using System;
using System.Collections;
using System.Collections.Generic;
using System.Threading.Tasks;
using Doudizhu.Net;
using Doudizhu.Protocol;
using Doudizhu.UI;
using Newtonsoft.Json;
using UnityEngine;

namespace Doudizhu
{
    /// <summary>
    /// 客户端总入口：创建全部 UI，负责登录、大厅、房间、对局消息分发与断线恢复。
    /// </summary>
    public class GameBootstrap : MonoBehaviour
    {
        [SerializeField] private string serverUrl = "http://127.0.0.1";
        [SerializeField] private int serverPort = 7350;
        [SerializeField] private string serverKey = "defaultkey";
        // 本地服务端地址，启动时可在登录界面选择。
        [SerializeField] private string localServerUrl = "http://127.0.0.1";
        [SerializeField] private int localServerPort = 7350;
        [SerializeField] private string localServerKey = "defaultkey";
        [SerializeField] private NetLogLevel netLogLevel = NetLogLevel.Info;

        private const string DeviceIdKey = "ddz_device_id";

        private Canvas _canvas;
        private LoginView _loginView;
        private LobbyView _lobbyView;
        private RoomView _roomView;
        private GameView _gameView;
        private SettleDialog _settleDialog;

        private NakamaService _net;
        private string _activeUrl;
        private int _activePort;
        private string _activeKey;
        private string _activeLabel = "云端";
        private string _netEndpoint;
        private ProfileResponse _profile;
        private RoomStateMessage _roomState;
        private int _mySeat = -1;

        private bool _loggingIn;
        private bool _settleOpen;
        private GameObject _toastRoot;
        private Coroutine _toastCoroutine;

        private void Awake()
        {
            // 确保打包后的客户端以窗口模式启动，避免全屏。
            if (!Application.isEditor)
            {
                Screen.fullScreenMode = FullScreenMode.Windowed;
            }

            _canvas = UIFactory.CreateCanvas();

            _loginView = new LoginView(_canvas.transform);
            _lobbyView = new LobbyView(_canvas.transform);
            _roomView = new RoomView(_canvas.transform);
            _gameView = new GameView(_canvas.transform);
            _settleDialog = new SettleDialog(_canvas.transform);

            _loginView.LocalServerSelected += OnLocalServerSelected;
            _loginView.CloudServerSelected += OnCloudServerSelected;
            _loginView.SwitchServerRequested += OnSwitchServerRequested;

            _lobbyView.QuickStartRequested += OnQuickStartRequested;
            _lobbyView.BotMatchRequested += OnBotMatchRequested;
            _lobbyView.CreateRoomRequested += OnCreateRoomRequested;
            _lobbyView.JoinRoomRequested += OnJoinRoomRequested;
            _lobbyView.LeaderboardRequested += OnLeaderboardRequested;
            _roomView.ReadyChanged += OnReadyChanged;
            _roomView.LeaveRequested += OnLeaveRoomRequested;

            _gameView.PlayRequested += OnPlayRequested;
            _gameView.PassRequested += OnPassRequested;
            _gameView.BidRequested += OnBidRequested;

            _lobbyView.Hide();
            _roomView.Hide();
            _gameView.Hide();
            _settleDialog.Hide();
            _loginView.ShowChoice();
        }

        private void Update()
        {
            if (_net != null) _net.Pump();
            if (_gameView != null) _gameView.Tick();
        }

        private void OnDestroy()
        {
            if (_net != null) _net.Shutdown();
        }

        // ------------------------------------------------------------------
        // 登录
        // ------------------------------------------------------------------

        private void OnLocalServerSelected()
        {
            BeginLogin(localServerUrl, localServerPort, localServerKey, "本地");
        }

        private void OnCloudServerSelected()
        {
            BeginLogin(serverUrl, serverPort, serverKey, "云端");
        }

        private void OnSwitchServerRequested()
        {
            if (_loggingIn) return;
            ShutdownNet();
            _loginView.ShowChoice();
        }

