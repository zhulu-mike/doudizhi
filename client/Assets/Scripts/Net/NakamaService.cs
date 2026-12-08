using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Threading.Tasks;
using Doudizhu.Protocol;
using Google.Protobuf;
using Nakama;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;
using Pb = Doudizhu.Protocol.Pb;

namespace Doudizhu.Net
{
    /// <summary>
    /// Nakama 连接封装：Device Auth、RPC、Matchmaker、Match Data 收发与断线重连。
    /// 所有对外事件都通过主线程队列派发，调用方在 Update 中调用 Pump 即可。
    /// </summary>
    public sealed class NakamaService
    {
        private readonly string _scheme;
        private readonly string _host;
        private readonly int _port;
        private readonly string _serverKey;

        private Client _client;
        private ISession _session;
        private ISocket _socket;
        private int _socketGeneration;
        private bool _isReconnecting;
        private bool _disposed;

        private readonly ConcurrentQueue<Action> _mainThreadQueue = new ConcurrentQueue<Action>();

        public string MatchId { get; private set; }
        public bool IsConnected { get; private set; }
        public bool IsLoggedIn { get { return _session != null; } }

        /// <summary>协议调试日志级别；Debug 时会打印 Match Data 的 JSON。</summary>
        public NetLogLevel LogLevel { get; set; } = NetLogLevel.Info;

        /// <summary>(opcode, json)</summary>
        public event Action<long, string> MatchStateReceived;
        /// <summary>进入 Match 成功（包括 Matchmaker 自动进房）</summary>
        public event Action<string> MatchJoined;
        public event Action<string> Disconnected;
        public event Action Reconnected;
        public event Action<string> ErrorRaised;

        public NakamaService(string baseUrl, int port, string serverKey)
        {
            Uri uri;
            if (!Uri.TryCreate(baseUrl, UriKind.Absolute, out uri))
            {
                throw new ArgumentException("服务器地址格式不正确：" + baseUrl);
            }

            _scheme = uri.Scheme;
            _host = uri.Host;
            _port = uri.IsDefaultPort ? port : uri.Port;
            _serverKey = serverKey;
        }

        public async Task AuthenticateAsync(string deviceId)
        {
            _socketGeneration++;
            if (_socket != null)
            {
                try { await _socket.CloseAsync(); }
                catch (Exception) { /* 忽略旧连接关闭异常 */ }
                _socket = null;
            }
            IsConnected = false;

            _client = new Client(_scheme, _host, _port, _serverKey, UnityWebRequestAdapter.Instance);
            _session = await _client.AuthenticateDeviceAsync(deviceId);
        }

        public async Task ConnectSocketAsync()
        {
            if (_session == null) throw new InvalidOperationException("尚未完成登录");

            int generation = ++_socketGeneration;
            if (_socket != null)
            {
                try { await _socket.CloseAsync(); }
                catch (Exception) { }
            }

            var socket = _client.NewSocket(useMainThread: true);
            Subscribe(socket, generation);
            _socket = socket;

            await socket.ConnectAsync(_session, true);
            IsConnected = true;
        }

