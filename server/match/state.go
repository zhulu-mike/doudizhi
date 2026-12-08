// Package match implements the authoritative Dou Dizhu match handler.
package match

import (
	"encoding/json"
	"math"
	"strconv"
	"time"

	"github.com/heroiclabs/nakama-common/runtime"
	"google.golang.org/protobuf/proto"

	"doudizhu-server/game"
	"doudizhu-server/protocolpb"
)

// ModuleName is the authoritative match handler identifier.
const ModuleName = "doudizhu"

// Match data opcodes (protocol v1).
const (
	OpReady      int64 = 1
	OpRoomState  int64 = 2
	OpDeal       int64 = 3
	OpBid        int64 = 4
	OpBidTurn    int64 = 5
	OpLandlord   int64 = 6
	OpPlay       int64 = 7
	OpPlayResult int64 = 8
	OpTurn       int64 = 9
	OpSettle     int64 = 10
	OpSnapshot   int64 = 11
	OpError      int64 = 12
	OpChat       int64 = 13
)

// Error codes.
const (
	ErrNotYourTurn    = "NOT_YOUR_TURN"
	ErrInvalidPhase   = "INVALID_PHASE"
	ErrInvalidCards   = "INVALID_CARDS"
	ErrCannotBeat     = "CANNOT_BEAT"
	ErrNotInHand      = "NOT_IN_HAND"
	ErrAlreadyReady   = "ALREADY_READY"
	ErrRoomFull       = "ROOM_FULL"
	ErrRoomNotFound   = "ROOM_NOT_FOUND"
	ErrNotEnoughGold  = "NOT_ENOUGH_GOLD"
	ErrNotInRoom      = "NOT_IN_ROOM"
)

// Phase is the match state machine phase.
type Phase string

const (
	PhaseWaitReady Phase = "wait_ready"
	PhaseBidding   Phase = "bidding"
	PhasePlaying   Phase = "playing"
	PhaseSettle    Phase = "settle"
)

const (
	seatCount     = 3
	handSize      = 17
	bottomSize    = 3
	turnTimeout   = 30 * time.Second
	bidTimeout    = 30 * time.Second
	settleTimeout = 8 * time.Second
	disconnectTTL = 5 * time.Minute
	maxRedeals    = 3
	botThinkDelay = 800 * time.Millisecond
)

// Seat is a player slot inside a match.
type Seat struct {
	Index       int
	UserID      string
	Username    string
	SessionID   string
	Presence    runtime.Presence
	Ready       bool
	Connected   bool
	Cards       []game.Card
	IsLandlord  bool
	IsBot       bool
	PlayedHands int
}

// LastPlay is the currently unbeaten play on the table.
type LastPlay struct {
	Seat    int
	Cards   []game.Card
	Pattern game.Pattern
}

// State is the in-memory match state.
type State struct {
	BaseScore   int64
	RoomCode    string
	Phase       Phase
	Seats       [seatCount]*Seat
	BottomCards []game.Card
	BotCount    int

	LandlordSeat int
	CurrentSeat  int
	LastPlay     *LastPlay
	PassCount    int
	Deadline     time.Time

	BombCount   int
	Redeals     int
	PlayedCards []game.Card
	BiddingSeat int
	BidsMade    int
	GameNo      int
	RecordKey   string

	AllDisconnectedSince time.Time
	Terminated           bool
}

// NewState builds a fresh match state from match parameters.
func NewState(params map[string]interface{}) *State {
	st := &State{
		BaseScore:    paramInt64(params, "base_score", 100),
		RoomCode:    paramString(params, "room_code"),
		Phase:       PhaseWaitReady,
		LandlordSeat: -1,
		BiddingSeat:  -1,
		CurrentSeat:  -1,
		RecordKey:    strconv.FormatInt(time.Now().UnixNano(), 10),
	}
	if st.BaseScore <= 0 {
		st.BaseScore = 100
	}
	bots := int(math.Round(paramFloat64(params, "bots", 0)))
	if bots < 0 {
		bots = 0
	}
	if bots > seatCount {
		bots = seatCount
	}
	st.BotCount = bots
	return st
}

func (st *State) seatIndexByUserID(userID string) int {
	for i, seat := range st.Seats {
		if seat != nil && seat.UserID == userID {
			return i
		}
	}
	return -1
}

func (st *State) seatIndexByPresence(p runtime.Presence) int {
	if p == nil {
		return -1
	}
	return st.seatIndexByUserID(p.GetUserId())
}

