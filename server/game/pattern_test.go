package game

import (
	"errors"
	"testing"
)

func mustCards(t *testing.T, in ...string) []Card {
	t.Helper()
	cards, err := ParseCards(in)
	if err != nil {
		t.Fatalf("ParseCards(%v): %v", in, err)
	}
	return cards
}

func TestParseAndEncodeCards(t *testing.T) {
	cases := []string{"3s", "10h", "Jc", "Qd", "Ks", "Ah", "2d", "BJ", "RJ"}
	for _, s := range cases {
		c, err := ParseCard(s)
		if err != nil {
			t.Fatalf("ParseCard(%q): %v", s, err)
		}
		if got := c.String(); got != s {
			t.Fatalf("round trip %q -> %q", s, got)
		}
	}
	if _, err := ParseCard("1s"); err == nil {
		t.Fatal("expected error parsing invalid rank")
	}
	if _, err := ParseCard("Ax"); err == nil {
		t.Fatal("expected error parsing invalid suit")
	}
}

func TestNewDeck(t *testing.T) {
	deck := NewDeck()
	if len(deck) != 54 {
		t.Fatalf("deck size = %d, want 54", len(deck))
	}
	seen := map[string]bool{}
	for _, c := range deck {
		seen[c.String()] = true
	}
	if len(seen) != 54 {
		t.Fatalf("deck has %d unique cards, want 54", len(seen))
	}
}

func TestShuffle(t *testing.T) {
	deck := NewDeck()
	original := make([]string, len(deck))
	for i, c := range deck {
		original[i] = c.String()
	}
	if err := Shuffle(deck); err != nil {
		t.Fatalf("Shuffle: %v", err)
	}
	same := true
	for i, c := range deck {
		if c.String() != original[i] {
			same = false
			break
		}
	}
	if same {
		t.Fatal("shuffle produced identical order")
	}
}

