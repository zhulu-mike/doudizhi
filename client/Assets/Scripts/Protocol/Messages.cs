using System.Collections.Generic;
using Newtonsoft.Json;

namespace Doudizhu.Protocol
{
    // ------------------------------------------------------------------
    // Match Data 消息（协议 v1）
    // ------------------------------------------------------------------

    [System.Serializable]
    public class SeatInfo
    {
        [JsonProperty("seat")] public int Seat;
        [JsonProperty("user_id")] public string UserId = string.Empty;
        [JsonProperty("username")] public string Username = string.Empty;
        [JsonProperty("ready")] public bool Ready;
        [JsonProperty("connected")] public bool Connected;
        [JsonProperty("cards_count")] public int CardsCount;
        [JsonProperty("is_landlord")] public bool IsLandlord;
    }

    [System.Serializable]
    public class RoomStateMessage
    {
        [JsonProperty("room_code")] public string RoomCode = string.Empty;
        [JsonProperty("phase")] public string Phase = string.Empty;
        [JsonProperty("my_seat")] public int MySeat;
        [JsonProperty("seats")] public List<SeatInfo> Seats = new List<SeatInfo>();
    }

    [System.Serializable]
    public class DealMessage
    {
        [JsonProperty("hand")] public List<string> Hand = new List<string>();
        [JsonProperty("phase")] public string Phase = string.Empty;
    }

    [System.Serializable]
    public class BidTurnMessage
    {
        [JsonProperty("seat")] public int Seat;
        [JsonProperty("deadline_ms")] public long DeadlineMs;
    }

    [System.Serializable]
    public class LandlordMessage
    {
        [JsonProperty("seat")] public int Seat;
        [JsonProperty("bottom_cards")] public List<string> BottomCards = new List<string>();
    }

    [System.Serializable]
    public class LastPlayInfo
    {
        [JsonProperty("seat")] public int Seat;
        [JsonProperty("cards")] public List<string> Cards = new List<string>();
    }

    [System.Serializable]
    public class PlayResultMessage
    {
        [JsonProperty("seat")] public int Seat;
        [JsonProperty("cards")] public List<string> Cards;
        [JsonProperty("pattern")] public string Pattern;
        [JsonProperty("pass")] public bool Pass;
    }

    [System.Serializable]
    public class TurnMessage
    {
        [JsonProperty("seat")] public int Seat;
        [JsonProperty("deadline_ms")] public long DeadlineMs;
        [JsonProperty("new_round")] public bool NewRound;
        [JsonProperty("last_play")] public LastPlayInfo LastPlay;
    }

    [System.Serializable]
    public class SettleResultEntry
    {
        [JsonProperty("seat")] public int Seat;
        [JsonProperty("delta")] public int Delta;
        [JsonProperty("gold")] public int Gold;
        [JsonProperty("cards")] public List<string> Cards = new List<string>();
    }

    [System.Serializable]
    public class SettleMessage
    {
        [JsonProperty("landlord_seat")] public int LandlordSeat;
        [JsonProperty("landlord_win")] public bool LandlordWin;
        [JsonProperty("multiplier")] public int Multiplier;
        [JsonProperty("base_score")] public int BaseScore;
        [JsonProperty("spring")] public bool Spring;
        [JsonProperty("results")] public List<SettleResultEntry> Results = new List<SettleResultEntry>();
    }

    [System.Serializable]
    public class SnapshotMessage
    {
        [JsonProperty("phase")] public string Phase = string.Empty;
        [JsonProperty("my_seat")] public int MySeat;
        [JsonProperty("hand")] public List<string> Hand = new List<string>();
        [JsonProperty("seats")] public List<SeatInfo> Seats = new List<SeatInfo>();
        [JsonProperty("landlord_seat")] public int LandlordSeat;
        [JsonProperty("bottom_cards")] public List<string> BottomCards = new List<string>();
        [JsonProperty("last_play")] public LastPlayInfo LastPlay;
        [JsonProperty("turn_seat")] public int TurnSeat;
        [JsonProperty("deadline_ms")] public long DeadlineMs;
    }

    [System.Serializable]
    public class ErrorMessage
    {
        [JsonProperty("code")] public string Code = string.Empty;
        [JsonProperty("msg")] public string Msg = string.Empty;
    }

    [System.Serializable]
    public class ChatMessage
    {
        [JsonProperty("seat")] public int Seat;
        [JsonProperty("text_id")] public int TextId;
        [JsonProperty("username")] public string Username = string.Empty;
    }

    // ------------------------------------------------------------------
    // 客户端请求体
    // ------------------------------------------------------------------

    [System.Serializable]
    public class ReadyRequest
    {
        [JsonProperty("ready")] public bool Ready;
    }

    [System.Serializable]
    public class BidRequest
    {
        [JsonProperty("call")] public bool Call;
    }

    [System.Serializable]
    public class PlayRequest
    {
        [JsonProperty("cards")] public List<string> Cards;
        [JsonProperty("pass")] public bool Pass;

        public static PlayRequest OfCards(IEnumerable<string> cards)
        {
            return new PlayRequest { Cards = new List<string>(cards), Pass = false };
        }

        public static PlayRequest OfPass()
        {
            return new PlayRequest { Pass = true };
        }

        public bool ShouldSerializeCards()
        {
            return Cards != null;
        }

        public bool ShouldSerializePass()
        {
            return Pass;
        }
    }

    [System.Serializable]
    public class ChatRequest
    {
        [JsonProperty("text_id")] public int TextId;
    }

    // ------------------------------------------------------------------
    // RPC 返回体
    // ------------------------------------------------------------------

    [System.Serializable]
    public class ProfileResponse
    {
        [JsonProperty("nickname")] public string Nickname = string.Empty;
        [JsonProperty("gold")] public int Gold;
        [JsonProperty("games")] public int Games;
        [JsonProperty("wins")] public int Wins;
    }

    [System.Serializable]
    public class CreateRoomResponse
    {
        [JsonProperty("room_code")] public string RoomCode = string.Empty;
        [JsonProperty("match_id")] public string MatchId = string.Empty;
    }

    [System.Serializable]
    public class JoinRoomResponse
    {
        [JsonProperty("match_id")] public string MatchId = string.Empty;
    }

    [System.Serializable]
    public class LeaderboardRecordDto
    {
        [JsonProperty("rank")] public int Rank;
        [JsonProperty("username")] public string Username = string.Empty;
        [JsonProperty("gold")] public int Gold;
    }

    [System.Serializable]
    public class LeaderboardResponse
    {
        [JsonProperty("records")] public List<LeaderboardRecordDto> Records = new List<LeaderboardRecordDto>();
    }

    [System.Serializable]
    public class UpdateNicknameResponse
    {
        [JsonProperty("ok")] public bool Ok;
    }
}
