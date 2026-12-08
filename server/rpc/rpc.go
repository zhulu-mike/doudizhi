// Package rpc implements the lobby-level RPCs used by the client.
package rpc

import (
	"context"
	"crypto/rand"
	"database/sql"
	"encoding/json"
	"errors"
	"fmt"
	"math/big"
	"strings"
	"sync"

	"github.com/heroiclabs/nakama-common/runtime"

	"doudizhu-server/storage"
)

const (
	// MatchModule is the registered authoritative match handler name.
	MatchModule = "doudizhu"
	// QuickMatchBaseScore is the fixed base score for quick match.
	QuickMatchBaseScore = 100
)

// rooms maps 6-digit room codes to authoritative match IDs. Match state itself
// lives in memory, so this in-process index is consistent with it.
var rooms sync.Map

// GetProfile returns the caller's persisted profile.
func GetProfile(ctx context.Context, logger runtime.Logger, db *sql.DB, nk runtime.NakamaModule, payload string) (string, error) {
	userID, err := userIDFromCtx(ctx)
	if err != nil {
		return "", err
	}
	profile, err := storage.GetOrCreate(ctx, logger, nk, userID, usernameFromCtx(ctx))
	if err != nil {
		return "", err
	}
	return marshal(profile)
}

// UpdateNickname validates and persists a new nickname.
func UpdateNickname(ctx context.Context, logger runtime.Logger, db *sql.DB, nk runtime.NakamaModule, payload string) (string, error) {
	userID, err := userIDFromCtx(ctx)
	if err != nil {
		return "", err
	}
	var req struct {
		Nickname string `json:"nickname"`
	}
	if err := decode(payload, &req); err != nil {
		return "", err
	}
	nickname := strings.TrimSpace(req.Nickname)
	if !storage.ValidNickname(nickname) {
		return "", fmt.Errorf("nickname must be %d-%d characters", storage.NicknameMin, storage.NicknameMax)
	}
	if _, err := storage.Update(ctx, logger, nk, userID, func(p *storage.Profile) error {
		p.Nickname = nickname
		return nil
	}); err != nil {
		return "", err
	}
	return marshal(map[string]bool{"ok": true})
}

// CreateRoom creates an authoritative match with a fresh 6-digit room code.
func CreateRoom(ctx context.Context, logger runtime.Logger, db *sql.DB, nk runtime.NakamaModule, payload string) (string, error) {
	userID, err := userIDFromCtx(ctx)
	if err != nil {
		return "", err
	}
	var req struct {
		BaseScore int64 `json:"base_score"`
	}
	if strings.TrimSpace(payload) != "" {
		if err := decode(payload, &req); err != nil {
			return "", err
		}
	}
	baseScore := req.BaseScore
	if baseScore <= 0 {
		baseScore = QuickMatchBaseScore
	}
	if baseScore > 100000 {
		return "", errors.New("base_score out of range")
	}

	code, err := reserveRoomCode()
	if err != nil {
		return "", err
	}
	matchID, err := nk.MatchCreate(ctx, MatchModule, map[string]interface{}{
		"base_score": float64(baseScore),
		"room_code":  code,
	})
	if err != nil {
		rooms.Delete(code)
		logger.Error("create_room failed user_id=%s err=%v", userID, err)
		return "", errors.New("failed to create room")
	}
	rooms.Store(code, matchID)
	logger.Info("room created user_id=%s room_code=%s match_id=%s base_score=%d", userID, code, matchID, baseScore)
	return marshal(map[string]string{"room_code": code, "match_id": matchID})
}