        private void BeginLogin(string url, int port, string key, string label)
        {
            _activeUrl = url;
            _activePort = port;
            _activeKey = key;
            _activeLabel = label;
            var ignored = LoginFlowAsync();
        }

        private void ShutdownNet()
        {
            if (_net == null) return;
            _net.Shutdown();
            _net = null;
            _netEndpoint = null;
        }

        private async Task LoginFlowAsync()
        {
            if (_loggingIn) return;
            _loggingIn = true;

            try
            {
                string endpoint = _activeUrl + ":" + _activePort;
                if (_net == null || _netEndpoint != endpoint)
                {
                    ShutdownNet();
                    _net = new NakamaService(_activeUrl, _activePort, _activeKey);
                    _net.LogLevel = netLogLevel;
                    WireNetworkEvents();
                    _netEndpoint = endpoint;
                }

                ShowLogin();
                _loginView.Show("正在连接" + _activeLabel + "服务器…");

                string deviceId = GetOrCreateDeviceId();
                Exception lastError = null;

                for (int attempt = 1; attempt <= 3; attempt++)
                {
                    bool waitBeforeRetry = false;

                    try
                    {
                        _loginView.Show("正在登录" + _activeLabel + "服务器…（第 " + attempt + "/3 次）");
                        Debug.Log("[Doudizhu] 开始登录，deviceId=" + deviceId);

                        await _net.AuthenticateAsync(deviceId);

                        _loginView.Show("登录成功，正在连接游戏服务器…");
                        await _net.ConnectSocketAsync();

                        _loginView.Show("正在加载玩家资料…");
                        var profile = await _net.GetProfileAsync();
                        if (profile == null) throw new InvalidOperationException("服务器未返回玩家资料");

                        _profile = profile;
                        Debug.Log("[Doudizhu] 登录成功，昵称=" + _profile.Nickname + " 金币=" + _profile.Gold);

                        await EnterLobbyAsync(false);
                        return;
                    }
                    catch (Exception ex)
                    {
                        lastError = ex;
                        Debug.LogWarning("[Doudizhu] 登录失败（第 " + attempt + "/3 次）：" + ex.Message);

                        if (attempt < 3)
                        {
                            _loginView.Show("登录失败：" + ex.Message + "\n" + attempt + " 秒后重试…");
                            waitBeforeRetry = true;
                        }
                    }

                    if (waitBeforeRetry)
                    {
                        await Task.Delay(1000 * attempt);
                    }
                }

                string message = lastError == null ? "未知错误" : lastError.Message;
                _loginView.ShowError("连接" + _activeLabel + "服务器失败：" + message,
                    () => { var ignored = LoginFlowAsync(); });
            }
            finally
            {
                _loggingIn = false;
            }
        }

        private static string GetOrCreateDeviceId()
        {
            string deviceId = PlayerPrefs.GetString(DeviceIdKey, string.Empty);
            if (string.IsNullOrEmpty(deviceId))
            {
                deviceId = Guid.NewGuid().ToString("N");
                PlayerPrefs.SetString(DeviceIdKey, deviceId);
                PlayerPrefs.Save();
            }
            return deviceId;
        }

        private async Task EnterLobbyAsync(bool refreshProfile)
        {
            if (refreshProfile && _net != null)
            {
                try
                {
                    var profile = await _net.GetProfileAsync();
                    if (profile != null) _profile = profile;
                }
                catch (Exception ex)
                {
                    Debug.LogWarning("[Doudizhu] 刷新资料失败：" + ex.Message);
                }
            }

            if (_profile == null)
            {
                _profile = new ProfileResponse { Nickname = "玩家", Gold = 0 };
            }

            _lobbyView.SetProfile(_profile);
            _lobbyView.SetStatus(string.Empty);
            _lobbyView.HideLeaderboard();
            ShowLobby();
        }

        // ------------------------------------------------------------------
        // 网络事件
        // ------------------------------------------------------------------

