using System;
using System.Collections.Generic;
using System.Linq;

namespace Doudizhu.Protocol
{
    public enum PatternType
    {
        Invalid = 0,
        Single,
        Pair,
        Triple,
        TripleOne,
        TripleTwo,
        Straight,
        DoubleStraight,
        Plane,
        PlaneOne,
        PlaneTwo,
        FourTwo,
        Bomb,
        Rocket
    }

    /// <summary>
    /// 牌型识别与比较。规则与服务端保持一致：
    /// 顺子/连对/飞机均至少 2 个连续三张（顺子至少 5 张、连对至少 3 对），
    /// 它们都不包含 2 和大小王。
    /// </summary>
    public sealed class CardPattern
    {
        public PatternType Type { get; private set; }
        public int MainValue { get; private set; }
        public int CardCount { get; private set; }
        public int ChainLength { get; private set; }

        public bool IsValid
        {
            get { return Type != PatternType.Invalid; }
        }

        public static readonly CardPattern Invalid = new CardPattern(PatternType.Invalid, 0, 0, 0);

        private CardPattern(PatternType type, int mainValue, int cardCount, int chainLength)
        {
            Type = type;
            MainValue = mainValue;
            CardCount = cardCount;
            ChainLength = chainLength;
        }

        public static CardPattern Detect(IEnumerable<Card> cards)
        {
            if (cards == null) return Invalid;

            var list = cards.ToList();
            int total = list.Count;
            if (total == 0) return Invalid;

            var counts = new Dictionary<int, int>();
            foreach (var card in list)
            {
                int value = card.Value;
                if (value <= 0) return Invalid;
                int count;
                counts.TryGetValue(value, out count);
                counts[value] = count + 1;
            }

            var values = counts.Keys.OrderBy(v => v).ToList();

            // 王炸
            if (total == 2 && counts.ContainsKey(Card.SmallJokerValue) && counts.ContainsKey(Card.BigJokerValue))
            {
                return new CardPattern(PatternType.Rocket, Card.BigJokerValue, 2, 0);
            }

            // 炸弹
            if (total == 4 && counts.Count == 1)
            {
                return new CardPattern(PatternType.Bomb, values[0], 4, 0);
            }

            if (total == 1)
            {
                return new CardPattern(PatternType.Single, values[0], 1, 0);
            }

            if (total == 2 && counts.Count == 1)
            {
                return new CardPattern(PatternType.Pair, values[0], 2, 0);
            }

            if (total == 3 && counts.Count == 1)
            {
                return new CardPattern(PatternType.Triple, values[0], 3, 0);
            }

            if (total == 4 && counts.Count == 2 && counts.ContainsValue(3))
            {
                return new CardPattern(PatternType.TripleOne, ValueWithCount(counts, 3), 4, 0);
            }

            if (total == 5 && counts.Count == 2 && counts.ContainsValue(3))
            {
                return new CardPattern(PatternType.TripleTwo, ValueWithCount(counts, 3), 5, 0);
            }

            // 顺子：>=5 张单牌连续，且不超过 A
            if (total >= 5 && counts.Count == total && IsConsecutive(values) &&
                values[values.Count - 1] <= Card.MaxStraightValue)
            {
                return new CardPattern(PatternType.Straight, values[values.Count - 1], total, total);
            }

            // 连对：>=3 对连续
            if (total >= 6 && total % 2 == 0 && counts.Count == total / 2 &&
                counts.Values.All(c => c == 2) && IsConsecutive(values) &&
                values[values.Count - 1] <= Card.MaxStraightValue)
            {
                return new CardPattern(PatternType.DoubleStraight, values[values.Count - 1], total, total / 2);
            }

            // 四带二：4 + 2 张单牌（6 张），或 4 + 两对（8 张）
            int fourCount = counts.Values.Count(c => c == 4);
            if (total == 6 && fourCount == 1)
            {
                return new CardPattern(PatternType.FourTwo, ValueWithCount(counts, 4), 6, 0);
            }
            if (total == 8 && fourCount == 1 && counts.Count == 3 &&
                counts.Values.Count(c => c == 2) == 2)
            {
                return new CardPattern(PatternType.FourTwo, ValueWithCount(counts, 4), 8, 0);
            }

            // 飞机：连续三张（>=2 组），可带同数量的单牌或对子
            var tripleValues = values
                .Where(v => counts[v] == 3 && v <= Card.MaxStraightValue)
                .OrderBy(v => v)
                .ToList();

            CardPattern bestPlane = null;
            for (int i = 0; i < tripleValues.Count; i++)
            {
                for (int j = i; j < tripleValues.Count; j++)
                {
                    if (tripleValues[j] != tripleValues[i] + (j - i)) break;

                    int chainLength = j - i + 1;
                    if (chainLength < 2) continue;

                    var plane = TryBuildPlane(counts, tripleValues[i], chainLength, total);
                    if (plane == null) continue;

                    if (bestPlane == null || plane.ChainLength > bestPlane.ChainLength)
                    {
                        bestPlane = plane;
                    }
                }
            }
            if (bestPlane != null) return bestPlane;

            return Invalid;
        }

