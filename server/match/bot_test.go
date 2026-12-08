package match

import (
	"testing"

	"doudizhu-server/game"
)

func botTestCards(t *testing.T, in ...string) []game.Card {
	t.Helper()
	cards, err := game.ParseCards(in)
	if err != nil {
		t.Fatalf("ParseCards(%v): %v", in, err)
	}
	return cards
}

func botTestPattern(t *testing.T, in ...string) game.Pattern {
	t.Helper()
	p, ok := game.Identify(botTestCards(t, in...))
	if !ok {
		t.Fatalf("Identify(%v) failed", in)
	}
	return p
}

// newBotTestContext 构造一个「座位 0 是农民、座位 2 是地主」的默认上下文。
func newBotTestContext(t *testing.T, hand []game.Card, last *game.Pattern) *botContext {
	t.Helper()
	ctx := &botContext{
		Seat:         0,
		Hand:         hand,
		LandlordSeat: 2,
		Remaining:    [seatCount]int{len(hand), 10, 10},
	}
	if last != nil {
		ctx.Last = last
		ctx.LastSeat = 2
	}
	return ctx
}

func assertBotPlay(t *testing.T, hand, cards []game.Card, last *game.Pattern) {
	t.Helper()
	if len(cards) == 0 {
		t.Fatal("bot returned no cards")
	}
	if _, err := game.ValidatePlay(hand, cards, last); err != nil {
		t.Fatalf("bot play %v rejected: %v", game.CardsToStrings(cards), err)
	}
}

func TestBotLeadsStructureInsteadOfLowestSingle(t *testing.T) {
	hand := botTestCards(t, "3s", "4s", "5s", "6s", "7s", "8s", "9s", "Ks", "Kh")
	ctx := newBotTestContext(t, hand, nil)
	cards := botChoosePlay(ctx)
	assertBotPlay(t, hand, cards, nil)
	p, ok := game.Identify(cards)
	if !ok || p.Type != game.PatternStraight || p.MainRank != 9 {
		t.Fatalf("lead = %v, want straight 3-9", game.CardsToStrings(cards))
	}
}

func TestBotPlaysWholeHandWhenItIsAPattern(t *testing.T) {
	hand := botTestCards(t, "3s", "4s", "5s", "6s", "7s")
	ctx := newBotTestContext(t, hand, nil)
	cards := botChoosePlay(ctx)
	if len(cards) != len(hand) {
		t.Fatalf("lead = %v, want whole hand", game.CardsToStrings(cards))
	}
}

func TestBotFollowsSingleWithCheapest(t *testing.T) {
	hand := botTestCards(t, "4s", "6h", "9c")
	last := botTestPattern(t, "5s")
	ctx := newBotTestContext(t, hand, &last)
	cards := botChoosePlay(ctx)
	assertBotPlay(t, hand, cards, &last)
	if len(cards) != 1 || cards[0].Rank != 6 {
		t.Fatalf("follow single = %v, want single 6", game.CardsToStrings(cards))
	}
}

func TestBotFollowsPair(t *testing.T) {
	hand := botTestCards(t, "4s", "4h", "6s", "6h", "9d")
	last := botTestPattern(t, "5s", "5h")
	ctx := newBotTestContext(t, hand, &last)
	cards := botChoosePlay(ctx)
	assertBotPlay(t, hand, cards, &last)
	if len(cards) != 2 || cards[0].Rank != 6 || cards[1].Rank != 6 {
		t.Fatalf("follow pair = %v, want pair of 6", game.CardsToStrings(cards))
	}
}

func TestBotPassesTeammatePlay(t *testing.T) {
	hand := botTestCards(t, "4s", "6h", "9c")
	last := botTestPattern(t, "5s")
	ctx := newBotTestContext(t, hand, &last)
	ctx.LastIsMate = true
	ctx.LastSeat = 1
	if cards := botChoosePlay(ctx); len(cards) != 0 {
		t.Fatalf("expected pass to teammate, got %v", game.CardsToStrings(cards))
	}
}

