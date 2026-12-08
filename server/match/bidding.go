package match

import (
	"context"
	"crypto/rand"
	"math/big"

	"github.com/heroiclabs/nakama-common/runtime"

	"doudizhu-server/game"
	"doudizhu-server/protocolpb"
)

// startDeal shuffles a fresh deck, deals 17 cards to each seat, and enters the
// bidding phase.
func (st *State) startDeal(ctx context.Context, logger runtime.Logger, nk runtime.NakamaModule, dispatcher runtime.MatchDispatcher) {
	if st.occupiedSeats() != seatCount {
		return
	}
	fromLobby := st.Phase == PhaseWaitReady || st.Phase == PhaseSettle

	deck := game.NewDeck()
	if err := game.Shuffle(deck); err != nil {
		logger.Error("shuffle failed room_code=%s err=%v", st.RoomCode, err)
		st.Terminated = true
		return
	}

	st.Phase = PhaseBidding
	st.LandlordSeat = -1
	st.CurrentSeat = -1
	st.LastPlay = nil
	st.PassCount = 0
	st.BombCount = 0
	st.PlayedCards = nil
	st.BidsMade = 0
	if fromLobby {
		st.Redeals = 0
		st.GameNo++
	}
	for _, seat := range st.Seats {
		seat.Cards = make([]game.Card, 0, handSize)
		seat.IsLandlord = false
		seat.PlayedHands = 0
		seat.Ready = false
	}

	idx := 0
	for i := 0; i < handSize; i++ {
		for s := 0; s < seatCount; s++ {
			st.Seats[s].Cards = append(st.Seats[s].Cards, deck[idx])
			idx++
		}
	}
	st.BottomCards = make([]game.Card, bottomSize)
	copy(st.BottomCards, deck[idx:idx+bottomSize])

	for _, seat := range st.Seats {
		game.SortDesc(seat.Cards)
	}

	st.BiddingSeat = randomInt(seatCount)
	st.Deadline = st.bidDeadline()

	for _, seat := range st.Seats {
		send(logger, dispatcher, seat.Presence, OpDeal, &protocolpb.Deal{
			Hand:  game.CardsToStrings(seat.Cards),
			Phase: string(PhaseBidding),
		})
	}
	broadcast(logger, dispatcher, st, OpBidTurn, &protocolpb.BidTurn{
		Seat:       int32(st.BiddingSeat),
		DeadlineMs: st.deadlineMs(),
	})
	for _, seat := range st.Seats {
		if seat.Connected {
			sendRoomState(logger, dispatcher, st, seat)
		}
	}
	updateLabel(dispatcher, st)
	logger.Info("deal room_code=%s first_bidder=%d redeals=%d", st.RoomCode, st.BiddingSeat, st.Redeals)
}

// resolveBid applies a call/decline decision for the current bidding seat.
func (st *State) resolveBid(ctx context.Context, logger runtime.Logger, nk runtime.NakamaModule, dispatcher runtime.MatchDispatcher, call bool) {
	if st.Phase != PhaseBidding {
		return
	}
	seat := st.Seats[st.BiddingSeat]
	if seat == nil {
		return
	}

	if call {
		st.LandlordSeat = seat.Index
		seat.IsLandlord = true
		seat.Cards = append(seat.Cards, st.BottomCards...)
		game.SortDesc(seat.Cards)
		st.Phase = PhasePlaying
		st.CurrentSeat = seat.Index
		st.LastPlay = nil
		st.PassCount = 0
		st.Deadline = st.playDeadline()

		logger.Info("landlord decided room_code=%s seat=%d user_id=%s bottom=%v", st.RoomCode, seat.Index, seat.UserID, game.CardsToStrings(st.BottomCards))
		broadcast(logger, dispatcher, st, OpLandlord, &protocolpb.Landlord{
			Seat:        int32(seat.Index),
			BottomCards: game.CardsToStrings(st.BottomCards),
		})
		broadcast(logger, dispatcher, st, OpTurn, &protocolpb.Turn{
			Seat:       int32(st.CurrentSeat),
			DeadlineMs: st.deadlineMs(),
			NewRound:   true,
			LastPlay:   lastPlayInfo(st),
		})
		for _, s := range st.Seats {
			if s.Connected {
				sendRoomState(logger, dispatcher, st, s)
			}
		}
		updateLabel(dispatcher, st)
		return
	}

	st.BidsMade++
	logger.Info("bid declined room_code=%s seat=%d bids_made=%d", st.RoomCode, seat.Index, st.BidsMade)

	if st.BidsMade >= seatCount {
		st.Redeals++
		if st.Redeals > maxRedeals {
			logger.Warn("all players declined bidding, terminating room_code=%s redeals=%d", st.RoomCode, st.Redeals-1)
			st.Terminated = true
			return
		}
		logger.Info("redealing room_code=%s redeal=%d", st.RoomCode, st.Redeals)
		st.startDeal(ctx, logger, nk, dispatcher)
		return
	}

	st.BiddingSeat = st.nextSeat(st.BiddingSeat)
	st.Deadline = st.bidDeadline()
	broadcast(logger, dispatcher, st, OpBidTurn, &protocolpb.BidTurn{
		Seat:       int32(st.BiddingSeat),
		DeadlineMs: st.deadlineMs(),
	})
}

func randomInt(n int) int {
	if n <= 0 {
		return 0
	}
	v, err := rand.Int(rand.Reader, big.NewInt(int64(n)))
	if err != nil {
		return 0
	}
	return int(v.Int64())
}
