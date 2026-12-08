// Package storage persists player profiles (nickname, gold, record) into
// Nakama Storage with optimistic concurrency control.
package storage

import (
	"context"
	"encoding/json"
	"errors"
	"fmt"
	"strings"
	"unicode/utf8"

	"github.com/heroiclabs/nakama-common/api"
	"github.com/heroiclabs/nakama-common/runtime"
)

const (
	Collection   = "doudizhu_profile"
	Key          = "data"
	InitialGold  = int64(10000)
	NicknameMin  = 2
	NicknameMax  = 12
	maxRetries   = 6
)

// Profile is the persisted player record.
type Profile struct {
	Nickname string `json:"nickname"`
	Gold     int64  `json:"gold"`
	Games    int64  `json:"games"`
	Wins     int64  `json:"wins"`
}

// DefaultNickname derives a 2-12 character nickname from the presence username.
func DefaultNickname(username, userID string) string {
	name := strings.TrimSpace(username)
	if utf8.RuneCountInString(name) < NicknameMin {
		suffix := userID
		if len(suffix) > 4 {
			suffix = suffix[len(suffix)-4:]
		}
		name = "玩家" + suffix
	}
	return name
}

// ValidNickname reports whether nickname satisfies the 2-12 character rule.
func ValidNickname(nickname string) bool {
	n := utf8.RuneCountInString(strings.TrimSpace(nickname))
	return n >= NicknameMin && n <= NicknameMax
}

// GetOrCreate loads the profile, creating it with the initial gold on first use.
func GetOrCreate(ctx context.Context, logger runtime.Logger, nk runtime.NakamaModule, userID, username string) (*Profile, error) {
	objects, err := nk.StorageRead(ctx, []*runtime.StorageRead{{
		Collection: Collection,
		Key:        Key,
		UserID:     userID,
	}})
	if err != nil {
		return nil, fmt.Errorf("read profile: %w", err)
	}
	if len(objects) > 0 {
		return decode(objects[0])
	}

	p := &Profile{
		Nickname: DefaultNickname(username, userID),
		Gold:     InitialGold,
	}
	value, err := json.Marshal(p)
	if err != nil {
		return nil, err
	}
	_, err = nk.StorageWrite(ctx, []*runtime.StorageWrite{{
		Collection:      Collection,
		Key:             Key,
		UserID:          userID,
		Value:           string(value),
		Version:         "*",
		PermissionRead:  1,
		PermissionWrite: 0,
	}})
	if err != nil {
		// Another request may have created the profile concurrently.
		objects, readErr := nk.StorageRead(ctx, []*runtime.StorageRead{{
			Collection: Collection,
			Key:        Key,
			UserID:     userID,
		}})
		if readErr == nil && len(objects) > 0 {
			return decode(objects[0])
		}
		logger.Error("failed to create profile user_id=%s err=%v", userID, err)
		return nil, fmt.Errorf("create profile: %w", err)
	}
	if logger != nil {
		logger.Info("profile created user_id=%s gold=%d", userID, InitialGold)
	}
	return p, nil
}

// Update applies mutate to the latest profile version, retrying on OCC conflicts.
func Update(ctx context.Context, logger runtime.Logger, nk runtime.NakamaModule, userID string, mutate func(*Profile) error) (*Profile, error) {
	var lastErr error
	for attempt := 0; attempt < maxRetries; attempt++ {
		objects, err := nk.StorageRead(ctx, []*runtime.StorageRead{{
			Collection: Collection,
			Key:        Key,
			UserID:     userID,
		}})
		if err != nil {
			return nil, fmt.Errorf("read profile: %w", err)
		}

		var p Profile
		version := "*"
		if len(objects) > 0 {
			decoded, err := decode(objects[0])
			if err != nil {
				return nil, err
			}
			p = *decoded
			version = objects[0].Version
		} else {
			p = Profile{Nickname: DefaultNickname("", userID), Gold: InitialGold}
		}

		if err := mutate(&p); err != nil {
			return nil, err
		}

		value, err := json.Marshal(&p)
		if err != nil {
			return nil, err
		}
		_, err = nk.StorageWrite(ctx, []*runtime.StorageWrite{{
			Collection:      Collection,
			Key:             Key,
			UserID:          userID,
			Value:           string(value),
			Version:         version,
			PermissionRead:  1,
			PermissionWrite: 0,
		}})
		if err == nil {
			return &p, nil
		}
		lastErr = err
		if !isVersionConflict(err) {
			return nil, fmt.Errorf("write profile: %w", err)
		}
	}
	return nil, fmt.Errorf("profile update conflict after %d attempts: %w", maxRetries, lastErr)
}

func decode(object *api.StorageObject) (*Profile, error) {
	var p Profile
	if err := json.Unmarshal([]byte(object.Value), &p); err != nil {
		return nil, errors.New("corrupt profile record: " + err.Error())
	}
	return &p, nil
}

func isVersionConflict(err error) bool {
	if err == nil {
		return false
	}
	msg := strings.ToLower(err.Error())
	return strings.Contains(msg, "version") || strings.Contains(msg, "conflict")
}
