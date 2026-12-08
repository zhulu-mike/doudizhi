package match

import (
	"github.com/heroiclabs/nakama-common/runtime"
	"google.golang.org/protobuf/encoding/protojson"
	"google.golang.org/protobuf/proto"
)

// protoLogEnabled 控制是否把 Match Data 的 Protobuf 内容转成 JSON 打到日志。
// 由环境变量 DDZ_LOG_LEVEL=debug 打开，正常运行时关闭。
var protoLogEnabled bool

// SetProtoLogEnabled 由 InitModule 根据日志级别调用。
func SetProtoLogEnabled(enabled bool) {
	protoLogEnabled = enabled
}

func logProto(logger runtime.Logger, direction string, opcode int64, msg proto.Message) {
	if !protoLogEnabled || logger == nil || msg == nil {
		return
	}
	data, err := protojson.MarshalOptions{UseProtoNames: true}.Marshal(msg)
	if err != nil {
		return
	}
	// DDZ_LOG_LEVEL=debug 时才输出，使用 Info 级别以兼容默认的 Nakama 日志级别。
	logger.Info("[matchdata] %s opcode=%d(%s) json=%s", direction, opcode, opName(opcode), string(data))
}

func opName(opcode int64) string {
	switch opcode {
	case OpReady:
		return "READY"
	case OpRoomState:
		return "ROOM_STATE"
	case OpDeal:
		return "DEAL"
	case OpBid:
		return "BID"
	case OpBidTurn:
		return "BID_TURN"
	case OpLandlord:
		return "LANDLORD"
	case OpPlay:
		return "PLAY"
	case OpPlayResult:
		return "PLAY_RESULT"
	case OpTurn:
		return "TURN"
	case OpSettle:
		return "SETTLE"
	case OpSnapshot:
		return "SNAPSHOT"
	case OpError:
		return "ERROR"
	case OpChat:
		return "CHAT"
	default:
		return "UNKNOWN"
	}
}
