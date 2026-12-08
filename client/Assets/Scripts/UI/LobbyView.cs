using System;
using System.Collections.Generic;
using System.Text;
using Doudizhu.Protocol;
using UnityEngine;
using UnityEngine.UI;

namespace Doudizhu.UI
{
    public sealed class LobbyView
    {
        public RectTransform Root { get; private set; }

        public event Action QuickStartRequested;
        public event Action BotMatchRequested;
        public event Action CreateRoomRequested;
        public event Action<string> JoinRoomRequested;
        public event Action LeaderboardRequested;

        private readonly Text _nicknameText;
        private readonly Text _goldText;
        private readonly Text _recordText;
        private readonly Text _statusText;
        private readonly Button _quickStartButton;
        private readonly Text _quickStartLabel;
        private readonly InputField _roomCodeInput;

        private readonly RectTransform _leaderboardOverlay;
        private readonly Text _leaderboardContent;

        public LobbyView(Transform parent)
        {
            var background = UIFactory.CreatePanel(parent, "LobbyView", UIFactory.BackgroundDark);
            Root = background.rectTransform;

            // 左上玩家信息
            var profilePanel = UIFactory.CreateImage(Root, "ProfilePanel", UIFactory.PanelGreen);
            UIFactory.Place(profilePanel.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(50f, -40f), new Vector2(660f, 130f));

            _nicknameText = UIFactory.CreateText(profilePanel.transform, "Nickname", "玩家", 36,
                TextAnchor.MiddleLeft, UIFactory.TextLight, false);
            UIFactory.Place(_nicknameText.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(28f, -16f), new Vector2(600f, 50f));

            _goldText = UIFactory.CreateText(profilePanel.transform, "Gold", "金币：0", 30,
                TextAnchor.MiddleLeft, UIFactory.AccentGold, false);
            UIFactory.Place(_goldText.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(28f, -68f), new Vector2(360f, 44f));

            _recordText = UIFactory.CreateText(profilePanel.transform, "Record", string.Empty, 22,
                TextAnchor.MiddleRight, UIFactory.TextMuted, false);
            UIFactory.Place(_recordText.rectTransform, new Vector2(1f, 0f), new Vector2(1f, 0f),
                new Vector2(-26f, 14f), new Vector2(300f, 40f));

            // 标题
            var title = UIFactory.CreateText(Root, "Title", "斗地主", 72, TextAnchor.MiddleCenter,
                UIFactory.AccentGold, false);
            UIFactory.Place(title.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(0f, 365f), new Vector2(800f, 110f));

            var subtitle = UIFactory.CreateText(Root, "Subtitle", "三人对战 · 服务端权威", 24,
                TextAnchor.MiddleCenter, UIFactory.TextMuted, false);
            UIFactory.Place(subtitle.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(0f, 305f), new Vector2(800f, 40f));

            // 主菜单
            _quickStartButton = UIFactory.CreateButton(Root, "QuickStart", "快速开始（三人匹配）", 34,
                UIFactory.ButtonGreen, OnQuickStartClicked);
            UIFactory.Place(_quickStartButton.GetComponent<RectTransform>(), new Vector2(0.5f, 0.5f),
                new Vector2(0.5f, 0.5f), new Vector2(0f, 170f), new Vector2(500f, 92f));
            _quickStartLabel = _quickStartButton.GetComponentInChildren<Text>();

            var botMatchButton = UIFactory.CreateButton(Root, "BotMatch", "人机对战", 30,
                UIFactory.ButtonGreen, OnBotMatchClicked);
            UIFactory.Place(botMatchButton.GetComponent<RectTransform>(), new Vector2(0.5f, 0.5f),
                new Vector2(0.5f, 0.5f), new Vector2(0f, 60f), new Vector2(500f, 76f));

            var createButton = UIFactory.CreateButton(Root, "CreateRoom", "创建房间（底分 100）", 30,
                UIFactory.PanelGreenLight, OnCreateRoomClicked);
            UIFactory.Place(createButton.GetComponent<RectTransform>(), new Vector2(0.5f, 0.5f),
                new Vector2(0.5f, 0.5f), new Vector2(0f, -40f), new Vector2(500f, 82f));

            _roomCodeInput = UIFactory.CreateInputField(Root, "RoomCodeInput", "输入 6 位房间码", 28);
            UIFactory.Place(_roomCodeInput.GetComponent<RectTransform>(), new Vector2(0.5f, 0.5f),
                new Vector2(0.5f, 0.5f), new Vector2(-115f, -150f), new Vector2(350f, 78f));

            var joinButton = UIFactory.CreateButton(Root, "JoinRoom", "加入房间", 28,
                UIFactory.PanelGreenLight, OnJoinRoomClicked);
            UIFactory.Place(joinButton.GetComponent<RectTransform>(), new Vector2(0.5f, 0.5f),
                new Vector2(0.5f, 0.5f), new Vector2(225f, -150f), new Vector2(210f, 78f));

            var leaderboardButton = UIFactory.CreateButton(Root, "Leaderboard", "金币排行榜", 28,
                UIFactory.ButtonGray, OnLeaderboardClicked);
            UIFactory.Place(leaderboardButton.GetComponent<RectTransform>(), new Vector2(0.5f, 0.5f),
                new Vector2(0.5f, 0.5f), new Vector2(0f, -258f), new Vector2(500f, 76f));

            _statusText = UIFactory.CreateText(Root, "Status", string.Empty, 26, TextAnchor.MiddleCenter,
                UIFactory.TextMuted, true);
            UIFactory.Place(_statusText.rectTransform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f),
                new Vector2(0f, 80f), new Vector2(1400f, 80f));