func (st *State) freeSeat() int {
	for i, seat := range st.Seats {
		if seat == nil {
			return i
		}
	}
	return -1
}

func (st *State) occupiedSeats() int {
	n := 0
	for _, seat := range st.Seats {
		if seat != nil {
			n++
		}
	}
	return n
}

// humanSeats counts non-bot seats, including disconnected ones that still hold
// their slot during a game.
func (st *State) humanSeats() int {
	n := 0
	for _, seat := range st.Seats {
		if seat != nil && !seat.IsBot {
			n++
		}
	}
	return n
}

// anyHumanConnected reports whether at least one human presence is attached.
func (st *State) anyHumanConnected() bool {
	for _, seat := range st.Seats {
		if seat != nil && !seat.IsBot && seat.Connected {
			return true
		}
	}
	return false
}

func (st *State) allReady() bool {
	for _, seat := range st.Seats {
		if seat == nil || !seat.Ready {
			return false
		}
	}
	return true
}

func (st *State) nextSeat(from int) int {
	for step := 1; step <= seatCount; step++ {
		idx := (from + step) % seatCount
		if st.Seats[idx] != nil {
			return idx
		}
	}
	return from
}

func (st *State) presences() []runtime.Presence {
	out := make([]runtime.Presence, 0, seatCount)
	for _, seat := range st.Seats {
		if seat != nil && seat.Presence != nil && seat.Connected {
			out = append(out, seat.Presence)
		}
	}
	return out
}

func (st *State) deadlineMs() int64 {
	if st.Deadline.IsZero() {
		return 0
	}
	remain := time.Until(st.Deadline).Milliseconds()
	if remain < 0 {
		return 0
	}
	return remain
}

func (st *State) seatInfo(seat *Seat) *protocolpb.SeatInfo {
	return &protocolpb.SeatInfo{
		Seat:       int32(seat.Index),
		UserId:     seat.UserID,
		Username:   seat.Username,
		Ready:      seat.Ready,
		Connected:  seat.Connected,
		CardsCount: int32(len(seat.Cards)),
		IsLandlord: seat.IsLandlord,
	}
}

func (st *State) seatInfos() []*protocolpb.SeatInfo {
	out := make([]*protocolpb.SeatInfo, 0, seatCount)
	for _, seat := range st.Seats {
		if seat != nil {
			out = append(out, st.seatInfo(seat))
		}
	}
	return out
}

func send(logger runtime.Logger, dispatcher runtime.MatchDispatcher, presence runtime.Presence, opcode int64, payload proto.Message) {
	if presence == nil || payload == nil {
		return
	}
	data, err := proto.Marshal(payload)
	if err != nil {
		return
	}
	logProto(logger, "send", opcode, payload)
	_ = dispatcher.BroadcastMessage(opcode, data, []runtime.Presence{presence}, presence, true)
}

func broadcast(logger runtime.Logger, dispatcher runtime.MatchDispatcher, st *State, opcode int64, payload proto.Message) {
	if payload == nil {
		return
	}
	data, err := proto.Marshal(payload)
	if err != nil {
		return
	}
	logProto(logger, "send", opcode, payload)
	_ = dispatcher.BroadcastMessage(opcode, data, st.presences(), nil, true)
}

func sendError(logger runtime.Logger, dispatcher runtime.MatchDispatcher, presence runtime.Presence, code, msg string) {
	send(logger, dispatcher, presence, OpError, &protocolpb.ErrorMessage{Code: code, Msg: msg})
}

func paramInt64(params map[string]interface{}, key string, def int64) int64 {
	v, ok := params[key]
	if !ok {
		return def
	}
	switch n := v.(type) {
	case float64:
		return int64(n)
	case float32:
		return int64(n)
	case int:
		return int64(n)
	case int64:
		return n
	case json.Number:
		if i, err := n.Int64(); err == nil {
			return i
		}
	}
	return def
}

func paramString(params map[string]interface{}, key string) string {
	if v, ok := params[key].(string); ok {
		return v
	}
	return ""
}

func paramFloat64(params map[string]interface{}, key string, def float64) float64 {
	v, ok := params[key]
	if !ok {
		return def
	}
	switch n := v.(type) {
	case float64:
		return n
	case float32:
		return float64(n)
	case int:
		return float64(n)
	case int64:
		return float64(n)
	case json.Number:
		if f, err := n.Float64(); err == nil {
			return f
		}
	}
	return def
}