        private void Subscribe(ISocket socket, int generation)
        {
            socket.Connected += () =>
            {
                if (generation != _socketGeneration) return;
                IsConnected = true;
            };

            socket.Closed += reason =>
            {
                if (generation != _socketGeneration) return;
                IsConnected = false;
                string message = string.IsNullOrEmpty(reason) ? "网络连接已断开" : "网络连接已断开：" + reason;
                Enqueue(() =>
                {
                    if (Disconnected != null) Disconnected(message);
                    TryReconnect();
                });
            };

            socket.ReceivedError += exception =>
            {
                if (generation != _socketGeneration) return;
                string message = exception == null ? "网络错误" : exception.Message;
                Enqueue(() =>
                {
                    if (ErrorRaised != null) ErrorRaised(message);
                });
            };

            socket.ReceivedMatchState += state =>
            {
                if (generation != _socketGeneration) return;

                long opCode = state.OpCode;
                string json = ProtoCodec.DecodeToJson(opCode, state.State);
                if (LogLevel == NetLogLevel.Debug)
                {
                    Debug.Log("[Doudizhu][proto] recv opcode=" + opCode + "(" + OpCodes.Name(opCode) + ") json=" + json);
                }

                Enqueue(() =>
                {
                    if (MatchStateReceived != null) MatchStateReceived(opCode, json);
                });
            };

            socket.ReceivedMatchmakerMatched += async matched =>
            {
                if (generation != _socketGeneration) return;

                try
                {
                    var match = string.IsNullOrEmpty(matched.MatchId)
                        ? await socket.JoinMatchAsync(matched)
                        : await socket.JoinMatchAsync(matched.MatchId);

                    if (generation != _socketGeneration) return;

                    MatchId = match != null && !string.IsNullOrEmpty(match.Id) ? match.Id : matched.MatchId;
                    string joinedMatchId = MatchId;

                    Enqueue(() =>
                    {
                        if (MatchJoined != null) MatchJoined(joinedMatchId);
                    });
                }
                catch (Exception ex)
                {
                    Enqueue(() =>
                    {
                        if (ErrorRaised != null) ErrorRaised("进入匹配对局失败：" + ex.Message);
                    });
                }
            };
        }

        private void TryReconnect()
        {
            if (_disposed || _isReconnecting || _session == null) return;

            _isReconnecting = true;
            // 不使用 await 等待，避免阻塞调用方；重连过程内部自行处理异常。
            var ignored = ReconnectLoopAsync();
        }

        private async Task ReconnectLoopAsync()
        {
            const int maxAttempts = 10;

            for (int attempt = 1; attempt <= maxAttempts; attempt++)
            {
                if (_disposed) break;

                await Task.Delay(Mathf.Min(1000 * attempt, 5000));
                if (_disposed) break;

                try
                {
                    int generation = ++_socketGeneration;
                    var socket = _client.NewSocket(useMainThread: true);
                    Subscribe(socket, generation);
                    _socket = socket;

                    await socket.ConnectAsync(_session, true);
                    IsConnected = true;

                    if (!string.IsNullOrEmpty(MatchId))
                    {
                        // 重新加入原 Match，服务端会推送 SNAPSHOT 恢复现场。
                        await socket.JoinMatchAsync(MatchId);
                    }

                    _isReconnecting = false;
                    Enqueue(() =>
                    {
                        if (Reconnected != null) Reconnected();
                    });
                    return;
                }
                catch (Exception ex)
                {
                    int currentAttempt = attempt;
                    Enqueue(() =>
                    {
                        if (ErrorRaised != null)
                        {
                            ErrorRaised("重连中（" + currentAttempt + "/" + maxAttempts + "）：" + ex.Message);
                        }
                    });
                }
            }

            _isReconnecting = false;
            if (_disposed) return;

            Enqueue(() =>
            {
                if (Disconnected != null) Disconnected("重连失败，请检查服务器后重新登录");
            });
        }

        public async Task<string> JoinMatchAsync(string matchId)
        {
            if (_socket == null || !IsConnected) throw new InvalidOperationException("尚未连接服务器");
            if (string.IsNullOrEmpty(matchId)) throw new ArgumentException("match_id 为空");

            var match = await _socket.JoinMatchAsync(matchId);
            MatchId = match != null && !string.IsNullOrEmpty(match.Id) ? match.Id : matchId;
            return MatchId;
        }

        public async Task LeaveMatchAsync()
        {
            string matchId = MatchId;
            MatchId = null;

            if (_socket == null || string.IsNullOrEmpty(matchId) || !IsConnected) return;

            try
            {
                await _socket.LeaveMatchAsync(matchId);
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[Doudizhu] 离开对局失败：" + ex.Message);
            }
        }

        public async Task StartMatchmakingAsync()
        {
            if (_socket == null || !IsConnected) throw new InvalidOperationException("尚未连接服务器");
            await _socket.AddMatchmakerAsync("*", 3, 3);
        }