func TestIdentifyPatterns(t *testing.T) {
	tests := []struct {
		name    string
		cards   []string
		want    PatternType
		main    int
		length  int
		chain   int
		wantOK  bool
	}{
		{name: "single", cards: []string{"3s"}, want: PatternSingle, main: 3, length: 1, chain: 1, wantOK: true},
		{name: "single joker", cards: []string{"RJ"}, want: PatternSingle, main: RankRJ, length: 1, chain: 1, wantOK: true},
		{name: "pair", cards: []string{"4s", "4h"}, want: PatternPair, main: 4, length: 2, chain: 1, wantOK: true},
		{name: "pair of jokers is rocket", cards: []string{"BJ", "RJ"}, want: PatternRocket, main: RankRJ, length: 2, chain: 1, wantOK: true},
		{name: "triple", cards: []string{"5s", "5h", "5c"}, want: PatternTriple, main: 5, length: 3, chain: 1, wantOK: true},
		{name: "triple one", cards: []string{"6s", "6h", "6c", "3d"}, want: PatternTripleOne, main: 6, length: 4, chain: 1, wantOK: true},
		{name: "triple two", cards: []string{"7s", "7h", "7c", "9s", "9d"}, want: PatternTripleTwo, main: 7, length: 5, chain: 1, wantOK: true},
		{name: "bomb", cards: []string{"8s", "8h", "8c", "8d"}, want: PatternBomb, main: 8, length: 4, chain: 1, wantOK: true},
		{name: "straight five", cards: []string{"3s", "4h", "5c", "6d", "7s"}, want: PatternStraight, main: 7, length: 5, chain: 5, wantOK: true},
		{name: "straight to ace", cards: []string{"10s", "Jh", "Qc", "Kd", "As"}, want: PatternStraight, main: RankA, length: 5, chain: 5, wantOK: true},
		{name: "straight twelve", cards: []string{"3s", "4s", "5s", "6s", "7s", "8s", "9s", "10s", "Js", "Qs", "Ks", "As"}, want: PatternStraight, main: RankA, length: 12, chain: 12, wantOK: true},
		{name: "straight with two invalid", cards: []string{"10s", "Jh", "Qc", "Kd", "As", "2s"}, wantOK: false},
		{name: "straight four invalid", cards: []string{"3s", "4h", "5c", "6d"}, wantOK: false},
		{name: "double straight three pairs", cards: []string{"3s", "3h", "4s", "4h", "5s", "5h"}, want: PatternDoubleStraight, main: 5, length: 6, chain: 3, wantOK: true},
		{name: "double straight four pairs", cards: []string{"7s", "7h", "8s", "8h", "9s", "9h", "10s", "10h"}, want: PatternDoubleStraight, main: RankTen, length: 8, chain: 4, wantOK: true},
		{name: "double straight two pairs invalid", cards: []string{"7s", "7h", "8s", "8h"}, wantOK: false},
		{name: "double straight with two invalid", cards: []string{"Js", "Jh", "Qs", "Qh", "Ks", "Kh", "As", "Ah", "2s", "2h"}, wantOK: false},
		{name: "plane two triples", cards: []string{"3s", "3h", "3c", "4s", "4h", "4c"}, want: PatternPlane, main: 4, length: 6, chain: 2, wantOK: true},
		{name: "plane three triples", cards: []string{"7s", "7h", "7c", "8s", "8h", "8c", "9s", "9h", "9c"}, want: PatternPlane, main: 9, length: 9, chain: 3, wantOK: true},
		{name: "plane one", cards: []string{"3s", "3h", "3c", "4s", "4h", "4c", "9d", "Kd"}, want: PatternPlaneOne, main: 4, length: 8, chain: 2, wantOK: true},
		{name: "plane one with pair as wings", cards: []string{"3s", "3h", "3c", "4s", "4h", "4c", "9d", "9s"}, want: PatternPlaneOne, main: 4, length: 8, chain: 2, wantOK: true},
		{name: "plane one three groups", cards: []string{"3s", "3h", "3c", "4s", "4h", "4c", "5s", "5h", "5c", "7d", "8d", "9d"}, want: PatternPlaneOne, main: 5, length: 12, chain: 3, wantOK: true},
		{name: "plane two", cards: []string{"3s", "3h", "3c", "4s", "4h", "4c", "5s", "5h", "6s", "6h"}, want: PatternPlaneTwo, main: 4, length: 10, chain: 2, wantOK: true},
		{name: "four groups plane wins over plane one", cards: []string{"3s", "3h", "3c", "4s", "4h", "4c", "5s", "5h", "5c", "6s", "6h", "6c"}, want: PatternPlane, main: 6, length: 12, chain: 4, wantOK: true},
		{name: "four two singles", cards: []string{"9s", "9h", "9c", "9d", "3s", "5d"}, want: PatternFourTwo, main: 9, length: 6, chain: 1, wantOK: true},
		{name: "four two pairs", cards: []string{"9s", "9h", "9c", "9d", "3s", "3h", "5s", "5h"}, want: PatternFourTwo, main: 9, length: 8, chain: 1, wantOK: true},
		{name: "four two invalid leftover", cards: []string{"9s", "9h", "9c", "9d", "3s", "3h", "5s", "6h"}, wantOK: false},
		{name: "invalid mixed", cards: []string{"3s", "5h", "7c"}, wantOK: false},
		{name: "invalid two different", cards: []string{"3s", "4h"}, wantOK: false},
		{name: "invalid empty", cards: []string{}, wantOK: false},
		{name: "invalid plane gap", cards: []string{"3s", "3h", "3c", "5s", "5h", "5c"}, wantOK: false},
	}

	for _, tc := range tests {
		t.Run(tc.name, func(t *testing.T) {
			cards := mustCards(t, tc.cards...)
			p, ok := Identify(cards)
			if ok != tc.wantOK {
				t.Fatalf("Identify ok = %v, want %v (pattern %+v)", ok, tc.wantOK, p)
			}
			if !tc.wantOK {
				return
			}
			if p.Type != tc.want {
				t.Fatalf("type = %s, want %s", p.Type, tc.want)
			}
			if p.MainRank != tc.main {
				t.Fatalf("main rank = %d, want %d", p.MainRank, tc.main)
			}
			if p.Length != tc.length {
				t.Fatalf("length = %d, want %d", p.Length, tc.length)
			}
			if p.ChainLen != tc.chain {
				t.Fatalf("chain = %d, want %d", p.ChainLen, tc.chain)
			}
		})
	}
}

