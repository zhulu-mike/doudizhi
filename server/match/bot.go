package match

import (
	"math/rand"
	"time"

	"doudizhu-server/game"
)

// botNames are assigned to bot seats in seat order.
var botNames = [seatCount]string{"机器人·左", "机器人·右", "机器人·中"}

// botShouldBid evaluates hand strength for the bidding phase. The last bidder
// always calls so that a table of bots can never dead-lock in repeated redeals.
func botShouldBid(hand []game.Card, lastBidder bool) bool {
	counts := game.CountRankHistogram(hand)
	score := 0
	if counts[game.RankRJ] > 0 {
		score += 4
	}
	if counts[game.RankBJ] > 0 {
		score += 3
	}
	score += counts[game.RankTwo] * 2
	score += counts[game.RankA]
	for rank, c := range counts {
		if c == 4 && rank <= game.RankTwo {
			score += 6
		}
	}

	if lastBidder {
		return true
	}
	switch {
	case score >= 9:
		return true
	case score >= 5:
		return rand.Float64() < 0.65
	default:
		return rand.Float64() < 0.15
	}
}

// botChoosePlay returns the cards a bot plays. A nil/empty result means pass.
// When last is nil the bot leads with its lowest single. Otherwise it looks for
// the cheapest combination that beats the last play, falls back to the smallest
// bomb or rocket, and finally passes.
func botChoosePlay(hand []game.Card, last *game.Pattern) []game.Card {
	if len(hand) == 0 {
		return nil
	}
	if last == nil {
		card, ok := game.SmallestSingle(hand)
		if !ok {
			return nil
		}
		return []game.Card{card}
	}

	if cards := botBeatSameType(hand, *last); len(cards) > 0 {
		if botPlayValid(hand, cards, last) {
			return cards
		}
	}
	if cards := botSmallestBomb(hand, *last); len(cards) > 0 {
		if botPlayValid(hand, cards, last) {
			return cards
		}
	}
	return nil
}

func botPlayValid(hand, cards []game.Card, last *game.Pattern) bool {
	_, err := game.ValidatePlay(hand, cards, last)
	return err == nil
}

func botBeatSameType(hand []game.Card, last game.Pattern) []game.Card {
	counts := game.CountRankHistogram(hand)
	switch last.Type {
	case game.PatternSingle:
		return pickLowestAbove(hand, counts, 1, last.MainRank)
	case game.PatternPair:
		return pickLowestAbove(hand, counts, 2, last.MainRank)
	case game.PatternTriple:
		return pickLowestAbove(hand, counts, 3, last.MainRank)
	case game.PatternTripleOne:
		return botTripleWithKickers(hand, counts, last.MainRank, 1, 1)
	case game.PatternTripleTwo:
		return botTripleWithKickers(hand, counts, last.MainRank, 2, 1)
	case game.PatternStraight:
		return botChain(hand, counts, last, 1)
	case game.PatternDoubleStraight:
		return botChain(hand, counts, last, 2)
	case game.PatternPlane:
		return botChain(hand, counts, last, 3)
	case game.PatternPlaneOne:
		return botPlaneWithKickers(hand, counts, last, 1)
	case game.PatternPlaneTwo:
		return botPlaneWithKickers(hand, counts, last, 2)
	case game.PatternFourTwo:
		return botFourTwo(hand, counts, last)
	case game.PatternBomb:
		return pickLowestAbove(hand, counts, 4, last.MainRank)
	}
	return nil
}

// pickLowestAbove returns n cards of the lowest rank strictly above `above`
// whose rank appears at least n times in hand.
func pickLowestAbove(hand []game.Card, counts map[int]int, n, above int) []game.Card {
	for rank := game.RankThree; rank <= game.RankRJ; rank++ {
		if rank <= above || counts[rank] < n {
			continue
		}
		return takeRank(hand, rank, n)
	}
	return nil
}

// takeRank copies the first n cards of the given rank from hand.
func takeRank(hand []game.Card, rank, n int) []game.Card {
	out := make([]game.Card, 0, n)
	for _, c := range hand {
		if c.Rank == rank && len(out) < n {
			out = append(out, c)
		}
	}
	if len(out) < n {
		return nil
	}
	return out
}

// takeLowestSingles picks n single cards, at most one per rank, excluding the
// given ranks.
func takeLowestSingles(hand []game.Card, excluded map[int]bool, n int) []game.Card {
	out := make([]game.Card, 0, n)
	for rank := game.RankThree; rank <= game.RankRJ && len(out) < n; rank++ {
		if excluded[rank] {
			continue
		}
		if cards := takeRank(hand, rank, 1); len(cards) == 1 {
			out = append(out, cards...)
		}
	}
	if len(out) < n {
		return nil
	}
	return out
}

// takeLowestPairs picks n pairs of the lowest ranks, excluding the given ranks.
func takeLowestPairs(hand []game.Card, excluded map[int]bool, n int) []game.Card {
	out := make([]game.Card, 0, 2*n)
	for rank := game.RankThree; rank <= game.RankTwo && len(out)/2 < n; rank++ {
		if excluded[rank] {
			continue
		}
		if cards := takeRank(hand, rank, 2); len(cards) == 2 {
			out = append(out, cards...)
		}
	}
	if len(out)/2 < n {
		return nil
	}
	return out
}

