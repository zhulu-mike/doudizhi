package game

import "sort"

// PatternType enumerates the supported card patterns.
type PatternType string

const (
	PatternSingle         PatternType = "single"
	PatternPair           PatternType = "pair"
	PatternTriple         PatternType = "triple"
	PatternTripleOne      PatternType = "triple_one"
	PatternTripleTwo      PatternType = "triple_two"
	PatternStraight       PatternType = "straight"
	PatternDoubleStraight PatternType = "double_straight"
	PatternPlane          PatternType = "plane"
	PatternPlaneOne       PatternType = "plane_one"
	PatternPlaneTwo       PatternType = "plane_two"
	PatternFourTwo        PatternType = "four_two"
	PatternBomb           PatternType = "bomb"
	PatternRocket         PatternType = "rocket"
)

// Pattern describes a recognised combination of cards.
type Pattern struct {
	Type     PatternType
	MainRank int // rank used for comparison (highest rank for chained patterns, quad rank for four_two)
	Length   int // number of cards
	ChainLen int // number of consecutive groups (1 unless straight/chain-like)
}

// Identify recognises the pattern formed by cards. The boolean is false for
// illegal combinations.
func Identify(cards []Card) (Pattern, bool) {
	n := len(cards)
	if n == 0 {
		return Pattern{}, false
	}
	counts := CountRankHistogram(cards)

	if n == 2 && counts[RankBJ] == 1 && counts[RankRJ] == 1 {
		return Pattern{Type: PatternRocket, MainRank: RankRJ, Length: 2, ChainLen: 1}, true
	}

	switch n {
	case 1:
		return Pattern{Type: PatternSingle, MainRank: cards[0].Rank, Length: 1, ChainLen: 1}, true
	case 2:
		if len(counts) == 1 {
			return Pattern{Type: PatternPair, MainRank: cards[0].Rank, Length: 2, ChainLen: 1}, true
		}
		return Pattern{}, false
	case 3:
		if len(counts) == 1 {
			return Pattern{Type: PatternTriple, MainRank: cards[0].Rank, Length: 3, ChainLen: 1}, true
		}
		return Pattern{}, false
	}

	// Bomb: four cards of the same rank.
	if n == 4 && len(counts) == 1 {
		return Pattern{Type: PatternBomb, MainRank: cards[0].Rank, Length: 4, ChainLen: 1}, true
	}
	// Triple with a single.
	if n == 4 {
		if trip, ok := rankWithCount(counts, 3); ok {
			return Pattern{Type: PatternTripleOne, MainRank: trip, Length: 4, ChainLen: 1}, true
		}
		return Pattern{}, false
	}
	// Triple with a pair.
	if n == 5 {
		if trip, ok := rankWithCount(counts, 3); ok {
			if _, ok := rankWithCount(counts, 2); ok {
				return Pattern{Type: PatternTripleTwo, MainRank: trip, Length: 5, ChainLen: 1}, true
			}
		}
	}
	// Four with two singles or two pairs.
	if p, ok := identifyFourTwo(counts, n); ok {
		return p, true
	}
	// Straight.
	if p, ok := identifyStraight(counts, n); ok {
		return p, true
	}
	// Consecutive pairs.
	if p, ok := identifyDoubleStraight(counts, n); ok {
		return p, true
	}
	// Plane family.
	if p, ok := identifyPlane(counts, n); ok {
		return p, true
	}
	return Pattern{}, false
}

func rankWithCount(counts map[int]int, want int) (int, bool) {
	for r, c := range counts {
		if c == want {
			return r, true
		}
	}
	return 0, false
}

func identifyFourTwo(counts map[int]int, n int) (Pattern, bool) {
	if n != 6 && n != 8 {
		return Pattern{}, false
	}
	quad, ok := rankWithCount(counts, 4)
	if !ok {
		return Pattern{}, false
	}
	remaining := n - 4
	if remaining == 2 {
		return Pattern{Type: PatternFourTwo, MainRank: quad, Length: n, ChainLen: 1}, true
	}
	// remaining == 4: must be exactly two pairs.
	pairs := 0
	for r, c := range counts {
		if r == quad {
			continue
		}
		if c != 2 {
			return Pattern{}, false
		}
		pairs++
	}
	if pairs == 2 {
		return Pattern{Type: PatternFourTwo, MainRank: quad, Length: n, ChainLen: 1}, true
	}
	return Pattern{}, false
}

