package match

import (
	"math/rand"
	"time"

	"doudizhu-server/game"
)

// botNames are assigned to bot seats in seat order.
var botNames = [seatCount]string{"机器人·左", "机器人·右", "机器人·中"}

// 机器人决策权重，可按手感调整。
const (
	botSolverBudget     = 20000
	botWeightPlays      = 12
	botWeightCard       = 1
	botWeightControl    = 2
	botWeightBomb       = 30
	botWeightBreak      = 2
	botMustBlockPenalty = 1000
)

// botContext 汇总机器人决策可用的公开信息。
// 注意：只能使用其他座位的剩牌数量，禁止读取其具体手牌。
type botContext struct {
	Seat         int
	Hand         []game.Card
	LandlordSeat int
	IsLandlord   bool
	Last         *game.Pattern
	LastSeat     int
	LastIsMate   bool
	Remaining    [seatCount]int
	Played       []game.Card
	Bottom       []game.Card
}

// botContext 从对局状态装配机器人决策上下文。
func (st *State) botContext(seat *Seat) *botContext {
	ctx := &botContext{
		Seat:         seat.Index,
		Hand:         seat.Cards,
		LandlordSeat: st.LandlordSeat,
		IsLandlord:   seat.IsLandlord,
		Played:       st.PlayedCards,
		Bottom:       st.BottomCards,
	}
	for i, s := range st.Seats {
		if s != nil {
			ctx.Remaining[i] = len(s.Cards)
		}
	}
	if st.LastPlay != nil {
		p := st.LastPlay.Pattern
		ctx.Last = &p
		ctx.LastSeat = st.LastPlay.Seat
		ctx.LastIsMate = !ctx.IsLandlord &&
			st.LastPlay.Seat != st.LandlordSeat &&
			st.LastPlay.Seat != seat.Index
	}
	return ctx
}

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
func botChoosePlay(ctx *botContext) []game.Card {
	if ctx == nil || len(ctx.Hand) == 0 {
		return nil
	}
	// 整手牌就是一个合法牌型：直接走完。
	if p, ok := game.Identify(ctx.Hand); ok {
		if ctx.Last == nil || game.CanBeat(*ctx.Last, p) {
			out := make([]game.Card, len(ctx.Hand))
			copy(out, ctx.Hand)
			return out
		}
	}
	if ctx.Last == nil {
		return botLead(ctx)
	}
	return botFollow(ctx)
}

// botLead 选择领出的牌。
func botLead(ctx *botContext) []game.Card {
	// 农民队友只剩一张：喂最小单张，让队友走掉。
	if mate := ctx.mateSeat(); mate >= 0 && ctx.Remaining[mate] == 1 {
		if card, ok := game.SmallestSingle(ctx.Hand); ok {
			return []game.Card{card}
		}
	}

	threat := ctx.threatSeat()
	threatLeft := 0
	if threat >= 0 {
		threatLeft = ctx.Remaining[threat]
	}
	// 对手只剩一张时，优先出非单张；若必须出单张，只保留确定压不住的最高单张。
	var safeSingle *game.Card
	if threatLeft == 1 {
		safeSingle = ctx.safeSingle()
	}

	solver := game.NewSolver(botSolverBudget)
	bestScore := 0
	var best []game.Card
	var bestPattern game.Pattern

	for _, cards := range game.CandidatePlays(ctx.Hand) {
		p, ok := game.Identify(cards)
		if !ok {
			continue
		}
		if threatLeft == 1 && p.Type == game.PatternSingle {
			if safeSingle == nil || cards[0].Rank != safeSingle.Rank {
				continue
			}
		}
		score := botScorePlay(ctx, solver, cards, p)
		// 对手剩两张时，尽量避免送对子。
		if threatLeft == 2 && p.Type == game.PatternPair {
			score -= 40
		}
		if best == nil || leadBetter(score, p, cards, bestScore, bestPattern, best) {
			best, bestScore, bestPattern = cards, score, p
		}
	}
	if best != nil {
		return best
	}
	if safeSingle != nil {
		return []game.Card{*safeSingle}
	}
	// 兜底：必须出牌时打最高单张，尽量不让一张牌的对手走掉。
	if card, ok := highestSingle(ctx.Hand); ok {
		return []game.Card{card}
	}
	return nil
}

// botFollow 选择跟牌或过牌。
func botFollow(ctx *botContext) []game.Card {
	// 农民不压队友的牌，除非整手牌能直接走完（前面已处理）。
	if ctx.LastIsMate {
		return nil
	}

	last := *ctx.Last
	mustBlock := ctx.mustBlock()
	solver := game.NewSolver(botSolverBudget)

	passScore := -botWeightPlays * solver.MinPlays(ctx.Hand)
	if mustBlock {
		passScore -= botMustBlockPenalty
	}

	bestScore := passScore
	var best []game.Card
	var bestPattern game.Pattern

	for _, cards := range game.CandidatePlays(ctx.Hand) {
		p, ok := game.Identify(cards)
		if !ok || !game.CanBeat(last, p) {
			continue
		}
		score := botScorePlay(ctx, solver, cards, p)
		if mustBlock && (p.Type == game.PatternBomb || p.Type == game.PatternRocket) {
			score += botWeightBomb // 拦截优先，不再惩罚炸弹
		}
		if best == nil {
			if score > bestScore {
				best, bestScore, bestPattern = cards, score, p
			}
			continue
		}
		if score > bestScore || (score == bestScore && followTie(p, cards, bestPattern, best)) {
			best, bestScore, bestPattern = cards, score, p
		}
	}
	return best
}