        private Task SendMatchStateAsync(long opCode, IMessage payload)
        {
            if (_socket == null || !IsConnected) throw new InvalidOperationException("尚未连接服务器");
            if (string.IsNullOrEmpty(MatchId)) throw new InvalidOperationException("尚未进入对局");

            byte[] data = payload == null ? Array.Empty<byte>() : payload.ToByteArray();
            if (LogLevel == NetLogLevel.Debug)
            {
                Debug.Log("[Doudizhu][proto] send opcode=" + opCode + "(" + OpCodes.Name(opCode) + ") json=" + ProtoCodec.Describe(payload));
            }
            return _socket.SendMatchStateAsync(MatchId, opCode, data);
        }

        public Task SendReadyAsync(bool ready)
        {
            return SendMatchStateAsync(OpCodes.Ready, new Pb.ReadyRequest { Ready = ready });
        }

        public Task SendBidAsync(bool call)
        {
            return SendMatchStateAsync(OpCodes.Bid, new Pb.BidRequest { Call = call });
        }

        public Task SendPlayAsync(IEnumerable<Card> cards)
        {
            var message = new Pb.PlayRequest();
            if (cards != null)
            {
                foreach (var card in cards) message.Cards.Add(card.ToString());
            }
            return SendMatchStateAsync(OpCodes.Play, message);
        }

        public Task SendPassAsync()
        {
            return SendMatchStateAsync(OpCodes.Play, new Pb.PlayRequest { Pass = true });
        }

        public Task<ProfileResponse> GetProfileAsync()
        {
            return RpcAsync<ProfileResponse>("get_profile", "{}");
        }

        public Task<CreateRoomResponse> CreateRoomAsync(int baseScore)
        {
            string payload = JsonConvert.SerializeObject(new { base_score = baseScore });
            return RpcAsync<CreateRoomResponse>("create_room", payload);
        }

        public Task<CreateRoomResponse> CreateBotMatchAsync()
        {
            string payload = JsonConvert.SerializeObject(new { bots = 2 });
            return RpcAsync<CreateRoomResponse>("create_bot_match", payload);
        }

        public Task<JoinRoomResponse> JoinRoomAsync(string roomCode)
        {
            string payload = JsonConvert.SerializeObject(new { room_code = roomCode });
            return RpcAsync<JoinRoomResponse>("join_room", payload);
        }

        public Task<LeaderboardResponse> GetLeaderboardAsync(int limit)
        {
            string payload = JsonConvert.SerializeObject(new { limit = limit });
            return RpcAsync<LeaderboardResponse>("get_leaderboard", payload);
        }

        public Task<UpdateNicknameResponse> UpdateNicknameAsync(string nickname)
        {
            string payload = JsonConvert.SerializeObject(new { nickname = nickname });
            return RpcAsync<UpdateNicknameResponse>("update_nickname", payload);
        }

        private async Task<T> RpcAsync<T>(string rpcId, string payload) where T : class
        {
            if (_client == null || _session == null) throw new InvalidOperationException("尚未完成登录");

            var rpc = await _client.RpcAsync(_session, rpcId, payload);
            if (rpc == null || string.IsNullOrEmpty(rpc.Payload)) return null;

            JObject json = JObject.Parse(rpc.Payload);
            var errorToken = json["error"];
            if (errorToken != null)
            {
                throw new InvalidOperationException(errorToken.ToString());
            }

            return json.ToObject<T>();
        }

        private void Enqueue(Action action)
        {
            if (action != null) _mainThreadQueue.Enqueue(action);
        }

        public void Pump()
        {
            Action action;
            while (_mainThreadQueue.TryDequeue(out action))
            {
                try
                {
                    action();
                }
                catch (Exception ex)
                {
                    Debug.LogException(ex);
                }
            }
        }

        public void Shutdown()
        {
            _disposed = true;
            _socketGeneration++;

            if (_socket != null)
            {
                try { var ignored = _socket.CloseAsync(); }
                catch (Exception) { }
                _socket = null;
            }

            IsConnected = false;
        }
    }
}
