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

func assertBotPlay(t *testing.T, hand, cards []game.Card, last *game.Pattern) {
	t.Helper()
	if len(cards) == 0 {
		t.Fatal("bot returned no cards")
	}
	if _, err := game.ValidatePlay(hand, cards, last); err != nil {
		t.Fatalf("bot play %v rejected: %v", game.CardsToStrings(cards), err)
	}
}

func TestBotLeadsLowestSingle(t *testing.T) {
	hand := botTestCards(t, "5s", "3h", "Kd")
	cards := botChoosePlay(hand, nil)
	assertBotPlay(t, hand, cards, nil)
	if len(cards) != 1 || cards[0].Rank != 3 {
		t.Fatalf("lead = %v, want single 3", game.CardsToStrings(cards))
	}
}

func TestBotFollowsSingle(t *testing.T) {
	hand := botTestCards(t, "4s", "6h", "9c")
	last := botTestPattern(t, "5s")
	cards := botChoosePlay(hand, &last)
	assertBotPlay(t, hand, cards, &last)
	if len(cards) != 1 || cards[0].Rank != 6 {
		t.Fatalf("follow single = %v, want single 6", game.CardsToStrings(cards))
	}
}

func TestBotFollowsPair(t *testing.T) {
	hand := botTestCards(t, "4s", "4h", "6s", "6h", "9d")
	last := botTestPattern(t, "5s", "5h")
	cards := botChoosePlay(hand, &last)
	assertBotPlay(t, hand, cards, &last)
	if len(cards) != 2 || cards[0].Rank != 6 || cards[1].Rank != 6 {
		t.Fatalf("follow pair = %v, want pair of 6", game.CardsToStrings(cards))
	}
}

func TestBotUsesBombWhenNoSameType(t *testing.T) {
	hand := botTestCards(t, "3s", "4h", "8s", "8h", "8c", "8d")
	last := botTestPattern(t, "9s", "9h")
	cards := botChoosePlay(hand, &last)
	assertBotPlay(t, hand, cards, &last)
	if p, ok := game.Identify(cards); !ok || p.Type != game.PatternBomb {
		t.Fatalf("follow with bomb = %v, want bomb", game.CardsToStrings(cards))
	}
}

func TestBotUsesRocketOverBomb(t *testing.T) {
	hand := botTestCards(t, "3s", "4h", "BJ", "RJ")
	last := botTestPattern(t, "9s", "9h", "9c", "9d")
	cards := botChoosePlay(hand, &last)
	assertBotPlay(t, hand, cards, &last)
	if p, ok := game.Identify(cards); !ok || p.Type != game.PatternRocket {
		t.Fatalf("follow with rocket = %v, want rocket", game.CardsToStrings(cards))
	}
}

func TestBotPassesWhenCannotBeat(t *testing.T) {
	hand := botTestCards(t, "3s", "4h")
	last := botTestPattern(t, "As")
	cards := botChoosePlay(hand, &last)
	if len(cards) != 0 {
		t.Fatalf("expected pass, got %v", game.CardsToStrings(cards))
	}
	if _, err := game.ValidatePlay(hand, cards, &last); err == nil {
		t.Fatal("empty pass should not be a valid play")
	}
}

func TestBotFollowsStraight(t *testing.T) {
	hand := botTestCards(t, "4s", "5h", "6c", "7d", "8s", "9h")
	last := botTestPattern(t, "3s", "4h", "5c", "6d", "7s")
	cards := botChoosePlay(hand, &last)
	assertBotPlay(t, hand, cards, &last)
	if p, ok := game.Identify(cards); !ok || p.Type != game.PatternStraight || p.MainRank != 8 {
		t.Fatalf("follow straight = %v, want straight to 8", game.CardsToStrings(cards))
	}
}

func TestBotFollowsFourTwo(t *testing.T) {
	hand := botTestCards(t, "9s", "9h", "9c", "9d", "3s", "5d", "Ks")
	last := botTestPattern(t, "7s", "7h", "7c", "7d", "3s", "5d")
	cards := botChoosePlay(hand, &last)
	assertBotPlay(t, hand, cards, &last)
	if p, ok := game.Identify(cards); !ok || p.Type != game.PatternFourTwo || p.MainRank != 9 {
		t.Fatalf("follow four two = %v, want four two with quad 9", game.CardsToStrings(cards))
	}
}
