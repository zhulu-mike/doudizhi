package storage

import (
	"context"
	"encoding/json"

	"github.com/heroiclabs/nakama-common/runtime"
)

// HistoryCollection stores one record per finished game (system owned).
const HistoryCollection = "doudizhu_history"

// MatchRecordPlayer is one participant's outcome of a game.
type MatchRecordPlayer struct {
	Seat       int    `json:"seat"`
	UserID     string `json:"user_id"`
	Username   string `json:"username"`
	IsLandlord bool   `json:"is_landlord"`
	Win        bool   `json:"win"`
	Delta      int64  `json:"delta"`
	Gold       int64  `json:"gold"`
}

// MatchRecord is the persisted result of a single game.
type MatchRecord struct {
	RoomCode     string              `json:"room_code"`
	BaseScore    int64               `json:"base_score"`
	LandlordSeat int                 `json:"landlord_seat"`
	LandlordWin  bool                `json:"landlord_win"`
	Multiplier   int64               `json:"multiplier"`
	Spring       bool                `json:"spring"`
	BombCount    int                 `json:"bomb_count"`
	FinishedAt   int64               `json:"finished_at"`
	Players      []MatchRecordPlayer `json:"players"`
}

// WriteMatchRecord persists one finished game; failures are logged but do not
// affect settlement.
func WriteMatchRecord(ctx context.Context, logger runtime.Logger, nk runtime.NakamaModule, key string, record MatchRecord) {
	value, err := json.Marshal(record)
	if err != nil {
		logger.Error("marshal match record failed key=%s err=%v", key, err)
		return
	}
	_, err = nk.StorageWrite(ctx, []*runtime.StorageWrite{{
		Collection:      HistoryCollection,
		Key:             key,
		Value:           string(value),
		Version:         "*",
		PermissionRead:  0,
		PermissionWrite: 0,
	}})
	if err != nil {
		logger.Error("write match record failed key=%s err=%v", key, err)
	}
}