            // 排行榜弹窗
            _leaderboardOverlay = BuildLeaderboardOverlay(Root);
            _leaderboardContent = _leaderboardOverlay.Find("Panel/Viewport/Content/Text").GetComponent<Text>();
            _leaderboardOverlay.gameObject.SetActive(false);
        }

        private RectTransform BuildLeaderboardOverlay(Transform parent)
        {
            var overlayImage = UIFactory.CreatePanel(parent, "LeaderboardOverlay", new Color(0f, 0f, 0f, 0.72f));
            var overlay = overlayImage.rectTransform;

            var panelImage = UIFactory.CreateImage(overlay, "Panel", UIFactory.PanelGreenLight);
            UIFactory.Place(panelImage.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                Vector2.zero, new Vector2(860f, 800f));

            var title = UIFactory.CreateText(panelImage.transform, "Title", "金币排行榜", 40,
                TextAnchor.MiddleCenter, UIFactory.AccentGold, false);
            UIFactory.Place(title.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
                new Vector2(0f, -20f), new Vector2(600f, 60f));

            var closeButton = UIFactory.CreateButton(panelImage.transform, "Close", "关闭", 24,
                UIFactory.ButtonGray, HideLeaderboard);
            UIFactory.Place(closeButton.GetComponent<RectTransform>(), new Vector2(1f, 1f),
                new Vector2(1f, 1f), new Vector2(-24f, -18f), new Vector2(110f, 54f));

            var viewportImage = UIFactory.CreateImage(panelImage.transform, "Viewport",
                new Color(0f, 0f, 0f, 0.18f));
            UIFactory.Place(viewportImage.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(0f, -30f), new Vector2(770f, 640f));
            var mask = viewportImage.gameObject.AddComponent<Mask>();
            mask.showMaskGraphic = true;

            var content = UIFactory.CreateRect(viewportImage.transform, "Content");
            content.anchorMin = new Vector2(0f, 1f);
            content.anchorMax = new Vector2(1f, 1f);
            content.pivot = new Vector2(0.5f, 1f);
            content.anchoredPosition = Vector2.zero;
            content.sizeDelta = new Vector2(0f, 640f);

            var contentText = UIFactory.CreateText(content, "Text", string.Empty, 28,
                TextAnchor.UpperLeft, UIFactory.TextLight, true);
            UIFactory.Stretch(contentText.rectTransform, 26f, 14f, 26f, 14f);

            var scroll = viewportImage.gameObject.AddComponent<ScrollRect>();
            scroll.viewport = viewportImage.rectTransform;
            scroll.content = content;
            scroll.horizontal = false;
            scroll.vertical = true;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.scrollSensitivity = 32f;

            return overlay;
        }

        public void Show()
        {
            Root.gameObject.SetActive(true);
        }

        public void Hide()
        {
            Root.gameObject.SetActive(false);
        }

        public void SetProfile(ProfileResponse profile)
        {
            if (profile == null)
            {
                _nicknameText.text = "玩家";
                _goldText.text = "金币：0";
                _recordText.text = string.Empty;
                return;
            }

            _nicknameText.text = string.IsNullOrEmpty(profile.Nickname) ? "玩家" : profile.Nickname;
            _goldText.text = "金币：" + profile.Gold;
            _recordText.text = "局数 " + profile.Games + " · 胜场 " + profile.Wins;
        }

        public void SetStatus(string message)
        {
            _statusText.text = message ?? string.Empty;
        }

        public void SetQuickStartEnabled(bool enabled)
        {
            _quickStartButton.interactable = enabled;
            _quickStartLabel.text = enabled ? "快速开始（三人匹配）" : "匹配中…";
        }

        public void ShowLeaderboard(IList<LeaderboardRecordDto> records)
        {
            var builder = new StringBuilder();
            if (records == null || records.Count == 0)
            {
                builder.Append("暂无排行数据");
            }
            else
            {
                builder.Append("排名    玩家                    金币\n\n");
                for (int i = 0; i < records.Count; i++)
                {
                    var record = records[i];
                    string name = record == null || string.IsNullOrEmpty(record.Username) ? "玩家" : record.Username;
                    int rank = record == null ? i + 1 : record.Rank;
                    int gold = record == null ? 0 : record.Gold;
                    builder.Append(rank.ToString().PadRight(8));
                    builder.Append(name.PadRight(22));
                    builder.Append(gold);
                    builder.Append('\n');
                }
            }

            _leaderboardContent.text = builder.ToString();

            var contentRect = _leaderboardContent.rectTransform.parent as RectTransform;
            if (contentRect != null)
            {
                float height = Mathf.Max(640f, records == null ? 640f : records.Count * 44f + 90f);
                contentRect.sizeDelta = new Vector2(0f, height);
            }

            _leaderboardOverlay.gameObject.SetActive(true);
            _leaderboardOverlay.SetAsLastSibling();
        }

        public void HideLeaderboard()
        {
            _leaderboardOverlay.gameObject.SetActive(false);
        }

        private void OnQuickStartClicked()
        {
            if (QuickStartRequested != null) QuickStartRequested();
        }

        private void OnCreateRoomClicked()
        {
            if (CreateRoomRequested != null) CreateRoomRequested();
        }

        private void OnBotMatchClicked()
        {
            if (BotMatchRequested != null) BotMatchRequested();
        }

        private void OnJoinRoomClicked()
        {
            string code = _roomCodeInput.text == null ? string.Empty : _roomCodeInput.text.Trim();
            if (JoinRoomRequested != null) JoinRoomRequested(code);
        }

        private void OnLeaderboardClicked()
        {
            if (LeaderboardRequested != null) LeaderboardRequested();
        }
    }
}
