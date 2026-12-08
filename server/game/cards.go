package game

import (
	"crypto/rand"
	"errors"
	"fmt"
	mrand "math/big"
	"sort"
	"strings"
)

// Rank constants. 3..15 map to card ranks, 16 = black joker, 17 = red joker.
const (
	RankThree = 3
	RankTen   = 10
	RankJ     = 11
	RankQ     = 12
	RankK     = 13
	RankA     = 14
	RankTwo   = 15
	RankBJ    = 16
	RankRJ    = 17
)

// Suits.
const (
	SuitSpade   = "s"
	SuitHeart   = "h"
	SuitClub    = "c"
	SuitDiamond = "d"
)

// Card is a single playing card. Jokers have an empty Suit.
type Card struct {
	Rank int
	Suit string
}

// String encodes the card using the wire format, e.g. "As", "10h", "2d", "BJ", "RJ".
func (c Card) String() string {
	switch c.Rank {
	case RankBJ:
		return "BJ"
	case RankRJ:
		return "RJ"
	}
	return rankLabel(c.Rank) + c.Suit
}

func rankLabel(rank int) string {
	switch rank {
	case RankJ:
		return "J"
	case RankQ:
		return "Q"
	case RankK:
		return "K"
	case RankA:
		return "A"
	case RankTwo:
		return "2"
	default:
		return fmt.Sprintf("%d", rank)
	}
}

// ParseCard decodes a wire-format card string.
func ParseCard(s string) (Card, error) {
	if s == "BJ" {
		return Card{Rank: RankBJ}, nil
	}
	if s == "RJ" {
		return Card{Rank: RankRJ}, nil
	}
	if len(s) < 2 {
		return Card{}, fmt.Errorf("invalid card %q", s)
	}
	suit := strings.ToLower(s[len(s)-1:])
	if suit != SuitSpade && suit != SuitHeart && suit != SuitClub && suit != SuitDiamond {
		return Card{}, fmt.Errorf("invalid suit in %q", s)
	}
	label := strings.ToUpper(s[:len(s)-1])
	var rank int
	switch label {
	case "J":
		rank = RankJ
	case "Q":
		rank = RankQ
	case "K":
		rank = RankK
	case "A":
		rank = RankA
	case "2":
		rank = RankTwo
	case "10":
		rank = RankTen
	case "3", "4", "5", "6", "7", "8", "9":
		rank = int(label[0] - '0')
	default:
		return Card{}, fmt.Errorf("invalid rank in %q", s)
	}
	return Card{Rank: rank, Suit: suit}, nil
}

// ParseCards decodes a list of wire-format cards.
func ParseCards(in []string) ([]Card, error) {
	out := make([]Card, 0, len(in))
	for _, s := range in {
		c, err := ParseCard(s)
		if err != nil {
			return nil, err
		}
		out = append(out, c)
	}
	return out, nil
}

// CardsToStrings encodes cards to the wire format.
func CardsToStrings(cards []Card) []string {
	out := make([]string, len(cards))
	for i, c := range cards {
		out[i] = c.String()
	}
	return out
}

// NewDeck returns a fresh ordered 54-card deck (52 standard cards + 2 jokers).
func NewDeck() []Card {
	suits := []string{SuitSpade, SuitHeart, SuitClub, SuitDiamond}
	deck := make([]Card, 0, 54)
	for rank := RankThree; rank <= RankTwo; rank++ {
		for _, s := range suits {
			deck = append(deck, Card{Rank: rank, Suit: s})
		}
	}
	deck = append(deck, Card{Rank: RankBJ}, Card{Rank: RankRJ})
	return deck
}

// Shuffle performs a Fisher-Yates shuffle backed by crypto/rand.
func Shuffle(cards []Card) error {
	for i := len(cards) - 1; i > 0; i-- {
		n, err := rand.Int(rand.Reader, mrand.NewInt(int64(i+1)))
		if err != nil {
			return err
		}
		j := int(n.Int64())
		cards[i], cards[j] = cards[j], cards[i]
	}
	return nil
}

// SortDesc sorts cards from strongest to weakest, using rank then suit for stability.
func SortDesc(cards []Card) {
	sort.SliceStable(cards, func(i, j int) bool {
		if cards[i].Rank != cards[j].Rank {
			return cards[i].Rank > cards[j].Rank
		}
		return cards[i].Suit < cards[j].Suit
	})
}

// SortAsc sorts cards from weakest to strongest.
func SortAsc(cards []Card) {
	sort.SliceStable(cards, func(i, j int) bool {
		if cards[i].Rank != cards[j].Rank {
			return cards[i].Rank < cards[j].Rank
		}
		return cards[i].Suit < cards[j].Suit
	})
}

// RemoveCards returns the cards in hand that are not listed in cards.
// It reports an error when cards contains a card not present in hand.
func RemoveCards(hand, cards []Card) ([]Card, error) {
	remaining := make([]Card, len(hand))
	copy(remaining, hand)
	for _, c := range cards {
		found := -1
		for i, h := range remaining {
			if h.Rank == c.Rank && h.Suit == c.Suit {
				found = i
				break
			}
		}
		if found < 0 {
			return nil, errors.New("card not in hand")
		}
		remaining = append(remaining[:found], remaining[found+1:]...)
	}
	return remaining, nil
}

// CountRankHistogram builds rank -> count.
func CountRankHistogram(cards []Card) map[int]int {
	m := make(map[int]int, len(cards))
	for _, c := range cards {
		m[c.Rank]++
	}
	return m
}