func botTripleWithKickers(hand []game.Card, counts map[int]int, above, kickerSize, kickerCount int) []game.Card {
	for rank := game.RankThree; rank <= game.RankTwo; rank++ {
		if rank <= above || counts[rank] < 3 {
			continue
		}
		cards := takeRank(hand, rank, 3)
		var kickers []game.Card
		if kickerSize == 1 {
			kickers = takeLowestSingles(hand, map[int]bool{rank: true}, kickerCount)
		} else {
			kickers = takeLowestPairs(hand, map[int]bool{rank: true}, kickerCount)
		}
		if len(kickers) != kickerSize*kickerCount {
			continue
		}
		cards = append(cards, kickers...)
		game.SortAsc(cards)
		return cards
	}
	return nil
}

// botChain handles straight, consecutive pairs and bare planes.
func botChain(hand []game.Card, counts map[int]int, last game.Pattern, groupSize int) []game.Card {
	length := last.ChainLen
	if length <= 0 {
		return nil
	}
	maxStart := game.RankA - length + 1
	for start := game.RankThree; start <= maxStart; start++ {
		top := start + length - 1
		if top <= last.MainRank {
			continue
		}
		cards, ok := takeChain(hand, counts, start, length, groupSize)
		if !ok {
			continue
		}
		return cards
	}
	return nil
}

func takeChain(hand []game.Card, counts map[int]int, start, length, groupSize int) ([]game.Card, bool) {
	out := make([]game.Card, 0, length*groupSize)
	for rank := start; rank < start+length; rank++ {
		if counts[rank] < groupSize {
			return nil, false
		}
		out = append(out, takeRank(hand, rank, groupSize)...)
	}
	game.SortAsc(out)
	return out, true
}

// botPlaneWithKickers handles plane_one (kickerSize 1) and plane_two (2).
func botPlaneWithKickers(hand []game.Card, counts map[int]int, last game.Pattern, kickerSize int) []game.Card {
	length := last.ChainLen
	if length <= 0 {
		return nil
	}
	maxStart := game.RankA - length + 1
	for start := game.RankThree; start <= maxStart; start++ {
		top := start + length - 1
		if top <= last.MainRank {
			continue
		}
		cards, ok := takeChain(hand, counts, start, length, 3)
		if !ok {
			continue
		}
		excluded := make(map[int]bool, length)
		for rank := start; rank < start+length; rank++ {
			excluded[rank] = true
		}
		var kickers []game.Card
		if kickerSize == 1 {
			kickers = takeLowestSingles(hand, excluded, length)
		} else {
			kickers = takeLowestPairs(hand, excluded, length)
		}
		if len(kickers) != kickerSize*length {
			continue
		}
		cards = append(cards, kickers...)
		game.SortAsc(cards)
		return cards
	}
	return nil
}

func botFourTwo(hand []game.Card, counts map[int]int, last game.Pattern) []game.Card {
	for rank := game.RankThree; rank <= game.RankTwo; rank++ {
		if rank <= last.MainRank || counts[rank] < 4 {
			continue
		}
		cards := takeRank(hand, rank, 4)
		excluded := map[int]bool{rank: true}
		var kickers []game.Card
		if last.Length == 8 {
			kickers = takeLowestPairs(hand, excluded, 2)
		} else {
			kickers = takeLowestSingles(hand, excluded, 2)
		}
		if len(kickers) == 0 {
			continue
		}
		cards = append(cards, kickers...)
		game.SortAsc(cards)
		return cards
	}
	return nil
}

// botSmallestBomb returns the lowest bomb that can beat last, or the rocket.
func botSmallestBomb(hand []game.Card, last game.Pattern) []game.Card {
	if last.Type == game.PatternRocket {
		return nil
	}
	counts := game.CountRankHistogram(hand)
	minRank := 0
	if last.Type == game.PatternBomb {
		minRank = last.MainRank
	}
	for rank := game.RankThree; rank <= game.RankTwo; rank++ {
		if counts[rank] >= 4 && rank > minRank {
			return takeRank(hand, rank, 4)
		}
	}
	if counts[game.RankBJ] > 0 && counts[game.RankRJ] > 0 {
		return []game.Card{{Rank: game.RankBJ}, {Rank: game.RankRJ}}
	}
	return nil
}

// bidDeadline gives bots a short think time while humans keep the full bid timeout.
func (st *State) bidDeadline() time.Time {
	if seat := st.Seats[st.BiddingSeat]; seat != nil && seat.IsBot {
		return time.Now().Add(botThinkDelay)
	}
	return time.Now().Add(bidTimeout)
}

// playDeadline gives bots a short think time while humans keep the full turn timeout.
func (st *State) playDeadline() time.Time {
	if seat := st.Seats[st.CurrentSeat]; seat != nil && seat.IsBot {
		return time.Now().Add(botThinkDelay)
	}
	return time.Now().Add(turnTimeout)
}
