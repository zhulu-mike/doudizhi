package game

import (
	"math/rand"
	"testing"
)

func handTestCards(t *testing.T, in ...string) []Card {
	t.Helper()
	cards, err := ParseCards(in)
	if err != nil {
		t.Fatalf("ParseCards(%v): %v", in, err)
	}
	return cards
}

func TestMinPlaysBasic(t *testing.T) {
	cases := []struct {
		name  string
		cards []string
		want  int
	}{
		{"单张", []string{"3s"}, 1},
		{"对子", []string{"3s", "3h"}, 1},
		{"三张", []string{"3s", "3h", "3c"}, 1},
		{"三带一", []string{"3s", "3h", "3c", "4s"}, 1},
		{"三带二", []string{"3s", "3h", "3c", "4s", "4h"}, 1},
		{"顺子", []string{"3s", "4s", "5s", "6s", "7s"}, 1},
		{"连对", []string{"3s", "3h", "4s", "4h", "5s", "5h"}, 1},
		{"飞机", []string{"3s", "3h", "3c", "4s", "4h", "4c"}, 1},
		{"飞机带两单", []string{"3s", "3h", "3c", "4s", "4h", "4c", "5s", "6s"}, 1},
		{"四带二", []string{"9s", "9h", "9c", "9d", "3s", "5d"}, 1},
		{"四带二后剩单张", []string{"9s", "9h", "9c", "9d", "3s", "5d", "Ks"}, 2},
		{"炸弹", []string{"8s", "8h", "8c", "8d"}, 1},
		{"王炸", []string{"BJ", "RJ"}, 1},
		{"三张加两张散牌", []string{"3s", "3h", "3c", "4s", "5s"}, 2},
		{"顺子加散牌", []string{"3s", "4s", "5s", "6s", "7s", "9s"}, 2},
		{"无结构散牌", []string{"3s", "3h", "4s", "4h", "5s"}, 3},
	}
	for _, tc := range cases {
		t.Run(tc.name, func(t *testing.T) {
			got := MinPlays(handTestCards(t, tc.cards...))
			if got != tc.want {
				t.Fatalf("MinPlays(%v) = %d, want %d", tc.cards, got, tc.want)
			}
		})
	}
}

func TestCandidatePlaysAreLegal(t *testing.T) {
	hand := handTestCards(t, "3s", "3h", "3c", "4s", "4h", "4c", "5s", "6s", "7s", "8s")
	plays := CandidatePlays(hand)
	if len(plays) == 0 {
		t.Fatal("CandidatePlays returned nothing")
	}
	seen := make(map[string]bool, len(plays))
	for _, cards := range plays {
		if _, err := ValidatePlay(hand, cards, nil); err != nil {
			t.Fatalf("candidate %v rejected: %v", CardsToStrings(cards), err)
		}
		key := ""
		for _, c := range cards {
			key += c.String() + ","
		}
		if seen[key] {
			t.Fatalf("duplicate candidate %v", CardsToStrings(cards))
		}
		seen[key] = true
	}
}

func TestMinPlaysRandomHands(t *testing.T) {
	rng := rand.New(rand.NewSource(1))
	for i := 0; i < 200; i++ {
		deck := NewDeck()
		rng.Shuffle(len(deck), func(a, b int) { deck[a], deck[b] = deck[b], deck[a] })
		hand := deck[:17]
		n := MinPlays(hand)
		if n < 1 || n > len(hand) {
			t.Fatalf("MinPlays(%v) = %d out of range", CardsToStrings(hand), n)
		}
		if again := MinPlays(hand); again != n {
			t.Fatalf("MinPlays not deterministic for %v: %d vs %d", CardsToStrings(hand), n, again)
		}
	}
}

func BenchmarkMinPlays(b *testing.B) {
	deck := NewDeck()
	rng := rand.New(rand.NewSource(7))
	rng.Shuffle(len(deck), func(i, j int) { deck[i], deck[j] = deck[j], deck[i] })
	hand := deck[:20]
	b.ResetTimer()
	for i := 0; i < b.N; i++ {
		MinPlays(hand)
	}
}