func identifyStraight(counts map[int]int, n int) (Pattern, bool) {
	if n < 5 || len(counts) != n {
		return Pattern{}, false
	}
	minR, maxR := 0, 0
	for r := range counts {
		if r > RankA {
			return Pattern{}, false
		}
		if minR == 0 || r < minR {
			minR = r
		}
		if r > maxR {
			maxR = r
		}
	}
	if maxR-minR+1 != n {
		return Pattern{}, false
	}
	return Pattern{Type: PatternStraight, MainRank: maxR, Length: n, ChainLen: n}, true
}

func identifyDoubleStraight(counts map[int]int, n int) (Pattern, bool) {
	if n < 6 || n%2 != 0 {
		return Pattern{}, false
	}
	groups := n / 2
	if len(counts) != groups {
		return Pattern{}, false
	}
	minR, maxR := 0, 0
	for r, c := range counts {
		if c != 2 || r > RankA {
			return Pattern{}, false
		}
		if minR == 0 || r < minR {
			minR = r
		}
		if r > maxR {
			maxR = r
		}
	}
	if maxR-minR+1 != groups {
		return Pattern{}, false
	}
	return Pattern{Type: PatternDoubleStraight, MainRank: maxR, Length: n, ChainLen: groups}, true
}

func identifyPlane(counts map[int]int, n int) (Pattern, bool) {
	var ranks []int
	for r, c := range counts {
		if c >= 3 && r <= RankA {
			ranks = append(ranks, r)
		}
	}
	if len(ranks) < 2 {
		return Pattern{}, false
	}
	sort.Ints(ranks)

	// Split into maximal consecutive runs.
	var runs [][]int
	cur := []int{ranks[0]}
	for i := 1; i < len(ranks); i++ {
		if ranks[i] == ranks[i-1]+1 {
			cur = append(cur, ranks[i])
		} else {
			runs = append(runs, cur)
			cur = []int{ranks[i]}
		}
	}
	runs = append(runs, cur)

	for _, run := range runs {
		for k := len(run); k >= 2; k-- {
			for start := 0; start+k <= len(run); start++ {
				if p, ok := tryPlaneShape(counts, run[start:start+k], n); ok {
					return p, true
				}
			}
		}
	}
	return Pattern{}, false
}

func tryPlaneShape(counts map[int]int, trip []int, n int) (Pattern, bool) {
	k := len(trip)
	main := trip[k-1]
	switch {
	case n == 3*k:
		return Pattern{Type: PatternPlane, MainRank: main, Length: n, ChainLen: k}, true
	case n == 4*k:
		rem := remainderCounts(counts, trip)
		// k single attachments, any ranks not fully consumed by the triples.
		total := 0
		for _, c := range rem {
			total += c
		}
		if total != k {
			return Pattern{}, false
		}
		return Pattern{Type: PatternPlaneOne, MainRank: main, Length: n, ChainLen: k}, true
	case n == 5*k:
		rem := remainderCounts(counts, trip)
		for _, c := range rem {
			if c != 2 {
				return Pattern{}, false
			}
		}
		return Pattern{Type: PatternPlaneTwo, MainRank: main, Length: n, ChainLen: k}, true
	}
	return Pattern{}, false
}

func remainderCounts(counts map[int]int, trip []int) map[int]int {
	rem := make(map[int]int, len(counts))
	for r, c := range counts {
		rem[r] = c
	}
	for _, r := range trip {
		rem[r] -= 3
		if rem[r] <= 0 {
			delete(rem, r)
		}
	}
	return rem
}

// CanBeat reports whether next can be played on top of prev.
func CanBeat(prev, next Pattern) bool {
	if next.Type == PatternRocket {
		return true
	}
	if prev.Type == PatternRocket {
		return false
	}
	if next.Type == PatternBomb {
		if prev.Type != PatternBomb {
			return true
		}
		return next.MainRank > prev.MainRank
	}
	if prev.Type != next.Type {
		return false
	}
	if prev.Length != next.Length || prev.ChainLen != next.ChainLen {
		return false
	}
	return next.MainRank > prev.MainRank
}
