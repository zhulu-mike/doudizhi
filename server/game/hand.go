package game

import "sort"

// handCounts 以点数（3..17）直接索引的手牌计数器，用于手牌分解计算。
type handCounts [18]int

func countsOf(cards []Card) handCounts {
	var c handCounts
	for _, card := range cards {
		c[card.Rank]++
	}
	return c
}

func (c handCounts) total() int {
	n := 0
	for r := RankThree; r <= RankRJ; r++ {
		n += c[r]
	}
	return n
}

func (c handCounts) empty() bool {
	for r := RankThree; r <= RankRJ; r++ {
		if c[r] > 0 {
			return false
		}
	}
	return true
}

func (c handCounts) lowest() int {
	for r := RankThree; r <= RankRJ; r++ {
		if c[r] > 0 {
			return r
		}
	}
	return 0
}

// Solver 计算「最少几手出完」并复用 memo，适合在一次机器人决策中批量评估多个候选。
type Solver struct {
	memo   map[handCounts]int
	nodes  int
	budget int
}

const defaultSolverBudget = 4000

// NewSolver 创建求解器。budget <= 0 时使用默认节点预算。
func NewSolver(budget int) *Solver {
	if budget <= 0 {
		budget = defaultSolverBudget
	}
	return &Solver{
		memo:   make(map[handCounts]int, 256),
		budget: budget,
	}
}

// MinPlays 返回把 cards 全部出完所需的最少手数。
func (s *Solver) MinPlays(cards []Card) int {
	return s.solve(countsOf(cards))
}

func (s *Solver) solve(c handCounts) int {
	if c.empty() {
		return 0
	}
	if v, ok := s.memo[c]; ok {
		return v
	}
	s.nodes++
	if s.nodes > s.budget {
		return greedyPlays(c)
	}

	best := c.total() // 全拆单张是天然上界
	// 王炸不一定包含最小牌，单独作为一条分支。
	if c[RankBJ] > 0 && c[RankRJ] > 0 {
		rest := c
		rest[RankBJ]--
		rest[RankRJ]--
		if n := 1 + s.solve(rest); n < best {
			best = n
		}
	}
	// 其余分解只需枚举「包含当前最小牌」的那一手，避免同构重复。
	for _, g := range genGroupsWithLowest(c) {
		rest := c
		for r := RankThree; r <= RankRJ; r++ {
			rest[r] -= g[r]
		}
		if n := 1 + s.solve(rest); n < best {
			best = n
		}
	}
	s.memo[c] = best
	return best
}

// MinPlays 是便捷入口，单次计算使用独立求解器。
func MinPlays(cards []Card) int {
	return NewSolver(defaultSolverBudget).MinPlays(cards)
}

// CandidatePlays 返回手牌能组成的所有合法牌型，供机器人评估候选出牌。
func CandidatePlays(hand []Card) [][]Card {
	groups := genGroups(countsOf(hand))
	seen := make(map[handCounts]bool, len(groups))
	out := make([][]Card, 0, len(groups))
	for _, g := range groups {
		if seen[g] {
			continue
		}
		seen[g] = true
		cards, ok := materialize(hand, g)
		if !ok {
			continue
		}
		if _, ok := Identify(cards); !ok {
			continue
		}
		SortAsc(cards)
		out = append(out, cards)
	}
	return out
}

// materialize 按点数计数从 hand 中取出对应的具体牌。
func materialize(hand []Card, want handCounts) ([]Card, bool) {
	pool := make([]Card, len(hand))
	copy(pool, hand)
	out := make([]Card, 0, want.total())
	for r := RankThree; r <= RankRJ; r++ {
		need := want[r]
		for need > 0 {
			idx := -1
			for i, c := range pool {
				if c.Rank == r {
					idx = i
					break
				}
			}
			if idx < 0 {
				return nil, false
			}
			out = append(out, pool[idx])
			pool = append(pool[:idx], pool[idx+1:]...)
			need--
		}
	}
	return out, true
}