        private void WireNetworkEvents()
        {
            _net.MatchStateReceived += HandleMatchState;
            _net.MatchJoined += HandleMatchJoined;

            _net.Disconnected += message =>
            {
                Debug.LogWarning("[Doudizhu] 连接断开：" + message);
                ShowToast(message);
            };

            _net.Reconnected += () =>
            {
                Debug.Log("[Doudizhu] 已重新连接");
                ShowToast("网络已重新连接");
            };

            _net.ErrorRaised += message =>
            {
                Debug.LogWarning("[Doudizhu] 网络错误：" + message);
                ShowToast(message);
                _lobbyView.SetQuickStartEnabled(true);
            };
        }

        private void HandleMatchJoined(string matchId)
        {
            Debug.Log("[Doudizhu] 已进入对局 matchId=" + matchId);
            _lobbyView.SetQuickStartEnabled(true);
            _lobbyView.SetStatus("匹配成功，正在进入房间…");
        }

        private void HandleMatchState(long opCode, string json)
        {
            try
            {
                switch (opCode)
                {
                    case OpCodes.RoomState:
                        HandleRoomState(json);
                        break;
                    case OpCodes.Deal:
                        HandleDeal(json);
                        break;
                    case OpCodes.BidTurn:
                        HandleBidTurn(json);
                        break;
                    case OpCodes.Landlord:
                        HandleLandlord(json);
                        break;
                    case OpCodes.PlayResult:
                        HandlePlayResult(json);
                        break;
                    case OpCodes.Turn:
                        HandleTurn(json);
                        break;
                    case OpCodes.Settle:
                        HandleSettle(json);
                        break;
                    case OpCodes.Snapshot:
                        HandleSnapshot(json);
                        break;
                    case OpCodes.Error:
                        HandleError(json);
                        break;
                    case OpCodes.Chat:
                        break;
                    default:
                        Debug.Log("[Doudizhu] 忽略未知 opcode=" + opCode);
                        break;
                }
            }
            catch (Exception ex)
            {
                Debug.LogException(ex);
                ShowToast("处理服务器消息失败：" + ex.Message);
            }
        }

        // ------------------------------------------------------------------
        // Match Data 各消息
        // ------------------------------------------------------------------

        private void HandleRoomState(string json)
        {
            var room = Deserialize<RoomStateMessage>(json);
            if (room == null) return;

            _roomState = room;
            _mySeat = room.MySeat;

            _gameView.ConfigureSeats(room.MySeat, room.Seats);

            if (room.Phase == "wait_ready")
            {
                _settleOpen = false;
                _settleDialog.Hide();
                ShowRoom();
                _roomView.SetRoom(room);
            }
            else if (room.Phase == "settle")
            {
                if (!_settleOpen)
                {
                    ShowRoom();
                    _roomView.SetRoom(room);
                }
            }
            else
            {
                ShowGame();
                _gameView.SetSeats(room.Seats);
            }
        }

        private void HandleDeal(string json)
        {
            var message = Deserialize<DealMessage>(json);
            if (message == null) return;

            _settleOpen = false;
            _settleDialog.Hide();
            ShowGame();
            _gameView.OnDeal(message);
        }

        private void HandleBidTurn(string json)
        {
            var message = Deserialize<BidTurnMessage>(json);
            if (message == null) return;

            ShowGame();
            _gameView.OnBidTurn(message);
        }

        private void HandleLandlord(string json)
        {
            var message = Deserialize<LandlordMessage>(json);
            if (message == null) return;

            ShowGame();
            _gameView.OnLandlord(message);
        }

        private void HandlePlayResult(string json)
        {
            var message = Deserialize<PlayResultMessage>(json);
            if (message == null) return;

            ShowGame();
            _gameView.OnPlayResult(message);
        }

        private void HandleTurn(string json)
        {
            var message = Deserialize<TurnMessage>(json);
            if (message == null) return;

            ShowGame();
            _gameView.OnTurn(message);
        }

