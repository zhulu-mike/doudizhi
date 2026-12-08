package match

import (
	"context"
	"database/sql"
	"encoding/json"
	"fmt"
	"time"

	"github.com/heroiclabs/nakama-common/runtime"
	"google.golang.org/protobuf/proto"

	"doudizhu-server/game"
	"doudizhu-server/protocolpb"
	"doudizhu-server/storage"
)

// Match implements runtime.Match for Dou Dizhu.
type Match struct{}

// New returns a new match handler instance.
func New() runtime.Match {
	return &Match{}
}

// MatchInit creates the in-memory match state.
func (m *Match) MatchInit(ctx context.Context, logger runtime.Logger, db *sql.DB, nk runtime.NakamaModule, params map[string]interface{}) (interface{}, int, string) {
	st := NewState(params)
	for i := 0; i < st.BotCount; i++ {
		st.Seats[i] = &Seat{
			Index:     i,
			UserID:    fmt.Sprintf("bot:%d", i),
			Username:  botNames[i],
			Ready:     true,
			Connected: true,
			IsBot:     true,
		}
	}
	logger.Info("match init room_code=%s base_score=%d bots=%d", st.RoomCode, st.BaseScore, st.BotCount)
	label, _ := json.Marshal(map[string]interface{}{
		"room_code":  st.RoomCode,
		"base_score": st.BaseScore,
		"phase":      string(st.Phase),
	})
	return st, 1, string(label)
}

// MatchJoinAttempt validates whether a presence may enter the match.
func (m *Match) MatchJoinAttempt(ctx context.Context, logger runtime.Logger, db *sql.DB, nk runtime.NakamaModule, dispatcher runtime.MatchDispatcher, tick int64, state interface{}, presence runtime.Presence, metadata map[string]string) (interface{}, bool, string) {
	st := state.(*State)
	if st.Terminated {
		return state, false, "MATCH_TERMINATED"
	}
	if st.seatIndexByUserID(presence.GetUserId()) >= 0 {
		return state, true, ""
	}
	if st.Phase != PhaseWaitReady || st.freeSeat() < 0 {
		return state, false, ErrRoomFull
	}
	profile, err := storage.GetOrCreate(ctx, logger, nk, presence.GetUserId(), presence.GetUsername())
	if err != nil {
		logger.Error("join attempt profile error user_id=%s err=%v", presence.GetUserId(), err)
		return state, false, "PROFILE_ERROR"
	}
	if profile.Gold < st.BaseScore {
		return state, false, ErrNotEnoughGold
	}
	return state, true, ""
}

// MatchJoin binds presences to seats and sends the initial state.
func (m *Match) MatchJoin(ctx context.Context, logger runtime.Logger, db *sql.DB, nk runtime.NakamaModule, dispatcher runtime.MatchDispatcher, tick int64, state interface{}, presences []runtime.Presence) interface{} {
	st := state.(*State)
	for _, presence := range presences {
		seatIdx := st.seatIndexByUserID(presence.GetUserId())
		if seatIdx >= 0 {
			seat := st.Seats[seatIdx]
			seat.Connected = true
			seat.Presence = presence
			seat.SessionID = presence.GetSessionId()
			logger.Info("seat reconnected room_code=%s seat=%d user_id=%s phase=%s", st.RoomCode, seat.Index, seat.UserID, st.Phase)
			continue
		}

		seatIdx = st.freeSeat()
		if seatIdx < 0 {
			logger.Warn("match join without free seat user_id=%s", presence.GetUserId())
			continue
		}
		nickname := storage.DefaultNickname(presence.GetUsername(), presence.GetUserId())
		if profile, err := storage.GetOrCreate(ctx, logger, nk, presence.GetUserId(), presence.GetUsername()); err == nil {
			nickname = profile.Nickname
		}
		st.Seats[seatIdx] = &Seat{
			Index:     seatIdx,
			UserID:    presence.GetUserId(),
			Username:  nickname,
			SessionID: presence.GetSessionId(),
			Presence:  presence,
			Connected: true,
		}
		logger.Info("seat joined room_code=%s seat=%d user_id=%s", st.RoomCode, seatIdx, presence.GetUserId())
	}

	for _, seat := range st.Seats {
		if seat != nil && seat.Connected {
			sendRoomState(logger, dispatcher, st, seat)
			if st.Phase != PhaseWaitReady {
				sendSnapshot(logger, dispatcher, st, seat)
			}
		}
	}
	updateLabel(dispatcher, st)
	return st
}