// genGroupsWithLowest 只枚举「包含当前最小牌」的牌型。任意一种完整分解里，
// 必然有一手包含最小牌，因此可以据此做无重复的递归搜索。
func genGroupsWithLowest(c handCounts) []handCounts {
	low := c.lowest()
	if low == 0 {
		return nil
	}
	groups := make([]handCounts, 0, 32)

	// 1) 最小牌作为核心：单张、对子、三张、炸弹
	var single handCounts
	single[low] = 1
	groups = append(groups, single)
	if c[low] >= 2 {
		var g handCounts
		g[low] = 2
		groups = append(groups, g)
	}
	if c[low] >= 3 {
		var g handCounts
		g[low] = 3
		groups = append(groups, g)
		core := handCounts{}
		core[low] = 3
		if kick, ok := singleKickers(c, core, 1); ok {
			g := core
			addCounts(&g, kick)
			groups = append(groups, g)
		}
		if kick, ok := pairKickers(c, core, 1); ok {
			g := core
			addCounts(&g, kick)
			groups = append(groups, g)
		}
	}
	if c[low] >= 4 {
		var g handCounts
		g[low] = 4
		groups = append(groups, g)
		core := handCounts{}
		core[low] = 4
		if kick, ok := singleKickers(c, core, 2); ok {
			g := core
			addCounts(&g, kick)
			groups = append(groups, g)
		}
		if kick, ok := pairKickers(c, core, 2); ok {
			g := core
			addCounts(&g, kick)
			groups = append(groups, g)
		}
	}

	// 2) 最小牌作为链首：顺子、连对、飞机
	var straight handCounts
	for r := low; r <= RankA; r++ {
		if c[r] < 1 {
			break
		}
		straight[r] = 1
		if r-low+1 >= 5 {
			cp := straight
			groups = append(groups, cp)
		}
	}
	var doubleStraight handCounts
	for r := low; r <= RankA; r++ {
		if c[r] < 2 {
			break
		}
		doubleStraight[r] = 2
		if r-low+1 >= 3 {
			cp := doubleStraight
			groups = append(groups, cp)
		}
	}
	planeCore := handCounts{}
	for r := low; r <= RankA; r++ {
		if c[r] < 3 {
			break
		}
		planeCore[r] = 3
		length := r - low + 1
		if length < 2 {
			continue
		}
		bare := planeCore
		groups = append(groups, bare)
		if kick, ok := singleKickers(c, planeCore, length); ok {
			g := planeCore
			addCounts(&g, kick)
			groups = append(groups, g)
		}
		if kick, ok := pairKickers(c, planeCore, length); ok {
			g := planeCore
			addCounts(&g, kick)
			groups = append(groups, g)
		}
	}

	// 3) 最小牌作为带牌：三带、四带二、飞机的翅膀
	for r := low + 1; r <= RankTwo; r++ {
		if c[r] >= 3 {
			core := handCounts{}
			core[r] = 3
			base := core
			base[low]++
			groups = append(groups, base)
			if c[low] >= 2 {
				basePair := core
				basePair[low] += 2
				groups = append(groups, basePair)
			}
		}
		if c[r] >= 4 {
			core := handCounts{}
			core[r] = 4
			base := core
			base[low]++
			if kick, ok := singleKickers(c, base, 1); ok {
				g := base
				addCounts(&g, kick)
				groups = append(groups, g)
			}
			if c[low] >= 2 {
				basePair := core
				basePair[low] += 2
				groups = append(groups, basePair)
				if kick, ok := pairKickers(c, basePair, 1); ok {
					g := basePair
					addCounts(&g, kick)
					groups = append(groups, g)
				}
			}
		}
	}
	// 飞机核心不包含最小牌时，最小牌只能做翅膀。
	for start := low + 1; start <= RankA-1; start++ {
		core := handCounts{}
		for r := start; r <= RankA; r++ {
			if c[r] < 3 {
				break
			}
			core[r] = 3
			length := r - start + 1
			if length < 2 {
				continue
			}
			base := core
			base[low]++
			if kick, ok := singleKickers(c, base, length-1); ok {
				g := base
				addCounts(&g, kick)
				groups = append(groups, g)
			}
			if c[low] >= 2 {
				basePair := core
				basePair[low] += 2
				if kick, ok := pairKickers(c, basePair, length-1); ok {
					g := basePair
					addCounts(&g, kick)
					groups = append(groups, g)
				}
			}
		}
	}

	return groups
}

