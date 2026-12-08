package storage

import (
	"context"

	"github.com/heroiclabs/nakama-common/runtime"
)

// LeaderboardID is the non-resetting gold leaderboard.
const LeaderboardID = "gold"

// EnsureLeaderboard creates the gold leaderboard if it does not exist yet.
func EnsureLeaderboard(ctx context.Context, nk runtime.NakamaModule) error {
	return nk.LeaderboardCreate(ctx, LeaderboardID, true, "desc", "set", "", nil)
}

// SubmitGold writes the player's current gold to the leaderboard.
func SubmitGold(ctx context.Context, logger runtime.Logger, nk runtime.NakamaModule, userID, username string, gold int64) {
	if _, err := nk.LeaderboardRecordWrite(ctx, LeaderboardID, userID, username, gold, 0, nil, nil); err != nil {
		logger.Error("leaderboard submit failed user_id=%s gold=%d err=%v", userID, gold, err)
	}
}

// LeaderboardRecord is the transport shape returned by get_leaderboard.
type LeaderboardRecord struct {
	Rank     int64  `json:"rank"`
	Username string `json:"username"`
	Gold     int64  `json:"gold"`
}

// TopGold returns the top limit records ordered by gold descending.
func TopGold(ctx context.Context, nk runtime.NakamaModule, limit int) ([]LeaderboardRecord, error) {
	if limit <= 0 {
		limit = 20
	}
	if limit > 100 {
		limit = 100
	}
	records, _, _, _, err := nk.LeaderboardRecordsList(ctx, LeaderboardID, nil, limit, "", 0)
	if err != nil {
		return nil, err
	}
	out := make([]LeaderboardRecord, 0, len(records))
	for i, r := range records {
		rank := r.Rank
		if rank == 0 {
			rank = int64(i + 1)
		}
		username := ""
		if r.Username != nil {
			username = r.Username.Value
		}
		out = append(out, LeaderboardRecord{
			Rank:     rank,
			Username: username,
			Gold:     r.Score,
		})
	}
	return out, nil
}