// MatchLeave handles disconnects. Seats are only released before the game starts.
func (m *Match) MatchLeave(ctx context.Context, logger runtime.Logger, db *sql.DB, nk runtime.NakamaModule, dispatcher runtime.MatchDispatcher, tick int64, state interface{}, presences []runtime.Presence) interface{} {
	st := state.(*State)
	for _, presence := range presences {
		seatIdx := st.seatIndexByUserID(presence.GetUserId())
		if seatIdx < 0 {
			continue
		}
		seat := st.Seats[seatIdx]
		seat.Connected = false
		seat.Presence = nil
		seat.SessionID = ""
		if st.Phase == PhaseWaitReady {
			st.Seats[seatIdx] = nil
			logger.Info("seat released room_code=%s seat=%d user_id=%s", st.RoomCode, seatIdx, seat.UserID)
			if st.occupiedSeats() == 0 {
				st.Terminated = true
			}
		} else {
			logger.Info("seat disconnected room_code=%s seat=%d user_id=%s phase=%s", st.RoomCode, seatIdx, seat.UserID, st.Phase)
		}
	}
	if !st.anyHumanConnected() {
		st.AllDisconnectedSince = time.Now()
		logger.Warn("all humans disconnected room_code=%s", st.RoomCode)
	}
	if st.BotCount > 0 && !st.anyHumanConnected() {
		st.Terminated = true
		logger.Info("bot match terminates, no human players remain room_code=%s", st.RoomCode)
	}
	for _, seat := range st.Seats {
		if seat != nil && seat.Connected {
			sendRoomState(logger, dispatcher, st, seat)
		}
	}
	updateLabel(dispatcher, st)
	return st
}

// MatchLoop processes client messages and drives timers.
func (m *Match) MatchLoop(ctx context.Context, logger runtime.Logger, db *sql.DB, nk runtime.NakamaModule, dispatcher runtime.MatchDispatcher, tick int64, state interface{}, messages []runtime.MatchData) interface{} {
	st := state.(*State)
	if st.Terminated {
		return nil
	}

	st.handleMessages(ctx, logger, db, nk, dispatcher, messages)
	if st.Terminated {
		return nil
	}

	now := time.Now()
	if st.occupiedSeats() > 0 && !st.anyHumanConnected() {
		if st.AllDisconnectedSince.IsZero() {
			st.AllDisconnectedSince = now
		} else if now.Sub(st.AllDisconnectedSince) >= disconnectTTL {
			logger.Warn("match terminating after disconnect timeout room_code=%s", st.RoomCode)
			return nil
		}
	} else {
		st.AllDisconnectedSince = time.Time{}
	}

	switch st.Phase {
	case PhaseWaitReady:
		if st.occupiedSeats() == seatCount && st.allReady() {
			st.startDeal(ctx, logger, nk, dispatcher)
		}
	case PhaseBidding:
		if !st.Deadline.IsZero() && now.After(st.Deadline) {
			seat := st.Seats[st.BiddingSeat]
			if seat != nil && seat.IsBot {
				call := botShouldBid(seat.Cards, st.BidsMade >= seatCount-1)
				logger.Info("bot bid room_code=%s seat=%d call=%v", st.RoomCode, seat.Index, call)
				st.resolveBid(ctx, logger, nk, dispatcher, call)
			} else {
				logger.Info("bid timeout room_code=%s seat=%d", st.RoomCode, st.BiddingSeat)
				st.resolveBid(ctx, logger, nk, dispatcher, false)
			}
		}
	case PhasePlaying:
		if !st.Deadline.IsZero() && now.After(st.Deadline) {
			logger.Info("play timeout room_code=%s seat=%d", st.RoomCode, st.CurrentSeat)
			st.autoAct(ctx, logger, nk, dispatcher)
		}
	case PhaseSettle:
		if !st.Deadline.IsZero() && now.After(st.Deadline) {
			st.toWaitReady(logger, dispatcher)
		}
	}

	if st.Terminated {
		return nil
	}
	return st
}