func TestCanBeat(t *testing.T) {
	last := func(cards ...string) Pattern {
		p, ok := Identify(mustCards(t, cards...))
		if !ok {
			t.Fatalf("invalid last pattern %v", cards)
		}
		return p
	}

	tests := []struct {
		name string
		prev Pattern
		next Pattern
		want bool
	}{
		{"higher single beats lower", last("3s"), last("4s"), true},
		{"lower single cannot beat higher", last("4s"), last("3s"), false},
		{"higher pair beats lower", last("3s", "3h"), last("4s", "4h"), true},
		{"pair cannot beat single", last("3s"), last("4s", "4h"), false},
		{"higher triple beats lower", last("3s", "3h", "3c"), last("4s", "4h", "4c"), true},
		{"bomb beats straight", last("3s", "4s", "5s", "6s", "7s"), last("9s", "9h", "9c", "9d"), true},
		{"higher bomb beats lower bomb", last("9s", "9h", "9c", "9d"), last("10s", "10h", "10c", "10d"), true},
		{"lower bomb cannot beat higher bomb", last("10s", "10h", "10c", "10d"), last("9s", "9h", "9c", "9d"), false},
		{"rocket beats bomb", last("10s", "10h", "10c", "10d"), last("BJ", "RJ"), true},
		{"nothing beats rocket", last("BJ", "RJ"), last("2s", "2h", "2c", "2d"), false},
		{"longer straight cannot beat shorter", last("3s", "4s", "5s", "6s", "7s"), last("4s", "5s", "6s", "7s", "8s", "9s"), false},
		{"higher straight same length beats", last("3s", "4s", "5s", "6s", "7s"), last("4s", "5s", "6s", "7s", "8s"), true},
		{"plane one same shape higher", last("3s", "3h", "3c", "4s", "4h", "4c", "9d", "Kd"), last("4s", "4h", "4c", "5s", "5h", "5c", "9d", "Kd"), true},
		{"plane one different chain length", last("3s", "3h", "3c", "4s", "4h", "4c", "9d", "Kd"), last("4s", "4h", "4c", "5s", "5h", "5c", "6s", "6h", "6c", "9d", "10d", "Jd"), false},
		{"four two higher quad beats lower", last("3s", "3h", "3c", "3d", "9d", "Kd"), last("4s", "4h", "4c", "4d", "9d", "Kd"), true},
		{"different type cannot beat", last("3s", "3h", "3c"), last("4s", "4h", "4c", "4d"), true}, // bomb beats triple
	}

	for _, tc := range tests {
		t.Run(tc.name, func(t *testing.T) {
			if got := CanBeat(tc.prev, tc.next); got != tc.want {
				t.Fatalf("CanBeat = %v, want %v", got, tc.want)
			}
		})
	}
}

func TestValidatePlay(t *testing.T) {
	hand := mustCards(t, "3s", "3h", "4s", "5s", "6s", "7s", "8d")

	// Valid lead.
	if _, err := ValidatePlay(hand, mustCards(t, "3s", "3h"), nil); err != nil {
		t.Fatalf("valid pair rejected: %v", err)
	}

	// Card not in hand.
	if _, err := ValidatePlay(hand, mustCards(t, "9s"), nil); !errors.Is(err, ErrNotInHand) {
		t.Fatalf("want ErrNotInHand, got %v", err)
	}

	// Invalid combination.
	if _, err := ValidatePlay(hand, mustCards(t, "3s", "4s"), nil); !errors.Is(err, ErrInvalidCard) {
		t.Fatalf("want ErrInvalidCard, got %v", err)
	}

	// Cannot beat.
	last := mustCards(t, "5d", "5h")
	p, _ := Identify(last)
	if _, err := ValidatePlay(hand, mustCards(t, "3s", "3h"), &p); !errors.Is(err, ErrCannotBeat) {
		t.Fatalf("want ErrCannotBeat, got %v", err)
	}

	// Empty play.
	if _, err := ValidatePlay(hand, nil, nil); !errors.Is(err, ErrInvalidCard) {
		t.Fatalf("want ErrInvalidCard for empty, got %v", err)
	}
}

func TestSmallestSingle(t *testing.T) {
	hand := mustCards(t, "As", "3h", "Kd", "BJ")
	c, ok := SmallestSingle(hand)
	if !ok || c.Rank != 3 {
		t.Fatalf("SmallestSingle = %v, %v", c, ok)
	}
	if _, ok := SmallestSingle(nil); ok {
		t.Fatal("expected false for empty hand")
	}
}

func TestRemoveCards(t *testing.T) {
	hand := mustCards(t, "3s", "3h", "4d")
	rest, err := RemoveCards(hand, mustCards(t, "3s", "4d"))
	if err != nil {
		t.Fatalf("RemoveCards: %v", err)
	}
	if len(rest) != 1 || rest[0].String() != "3h" {
		t.Fatalf("unexpected remaining %v", rest)
	}
	if _, err := RemoveCards(hand, mustCards(t, "9s")); err == nil {
		t.Fatal("expected error removing absent card")
	}
}
