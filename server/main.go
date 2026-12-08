package main

import (
	"context"
	"database/sql"
	"os"
	"strings"

	"github.com/heroiclabs/nakama-common/runtime"

	"doudizhu-server/match"
	"doudizhu-server/rpc"
	"doudizhu-server/storage"
)

// InitModule registers the authoritative match handler, lobby RPCs, the
// matchmaker hook and the gold leaderboard.
func InitModule(ctx context.Context, logger runtime.Logger, db *sql.DB, nk runtime.NakamaModule, initializer runtime.Initializer) error {
	match.SetProtoLogEnabled(strings.EqualFold(strings.TrimSpace(os.Getenv("DDZ_LOG_LEVEL")), "debug"))
	if err := initializer.RegisterMatch(match.ModuleName, func(ctx context.Context, logger runtime.Logger, db *sql.DB, nk runtime.NakamaModule) (runtime.Match, error) {
		return match.New(), nil
	}); err != nil {
		return err
	}

	rpcs := map[string]func(context.Context, runtime.Logger, *sql.DB, runtime.NakamaModule, string) (string, error){
		"get_profile":      rpc.GetProfile,
		"update_nickname":  rpc.UpdateNickname,
		"create_room":      rpc.CreateRoom,
		"join_room":        rpc.JoinRoom,
		"create_bot_match": rpc.CreateBotMatch,
		"get_leaderboard":  rpc.GetLeaderboard,
	}
	for id, fn := range rpcs {
		if err := initializer.RegisterRpc(id, fn); err != nil {
			return err
		}
	}

	if err := initializer.RegisterMatchmakerMatched(matchmakerMatched); err != nil {
		return err
	}

	if err := storage.EnsureLeaderboard(ctx, nk); err != nil {
		logger.Warn("failed to ensure gold leaderboard: %v", err)
	}

	logger.Info("doudizhu module loaded")
	return nil
}

// matchmakerMatched creates a 3-player quick match; Nakama moves the matched
// presences into the new authoritative match automatically.
func matchmakerMatched(ctx context.Context, logger runtime.Logger, db *sql.DB, nk runtime.NakamaModule, entries []runtime.MatchmakerEntry) (string, error) {
	logger.Info("matchmaker matched entries=%d", len(entries))
	if len(entries) != 3 {
		logger.Warn("ignoring matchmaker result with %d entries", len(entries))
		return "", nil
	}
	matchID, err := nk.MatchCreate(ctx, match.ModuleName, map[string]interface{}{
		"base_score": float64(rpc.QuickMatchBaseScore),
	})
	if err != nil {
		logger.Error("failed to create quick match err=%v", err)
		return "", err
	}
	logger.Info("quick match created match_id=%s", matchID)
	return matchID, nil
}