func TestBotFeedsTeammateWithLowestSingle(t *testing.T) {
	hand := botTestCards(t, "4s", "9c")
	ctx := newBotTestContext(t, hand, nil)
	ctx.Remaining[1] = 1 // 队友只剩一张
	cards := botChoosePlay(ctx)
	assertBotPlay(t, hand, cards, nil)
	if len(cards) != 1 || cards[0].Rank != 4 {
		t.Fatalf("feed = %v, want single 4", game.CardsToStrings(cards))
	}
}

func TestBotAvoidsLowSingleWhenLandlordHasOneCard(t *testing.T) {
	hand := botTestCards(t, "3s", "4s", "5s", "5h", "8d")
	ctx := newBotTestContext(t, hand, nil)
	ctx.Remaining[2] = 1 // 地主只剩一张
	cards := botChoosePlay(ctx)
	assertBotPlay(t, hand, cards, nil)
	p, ok := game.Identify(cards)
	if !ok || p.Type != game.PatternPair {
		t.Fatalf("lead = %v, want pair instead of single", game.CardsToStrings(cards))
	}
}

func TestBotKeepsBombWhenNoThreat(t *testing.T) {
	hand := botTestCards(t, "3s", "4h", "8s", "8h", "8c", "8d")
	last := botTestPattern(t, "9s")
	ctx := newBotTestContext(t, hand, &last)
	if cards := botChoosePlay(ctx); len(cards) != 0 {
		t.Fatalf("expected pass instead of breaking bomb, got %v", game.CardsToStrings(cards))
	}
}

func TestBotBombsWhenLandlordNearWin(t *testing.T) {
	hand := botTestCards(t, "3s", "4h", "8s", "8h", "8c", "8d")
	last := botTestPattern(t, "9s", "9h")
	ctx := newBotTestContext(t, hand, &last)
	ctx.Remaining[2] = 1 // 地主即将走完
	cards := botChoosePlay(ctx)
	assertBotPlay(t, hand, cards, &last)
	if p, ok := game.Identify(cards); !ok || p.Type != game.PatternBomb {
		t.Fatalf("follow = %v, want bomb", game.CardsToStrings(cards))
	}
}

func TestBotFollowsStraight(t *testing.T) {
	hand := botTestCards(t, "4s", "5h", "6c", "7d", "8s", "9h")
	last := botTestPattern(t, "3s", "4h", "5c", "6d", "7s")
	ctx := newBotTestContext(t, hand, &last)
	cards := botChoosePlay(ctx)
	assertBotPlay(t, hand, cards, &last)
	if p, ok := game.Identify(cards); !ok || p.Type != game.PatternStraight || p.MainRank != 8 {
		t.Fatalf("follow straight = %v, want straight to 8", game.CardsToStrings(cards))
	}
}

func TestBotFollowsFourTwo(t *testing.T) {
	hand := botTestCards(t, "9s", "9h", "9c", "9d", "3s", "5d", "Ks")
	last := botTestPattern(t, "7s", "7h", "7c", "7d", "3s", "5d")
	ctx := newBotTestContext(t, hand, &last)
	cards := botChoosePlay(ctx)
	assertBotPlay(t, hand, cards, &last)
	if p, ok := game.Identify(cards); !ok || p.Type != game.PatternFourTwo || p.MainRank != 9 {
		t.Fatalf("follow four two = %v, want four two with quad 9", game.CardsToStrings(cards))
	}
}

func TestBotPassesWhenCannotBeat(t *testing.T) {
	hand := botTestCards(t, "3s", "4h")
	last := botTestPattern(t, "As")
	ctx := newBotTestContext(t, hand, &last)
	if cards := botChoosePlay(ctx); len(cards) != 0 {
		t.Fatalf("expected pass, got %v", game.CardsToStrings(cards))
	}
}