        private void HandleSettle(string json)
        {
            var message = Deserialize<SettleMessage>(json);
            if (message == null) return;

            if (message.Results != null)
            {
                for (int i = 0; i < message.Results.Count; i++)
                {
                    var result = message.Results[i];
                    if (result != null && result.Seat == _mySeat && _profile != null)
                    {
                        _profile.Gold = result.Gold;
                        _lobbyView.SetProfile(_profile);
                        break;
                    }
                }
            }

            ShowGame();
            _gameView.OnSettle();
            _gameView.ShowRemainingHands(message.Results);

            _settleOpen = true;
            _settleDialog.Show(message, _mySeat, OnSettleAgain, OnSettleExit);
        }

        private void HandleSnapshot(string json)
        {
            var message = Deserialize<SnapshotMessage>(json);
            if (message == null) return;

            _settleOpen = false;
            _settleDialog.Hide();
            _mySeat = message.MySeat;

            _roomState = new RoomStateMessage
            {
                RoomCode = _roomState == null ? string.Empty : _roomState.RoomCode,
                Phase = message.Phase,
                MySeat = message.MySeat,
                Seats = message.Seats
            };

            ShowGame();
            _gameView.ApplySnapshot(message);
        }

        private void HandleError(string json)
        {
            var message = Deserialize<ErrorMessage>(json);
            if (message == null) return;

            string text = LocalizeError(message.Code, message.Msg);
            ShowToast(text);
            _gameView.UnlockInput();
        }

        private static string LocalizeError(string code, string serverMessage)
        {
            string localized;
            switch (code)
            {
                case "NOT_YOUR_TURN": localized = "还没有轮到你操作"; break;
                case "INVALID_PHASE": localized = "当前阶段不能进行该操作"; break;
                case "INVALID_CARDS": localized = "牌型不合法"; break;
                case "CANNOT_BEAT": localized = "管不上上家的牌"; break;
                case "NOT_IN_HAND": localized = "手牌中没有这些牌"; break;
                case "ALREADY_READY": localized = "已经准备好了"; break;
                case "ROOM_FULL": localized = "房间人数已满"; break;
                case "ROOM_NOT_FOUND": localized = "房间不存在"; break;
                case "NOT_ENOUGH_GOLD": localized = "金币不足"; break;
                case "NOT_IN_ROOM": localized = "当前不在房间中"; break;
                default: localized = string.IsNullOrEmpty(code) ? "操作失败" : "操作失败（" + code + "）"; break;
            }

            if (!string.IsNullOrEmpty(serverMessage))
            {
                localized += "：" + serverMessage;
            }
            return localized;
        }

        // ------------------------------------------------------------------
        // 大厅交互
        // ------------------------------------------------------------------

        private async void OnQuickStartRequested()
        {
            if (_net == null || !_net.IsConnected)
            {
                ShowToast("尚未连接服务器");
                return;
            }

            _lobbyView.SetQuickStartEnabled(false);
            _lobbyView.SetStatus("正在匹配，三位玩家凑齐后自动开局…");

            try
            {
                await _net.StartMatchmakingAsync();
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[Doudizhu] 开始匹配失败：" + ex.Message);
                ShowToast("开始匹配失败：" + ex.Message);
                _lobbyView.SetQuickStartEnabled(true);
                _lobbyView.SetStatus(string.Empty);
            }
        }

        private async void OnBotMatchRequested()
        {
            if (_net == null || !_net.IsConnected)
            {
                ShowToast("尚未连接服务器");
                return;
            }

            _lobbyView.SetStatus("正在创建人机对局…");

            try
            {
                var response = await _net.CreateBotMatchAsync();
                if (response == null || string.IsNullOrEmpty(response.MatchId))
                {
                    throw new InvalidOperationException("服务器未返回对局信息");
                }

                // 机器人对局没有房主与房间码，直接加入 Match 并自动准备。
                await _net.JoinMatchAsync(response.MatchId);
                await _net.SendReadyAsync(true);
                _lobbyView.SetStatus("已进入人机对局");
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[Doudizhu] 创建人机对局失败：" + ex.Message);
                ShowToast("创建人机对局失败：" + ex.Message);
                _lobbyView.SetStatus(string.Empty);
            }
        }