// CreateBotMatch creates a match filled with server-side bots. The caller (and
// any other human) joins the remaining seat(s) via the returned match_id.
func CreateBotMatch(ctx context.Context, logger runtime.Logger, db *sql.DB, nk runtime.NakamaModule, payload string) (string, error) {
	userID, err := userIDFromCtx(ctx)
	if err != nil {
		return "", err
	}
	bots := 2
	raw := strings.TrimSpace(payload)
	// The HTTP RPC gateway forwards the body verbatim, so accept both a raw
	// JSON object and a JSON-encoded string containing the object.
	if strings.HasPrefix(raw, "\"") {
		var inner string
		if err := json.Unmarshal([]byte(raw), &inner); err != nil {
			return "", errors.New("invalid JSON payload")
		}
		raw = strings.TrimSpace(inner)
	}
	if raw != "" {
		var req struct {
			Bots *int `json:"bots"`
		}
		if err := json.Unmarshal([]byte(raw), &req); err != nil {
			return "", errors.New("invalid JSON payload")
		}
		if req.Bots != nil {
			bots = *req.Bots
		}
	}
	if bots < 1 || bots > 3 {
		return "", errors.New("bots must be between 1 and 3")
	}

	matchID, err := nk.MatchCreate(ctx, MatchModule, map[string]interface{}{
		"base_score": float64(QuickMatchBaseScore),
		"bots":       float64(bots),
	})
	if err != nil {
		logger.Error("create_bot_match failed user_id=%s bots=%d err=%v", userID, bots, err)
		return "", errors.New("failed to create bot match")
	}
	logger.Info("bot match created user_id=%s match_id=%s bots=%d", userID, matchID, bots)
	return marshal(map[string]string{"match_id": matchID})
}

// JoinRoom resolves a room code to its match ID.
func JoinRoom(ctx context.Context, logger runtime.Logger, db *sql.DB, nk runtime.NakamaModule, payload string) (string, error) {
	userID, err := userIDFromCtx(ctx)
	if err != nil {
		return "", err
	}
	var req struct {
		RoomCode string `json:"room_code"`
	}
	if err := decode(payload, &req); err != nil {
		return "", err
	}
	code := strings.TrimSpace(req.RoomCode)
	value, ok := rooms.Load(code)
	if !ok {
		return "", errors.New("ROOM_NOT_FOUND")
	}
	matchID, _ := value.(string)
	if matchID == "" {
		return "", errors.New("ROOM_NOT_FOUND")
	}
	// Drop stale entries whose match has already terminated.
	if match, err := nk.MatchGet(ctx, matchID); err != nil || match == nil {
		rooms.Delete(code)
		return "", errors.New("ROOM_NOT_FOUND")
	}
	logger.Info("room joined user_id=%s room_code=%s match_id=%s", userID, code, matchID)
	return marshal(map[string]string{"match_id": matchID})
}

// GetLeaderboard returns the top gold records.
func GetLeaderboard(ctx context.Context, logger runtime.Logger, db *sql.DB, nk runtime.NakamaModule, payload string) (string, error) {
	var req struct {
		Limit int `json:"limit"`
	}
	if strings.TrimSpace(payload) != "" {
		if err := decode(payload, &req); err != nil {
			return "", err
		}
	}
	records, err := storage.TopGold(ctx, nk, req.Limit)
	if err != nil {
		logger.Error("get_leaderboard failed err=%v", err)
		return "", errors.New("failed to load leaderboard")
	}
	return marshal(map[string]interface{}{"records": records})
}

func reserveRoomCode() (string, error) {
	for i := 0; i < 32; i++ {
		n, err := rand.Int(rand.Reader, big.NewInt(1000000))
		if err != nil {
			return "", err
		}
		code := fmt.Sprintf("%06d", n.Int64())
		if _, loaded := rooms.LoadOrStore(code, ""); !loaded {
			return code, nil
		}
	}
	return "", errors.New("failed to allocate room code")
}

func userIDFromCtx(ctx context.Context) (string, error) {
	userID, ok := ctx.Value(runtime.RUNTIME_CTX_USER_ID).(string)
	if !ok || userID == "" {
		return "", errors.New("authentication required")
	}
	return userID, nil
}

func usernameFromCtx(ctx context.Context) string {
	username, _ := ctx.Value(runtime.RUNTIME_CTX_USERNAME).(string)
	return username
}

func decode(payload string, out interface{}) error {
	if strings.TrimSpace(payload) == "" {
		return errors.New("empty payload")
	}
	if err := json.Unmarshal([]byte(payload), out); err != nil {
		return errors.New("invalid JSON payload")
	}
	return nil
}

func marshal(v interface{}) (string, error) {
	b, err := json.Marshal(v)
	if err != nil {
		return "", err
	}
	return string(b), nil
}