        private static CardPattern TryBuildPlane(Dictionary<int, int> counts, int start, int chainLength, int total)
        {
            int used = chainLength * 3;
            int leftover = total - used;
            int highValue = start + chainLength - 1;

            if (leftover == 0)
            {
                return new CardPattern(PatternType.Plane, highValue, total, chainLength);
            }

            if (leftover == chainLength)
            {
                return new CardPattern(PatternType.PlaneOne, highValue, total, chainLength);
            }

            if (leftover == chainLength * 2)
            {
                int pairGroups = 0;
                foreach (var kv in counts)
                {
                    bool inChain = kv.Key >= start && kv.Key < start + chainLength;
                    if (inChain) continue;

                    if (kv.Value != 2) return null;
                    pairGroups++;
                }

                if (pairGroups == chainLength)
                {
                    return new CardPattern(PatternType.PlaneTwo, highValue, total, chainLength);
                }
            }

            return null;
        }

        private static bool IsConsecutive(List<int> values)
        {
            for (int i = 1; i < values.Count; i++)
            {
                if (values[i] != values[i - 1] + 1) return false;
            }
            return true;
        }

        private static int ValueWithCount(Dictionary<int, int> counts, int count)
        {
            foreach (var kv in counts)
            {
                if (kv.Value == count) return kv.Key;
            }
            return 0;
        }

        /// <summary>
        /// 当前牌型 current 是否大过 previous。
        /// </summary>
        public static bool CanBeat(CardPattern previous, CardPattern current)
        {
            if (previous == null || current == null) return false;
            if (!previous.IsValid || !current.IsValid) return false;

            if (current.Type == PatternType.Rocket) return previous.Type != PatternType.Rocket;
            if (previous.Type == PatternType.Rocket) return false;

            if (current.Type == PatternType.Bomb)
            {
                if (previous.Type != PatternType.Bomb) return true;
                return current.MainValue > previous.MainValue;
            }

            if (previous.Type == PatternType.Bomb) return false;

            if (current.Type != previous.Type) return false;
            if (current.CardCount != previous.CardCount) return false;

            return current.MainValue > previous.MainValue;
        }

        public static string ToProtocolName(PatternType type)
        {
            switch (type)
            {
                case PatternType.Single: return "single";
                case PatternType.Pair: return "pair";
                case PatternType.Triple: return "triple";
                case PatternType.TripleOne: return "triple_one";
                case PatternType.TripleTwo: return "triple_two";
                case PatternType.Straight: return "straight";
                case PatternType.DoubleStraight: return "double_straight";
                case PatternType.Plane: return "plane";
                case PatternType.PlaneOne: return "plane_one";
                case PatternType.PlaneTwo: return "plane_two";
                case PatternType.FourTwo: return "four_two";
                case PatternType.Bomb: return "bomb";
                case PatternType.Rocket: return "rocket";
                default: return string.Empty;
            }
        }