// genGroups 枚举当前手牌可以构成的所有牌型（以计数器表示）。
func genGroups(c handCounts) []handCounts {
	groups := make([]handCounts, 0, 48)

	// 单张、对子、三张、炸弹
	for r := RankThree; r <= RankRJ; r++ {
		maxN := c[r]
		if maxN > 4 {
			maxN = 4
		}
		for n := 1; n <= maxN; n++ {
			var g handCounts
			g[r] = n
			groups = append(groups, g)
		}
	}

	// 王炸
	if c[RankBJ] > 0 && c[RankRJ] > 0 {
		var g handCounts
		g[RankBJ] = 1
		g[RankRJ] = 1
		groups = append(groups, g)
	}

	// 三带一、三带二
	for t := RankThree; t <= RankTwo; t++ {
		if c[t] < 3 {
			continue
		}
		core := handCounts{}
		core[t] = 3
		if kick, ok := singleKickers(c, core, 1); ok {
			var g handCounts
			g[t] = 3
			addCounts(&g, kick)
			groups = append(groups, g)
		}
		if kick, ok := pairKickers(c, core, 1); ok {
			var g handCounts
			g[t] = 3
			addCounts(&g, kick)
			groups = append(groups, g)
		}
	}

	// 顺子（至少 5 张，不含 2 和王）
	for start := RankThree; start <= RankA; start++ {
		var g handCounts
		for r := start; r <= RankA; r++ {
			if c[r] < 1 {
				break
			}
			g[r] = 1
			if r-start+1 >= 5 {
				cp := g
				groups = append(groups, cp)
			}
		}
	}

	// 连对（至少 3 对）
	for start := RankThree; start <= RankA-2; start++ {
		var g handCounts
		for r := start; r <= RankA; r++ {
			if c[r] < 2 {
				break
			}
			g[r] = 2
			if r-start+1 >= 3 {
				cp := g
				groups = append(groups, cp)
			}
		}
	}

	// 飞机（至少 2 个三张），含带单、带对
	for start := RankThree; start <= RankA-1; start++ {
		core := handCounts{}
		for r := start; r <= RankA; r++ {
			if c[r] < 3 {
				break
			}
			core[r] = 3
			length := r - start + 1
			if length < 2 {
				continue
			}
			bare := core
			groups = append(groups, bare)
			if kick, ok := singleKickers(c, core, length); ok {
				g := core
				addCounts(&g, kick)
				groups = append(groups, g)
			}
			if kick, ok := pairKickers(c, core, length); ok {
				g := core
				addCounts(&g, kick)
				groups = append(groups, g)
			}
		}
	}

	// 四带二（两张单牌或两对）
	for q := RankThree; q <= RankTwo; q++ {
		if c[q] < 4 {
			continue
		}
		core := handCounts{}
		core[q] = 4
		if kick, ok := singleKickers(c, core, 2); ok {
			g := core
			addCounts(&g, kick)
			groups = append(groups, g)
		}
		if kick, ok := pairKickers(c, core, 2); ok {
			g := core
			addCounts(&g, kick)
			groups = append(groups, g)
		}
	}

	return groups
}

// singleKickers 从非核心牌中取 k 张单牌，优先不拆对子，再优先小牌。
func singleKickers(c, core handCounts, k int) (handCounts, bool) {
	var kick handCounts
	ranks := make([]int, 0, 15)
	for r := RankThree; r <= RankRJ; r++ {
		if c[r]-core[r] > 0 {
			ranks = append(ranks, r)
		}
	}
	sort.Slice(ranks, func(i, j int) bool {
		ai := c[ranks[i]] - core[ranks[i]]
		aj := c[ranks[j]] - core[ranks[j]]
		if (ai == 1) != (aj == 1) {
			return ai == 1
		}
		return ranks[i] < ranks[j]
	})

	need := k
	for _, r := range ranks {
		if need == 0 {
			break
		}
		kick[r]++
		need--
	}
	if need > 0 {
		for _, r := range ranks {
			if need == 0 {
				break
			}
			avail := c[r] - core[r] - kick[r]
			if avail <= 0 {
				continue
			}
			if avail > need {
				avail = need
			}
			kick[r] += avail
			need -= avail
		}
	}
	if need > 0 {
		return handCounts{}, false
	}
	return kick, true
}

// pairKickers 从非核心牌中取 k 个对子，优先不拆三张/炸弹，再优先小牌。
func pairKickers(c, core handCounts, k int) (handCounts, bool) {
	var kick handCounts
	ranks := make([]int, 0, 15)
	for r := RankThree; r <= RankRJ; r++ {
		if c[r]-core[r] >= 2 {
			ranks = append(ranks, r)
		}
	}
	sort.Slice(ranks, func(i, j int) bool {
		ai := c[ranks[i]] - core[ranks[i]]
		aj := c[ranks[j]] - core[ranks[j]]
		if (ai == 2) != (aj == 2) {
			return ai == 2
		}
		return ranks[i] < ranks[j]
	})

	need := k
	for _, r := range ranks {
		if need == 0 {
			break
		}
		kick[r] = 2
		need--
	}
	if need > 0 {
		return handCounts{}, false
	}
	return kick, true
}

func addCounts(dst *handCounts, src handCounts) {
	for r := RankThree; r <= RankRJ; r++ {
		dst[r] += src[r]
	}
}

// greedyPlays 是预算耗尽时的兜底估计：每次贪心取张数最多的牌型。
func greedyPlays(c handCounts) int {
	plays := 0
	for !c.empty() {
		plays++
		groups := genGroupsWithLowest(c)
		best := groups[0]
		bestLen := best.total()
		for _, g := range groups[1:] {
			if n := g.total(); n > bestLen {
				best = g
				bestLen = n
			}
		}
		for r := RankThree; r <= RankRJ; r++ {
			c[r] -= best[r]
		}
	}
	return plays
}
