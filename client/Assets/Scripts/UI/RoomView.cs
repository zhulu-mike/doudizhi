using System;
using System.Collections.Generic;
using Doudizhu.Protocol;
using UnityEngine;
using UnityEngine.UI;

namespace Doudizhu.UI
{
    public sealed class RoomView
    {
        public RectTransform Root { get; private set; }

        public event Action<bool> ReadyChanged;
        public event Action LeaveRequested;

        private readonly Text _roomCodeText;
        private readonly Text _phaseText;
        private readonly Text _statusText;
        private readonly Button _readyButton;
        private readonly Text _readyLabel;
        private readonly List<SeatSlot> _seatSlots = new List<SeatSlot>();

        private int _mySeat = -1;
        private bool _myReady;
        private bool _hasState;

        public RoomView(Transform parent)
        {
            var background = UIFactory.CreatePanel(parent, "RoomView", UIFactory.BackgroundDark);
            Root = background.rectTransform;

            var title = UIFactory.CreateText(Root, "Title", "准备房间", 58, TextAnchor.MiddleCenter,
                UIFactory.AccentGold, false);
            UIFactory.Place(title.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
                new Vector2(0f, -55f), new Vector2(700f, 80f));

            _roomCodeText = UIFactory.CreateText(Root, "RoomCode", "房间号：--", 36,
                TextAnchor.MiddleCenter, UIFactory.TextLight, false);
            UIFactory.Place(_roomCodeText.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
                new Vector2(0f, -140f), new Vector2(700f, 50f));

            _phaseText = UIFactory.CreateText(Root, "Phase", "等待玩家准备", 26,
                TextAnchor.MiddleCenter, UIFactory.TextMuted, false);
            UIFactory.Place(_phaseText.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
                new Vector2(0f, -195f), new Vector2(700f, 40f));

            var positions = new[] { -620f, 0f, 620f };
            for (int i = 0; i < 3; i++)
            {
                var slot = new SeatSlot(Root, i, new Vector2(positions[i], 110f));
                _seatSlots.Add(slot);
            }

            _readyButton = UIFactory.CreateButton(Root, "ReadyButton", "准备", 34,
                UIFactory.ButtonGreen, OnReadyClicked);
            UIFactory.Place(_readyButton.GetComponent<RectTransform>(), new Vector2(0.5f, 0.5f),
                new Vector2(0.5f, 0.5f), new Vector2(0f, -270f), new Vector2(380f, 92f));
            _readyLabel = _readyButton.GetComponentInChildren<Text>();

            var leaveButton = UIFactory.CreateButton(Root, "LeaveButton", "退出房间", 24,
                UIFactory.ButtonGray, OnLeaveClicked);
            UIFactory.Place(leaveButton.GetComponent<RectTransform>(), new Vector2(1f, 1f),
                new Vector2(1f, 1f), new Vector2(-40f, -40f), new Vector2(180f, 64f));

            _statusText = UIFactory.CreateText(Root, "Status", "等待其他玩家加入…", 24,
                TextAnchor.MiddleCenter, UIFactory.TextMuted, true);
            UIFactory.Place(_statusText.rectTransform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f),
                new Vector2(0f, 90f), new Vector2(1400f, 60f));

            _readyButton.interactable = false;
        }

        public void Show()
        {
            Root.gameObject.SetActive(true);
        }

        public void Hide()
        {
            Root.gameObject.SetActive(false);
        }

        public void SetRoom(RoomStateMessage room)
        {
            if (room == null) return;

            _hasState = true;
            _mySeat = room.MySeat;
            _roomCodeText.text = "房间号：" + (string.IsNullOrEmpty(room.RoomCode) ? "--" : room.RoomCode);
            _phaseText.text = PhaseText(room.Phase);

            bool mySeatFound = false;
            _myReady = false;

            for (int seat = 0; seat < 3; seat++)
            {
                SeatInfo info = FindSeat(room.Seats, seat);
                bool isMe = seat == _mySeat;
                _seatSlots[seat].Set(info, isMe);

                if (isMe && info != null)
                {
                    mySeatFound = true;
                    _myReady = info.Ready;
                }
            }

            _readyButton.interactable = mySeatFound;
            _readyLabel.text = _myReady ? "取消准备" : "准备";

            if (room.Phase == "wait_ready")
            {
                _statusText.text = _myReady ? "已准备，等待其他玩家…" : "点击「准备」，三人全部准备后自动开局";
            }
            else if (room.Phase == "settle")
            {
                _statusText.text = "本局已结束，等待玩家再来一局";
            }
            else
            {
                _statusText.text = "对局进行中…";
            }
        }

