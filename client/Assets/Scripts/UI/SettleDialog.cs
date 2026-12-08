using System;
using Doudizhu.Protocol;
using UnityEngine;
using UnityEngine.UI;

namespace Doudizhu.UI
{
    public sealed class SettleDialog
    {
        public RectTransform Root { get; private set; }

        private readonly Text _titleText;
        private readonly Text _detailText;
        private readonly Text _goldText;
        private readonly Button _againButton;
        private readonly Button _exitButton;
        private Action _onAgain;
        private Action _onExit;

        public SettleDialog(Transform parent)
        {
            var overlay = UIFactory.CreatePanel(parent, "SettleDialog", new Color(0f, 0f, 0f, 0.70f));
            Root = overlay.rectTransform;

            var panel = UIFactory.CreateImage(Root, "Panel", UIFactory.PanelGreenLight);
            UIFactory.Place(panel.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                Vector2.zero, new Vector2(760f, 600f));

            _titleText = UIFactory.CreateText(panel.transform, "Title", "胜利", 52,
                TextAnchor.MiddleCenter, UIFactory.AccentGold, false);
            UIFactory.Place(_titleText.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
                new Vector2(0f, -40f), new Vector2(600f, 74f));

            _detailText = UIFactory.CreateText(panel.transform, "Detail", string.Empty, 28,
                TextAnchor.UpperCenter, UIFactory.TextLight, true);
            UIFactory.Place(_detailText.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
                new Vector2(0f, -130f), new Vector2(640f, 220f));

            _goldText = UIFactory.CreateText(panel.transform, "Gold", string.Empty, 32,
                TextAnchor.MiddleCenter, UIFactory.AccentGold, false);
            UIFactory.Place(_goldText.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(0f, -40f), new Vector2(640f, 60f));

            _againButton = UIFactory.CreateButton(panel.transform, "AgainButton", "再来一局", 30,
                UIFactory.ButtonGreen, OnAgainClicked);
            UIFactory.Place(_againButton.GetComponent<RectTransform>(), new Vector2(0.5f, 0f),
                new Vector2(0.5f, 0f), new Vector2(-125f, 44f), new Vector2(230f, 78f));

            _exitButton = UIFactory.CreateButton(panel.transform, "ExitButton", "返回大厅", 26,
                UIFactory.ButtonGray, OnExitClicked);
            UIFactory.Place(_exitButton.GetComponent<RectTransform>(), new Vector2(0.5f, 0f),
                new Vector2(0.5f, 0f), new Vector2(125f, 44f), new Vector2(200f, 68f));

            Root.gameObject.SetActive(false);
        }

        public void Show(SettleMessage message, int mySeat, Action onAgain, Action onExit)
        {
            _onAgain = onAgain;
            _onExit = onExit;

            if (message == null)
            {
                _titleText.text = "结算";
                _detailText.text = string.Empty;
                _goldText.text = string.Empty;
                Root.gameObject.SetActive(true);
                Root.SetAsLastSibling();
                return;
            }

            bool isLandlord = message.LandlordSeat == mySeat;
            bool win = isLandlord == message.LandlordWin;

            _titleText.text = win ? "胜利" : "失败";
            _titleText.color = win ? UIFactory.AccentGold : new Color(1f, 0.55f, 0.5f, 1f);

            SettleResultEntry mine = null;
            if (message.Results != null)
            {
                for (int i = 0; i < message.Results.Count; i++)
                {
                    if (message.Results[i] != null && message.Results[i].Seat == mySeat)
                    {
                        mine = message.Results[i];
                        break;
                    }
                }
            }

            int gold = mine == null ? 0 : mine.Gold;
            int delta = mine == null ? 0 : mine.Delta;

            string identity = isLandlord ? "地主" : "农民";
            string springText = message.Spring ? "是（×2）" : "否";

            _detailText.text =
                "身份：" + identity + "\n" +
                "底分：" + message.BaseScore + "    倍数：×" + message.Multiplier + "\n" +
                "春天：" + springText + "\n" +
                "金币变化：" + (delta >= 0 ? "+" : string.Empty) + delta;

            _goldText.text = "当前金币：" + gold;

            Root.gameObject.SetActive(true);
            Root.SetAsLastSibling();
        }

        public void Hide()
        {
            Root.gameObject.SetActive(false);
        }

        private void OnAgainClicked()
        {
            var action = _onAgain;
            if (action != null) action();
        }

        private void OnExitClicked()
        {
            var action = _onExit;
            if (action != null) action();
        }
    }
}
