using System;
using System.Collections.Generic;
using Doudizhu.Protocol;
using Google.Protobuf;
using Newtonsoft.Json;
using Pb = Doudizhu.Protocol.Pb;

namespace Doudizhu.Net
{
    /// <summary>网络日志级别。Debug 时会把 Protobuf 内容转成 JSON 打印到控制台。</summary>
    public enum NetLogLevel
    {
        Info = 0,
        Debug = 1
    }

    /// <summary>
    /// Match Data 的 Protobuf 编解码：上行发送前把消息格式化成 JSON 打日志，
    /// 下行解析后转换成原有 DTO 并序列化为 JSON，保持 UI 层不变。
    /// </summary>
    public static class ProtoCodec
    {
        public static string Describe(IMessage message)
        {
            return message == null ? "{}" : JsonFormatter.Default.Format(message);
        }

        /// <summary>把服务端下发的 Protobuf 数据解码成 DTO JSON；未知 opcode 返回 "{}"。</summary>
        public static string DecodeToJson(long opCode, byte[] data)
        {
            try
            {
                switch (opCode)
                {
                    case OpCodes.RoomState:
                        return ToJson(Map(Pb.RoomState.Parser.ParseFrom(data)));
                    case OpCodes.Deal:
                        return ToJson(Map(Pb.Deal.Parser.ParseFrom(data)));
                    case OpCodes.BidTurn:
                        return ToJson(Map(Pb.BidTurn.Parser.ParseFrom(data)));
                    case OpCodes.Landlord:
                        return ToJson(Map(Pb.Landlord.Parser.ParseFrom(data)));
                    case OpCodes.PlayResult:
                        return ToJson(Map(Pb.PlayResult.Parser.ParseFrom(data)));
                    case OpCodes.Turn:
                        return ToJson(Map(Pb.Turn.Parser.ParseFrom(data)));
                    case OpCodes.Settle:
                        return ToJson(Map(Pb.Settle.Parser.ParseFrom(data)));
                    case OpCodes.Snapshot:
                        return ToJson(Map(Pb.Snapshot.Parser.ParseFrom(data)));
                    case OpCodes.Error:
                        return ToJson(Map(Pb.ErrorMessage.Parser.ParseFrom(data)));
                    case OpCodes.Chat:
                        return ToJson(Map(Pb.Chat.Parser.ParseFrom(data)));
                    default:
                        return "{}";
                }
            }
            catch (Exception ex)
            {
                UnityEngine.Debug.LogWarning("[Doudizhu] Protobuf 解析失败 opcode=" + opCode + "：" + ex.Message);
                return "{}";
            }
        }

        private static string ToJson(object dto)
        {
            return JsonConvert.SerializeObject(dto);
        }

        private static List<SeatInfo> MapSeats(IEnumerable<Pb.SeatInfo> seats)
        {
            var result = new List<SeatInfo>();
            if (seats == null) return result;
            foreach (var s in seats) result.Add(Map(s));
            return result;
        }

        private static SeatInfo Map(Pb.SeatInfo s)
        {
            return new SeatInfo
            {
                Seat = s.Seat,
                UserId = s.UserId,
                Username = s.Username,
                Ready = s.Ready,
                Connected = s.Connected,
                CardsCount = s.CardsCount,
                IsLandlord = s.IsLandlord
            };
        }

        private static RoomStateMessage Map(Pb.RoomState m)
        {
            return new RoomStateMessage
            {
                RoomCode = m.RoomCode,
                Phase = m.Phase,
                MySeat = m.MySeat,
                Seats = MapSeats(m.Seats)
            };
        }

        private static DealMessage Map(Pb.Deal m)
        {
            return new DealMessage
            {
                Hand = new List<string>(m.Hand),
                Phase = m.Phase
            };
        }

        private static BidTurnMessage Map(Pb.BidTurn m)
        {
            return new BidTurnMessage { Seat = m.Seat, DeadlineMs = m.DeadlineMs };
        }

        private static LandlordMessage Map(Pb.Landlord m)
        {
            return new LandlordMessage
            {
                Seat = m.Seat,
                BottomCards = new List<string>(m.BottomCards)
            };
        }

        private static LastPlayInfo MapLastPlay(Pb.LastPlay p)
        {
            if (p == null) return null;
            return new LastPlayInfo
            {
                Seat = p.Seat,
                Cards = new List<string>(p.Cards)
            };
        }

        private static PlayResultMessage Map(Pb.PlayResult m)
        {
            return new PlayResultMessage
            {
                Seat = m.Seat,
                Cards = new List<string>(m.Cards),
                Pattern = m.Pattern,
                Pass = m.Pass
            };
        }

        private static TurnMessage Map(Pb.Turn m)
        {
            return new TurnMessage
            {
                Seat = m.Seat,
                DeadlineMs = m.DeadlineMs,
                NewRound = m.NewRound,
                LastPlay = MapLastPlay(m.LastPlay)
            };
        }

        private static SettleMessage Map(Pb.Settle m)
        {
            var message = new SettleMessage
            {
                LandlordSeat = m.LandlordSeat,
                LandlordWin = m.LandlordWin,
                Multiplier = m.Multiplier,
                BaseScore = m.BaseScore,
                Spring = m.Spring
            };
            foreach (var r in m.Results)
            {
                message.Results.Add(new SettleResultEntry
                {
                    Seat = r.Seat,
                    Delta = (int)r.Delta,
                    Gold = (int)r.Gold,
                    Cards = new List<string>(r.Cards)
                });
            }
            return message;
        }

        private static SnapshotMessage Map(Pb.Snapshot m)
        {
            return new SnapshotMessage
            {
                Phase = m.Phase,
                MySeat = m.MySeat,
                Hand = new List<string>(m.Hand),
                Seats = MapSeats(m.Seats),
                LandlordSeat = m.LandlordSeat,
                BottomCards = new List<string>(m.BottomCards),
                LastPlay = MapLastPlay(m.LastPlay),
                TurnSeat = m.TurnSeat,
                DeadlineMs = m.DeadlineMs
            };
        }

        private static ErrorMessage Map(Pb.ErrorMessage m)
        {
            return new ErrorMessage { Code = m.Code, Msg = m.Msg };
        }

        private static ChatMessage Map(Pb.Chat m)
        {
            return new ChatMessage { Seat = m.Seat, TextId = m.TextId, Username = m.Username };
        }
    }
}
