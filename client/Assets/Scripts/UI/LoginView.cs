using System;
using UnityEngine;
using UnityEngine.UI;

namespace Doudizhu.UI
{
    public sealed class LoginView
    {
        public RectTransform Root { get; private set; }

        public event Action LocalServerSelected;
        public event Action CloudServerSelected;
        public event Action SwitchServerRequested;

        private readonly Text _status;
        private readonly Button _localButton;
        private readonly Button _cloudButton;
        private readonly Button _retryButton;
        private readonly Button _switchButton;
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
                new Vector2(0f, 140f), new Vector2(1000f, 60f));

            _localButton = UIFactory.CreateButton(Root, "LocalButton", "本地服务端", 30,
                UIFactory.ButtonGreen, OnLocalClicked);
            UIFactory.Place(_localButton.GetComponent<RectTransform>(), new Vector2(0.5f, 0.5f),
                new Vector2(0.5f, 0.5f), new Vector2(-170f, 20f), new Vector2(300f, 88f));

            _cloudButton = UIFactory.CreateButton(Root, "CloudButton", "云端服务端", 30,
                UIFactory.ButtonGray, OnCloudClicked);
            UIFactory.Place(_cloudButton.GetComponent<RectTransform>(), new Vector2(0.5f, 0.5f),
                new Vector2(0.5f, 0.5f), new Vector2(170f, 20f), new Vector2(300f, 88f));

            _status = UIFactory.CreateText(Root, "Status", string.Empty, 30, TextAnchor.MiddleCenter,
                UIFactory.TextLight, true);
            UIFactory.Place(_status.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(0f, -100f), new Vector2(1200f, 120f));

            _retryButton = UIFactory.CreateButton(Root, "RetryButton", "重试", 30,
                UIFactory.ButtonGreen, OnRetryClicked);
            UIFactory.Place(_retryButton.GetComponent<RectTransform>(), new Vector2(0.5f, 0.5f),
                new Vector2(0.5f, 0.5f), new Vector2(-170f, -260f), new Vector2(280f, 84f));
            _retryButton.gameObject.SetActive(false);

            _switchButton = UIFactory.CreateButton(Root, "SwitchButton", "切换服务器", 30,
                UIFactory.ButtonGray, OnSwitchClicked);
            UIFactory.Place(_switchButton.GetComponent<RectTransform>(), new Vector2(0.5f, 0.5f),
                new Vector2(0.5f, 0.5f), new Vector2(170f, -260f), new Vector2(280f, 84f));
            _switchButton.gameObject.SetActive(false);

            var footer = UIFactory.CreateText(Root, "Footer", "首次启动将自动注册设备账号", 22,
                TextAnchor.MiddleCenter, UIFactory.TextMuted, false);
            UIFactory.Place(footer.rectTransform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f),
                new Vector2(0f, 70f), new Vector2(1000f, 40f));
        }

        /// <summary>显示服务器选择。</summary>
        public void ShowChoice()
        {
            Root.gameObject.SetActive(true);
            _localButton.gameObject.SetActive(true);
            _cloudButton.gameObject.SetActive(true);
            _retryButton.gameObject.SetActive(false);
            _switchButton.gameObject.SetActive(false);
            _status.text = "请选择要连接的服务器";
            _status.color = UIFactory.TextLight;
        }

        /// <summary>显示连接/登录进度。</summary>
        public void Show(string status)
        {
            Root.gameObject.SetActive(true);
            _localButton.gameObject.SetActive(false);
            _cloudButton.gameObject.SetActive(false);
            _retryButton.gameObject.SetActive(false);
            _switchButton.gameObject.SetActive(false);
            _status.text = status;
            _status.color = UIFactory.TextLight;
        }

        /// <summary>显示失败信息，支持重试当前服务器或返回重新选择。</summary>
        public void ShowError(string message, Action retryAction)
        {
            Root.gameObject.SetActive(true);
            _localButton.gameObject.SetActive(false);
            _cloudButton.gameObject.SetActive(false);
            _retryAction = retryAction;
            _status.text = message;
            _status.color = new Color(1f, 0.55f, 0.5f, 1f);
            _retryButton.gameObject.SetActive(true);
            _switchButton.gameObject.SetActive(true);
        }

        public void Hide()
        {
            Root.gameObject.SetActive(false);
        }

        private void OnLocalClicked()
        {
            var handler = LocalServerSelected;
            if (handler != null) handler();
        }

        private void OnCloudClicked()
        {
            var handler = CloudServerSelected;
            if (handler != null) handler();
        }

        private void OnSwitchClicked()
        {
            var handler = SwitchServerRequested;
            if (handler != null) handler();
        }

        private void OnRetryClicked()
        {
            _retryButton.gameObject.SetActive(false);
            var action = _retryAction;
            if (action != null) action();
        }
    }
}