// MatchTerminate is called when the match is shut down.
func (m *Match) MatchTerminate(ctx context.Context, logger runtime.Logger, db *sql.DB, nk runtime.NakamaModule, dispatcher runtime.MatchDispatcher, tick int64, state interface{}, graceSeconds int) interface{} {
	st := state.(*State)
	st.Terminated = true
	logger.Info("match terminated room_code=%s phase=%s grace=%d", st.RoomCode, st.Phase, graceSeconds)
	return st
}

// MatchSignal accepts out-of-band signals; "terminate" ends the match.
func (m *Match) MatchSignal(ctx context.Context, logger runtime.Logger, db *sql.DB, nk runtime.NakamaModule, dispatcher runtime.MatchDispatcher, tick int64, state interface{}, data string) (interface{}, string) {
	st := state.(*State)
	if data == "terminate" {
		st.Terminated = true
	}
	return st, "ok"
}

func (st *State) handleMessages(ctx context.Context, logger runtime.Logger, db *sql.DB, nk runtime.NakamaModule, dispatcher runtime.MatchDispatcher, messages []runtime.MatchData) {
	for _, msg := range messages {
		// A MatchData value is itself the sender presence in the Go runtime.
		presence := runtime.Presence(msg)
		seatIdx := st.seatIndexByPresence(presence)
		if seatIdx < 0 {
			sendError(logger, dispatcher, presence, ErrNotInRoom, "player is not seated in this match")
			continue
		}
		seat := st.Seats[seatIdx]
		// Refresh the presence binding; reconnects may produce a new session.
		seat.Presence = presence
		seat.Connected = true
		seat.SessionID = presence.GetSessionId()

		switch msg.GetOpCode() {
		case OpReady:
			st.handleReady(logger, nk, dispatcher, seat, msg.GetData())
		case OpBid:
			st.handleBid(ctx, logger, nk, dispatcher, seat, msg.GetData())
		case OpPlay:
			st.handlePlay(ctx, logger, nk, dispatcher, seat, msg.GetData())
		case OpChat:
			st.handleChat(logger, dispatcher, seat, msg.GetData())
		default:
			sendError(logger, dispatcher, presence, ErrInvalidPhase, "unknown opcode")
		}
		if st.Terminated {
			return
		}
	}
}

func (st *State) handleReady(logger runtime.Logger, nk runtime.NakamaModule, dispatcher runtime.MatchDispatcher, seat *Seat, data []byte) {
	if st.Phase != PhaseWaitReady && st.Phase != PhaseSettle {
		sendError(logger, dispatcher, seat.Presence, ErrInvalidPhase, "ready is not allowed in phase "+string(st.Phase))
		return
	}
	var req protocolpb.ReadyRequest
	if len(data) > 0 {
		if err := proto.Unmarshal(data, &req); err != nil {
			sendError(logger, dispatcher, seat.Presence, ErrInvalidPhase, "invalid ready payload")
			return
		}
	}
	logProto(logger, "recv", OpReady, &req)
	ready := true
	if len(data) > 0 {
		ready = req.Ready
	}
	if ready && seat.Ready {
		sendError(logger, dispatcher, seat.Presence, ErrAlreadyReady, "player is already ready")
		return
	}
	seat.Ready = ready
	logger.Info("ready room_code=%s seat=%d ready=%v", st.RoomCode, seat.Index, ready)
	for _, s := range st.Seats {
		if s != nil && s.Connected {
			sendRoomState(logger, dispatcher, st, s)
		}
	}
	if st.occupiedSeats() == seatCount && st.allReady() {
		st.startDeal(context.Background(), logger, nk, dispatcher)
	}
}

func (st *State) handleBid(ctx context.Context, logger runtime.Logger, nk runtime.NakamaModule, dispatcher runtime.MatchDispatcher, seat *Seat, data []byte) {
	if st.Phase != PhaseBidding {
		sendError(logger, dispatcher, seat.Presence, ErrInvalidPhase, "bid is not allowed in phase "+string(st.Phase))
		return
	}
	if seat.Index != st.BiddingSeat {
		sendError(logger, dispatcher, seat.Presence, ErrNotYourTurn, "it is not this seat's bid turn")
		return
	}
	var req protocolpb.BidRequest
	if len(data) > 0 {
		if err := proto.Unmarshal(data, &req); err != nil {
			sendError(logger, dispatcher, seat.Presence, ErrInvalidPhase, "invalid bid payload")
			return
		}
	}
	logProto(logger, "recv", OpBid, &req)
	st.resolveBid(ctx, logger, nk, dispatcher, req.Call)
}

