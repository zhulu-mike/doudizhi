package game

import "errors"

// Validation errors surfaced to the match layer and mapped to ERROR opcodes.
var (
	ErrNotInHand   = errors.New("cards not in hand")
	ErrInvalidCard = errors.New("invalid card combination")
	ErrCannotBeat  = errors.New("cannot beat last play")
)

// ValidatePlay verifies cards belong to hand, form a legal pattern, and (when
// last is non-nil) that the pattern beats the last play.
func ValidatePlay(hand, cards []Card, last *Pattern) (Pattern, error) {
	if len(cards) == 0 {
		return Pattern{}, ErrInvalidCard
	}
	if _, err := RemoveCards(hand, cards); err != nil {
		return Pattern{}, ErrNotInHand
	}
	p, ok := Identify(cards)
	if !ok {
		return Pattern{}, ErrInvalidCard
	}
	if last != nil && !CanBeat(*last, p) {
		return Pattern{}, ErrCannotBeat
	}
	return p, nil
}

// SmallestSingle returns the lowest card in hand (used by timeout auto-play for
// the leading player).
func SmallestSingle(hand []Card) (Card, bool) {
	if len(hand) == 0 {
		return Card{}, false
	}
	lowest := hand[0]
	for _, c := range hand[1:] {
		if c.Rank < lowest.Rank {
			lowest = c
		}
	}
	return lowest, true
}
