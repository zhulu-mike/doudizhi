using System;
using UnityEngine;
using UnityEngine.UI;

namespace Doudizhu.UI
{
    public sealed class LoginView
    {
        public RectTransform Root { get; private set; }

        private readonly Text _status;
        private readonly Button _retryButton;
        private Action _retryAction;

        public LoginView(Transform parent)
        {
            var background = UIFactory.CreatePanel(parent, "LoginView", UIFactory.BackgroundDark);
            Root = background.rectTransform;

            var title = UIFactory.CreateText(Root, "Title", "斗地主", 96, TextAnchor.MiddleCenter,
                UIFactory.AccentGold, false);
            UIFactory.Place(title.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(0f, 240f), new Vector2(1000f, 160f));

            var subtitle = UIFactory.CreateText(Root, "Subtitle", "Nakama 网络对战", 32, TextAnchor.MiddleCenter,
                UIFactory.TextMuted, false);
            UIFactory.Place(subtitle.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(0f, 130f), new Vector2(1000f, 60f));

            _status = UIFactory.CreateText(Root, "Status", string.Empty, 30, TextAnchor.MiddleCenter,
                UIFactory.TextLight, true);
            UIFactory.Place(_status.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(0f, -80f), new Vector2(1200f, 120f));

            _retryButton = UIFactory.CreateButton(Root, "RetryButton", "重试", 32,
                UIFactory.ButtonGreen, OnRetryClicked);
            UIFactory.Place(_retryButton.GetComponent<RectTransform>(), new Vector2(0.5f, 0.5f),
                new Vector2(0.5f, 0.5f), new Vector2(0f, -260f), new Vector2(280f, 84f));
            _retryButton.gameObject.SetActive(false);

            var footer = UIFactory.CreateText(Root, "Footer", "首次启动将自动注册设备账号", 22,
                TextAnchor.MiddleCenter, UIFactory.TextMuted, false);
            UIFactory.Place(footer.rectTransform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f),
                new Vector2(0f, 70f), new Vector2(1000f, 40f));
        }

        public void Show(string status)
        {
            Root.gameObject.SetActive(true);
            _retryButton.gameObject.SetActive(false);
            _status.text = status;
            _status.color = UIFactory.TextLight;
        }

        public void ShowError(string message, Action retryAction)
        {
            Root.gameObject.SetActive(true);
            _retryAction = retryAction;
            _status.text = message;
            _status.color = new Color(1f, 0.55f, 0.5f, 1f);
            _retryButton.gameObject.SetActive(true);
        }

        public void Hide()
        {
            Root.gameObject.SetActive(false);
        }

        private void OnRetryClicked()
        {
            _retryButton.gameObject.SetActive(false);
            var action = _retryAction;
            if (action != null) action();
        }
    }
}