func (st *State) handlePlay(ctx context.Context, logger runtime.Logger, nk runtime.NakamaModule, dispatcher runtime.MatchDispatcher, seat *Seat, data []byte) {
	if st.Phase != PhasePlaying {
		sendError(logger, dispatcher, seat.Presence, ErrInvalidPhase, "play is not allowed in phase "+string(st.Phase))
		return
	}
	if seat.Index != st.CurrentSeat {
		sendError(logger, dispatcher, seat.Presence, ErrNotYourTurn, "it is not this seat's turn")
		return
	}
	var req protocolpb.PlayRequest
	if err := proto.Unmarshal(data, &req); err != nil {
		sendError(logger, dispatcher, seat.Presence, ErrInvalidCards, "invalid play payload")
		return
	}
	logProto(logger, "recv", OpPlay, &req)
	if req.Pass {
		st.applyPass(logger, dispatcher, seat)
		return
	}
	st.applyPlayCards(ctx, logger, nk, dispatcher, seat, req.Cards)
}

func (st *State) handleChat(logger runtime.Logger, dispatcher runtime.MatchDispatcher, seat *Seat, data []byte) {
	var req protocolpb.ChatRequest
	if err := proto.Unmarshal(data, &req); err != nil {
		sendError(logger, dispatcher, seat.Presence, ErrInvalidPhase, "invalid chat payload")
		return
	}
	logProto(logger, "recv", OpChat, &req)
	broadcast(logger, dispatcher, st, OpChat, &protocolpb.Chat{
		Seat:     int32(seat.Index),
		TextId:   req.TextId,
		Username: seat.Username,
	})
}

func sendRoomState(logger runtime.Logger, dispatcher runtime.MatchDispatcher, st *State, seat *Seat) {
	send(logger, dispatcher, seat.Presence, OpRoomState, &protocolpb.RoomState{
		RoomCode: st.RoomCode,
		Phase:    string(st.Phase),
		MySeat:   int32(seat.Index),
		Seats:    st.seatInfos(),
	})
}

func sendSnapshot(logger runtime.Logger, dispatcher runtime.MatchDispatcher, st *State, seat *Seat) {
	lastPlay := lastPlayInfo(st)
	bottom := []string{}
	if st.LandlordSeat >= 0 {
		bottom = game.CardsToStrings(st.BottomCards)
	}
	deadline := int64(0)
	if st.Phase == PhaseBidding || st.Phase == PhasePlaying {
		deadline = st.deadlineMs()
	}
	turnSeat := -1
	switch st.Phase {
	case PhaseBidding:
		turnSeat = st.BiddingSeat
	case PhasePlaying:
		turnSeat = st.CurrentSeat
	}
	send(logger, dispatcher, seat.Presence, OpSnapshot, &protocolpb.Snapshot{
		Phase:        string(st.Phase),
		MySeat:       int32(seat.Index),
		Hand:         game.CardsToStrings(seat.Cards),
		Seats:        st.seatInfos(),
		LandlordSeat: int32(st.LandlordSeat),
		BottomCards:  bottom,
		LastPlay:     lastPlay,
		TurnSeat:     int32(turnSeat),
		DeadlineMs:   deadline,
	})
}

func lastPlayInfo(st *State) *protocolpb.LastPlay {
	if st.LastPlay == nil {
		return nil
	}
	return &protocolpb.LastPlay{
		Seat:  int32(st.LastPlay.Seat),
		Cards: game.CardsToStrings(st.LastPlay.Cards),
	}
}

func updateLabel(dispatcher runtime.MatchDispatcher, st *State) {
	label, err := json.Marshal(map[string]interface{}{
		"room_code":  st.RoomCode,
		"base_score": st.BaseScore,
		"phase":      string(st.Phase),
		"players":    st.occupiedSeats(),
	})
	if err == nil {
		_ = dispatcher.MatchLabelUpdate(string(label))
	}
}