        public static string ToChineseName(string protocolName)
        {
            switch (protocolName)
            {
                case "single": return "单张";
                case "pair": return "对子";
                case "triple": return "三张";
                case "triple_one": return "三带一";
                case "triple_two": return "三带二";
                case "straight": return "顺子";
                case "double_straight": return "连对";
                case "plane": return "飞机";
                case "plane_one": return "飞机带单";
                case "plane_two": return "飞机带对";
                case "four_two": return "四带二";
                case "bomb": return "炸弹";
                case "rocket": return "王炸";
                default: return string.Empty;
            }
        }

        public static string ToChineseName(PatternType type)
        {
            return ToChineseName(ToProtocolName(type));
        }
    }

    /// <summary>
    /// 提示：枚举手中所有能压过上一手牌的牌型组合。
    /// 同牌型在前（按主点数升序），炸弹其次，王炸最后。
    /// </summary>
    public static class HintFinder
    {
        public static List<List<Card>> FindHints(IEnumerable<Card> handCards, IEnumerable<Card> lastPlayCards)
        {
            var hand = new List<Card>();
            if (handCards != null) hand.AddRange(handCards);
            hand.Sort();

            var hints = new List<List<Card>>();
            if (hand.Count == 0) return hints;

            var lastPlay = lastPlayCards == null ? new List<Card>() : lastPlayCards.ToList();

            if (lastPlay.Count == 0)
            {
                hints.Add(new List<Card> { hand[0] });
                return hints;
            }

            var previous = CardPattern.Detect(lastPlay);
            if (!previous.IsValid) return hints;

            var groups = GroupCards(hand);
            var seen = new HashSet<string>();

            switch (previous.Type)
            {
                case PatternType.Single:
                    AddSingles(groups, previous, hints, seen);
                    break;
                case PatternType.Pair:
                    AddPairs(groups, previous, hints, seen);
                    break;
                case PatternType.Triple:
                    AddTriples(groups, previous, hints, seen);
                    break;
                case PatternType.TripleOne:
                    AddTripleWithAttachment(groups, previous, hints, seen, false);
                    break;
                case PatternType.TripleTwo:
                    AddTripleWithAttachment(groups, previous, hints, seen, true);
                    break;
                case PatternType.Straight:
                    AddStraights(groups, previous, hints, seen);
                    break;
                case PatternType.DoubleStraight:
                    AddDoubleStraights(groups, previous, hints, seen);
                    break;
                case PatternType.Plane:
                    AddPlanes(groups, previous, hints, seen, 0);
                    break;
                case PatternType.PlaneOne:
                    AddPlanes(groups, previous, hints, seen, 1);
                    break;
                case PatternType.PlaneTwo:
                    AddPlanes(groups, previous, hints, seen, 2);
                    break;
                case PatternType.FourTwo:
                    AddFourTwo(groups, previous, hints, seen);
                    break;
            }

            // 炸弹兜底
            foreach (var kv in groups)
            {
                if (kv.Value.Count == 4)
                {
                    AddCandidate(Take(kv.Value, 4), previous, hints, seen);
                }
            }

            // 王炸
            if (groups.ContainsKey(Card.SmallJokerValue) && groups.ContainsKey(Card.BigJokerValue))
            {
                var rocket = new List<Card>
                {
                    groups[Card.SmallJokerValue][0],
                    groups[Card.BigJokerValue][0]
                };
                AddCandidate(rocket, previous, hints, seen);
            }

            hints.Sort((left, right) =>
            {
                var a = CardPattern.Detect(left);
                var b = CardPattern.Detect(right);

                int rankA = RankOf(a, previous);
                int rankB = RankOf(b, previous);
                if (rankA != rankB) return rankA.CompareTo(rankB);

                int valueCompare = a.MainValue.CompareTo(b.MainValue);
                if (valueCompare != 0) return valueCompare;

                return a.CardCount.CompareTo(b.CardCount);
            });

            return hints;
        }

        private static int RankOf(CardPattern pattern, CardPattern previous)
        {
            if (pattern.Type == previous.Type) return 0;
            if (pattern.Type == PatternType.Bomb) return 1;
            if (pattern.Type == PatternType.Rocket) return 2;
            return 3;
        }

