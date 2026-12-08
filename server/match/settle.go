package match

import (
	"context"
	"fmt"
	"time"

	"github.com/heroiclabs/nakama-common/runtime"

	"doudizhu-server/game"
	"doudizhu-server/protocolpb"
	"doudizhu-server/storage"
)

// settle ends the game, applies gold/record changes and broadcasts the result.
func (st *State) settle(ctx context.Context, logger runtime.Logger, nk runtime.NakamaModule, dispatcher runtime.MatchDispatcher, winnerSeat int) {
	landlordWin := winnerSeat == st.LandlordSeat

	spring := false
	if landlordWin {
		spring = true
		for _, seat := range st.Seats {
			if seat != nil && seat.Index != st.LandlordSeat && seat.PlayedHands > 0 {
				spring = false
				break
			}
		}
	} else if landlord := st.Seats[st.LandlordSeat]; landlord != nil && landlord.PlayedHands == 1 {
		// Anti-spring: the landlord only ever played the opening hand.
		spring = true
	}

	bombs := st.BombCount
	if bombs > 20 {
		bombs = 20
	}
	multiplier := int64(1) << uint(bombs)
	if spring {
		multiplier *= 2
	}
	base := st.BaseScore

	results := make([]*protocolpb.SettleResult, 0, seatCount)
	players := make([]storage.MatchRecordPlayer, 0, seatCount)
	for _, seat := range st.Seats {
		if seat == nil {
			continue
		}
		isLandlord := seat.Index == st.LandlordSeat
		var nominal int64
		if isLandlord {
			if landlordWin {
				nominal = 2 * base * multiplier
			} else {
				nominal = -2 * base * multiplier
			}
		} else {
			if landlordWin {
				nominal = -base * multiplier
			} else {
				nominal = base * multiplier
			}
		}
		won := (isLandlord && landlordWin) || (!isLandlord && !landlordWin)

		if seat.IsBot {
			// Bots never touch Storage or the leaderboard; report simulated gold.
			results = append(results, &protocolpb.SettleResult{
				Seat:  int32(seat.Index),
				Delta: nominal,
				Gold:  storage.InitialGold + nominal,
				Cards: game.CardsToStrings(seat.Cards),
			})
			logger.Info("settle bot room_code=%s seat=%d is_landlord=%v won=%v nominal=%d gold=%d",
				st.RoomCode, seat.Index, isLandlord, won, nominal, storage.InitialGold+nominal)
			continue
		}

		var goldBefore, goldAfter int64
		updated, err := storage.Update(ctx, logger, nk, seat.UserID, func(p *storage.Profile) error {
			goldBefore = p.Gold
			p.Gold += nominal
			if p.Gold < 0 {
				p.Gold = 0
			}
			goldAfter = p.Gold
			p.Games++
			if won {
				p.Wins++
			}
			return nil
		})
		if err != nil {
			logger.Error("settle profile update failed room_code=%s user_id=%s err=%v", st.RoomCode, seat.UserID, err)
			if p, getErr := storage.GetOrCreate(ctx, logger, nk, seat.UserID, seat.Username); getErr == nil {
				goldBefore = p.Gold
				goldAfter = p.Gold
			}
		} else {
			goldAfter = updated.Gold
			storage.SubmitGold(ctx, logger, nk, seat.UserID, seat.Username, goldAfter)
		}

		results = append(results, &protocolpb.SettleResult{
			Seat:  int32(seat.Index),
			Delta: goldAfter - goldBefore,
			Gold:  goldAfter,
			Cards: game.CardsToStrings(seat.Cards),
		})
		players = append(players, storage.MatchRecordPlayer{
			Seat:       seat.Index,
			UserID:     seat.UserID,
			Username:   seat.Username,
			IsLandlord: isLandlord,
			Win:        won,
			Delta:      goldAfter - goldBefore,
			Gold:       goldAfter,
		})
		logger.Info("settle player room_code=%s seat=%d user_id=%s is_landlord=%v won=%v nominal=%d delta=%d gold=%d",
			st.RoomCode, seat.Index, seat.UserID, isLandlord, won, nominal, goldAfter-goldBefore, goldAfter)
	}

	if len(players) > 0 {
		storage.WriteMatchRecord(ctx, logger, nk, fmt.Sprintf("%s-%d", st.RecordKey, st.GameNo), storage.MatchRecord{
			RoomCode:     st.RoomCode,
			BaseScore:    base,
			LandlordSeat: st.LandlordSeat,
			LandlordWin:  landlordWin,
			Multiplier:   multiplier,
			Spring:       spring,
			BombCount:    st.BombCount,
			FinishedAt:   time.Now().Unix(),
			Players:      players,
		})
	}
	st.Phase = PhaseSettle
	st.Deadline = time.Now().Add(settleTimeout)
	st.LastPlay = nil
	st.CurrentSeat = -1
	for _, seat := range st.Seats {
		if seat != nil {
			seat.Ready = false
		}
	}

	broadcast(logger, dispatcher, st, OpSettle, &protocolpb.Settle{
		LandlordSeat: int32(st.LandlordSeat),
		LandlordWin:  landlordWin,
		Multiplier:   int32(multiplier),
		BaseScore:    int32(base),
		Spring:       spring,
		Results:      results,
	})
	for _, seat := range st.Seats {
		if seat != nil && seat.Connected {
			sendRoomState(logger, dispatcher, st, seat)
		}
	}
	updateLabel(dispatcher, st)
	logger.Info("settle room_code=%s landlord_seat=%d winner_seat=%d landlord_win=%v spring=%v multiplier=%d base=%d",
		st.RoomCode, st.LandlordSeat, winnerSeat, landlordWin, spring, multiplier, base)
}

// toWaitReady resets the table after the settle display window.
func (st *State) toWaitReady(logger runtime.Logger, dispatcher runtime.MatchDispatcher) {
	st.Phase = PhaseWaitReady
	st.Deadline = time.Time{}
	st.LandlordSeat = -1
	st.BottomCards = nil
	st.LastPlay = nil
	st.PassCount = 0
	st.BombCount = 0
	st.Redeals = 0
	st.PlayedCards = nil

	for i, seat := range st.Seats {
		if seat == nil {
			continue
		}
		if !seat.Connected {
			st.Seats[i] = nil
			continue
		}
		seat.Ready = seat.IsBot
		seat.Cards = nil
		seat.IsLandlord = false
		seat.PlayedHands = 0
	}

	for _, seat := range st.Seats {
		if seat != nil && seat.Connected {
			sendRoomState(logger, dispatcher, st, seat)
		}
	}
	updateLabel(dispatcher, st)
	if st.occupiedSeats() == 0 || (st.BotCount > 0 && st.humanSeats() == 0) {
		st.Terminated = true
		logger.Info("match terminates, no human players remain room_code=%s", st.RoomCode)
		return
	}
	logger.Info("match waiting for ready room_code=%s players=%d", st.RoomCode, st.occupiedSeats())
}
