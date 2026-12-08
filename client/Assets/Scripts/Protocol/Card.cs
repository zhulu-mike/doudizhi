using System;
using System.Collections.Generic;

namespace Doudizhu.Protocol
{
    /// <summary>
    /// 一张牌。协议编码示例："As"（黑桃 A）、"10h"（红桃 10）、"BJ"（小王）、"RJ"（大王）。
    /// </summary>
    public struct Card : IComparable<Card>, IEquatable<Card>
    {
        public string Rank; // "3".."10","J","Q","K","A","2","BJ","RJ"
        public string Suit; // "s","h","c","d"；王为空

        public const int SmallJokerValue = 16;
        public const int BigJokerValue = 17;
        public const int MaxStraightValue = 14; // A

        public Card(string rank, string suit)
        {
            Rank = rank ?? string.Empty;
            Suit = suit ?? string.Empty;
        }

        public bool IsJoker
        {
            get { return Rank == "BJ" || Rank == "RJ"; }
        }

        public bool IsSmallJoker
        {
            get { return Rank == "BJ"; }
        }

        public bool IsBigJoker
        {
            get { return Rank == "RJ"; }
        }

        public int Value
        {
            get { return RankValue(Rank); }
        }

        public bool IsRed
        {
            get
            {
                if (Rank == "RJ") return true;
                if (Rank == "BJ") return false;
                return Suit == "h" || Suit == "d";
            }
        }

        /// <summary>牌面文字，例如 "A♠"、"10♥"、"小王"。</summary>
        public string DisplayText
        {
            get
            {
                if (Rank == "RJ") return "大王";
                if (Rank == "BJ") return "小王";
                return Rank + SuitSymbol(Suit);
            }
        }

        public static int RankValue(string rank)
        {
            switch (rank)
            {
                case "3": return 3;
                case "4": return 4;
                case "5": return 5;
                case "6": return 6;
                case "7": return 7;
                case "8": return 8;
                case "9": return 9;
                case "10": return 10;
                case "J": return 11;
                case "Q": return 12;
                case "K": return 13;
                case "A": return 14;
                case "2": return 15;
                case "BJ": return SmallJokerValue;
                case "RJ": return BigJokerValue;
                default: return 0;
            }
        }

        public static string SuitSymbol(string suit)
        {
            switch (suit)
            {
                case "s": return "♠";
                case "h": return "♥";
                case "c": return "♣";
                case "d": return "♦";
                default: return string.Empty;
            }
        }

        public static Card Parse(string encoded)
        {
            if (string.IsNullOrEmpty(encoded)) return default(Card);

            string text = encoded.Trim();
            if (text == "BJ" || text == "RJ") return new Card(text, string.Empty);
            if (text.Length < 2) return new Card(text, string.Empty);

            string suit = text.Substring(text.Length - 1);
            string rank = text.Substring(0, text.Length - 1);
            return new Card(rank, suit);
        }

        public static List<Card> ParseMany(IEnumerable<string> encodedCards)
        {
            var result = new List<Card>();
            if (encodedCards == null) return result;

            foreach (var text in encodedCards)
            {
                if (string.IsNullOrEmpty(text)) continue;
                result.Add(Parse(text));
            }
            return result;
        }

        public int CompareTo(Card other)
        {
            int valueCompare = Value.CompareTo(other.Value);
            if (valueCompare != 0) return valueCompare;
            return string.CompareOrdinal(Suit, other.Suit);
        }

        public bool Equals(Card other)
        {
            return Rank == other.Rank && Suit == other.Suit;
        }

        public override bool Equals(object obj)
        {
            return obj is Card && Equals((Card)obj);
        }

        public override int GetHashCode()
        {
            unchecked
            {
                return ((Rank != null ? Rank.GetHashCode() : 0) * 397) ^ (Suit != null ? Suit.GetHashCode() : 0);
            }
        }

        public override string ToString()
        {
            return IsJoker ? Rank : Rank + Suit;
        }
    }
}