        private async void OnCreateRoomRequested()
        {
            if (_net == null || !_net.IsConnected)
            {
                ShowToast("尚未连接服务器");
                return;
            }

            _lobbyView.SetStatus("正在创建房间…");

            try
            {
                var response = await _net.CreateRoomAsync(100);
                if (response == null || string.IsNullOrEmpty(response.MatchId))
                {
                    throw new InvalidOperationException("服务器未返回房间信息");
                }

                await _net.JoinMatchAsync(response.MatchId);
                _lobbyView.SetStatus("房间创建成功，房间号：" + response.RoomCode);
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[Doudizhu] 创建房间失败：" + ex.Message);
                ShowToast("创建房间失败：" + ex.Message);
                _lobbyView.SetStatus(string.Empty);
            }
        }

        private async void OnJoinRoomRequested(string roomCode)
        {
            if (_net == null || !_net.IsConnected)
            {
                ShowToast("尚未连接服务器");
                return;
            }

            if (string.IsNullOrEmpty(roomCode) || roomCode.Length != 6 || !IsAllDigits(roomCode))
            {
                ShowToast("请输入 6 位数字房间码");
                return;
            }

            _lobbyView.SetStatus("正在加入房间 " + roomCode + "…");

            try
            {
                var response = await _net.JoinRoomAsync(roomCode);
                if (response == null || string.IsNullOrEmpty(response.MatchId))
                {
                    throw new InvalidOperationException("服务器未返回对局信息");
                }

                await _net.JoinMatchAsync(response.MatchId);
                _lobbyView.SetStatus("已加入房间：" + roomCode);
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[Doudizhu] 加入房间失败：" + ex.Message);
                ShowToast("加入房间失败：" + ex.Message);
                _lobbyView.SetStatus(string.Empty);
            }
        }

        private async void OnLeaderboardRequested()
        {
            if (_net == null || !_net.IsConnected)
            {
                ShowToast("尚未连接服务器");
                return;
            }

            try
            {
                var response = await _net.GetLeaderboardAsync(50);
                _lobbyView.ShowLeaderboard(response == null ? null : response.Records);
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[Doudizhu] 获取排行榜失败：" + ex.Message);
                ShowToast("获取排行榜失败：" + ex.Message);
            }
        }

        private static bool IsAllDigits(string text)
        {
            for (int i = 0; i < text.Length; i++)
            {
                if (!char.IsDigit(text[i])) return false;
            }
            return true;
        }

        // ------------------------------------------------------------------
        // 房间交互
        // ------------------------------------------------------------------

        private async void OnReadyChanged(bool ready)
        {
            if (_net == null) return;

            var mySeatInfo = FindSeat(_roomState == null ? null : _roomState.Seats, _mySeat);
            if (mySeatInfo != null) mySeatInfo.Ready = ready;

            try
            {
                await _net.SendReadyAsync(ready);
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[Doudizhu] 准备操作失败：" + ex.Message);
                ShowToast("准备操作失败：" + ex.Message);

                if (mySeatInfo != null)
                {
                    mySeatInfo.Ready = !ready;
                    _roomView.SetRoom(_roomState);
                }
            }
        }

        private async void OnLeaveRoomRequested()
        {
            if (_net != null)
            {
                await _net.LeaveMatchAsync();
            }

            _roomState = null;
            _settleOpen = false;
            _settleDialog.Hide();
            ShowLobby();
            await EnterLobbyAsync(true);
        }

        private void OnSettleAgain()
        {
            _settleDialog.Hide();
            _settleOpen = false;

            if (_roomState != null)
            {
                _roomState.Phase = "wait_ready";
                var mine = FindSeat(_roomState.Seats, _mySeat);
                if (mine != null) mine.Ready = true;
            }

            ShowRoom();
            if (_roomState != null) _roomView.SetRoom(_roomState);
            else _roomView.SetStatus("等待房间信息…");

            var ignored = SendReadyAfterSettleAsync();
        }

        private async Task SendReadyAfterSettleAsync()
        {
            if (_net == null) return;

            try
            {
                await _net.SendReadyAsync(true);
                _roomView.SetStatus("已准备，等待其他玩家…");
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[Doudizhu] 再来一局失败：" + ex.Message);
                ShowToast("再来一局失败：" + ex.Message);
            }
        }

