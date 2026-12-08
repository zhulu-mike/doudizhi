package match

import (
	"context"

	"github.com/heroiclabs/nakama-common/runtime"

	"doudizhu-server/game"
)

// applyPlayCards validates and applies a card play from seat.
func (st *State) applyPlayCards(ctx context.Context, logger runtime.Logger, nk runtime.NakamaModule, dispatcher runtime.MatchDispatcher, seat *Seat, cardStrings []string) {
	cards, err := game.ParseCards(cardStrings)
	if err != nil {
		sendError(dispatcher, seat.Presence, ErrInvalidCards, "unknown card encoding")
		return
	}

	var lastPattern *game.Pattern
	if st.LastPlay != nil {
		p := st.LastPlay.Pattern
		lastPattern = &p
	}
	pattern, err := game.ValidatePlay(seat.Cards, cards, lastPattern)
	if err != nil {
		switch err {
		case game.ErrNotInHand:
			sendError(dispatcher, seat.Presence, ErrNotInHand, "cards are not in hand")
		case game.ErrCannotBeat:
			sendError(dispatcher, seat.Presence, ErrCannotBeat, "cards cannot beat the last play")
		default:
			sendError(dispatcher, seat.Presence, ErrInvalidCards, "illegal card combination")
		}
		return
	}

	remaining, err := game.RemoveCards(seat.Cards, cards)
	if err != nil {
		sendError(dispatcher, seat.Presence, ErrNotInHand, "cards are not in hand")
		return
	}
	seat.Cards = remaining
	seat.PlayedHands++

	st.LastPlay = &LastPlay{Seat: seat.Index, Cards: cards, Pattern: pattern}
	st.PassCount = 0
	if pattern.Type == game.PatternBomb || pattern.Type == game.PatternRocket {
		st.BombCount++
	}

	broadcast(dispatcher, st, OpPlayResult, map[string]interface{}{
		"seat":    seat.Index,
		"cards":   game.CardsToStrings(cards),
		"pattern": string(pattern.Type),
	})
	logger.Info("play room_code=%s seat=%d user_id=%s cards=%v pattern=%s remaining=%d bombs=%d",
		st.RoomCode, seat.Index, seat.UserID, game.CardsToStrings(cards), pattern.Type, len(seat.Cards), st.BombCount)

	if len(seat.Cards) == 0 {
		st.settle(ctx, logger, nk, dispatcher, seat.Index)
		return
	}

	st.CurrentSeat = st.nextSeat(seat.Index)
	st.Deadline = st.playDeadline()
	broadcast(dispatcher, st, OpTurn, st.turnPayload())
	updateLabel(dispatcher, st)
}

// applyPass records a pass and advances the turn (or starts a new round).
func (st *State) applyPass(logger runtime.Logger, dispatcher runtime.MatchDispatcher, seat *Seat) {
	if st.LastPlay == nil {
		sendError(dispatcher, seat.Presence, ErrInvalidCards, "cannot pass when leading the round")
		return
	}
	broadcast(dispatcher, st, OpPlayResult, map[string]interface{}{
		"seat": seat.Index,
		"pass": true,
	})
	logger.Info("pass room_code=%s seat=%d user_id=%s", st.RoomCode, seat.Index, seat.UserID)

	st.PassCount++
	st.CurrentSeat = st.nextSeat(st.CurrentSeat)
	if st.PassCount >= 2 {
		// Two consecutive passes: the last player to play leads a new round.
		st.CurrentSeat = st.LastPlay.Seat
		st.LastPlay = nil
		st.PassCount = 0
		st.Deadline = st.playDeadline()
		broadcast(dispatcher, st, OpTurn, st.turnPayload())
		updateLabel(dispatcher, st)
		return
	}

	st.Deadline = st.playDeadline()
	broadcast(dispatcher, st, OpTurn, st.turnPayload())
	updateLabel(dispatcher, st)
}

// autoAct implements the timeout policy. Bots use their own decision logic;
// human timeouts keep the original "lowest single or pass" fallback.
func (st *State) autoAct(ctx context.Context, logger runtime.Logger, nk runtime.NakamaModule, dispatcher runtime.MatchDispatcher) {
	seat := st.Seats[st.CurrentSeat]
	if seat == nil {
		return
	}

	if seat.IsBot {
		var last *game.Pattern
		if st.LastPlay != nil {
			p := st.LastPlay.Pattern
			last = &p
		}
		cards := botChoosePlay(seat.Cards, last)
		if len(cards) == 0 {
			if st.LastPlay == nil {
				logger.Warn("bot leading with empty hand room_code=%s seat=%d", st.RoomCode, seat.Index)
				return
			}
			logger.Info("bot pass room_code=%s seat=%d", st.RoomCode, seat.Index)
			st.applyPass(logger, dispatcher, seat)
			return
		}
		st.applyPlayCards(ctx, logger, nk, dispatcher, seat, game.CardsToStrings(cards))
		return
	}

	if st.LastPlay == nil {
		card, ok := game.SmallestSingle(seat.Cards)
		if !ok {
			logger.Warn("timeout with empty hand room_code=%s seat=%d", st.RoomCode, seat.Index)
			return
		}
		logger.Info("auto play lowest single room_code=%s seat=%d card=%s", st.RoomCode, seat.Index, card.String())
		st.applyPlayCards(ctx, logger, nk, dispatcher, seat, []string{card.String()})
		return
	}
	logger.Info("auto pass room_code=%s seat=%d", st.RoomCode, seat.Index)
	st.applyPass(logger, dispatcher, seat)
}

func (st *State) turnPayload() map[string]interface{} {
	return map[string]interface{}{
		"seat":        st.CurrentSeat,
		"deadline_ms": st.deadlineMs(),
		"new_round":   st.LastPlay == nil,
		"last_play":   lastPlayInfo(st),
	}
}
