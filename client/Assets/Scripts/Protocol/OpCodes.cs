namespace Doudizhu.Protocol
{
    /// <summary>
    /// Match Data opcode 定义，与服务端协议 v1 保持一致。
    /// </summary>
    public static class OpCodes
    {
        public const long Ready = 1;          // C→S {"ready":bool}
        public const long RoomState = 2;      // S→C 房间状态
        public const long Deal = 3;           // S→C 个人手牌
        public const long Bid = 4;            // C→S {"call":bool}
        public const long BidTurn = 5;        // S→C 叫地主回合
        public const long Landlord = 6;       // S→C 地主与底牌
        public const long Play = 7;           // C→S {"cards":[...]} / {"pass":true}
        public const long PlayResult = 8;     // S→C 出牌结果
        public const long Turn = 9;           // S→C 行动回合
        public const long Settle = 10;        // S→C 结算
        public const long Snapshot = 11;      // S→C 断线重连快照
        public const long Error = 12;         // S→C 错误
        public const long Chat = 13;          // 双向快捷聊天

        public static string Name(long opCode)
        {
            switch (opCode)
            {
                case Ready: return "READY";
                case RoomState: return "ROOM_STATE";
                case Deal: return "DEAL";
                case Bid: return "BID";
                case BidTurn: return "BID_TURN";
                case Landlord: return "LANDLORD";
                case Play: return "PLAY";
                case PlayResult: return "PLAY_RESULT";
                case Turn: return "TURN";
                case Settle: return "SETTLE";
                case Snapshot: return "SNAPSHOT";
                case Error: return "ERROR";
                case Chat: return "CHAT";
                default: return "UNKNOWN(" + opCode + ")";
            }
        }
    }
}