// botScorePlay 为一次出牌打分：剩牌越少手数越少越好，同时惩罚拆牌与过早交控制牌。
func botScorePlay(ctx *botContext, solver *game.Solver, cards []game.Card, p game.Pattern) int {
	remaining, err := game.RemoveCards(ctx.Hand, cards)
	if err != nil {
		return -1 << 30
	}
	score := -botWeightPlays*solver.MinPlays(remaining) + botWeightCard*len(cards)
	for _, c := range cards {
		if c.Rank >= game.RankTwo {
			score -= botWeightControl
		}
	}
	if p.Type == game.PatternBomb || p.Type == game.PatternRocket {
		score -= botWeightBomb
	}
	score -= botWeightBreak * countBreaks(ctx.Hand, remaining)
	return score
}

// countBreaks 统计这次出牌破坏了多少结构（炸弹、对子、三张、王炸）。
func countBreaks(hand, remaining []game.Card) int {
	before := game.CountRankHistogram(hand)
	after := game.CountRankHistogram(remaining)
	breaks := 0
	for rank, b := range before {
		a := after[rank]
		if a <= 0 || a == b {
			continue
		}
		switch {
		case b == 4:
			breaks += 4
		case b == 3:
			breaks++
		case b == 2:
			breaks++
		}
	}
	if before[game.RankBJ] > 0 && before[game.RankRJ] > 0 {
		if (after[game.RankBJ] > 0) != (after[game.RankRJ] > 0) {
			breaks += 4
		}
	}
	return breaks
}

func leadBetter(score int, p game.Pattern, cards []game.Card, bestScore int, bestPattern game.Pattern, best []game.Card) bool {
	if score != bestScore {
		return score > bestScore
	}
	if len(cards) != len(best) {
		return len(cards) > len(best)
	}
	return p.MainRank < bestPattern.MainRank
}

func followTie(p game.Pattern, cards []game.Card, bestPattern game.Pattern, best []game.Card) bool {
	if p.MainRank != bestPattern.MainRank {
		return p.MainRank < bestPattern.MainRank
	}
	return len(cards) < len(best)
}

// mateSeat 返回农民队友的座位，地主返回 -1。
func (ctx *botContext) mateSeat() int {
	if ctx.IsLandlord {
		return -1
	}
	for i := 0; i < seatCount; i++ {
		if i != ctx.Seat && i != ctx.LandlordSeat {
			return i
		}
	}
	return -1
}

// threatSeat 返回最需要防范的对手座位。
func (ctx *botContext) threatSeat() int {
	if !ctx.IsLandlord {
		return ctx.LandlordSeat
	}
	best := -1
	for i := 0; i < seatCount; i++ {
		if i == ctx.Seat {
			continue
		}
		if best < 0 || ctx.Remaining[i] < ctx.Remaining[best] {
			best = i
		}
	}
	return best
}

// mustBlock 判断当前是否必须拦截：对手已经逼近走完。
func (ctx *botContext) mustBlock() bool {
	if ctx.Last == nil {
		return false
	}
	if ctx.IsLandlord {
		for i := 0; i < seatCount; i++ {
			if i == ctx.Seat {
				continue
			}
			if ctx.Remaining[i] <= 1 {
				return true
			}
		}
		return false
	}
	return ctx.LastSeat == ctx.LandlordSeat && ctx.Remaining[ctx.LandlordSeat] <= 2
}

// safeSingle 找出一张确定不会被「只剩一张」的对手压过的单牌。
// 依赖公开信息：自己手牌 + 全场已出牌 + 底牌。
func (ctx *botContext) safeSingle() *game.Card {
	var best game.Card
	found := false
	for _, card := range ctx.Hand {
		if ctx.unseenAbove(card.Rank) != 0 {
			continue
		}
		if !found || card.Rank > best.Rank {
			best = card
			found = true
		}
	}
	if !found {
		return nil
	}
	return &best
}

// unseenAbove 返回比 rank 大的、仍未公开的牌数。
func (ctx *botContext) unseenAbove(rank int) int {
	seen := make(map[int]int, 18)
	for _, c := range ctx.Hand {
		seen[c.Rank]++
	}
	for _, c := range ctx.Played {
		seen[c.Rank]++
	}
	// 地主手里已经包含底牌，避免重复计数。
	if !ctx.IsLandlord {
		for _, c := range ctx.Bottom {
			seen[c.Rank]++
		}
	}
	total := 0
	for r := rank + 1; r <= game.RankRJ; r++ {
		capacity := 4
		if r >= game.RankBJ {
			capacity = 1
		}
		if left := capacity - seen[r]; left > 0 {
			total += left
		}
	}
	return total
}

func highestSingle(hand []game.Card) (game.Card, bool) {
	if len(hand) == 0 {
		return game.Card{}, false
	}
	hi := hand[0]
	for _, c := range hand[1:] {
		if c.Rank > hi.Rank {
			hi = c
		}
	}
	return hi, true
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