        private static SortedDictionary<int, List<Card>> GroupCards(List<Card> hand)
        {
            var groups = new SortedDictionary<int, List<Card>>();
            foreach (var card in hand)
            {
                List<Card> list;
                if (!groups.TryGetValue(card.Value, out list))
                {
                    list = new List<Card>();
                    groups[card.Value] = list;
                }
                list.Add(card);
            }
            foreach (var list in groups.Values) list.Sort();
            return groups;
        }

        private static void AddSingles(SortedDictionary<int, List<Card>> groups, CardPattern previous,
            List<List<Card>> hints, HashSet<string> seen)
        {
            foreach (var kv in groups)
            {
                if (kv.Key <= previous.MainValue) continue;
                AddCandidate(Take(kv.Value, 1), previous, hints, seen);
            }
        }

        private static void AddPairs(SortedDictionary<int, List<Card>> groups, CardPattern previous,
            List<List<Card>> hints, HashSet<string> seen)
        {
            foreach (var kv in groups)
            {
                if (kv.Key <= previous.MainValue || kv.Value.Count < 2) continue;
                AddCandidate(Take(kv.Value, 2), previous, hints, seen);
            }
        }

        private static void AddTriples(SortedDictionary<int, List<Card>> groups, CardPattern previous,
            List<List<Card>> hints, HashSet<string> seen)
        {
            foreach (var kv in groups)
            {
                if (kv.Key <= previous.MainValue || kv.Value.Count < 3) continue;
                AddCandidate(Take(kv.Value, 3), previous, hints, seen);
            }
        }

        private static void AddTripleWithAttachment(SortedDictionary<int, List<Card>> groups, CardPattern previous,
            List<List<Card>> hints, HashSet<string> seen, bool pairAttachment)
        {
            foreach (var kv in groups)
            {
                if (kv.Key <= previous.MainValue || kv.Value.Count < 3) continue;

                var candidate = Take(kv.Value, 3);

                if (pairAttachment)
                {
                    foreach (var other in groups)
                    {
                        if (other.Key == kv.Key || other.Value.Count < 2) continue;
                        candidate.AddRange(Take(other.Value, 2));
                        break;
                    }
                    if (candidate.Count != 5) continue;
                }
                else
                {
                    Card? attachment = null;
                    foreach (var other in groups)
                    {
                        if (other.Key == kv.Key) continue;
                        attachment = other.Value[0];
                        break;
                    }
                    if (!attachment.HasValue) continue;
                    candidate.Add(attachment.Value);
                }

                AddCandidate(candidate, previous, hints, seen);
            }
        }

        private static void AddStraights(SortedDictionary<int, List<Card>> groups, CardPattern previous,
            List<List<Card>> hints, HashSet<string> seen)
        {
            int length = previous.ChainLength;
            if (length < 5) return;

            var available = groups.Keys
                .Where(v => v <= Card.MaxStraightValue && v >= 3)
                .OrderBy(v => v)
                .ToList();

            foreach (var run in FindRuns(available, length))
            {
                var candidate = new List<Card>();
                foreach (int value in run) candidate.Add(groups[value][0]);
                AddCandidate(candidate, previous, hints, seen);
            }
        }

        private static void AddDoubleStraights(SortedDictionary<int, List<Card>> groups, CardPattern previous,
            List<List<Card>> hints, HashSet<string> seen)
        {
            int length = previous.ChainLength;
            if (length < 3) return;

            var available = groups
                .Where(kv => kv.Key <= Card.MaxStraightValue && kv.Key >= 3 && kv.Value.Count >= 2)
                .Select(kv => kv.Key)
                .OrderBy(v => v)
                .ToList();

            foreach (var run in FindRuns(available, length))
            {
                var candidate = new List<Card>();
                foreach (int value in run) candidate.AddRange(Take(groups[value], 2));
                AddCandidate(candidate, previous, hints, seen);
            }
        }