        private async void OnSettleExit()
        {
            _settleDialog.Hide();
            _settleOpen = false;

            if (_net != null) await _net.LeaveMatchAsync();

            _roomState = null;
            ShowLobby();
            await EnterLobbyAsync(true);
        }

        // ------------------------------------------------------------------
        // 对局交互
        // ------------------------------------------------------------------

        private async void OnPlayRequested(List<Card> cards)
        {
            if (_net == null) return;

            try
            {
                await _net.SendPlayAsync(cards);
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[Doudizhu] 出牌失败：" + ex.Message);
                ShowToast("出牌失败：" + ex.Message);
                _gameView.UnlockInput();
            }
        }

        private async void OnPassRequested()
        {
            if (_net == null) return;

            try
            {
                await _net.SendPassAsync();
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[Doudizhu] 不出失败：" + ex.Message);
                ShowToast("发送「不出」失败：" + ex.Message);
                _gameView.UnlockInput();
            }
        }

        private async void OnBidRequested(bool call)
        {
            if (_net == null) return;

            try
            {
                await _net.SendBidAsync(call);
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[Doudizhu] 叫地主失败：" + ex.Message);
                ShowToast("叫地主失败：" + ex.Message);
                _gameView.UnlockInput();
            }
        }

        // ------------------------------------------------------------------
        // 界面切换 / 工具
        // ------------------------------------------------------------------

        private void ShowLogin()
        {
            _lobbyView.Hide();
            _roomView.Hide();
            _gameView.Hide();
            _settleDialog.Hide();
            _settleOpen = false;
        }

        private void ShowLobby()
        {
            _loginView.Hide();
            _roomView.Hide();
            _gameView.Hide();
            _settleDialog.Hide();
            _settleOpen = false;
            _lobbyView.Show();
        }

        private void ShowRoom()
        {
            _loginView.Hide();
            _lobbyView.Hide();
            _gameView.Hide();
            _roomView.Show();
        }

        private void ShowGame()
        {
            _loginView.Hide();
            _lobbyView.Hide();
            _roomView.Hide();
            _gameView.Show();
        }

        private static SeatInfo FindSeat(List<SeatInfo> seats, int seat)
        {
            if (seats == null) return null;

            for (int i = 0; i < seats.Count; i++)
            {
                if (seats[i] != null && seats[i].Seat == seat) return seats[i];
            }
            return null;
        }

        private static T Deserialize<T>(string json) where T : class
        {
            if (string.IsNullOrEmpty(json)) return null;

            try
            {
                return JsonConvert.DeserializeObject<T>(json);
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[Doudizhu] JSON 解析失败：" + ex.Message + " payload=" + json);
                return null;
            }
        }

        private void ShowToast(string message)
        {
            if (string.IsNullOrEmpty(message)) return;

            if (_toastRoot != null)
            {
                Destroy(_toastRoot);
                _toastRoot = null;
            }

            var image = UIFactory.CreateImage(_canvas.transform, "Toast", new Color(0f, 0f, 0f, 0.88f));
            UIFactory.Place(image.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(0f, 0f), new Vector2(980f, 70f));

            var text = UIFactory.CreateText(image.transform, "Text", message, 24,
                TextAnchor.MiddleCenter, UIFactory.TextLight, true);
            UIFactory.Stretch(text.rectTransform, 18f, 4f, 18f, 4f);

            _toastRoot = image.gameObject;
            _toastRoot.transform.SetAsLastSibling();

            if (_toastCoroutine != null) StopCoroutine(_toastCoroutine);
            _toastCoroutine = StartCoroutine(HideToastAfter(3f));
        }

        private IEnumerator HideToastAfter(float seconds)
        {
            yield return new WaitForSeconds(seconds);

            if (_toastRoot != null)
            {
                Destroy(_toastRoot);
                _toastRoot = null;
            }
            _toastCoroutine = null;
        }
    }
}
