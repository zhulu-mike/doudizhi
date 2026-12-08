using System;
using System.Collections.Generic;
using Doudizhu.Protocol;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Doudizhu.UI
{
    /// <summary>
    /// UI 由运行时代码构建，不依赖预制体；牌面图片从 Resources/Cards 加载。
    /// Canvas 使用 1920x1080 参考分辨率并做宽高自适应。
    /// </summary>
    public static class UIFactory
    {
        public static readonly Color BackgroundDark = new Color(0.035f, 0.075f, 0.06f, 1f);
        public static readonly Color PanelGreen = new Color(0.075f, 0.18f, 0.13f, 0.95f);
        public static readonly Color PanelGreenLight = new Color(0.12f, 0.30f, 0.20f, 0.98f);
        public static readonly Color AccentGold = new Color(0.95f, 0.74f, 0.25f, 1f);
        public static readonly Color ButtonGreen = new Color(0.15f, 0.48f, 0.30f, 1f);
        public static readonly Color ButtonRed = new Color(0.62f, 0.20f, 0.18f, 1f);
        public static readonly Color ButtonGray = new Color(0.22f, 0.28f, 0.25f, 1f);
        public static readonly Color TextLight = new Color(0.94f, 0.96f, 0.92f, 1f);
        public static readonly Color TextMuted = new Color(0.66f, 0.72f, 0.68f, 1f);
        public static readonly Color CardFace = new Color(0.98f, 0.97f, 0.92f, 1f);
        public static readonly Color CardBack = new Color(0.10f, 0.22f, 0.42f, 1f);
        public static readonly Color CardSelected = new Color(1f, 0.88f, 0.52f, 1f);
        public static readonly Color CardRed = new Color(0.78f, 0.13f, 0.12f, 1f);
        public static readonly Color CardBlack = new Color(0.10f, 0.11f, 0.12f, 1f);

        private static Font _font;

        public static Font DefaultFont
        {
            get
            {
                if (_font == null) _font = LoadFont();
                return _font;
            }
        }

        private static Font LoadFont()
        {
            Font font = null;

            try
            {
                font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            }
            catch (Exception) { }

            if (font == null)
            {
                try
                {
                    font = Resources.GetBuiltinResource<Font>("Arial.ttf");
                }
                catch (Exception) { }
            }

            if (font == null)
            {
                font = Font.CreateDynamicFontFromOSFont(
                    new[] { "Microsoft YaHei", "SimHei", "Arial" }, 20);
            }

            return font;
        }

        public static Canvas CreateCanvas()
        {
            var go = new GameObject("Canvas", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            var canvas = go.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 0;

            var scaler = go.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 0.5f;

            if (UnityEngine.Object.FindObjectOfType<EventSystem>() == null)
            {
                new GameObject("EventSystem", typeof(EventSystem), typeof(StandaloneInputModule));
            }

            return canvas;
        }

        public static RectTransform CreateRect(Transform parent, string name)
        {
            var go = new GameObject(name, typeof(RectTransform));
            var rect = go.GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            return rect;
        }

        public static Image CreateImage(Transform parent, string name, Color color)
        {
            var rect = CreateRect(parent, name);
            var image = rect.gameObject.AddComponent<Image>();
            image.color = color;
            return image;
        }

        public static Image CreatePanel(Transform parent, string name, Color color)
        {
            var image = CreateImage(parent, name, color);
            Stretch(image.rectTransform);
            return image;
        }

        public static Text CreateText(Transform parent, string name, string content, int fontSize,
            TextAnchor alignment, Color color, bool wrap = true)
        {
            var rect = CreateRect(parent, name);
            var text = rect.gameObject.AddComponent<Text>();
            text.font = DefaultFont;
            text.text = content;
            text.fontSize = fontSize;
            text.alignment = alignment;
            text.color = color;
            text.raycastTarget = false;
            text.supportRichText = false;
            text.horizontalOverflow = wrap ? HorizontalWrapMode.Wrap : HorizontalWrapMode.Overflow;
            text.verticalOverflow = VerticalWrapMode.Overflow;
            text.lineSpacing = 1f;
            return text;
        }

        public static Button CreateButton(Transform parent, string name, string label, int fontSize,
            Color backgroundColor, UnityAction onClick)
        {
            var rect = CreateRect(parent, name);
            var image = rect.gameObject.AddComponent<Image>();
            image.color = backgroundColor;

            var button = rect.gameObject.AddComponent<Button>();
            button.targetGraphic = image;
            button.transition = Selectable.Transition.ColorTint;

            var colors = button.colors;
            colors.normalColor = Color.white;
            colors.highlightedColor = new Color(1.08f, 1.08f, 1.08f, 1f);
            colors.pressedColor = new Color(0.82f, 0.82f, 0.82f, 1f);
            colors.selectedColor = Color.white;
            colors.disabledColor = new Color(0.45f, 0.45f, 0.45f, 0.55f);
            colors.colorMultiplier = 1f;
            button.colors = colors;

            var navigation = button.navigation;
            navigation.mode = Navigation.Mode.None;
            button.navigation = navigation;

            if (onClick != null) button.onClick.AddListener(onClick);

            var text = CreateText(rect, "Label", label, fontSize, TextAnchor.MiddleCenter, TextLight, false);
            Stretch(text.rectTransform, 6f, 2f, 6f, 2f);

            return button;
        }

        public static InputField CreateInputField(Transform parent, string name, string placeholderText, int fontSize)
        {
            var rect = CreateRect(parent, name);
            var image = rect.gameObject.AddComponent<Image>();
            image.color = new Color(0.04f, 0.09f, 0.07f, 0.98f);

            var input = rect.gameObject.AddComponent<InputField>();
            input.targetGraphic = image;
            input.lineType = InputField.LineType.SingleLine;
            input.characterLimit = 6;
            input.contentType = InputField.ContentType.Standard;

            var textRect = CreateRect(rect, "Text");
            Stretch(textRect, 14f, 4f, 14f, 4f);
            var text = textRect.gameObject.AddComponent<Text>();
            text.font = DefaultFont;
            text.fontSize = fontSize;
            text.alignment = TextAnchor.MiddleLeft;
            text.color = TextLight;
            text.supportRichText = false;
            text.horizontalOverflow = HorizontalWrapMode.Overflow;
            text.verticalOverflow = VerticalWrapMode.Overflow;
            text.raycastTarget = false;

            var placeholderRect = CreateRect(rect, "Placeholder");
            Stretch(placeholderRect, 14f, 4f, 14f, 4f);
            var placeholder = placeholderRect.gameObject.AddComponent<Text>();
            placeholder.font = DefaultFont;
            placeholder.fontSize = fontSize;
            placeholder.alignment = TextAnchor.MiddleLeft;
            placeholder.color = TextMuted;
            placeholder.text = placeholderText;
            placeholder.supportRichText = false;
            placeholder.horizontalOverflow = HorizontalWrapMode.Overflow;
            placeholder.verticalOverflow = VerticalWrapMode.Overflow;
            placeholder.raycastTarget = false;

            input.textComponent = text;
            input.placeholder = placeholder;
            input.text = string.Empty;

            return input;
        }

        private static readonly Dictionary<string, Sprite> CardSpriteCache = new Dictionary<string, Sprite>();

        /// <summary>按牌面编码（如 "As"、"10h"、"BJ"、"back"）从 Resources/Cards 加载并缓存精灵。</summary>
        internal static Sprite LoadCardSprite(string key)
        {
            if (string.IsNullOrEmpty(key)) return null;

            Sprite cached;
            if (CardSpriteCache.TryGetValue(key, out cached)) return cached;

            Sprite sprite = Resources.Load<Sprite>("Cards/" + key);
            if (sprite == null)
            {
                Texture2D texture = Resources.Load<Texture2D>("Cards/" + key);
                if (texture != null)
                {
                    sprite = Sprite.Create(texture, new Rect(0, 0, texture.width, texture.height),
                        new Vector2(0.5f, 0.5f), 100f);
                }
            }

            CardSpriteCache[key] = sprite;
            return sprite;
        }

        public static CardView CreateCardView(Transform parent, string name, Vector2 size, int fontSize)
        {
            var rect = CreateRect(parent, name);
            rect.sizeDelta = size;

            var background = rect.gameObject.AddComponent<Image>();
            background.color = CardFace;

            var art = CreateRect(rect, "Art").gameObject.AddComponent<Image>();
            art.raycastTarget = false;
            art.enabled = false;
            Stretch(art.rectTransform);

            var button = rect.gameObject.AddComponent<Button>();
            button.targetGraphic = background;
            button.transition = Selectable.Transition.None;

            var label = CreateText(rect, "Label", string.Empty, fontSize, TextAnchor.MiddleCenter, CardBlack, false);
            Stretch(label.rectTransform, 2f, 2f, 2f, 2f);

            return new CardView(rect, background, art, label, button, fontSize);
        }

        public static void Place(RectTransform rect, Vector2 anchor, Vector2 pivot, Vector2 position, Vector2 size)
        {
            rect.anchorMin = anchor;
            rect.anchorMax = anchor;
            rect.pivot = pivot;
            rect.anchoredPosition = position;
            rect.sizeDelta = size;
        }

        public static void Stretch(RectTransform rect, float left = 0f, float bottom = 0f, float right = 0f, float top = 0f)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.offsetMin = new Vector2(left, bottom);
            rect.offsetMax = new Vector2(-right, -top);
        }

        public sealed class CardView
        {
            public RectTransform Root { get; private set; }
            public Button Button { get; private set; }
            public Card Card { get; private set; }
            public bool FaceUp { get; private set; }

            private readonly Image _background;
            private readonly Image _art;
            private readonly Text _label;
            private readonly int _baseFontSize;
            private bool _useArt;

            internal CardView(RectTransform root, Image background, Image art, Text label, Button button, int fontSize)
            {
                Root = root;
                _background = background;
                _art = art;
                _label = label;
                Button = button;
                _baseFontSize = fontSize;
            }

            public void SetCard(Card card, bool faceUp)
            {
                Card = card;
                FaceUp = faceUp;

                string key = faceUp ? card.ToString() : "back";
                Sprite sprite = LoadCardSprite(key);
                if (sprite != null)
                {
                    _useArt = true;
                    _art.enabled = true;
                    _art.sprite = sprite;
                    _art.color = Color.white;
                    _background.color = new Color(1f, 1f, 1f, 0f);
                    _label.text = string.Empty;
                    return;
                }

                // 没有图片资源时退回文字牌面。
                _useArt = false;
                _art.enabled = false;

                if (!faceUp)
                {
                    _background.color = CardBack;
                    _label.text = "?";
                    _label.color = new Color(0.80f, 0.85f, 0.95f, 0.9f);
                    _label.fontSize = Mathf.Max(16, _baseFontSize);
                    return;
                }

                _background.color = CardFace;
                _label.text = card.DisplayText;
                _label.color = card.IsRed ? CardRed : CardBlack;
                _label.fontSize = card.IsJoker ? Mathf.Max(16, _baseFontSize - 8) : _baseFontSize;
            }

            public void SetSelected(bool selected)
            {
                if (!FaceUp) return;

                if (_useArt)
                {
                    _art.color = selected ? new Color(1f, 0.93f, 0.66f) : Color.white;
                    return;
                }

                _background.color = selected ? CardSelected : CardFace;
            }

            public void SetInteractable(bool interactable)
            {
                Button.interactable = interactable;
                _background.raycastTarget = interactable;
            }
        }
    }
}