        public void SetStatus(string message)
        {
            _statusText.text = message ?? string.Empty;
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

        private static string PhaseText(string phase)
        {
            switch (phase)
            {
                case "wait_ready": return "等待准备";
                case "bidding": return "叫地主中";
                case "playing": return "对局进行中";
                case "settle": return "本局结算";
                default: return string.IsNullOrEmpty(phase) ? "等待房间状态" : phase;
            }
        }

        private void OnReadyClicked()
        {
            if (!_hasState) return;
            bool next = !_myReady;
            _myReady = next;
            _readyLabel.text = next ? "取消准备" : "准备";
            if (ReadyChanged != null) ReadyChanged(next);
        }

        private void OnLeaveClicked()
        {
            if (LeaveRequested != null) LeaveRequested();
        }

        private sealed class SeatSlot
        {
            private readonly Image _background;
            private readonly Text _seatLabel;
            private readonly Text _nameText;
            private readonly Text _readyText;
            private readonly Text _infoText;
            private readonly Text _roleText;

            public SeatSlot(Transform parent, int seatIndex, Vector2 position)
            {
                _background = UIFactory.CreateImage(parent, "Seat" + seatIndex, UIFactory.PanelGreen);
                UIFactory.Place(_background.rectTransform, new Vector2(0.5f, 0.5f),
                    new Vector2(0.5f, 0.5f), position, new Vector2(400f, 310f));

                _seatLabel = UIFactory.CreateText(_background.transform, "SeatIndex", "座位 " + (seatIndex + 1), 22,
                    TextAnchor.MiddleCenter, UIFactory.TextMuted, false);
                UIFactory.Place(_seatLabel.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
                    new Vector2(0f, -16f), new Vector2(300f, 34f));

                _nameText = UIFactory.CreateText(_background.transform, "Name", "等待玩家", 34,
                    TextAnchor.MiddleCenter, UIFactory.TextLight, true);
                UIFactory.Place(_nameText.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                    new Vector2(0f, 60f), new Vector2(360f, 60f));

                _readyText = UIFactory.CreateText(_background.transform, "Ready", "未准备", 28,
                    TextAnchor.MiddleCenter, UIFactory.TextMuted, false);
                UIFactory.Place(_readyText.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                    new Vector2(0f, 5f), new Vector2(360f, 44f));

                _infoText = UIFactory.CreateText(_background.transform, "Info", string.Empty, 22,
                    TextAnchor.MiddleCenter, UIFactory.TextMuted, false);
                UIFactory.Place(_infoText.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                    new Vector2(0f, -48f), new Vector2(360f, 40f));

                _roleText = UIFactory.CreateText(_background.transform, "Role", string.Empty, 26,
                    TextAnchor.MiddleCenter, UIFactory.AccentGold, false);
                UIFactory.Place(_roleText.rectTransform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f),
                    new Vector2(0f, 18f), new Vector2(360f, 40f));
            }

            public void Set(SeatInfo info, bool isMe)
            {
                _background.color = isMe ? UIFactory.PanelGreenLight : UIFactory.PanelGreen;
                _seatLabel.text = "座位 " + (info == null ? "-" : (info.Seat + 1).ToString());

                if (info == null)
                {
                    _nameText.text = "等待玩家";
                    _readyText.text = "未准备";
                    _readyText.color = UIFactory.TextMuted;
                    _infoText.text = string.Empty;
                    _roleText.text = string.Empty;
                    return;
                }

                _nameText.text = string.IsNullOrEmpty(info.Username) ? "玩家" + (info.Seat + 1) : info.Username;
                if (isMe) _nameText.text += "（我）";

                _readyText.text = info.Ready ? "已准备" : "未准备";
                _readyText.color = info.Ready ? new Color(0.45f, 0.92f, 0.55f, 1f) : UIFactory.TextMuted;

                _infoText.text = info.Connected
                    ? "手牌 " + info.CardsCount + " 张"
                    : "离线";

                _roleText.text = info.IsLandlord ? "地主" : string.Empty;
            }
        }
    }
}