        private static void AddPlanes(SortedDictionary<int, List<Card>> groups, CardPattern previous,
            List<List<Card>> hints, HashSet<string> seen, int attachmentMode)
        {
            int length = previous.ChainLength;
            if (length < 2) return;

            var available = groups
                .Where(kv => kv.Key <= Card.MaxStraightValue && kv.Key >= 3 && kv.Value.Count >= 3)
                .Select(kv => kv.Key)
                .OrderBy(v => v)
                .ToList();

            foreach (var run in FindRuns(available, length))
            {
                var candidate = new List<Card>();
                foreach (int value in run) candidate.AddRange(Take(groups[value], 3));

                if (attachmentMode == 0)
                {
                    AddCandidate(candidate, previous, hints, seen);
                    continue;
                }

                var used = new HashSet<int>(run);

                if (attachmentMode == 1)
                {
                    var remaining = RemainingCards(groups, used);
                    if (remaining.Count < length) continue;
                    candidate.AddRange(remaining.Take(length));
                }
                else
                {
                    var pairs = new List<Card>();
                    foreach (var kv in groups)
                    {
                        if (used.Contains(kv.Key) || kv.Value.Count < 2) continue;
                        pairs.AddRange(Take(kv.Value, 2));
                        if (pairs.Count >= length * 2) break;
                    }
                    if (pairs.Count < length * 2) continue;
                    candidate.AddRange(pairs.Take(length * 2));
                }

                AddCandidate(candidate, previous, hints, seen);
            }
        }

        private static void AddFourTwo(SortedDictionary<int, List<Card>> groups, CardPattern previous,
            List<List<Card>> hints, HashSet<string> seen)
        {
            foreach (var kv in groups)
            {
                if (kv.Value.Count != 4) continue;

                var candidate = Take(kv.Value, 4);
                var remaining = RemainingCards(groups, new HashSet<int> { kv.Key });

                if (previous.CardCount == 6)
                {
                    if (remaining.Count < 2) continue;
                    candidate.AddRange(remaining.Take(2));
                }
                else if (previous.CardCount == 8)
                {
                    var pairs = new List<Card>();
                    foreach (var other in groups)
                    {
                        if (other.Key == kv.Key || other.Value.Count < 2) continue;
                        pairs.AddRange(Take(other.Value, 2));
                        if (pairs.Count >= 4) break;
                    }
                    if (pairs.Count < 4) continue;
                    candidate.AddRange(pairs.Take(4));
                }
                else
                {
                    continue;
                }

                AddCandidate(candidate, previous, hints, seen);
            }
        }

        private static List<Card> RemainingCards(SortedDictionary<int, List<Card>> groups,
            HashSet<int> usedValues)
        {
            // 提示只做简化枚举：被牌型主体占用的点数整组排除，不拆炸弹补翅膀。
            var remaining = new List<Card>();
            foreach (var kv in groups)
            {
                if (usedValues.Contains(kv.Key)) continue;
                for (int i = 0; i < kv.Value.Count; i++) remaining.Add(kv.Value[i]);
            }
            remaining.Sort();
            return remaining;
        }

        private static List<List<int>> FindRuns(List<int> available, int length)
        {
            var runs = new List<List<int>>();
            if (length <= 0) return runs;

            var set = new HashSet<int>(available);
            foreach (int start in available)
            {
                if (start + length - 1 > Card.MaxStraightValue) continue;

                bool ok = true;
                for (int value = start; value < start + length; value++)
                {
                    if (!set.Contains(value))
                    {
                        ok = false;
                        break;
                    }
                }
                if (ok) runs.Add(Enumerable.Range(start, length).ToList());
            }
            return runs;
        }

        private static List<Card> Take(List<Card> cards, int count)
        {
            var result = new List<Card>();
            for (int i = 0; i < count && i < cards.Count; i++) result.Add(cards[i]);
            return result;
        }

        private static void AddCandidate(List<Card> cards, CardPattern previous,
            List<List<Card>> hints, HashSet<string> seen)
        {
            if (cards == null || cards.Count == 0) return;

            var pattern = CardPattern.Detect(cards);
            if (!pattern.IsValid) return;
            if (!CardPattern.CanBeat(previous, pattern)) return;

            var normal = cards.OrderBy(c => c.Value).ThenBy(c => c.Suit).ToList();
            string key = string.Join("|", normal.Select(c => c.ToString()));
            if (seen.Add(key)) hints.Add(cards);
        }
    }
}
