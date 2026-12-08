using System;
using System.Collections.Generic;
using Doudizhu.Protocol;
using UnityEngine;
using UnityEngine.UI;

namespace Doudizhu.UI
{
    /// <summary>
    /// 对局界面。座位方位按 my_seat 旋转：
    /// 自己（rel=0）在下方，下家（rel=1）在右侧，上家（rel=2）在左侧。
    /// </summary>
    public sealed class GameView
    {
        public RectTransform Root { get; private set; }

        public event Action<List<Card>> PlayRequested;
        public event Action PassRequested;
        public event Action<bool> BidRequested;

        private readonly RectTransform _tableLayer;
        private readonly RectTransform _handLayer;
        private readonly RectTransform _actionRoot;
        private readonly RectTransform _bidRoot;
        private readonly RectTransform _bottomRoot;

        private readonly Text _bottomLabel;
        private readonly Text _turnText;
        private readonly Text _countdownText;
        private readonly Text _hintText;

        private readonly Button _playButton;
        private readonly Button _passButton;
        private readonly Button _hintButton;
        private readonly Button _resetButton;
        private readonly Button _callButton;
        private readonly Button _noCallButton;

        private readonly List<UIFactory.CardView> _bottomViews = new List<UIFactory.CardView>();
        private readonly List<UIFactory.CardView> _handViews = new List<UIFactory.CardView>();
        private readonly Dictionary<int, PlayerPanel> _panels = new Dictionary<int, PlayerPanel>();
        private readonly Dictionary<int, PlayArea> _playAreas = new Dictionary<int, PlayArea>();
        private readonly Dictionary<int, RevealArea> _revealAreas = new Dictionary<int, RevealArea>();

        private readonly List<Card> _hand = new List<Card>();
        private readonly HashSet<Card> _selected = new HashSet<Card>();
        private List<List<Card>> _hints = new List<List<Card>>();
        private int _hintIndex;
        private bool _hintsPrepared;

        private int _mySeat = -1;
        private int _landlordSeat = -1;
        private bool _landlordAnnounced;
        private bool _phaseBidding;
        private bool _phasePlaying;
        private bool _myTurn;
        private bool _newRound = true;
        private bool _inputLocked;
        private long _deadlineMs;
        private LastPlayInfo _lastPlay;

        private CardPattern _selectedPattern = CardPattern.Invalid;
        private bool _canSubmit;

        private bool _dealing;
        private float _dealStartTime;
        private int _revealedCount;
        private const float DealInterval = 0.045f;

        public GameView(Transform parent)
        {
            var background = UIFactory.CreatePanel(parent, "GameView", UIFactory.BackgroundDark);
            Root = background.rectTransform;

            _tableLayer = UIFactory.CreateRect(Root, "TableLayer");
            UIFactory.Stretch(_tableLayer);

            _handLayer = UIFactory.CreateRect(Root, "HandLayer");
            UIFactory.Stretch(_handLayer);

            // 底牌
            _bottomRoot = UIFactory.CreateRect(Root, "BottomCards");
            UIFactory.Place(_bottomRoot, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(0f, 410f), new Vector2(440f, 190f));

            _bottomLabel = UIFactory.CreateText(Root, "BottomLabel", "底牌", 24, TextAnchor.MiddleCenter,
                UIFactory.TextMuted, false);
            UIFactory.Place(_bottomLabel.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(0f, 518f), new Vector2(300f, 32f));

            _turnText = UIFactory.CreateText(Root, "TurnText", string.Empty, 30, TextAnchor.MiddleCenter,
                UIFactory.TextLight, true);
            UIFactory.Place(_turnText.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(0f, 270f), new Vector2(1100f, 52f));

            _countdownText = UIFactory.CreateText(Root, "Countdown", string.Empty, 26, TextAnchor.MiddleCenter,
                UIFactory.TextMuted, false);
            UIFactory.Place(_countdownText.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(0f, 205f), new Vector2(800f, 40f));

            // 三个座位与出牌展示区
            for (int seat = 0; seat < 3; seat++)
            {
                _panels[seat] = new PlayerPanel(Root, seat);
                _playAreas[seat] = new PlayArea(_tableLayer, seat);
                _revealAreas[seat] = new RevealArea(_tableLayer, seat);
            }

            // 操作按钮
            _actionRoot = UIFactory.CreateRect(Root, "ActionRoot");
            UIFactory.Place(_actionRoot, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(0f, -295f), new Vector2(800f, 64f));

            _playButton = UIFactory.CreateButton(_actionRoot, "PlayButton", "出牌", 28,
                UIFactory.ButtonGreen, OnPlayClicked);
            UIFactory.Place(_playButton.GetComponent<RectTransform>(), new Vector2(0.5f, 0.5f),
                new Vector2(0.5f, 0.5f), new Vector2(-270f, 0f), new Vector2(150f, 60f));

            _passButton = UIFactory.CreateButton(_actionRoot, "PassButton", "不出", 28,
                UIFactory.ButtonGray, OnPassClicked);
            UIFactory.Place(_passButton.GetComponent<RectTransform>(), new Vector2(0.5f, 0.5f),
                new Vector2(0.5f, 0.5f), new Vector2(-90f, 0f), new Vector2(150f, 60f));

            _hintButton = UIFactory.CreateButton(_actionRoot, "HintButton", "提示", 28,
                UIFactory.PanelGreenLight, OnHintClicked);
            UIFactory.Place(_hintButton.GetComponent<RectTransform>(), new Vector2(0.5f, 0.5f),
                new Vector2(0.5f, 0.5f), new Vector2(90f, 0f), new Vector2(150f, 60f));

            _resetButton = UIFactory.CreateButton(_actionRoot, "ResetButton", "重选", 28,
                UIFactory.ButtonGray, OnResetClicked);
            UIFactory.Place(_resetButton.GetComponent<RectTransform>(), new Vector2(0.5f, 0.5f),
                new Vector2(0.5f, 0.5f), new Vector2(270f, 0f), new Vector2(150f, 60f));

            // 叫地主按钮
            _bidRoot = UIFactory.CreateRect(Root, "BidRoot");
            UIFactory.Place(_bidRoot, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(0f, -295f), new Vector2(600f, 64f));

            _callButton = UIFactory.CreateButton(_bidRoot, "CallButton", "叫地主", 30,
                UIFactory.ButtonGreen, OnCallClicked);
            UIFactory.Place(_callButton.GetComponent<RectTransform>(), new Vector2(0.5f, 0.5f),
                new Vector2(0.5f, 0.5f), new Vector2(-120f, 0f), new Vector2(200f, 64f));

            _noCallButton = UIFactory.CreateButton(_bidRoot, "NoCallButton", "不叫", 30,
                UIFactory.ButtonRed, OnNoCallClicked);
            UIFactory.Place(_noCallButton.GetComponent<RectTransform>(), new Vector2(0.5f, 0.5f),
                new Vector2(0.5f, 0.5f), new Vector2(120f, 0f), new Vector2(200f, 64f));

            _hintText = UIFactory.CreateText(Root, "HintText", string.Empty, 24, TextAnchor.MiddleCenter,
                UIFactory.AccentGold, false);
            UIFactory.Place(_hintText.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(0f, -350f), new Vector2(1500f, 36f));

            _actionRoot.gameObject.SetActive(false);
            _bidRoot.gameObject.SetActive(false);
            _bottomRoot.gameObject.SetActive(false);
            _bottomLabel.gameObject.SetActive(false);

            EnsureBottomViews();
        }

        public void Show()
        {
            Root.gameObject.SetActive(true);
        }

        public void Hide()
        {
            Root.gameObject.SetActive(false);
        }

        public void ConfigureSeats(int mySeat, List<SeatInfo> seats)
        {
            _mySeat = mySeat;

            for (int seat = 0; seat < 3; seat++)
            {
                int relative = mySeat >= 0 ? ((seat - mySeat) % 3 + 3) % 3 : seat;
                _panels[seat].SetPosition(relative);
                _playAreas[seat].SetPosition(relative);
                _revealAreas[seat].SetPosition(relative);
            }

            if (seats != null) SetSeats(seats);
        }

        public void SetSeats(List<SeatInfo> seats)
        {
            if (seats == null) return;

            if (_landlordSeat < 0)
            {
                for (int i = 0; i < seats.Count; i++)
                {
                    if (seats[i] != null && seats[i].IsLandlord)
                    {
                        _landlordSeat = seats[i].Seat;
                        break;
                    }
                }
            }

            for (int seat = 0; seat < 3; seat++)
            {
                SeatInfo info = null;
                for (int i = 0; i < seats.Count; i++)
                {
                    if (seats[i] != null && seats[i].Seat == seat)
                    {
                        info = seats[i];
                        break;
                    }
                }

                _panels[seat].SetData(info, seat == _mySeat);
                _panels[seat].SetLandlord(seat == _landlordSeat);
            }
        }

        public void OnDeal(DealMessage message)
        {
            if (message == null) return;

            _phaseBidding = true;
            _phasePlaying = false;
            _myTurn = false;
            _inputLocked = false;
            _newRound = true;
            _lastPlay = null;
            _landlordSeat = -1;
            _landlordAnnounced = false;
            SetDeadline(0);

            foreach (var panel in _panels.Values)
            {
                panel.SetCount(17);
                panel.SetLandlord(false);
                panel.SetHighlight(false);
            }

            ClearAllPlayAreas();
            ClearRevealAreas();
            SetHand(Card.ParseMany(message.Hand), true);
            ShowBottomFaceDown();

            _actionRoot.gameObject.SetActive(false);
            _bidRoot.gameObject.SetActive(false);
            _turnText.text = "发牌完成，等待叫地主";
            _countdownText.text = string.Empty;
            _hintText.text = string.Empty;

            UpdateActionState();
        }

        public void OnBidTurn(BidTurnMessage message)
        {
            if (message == null) return;

            CompleteDealAnimation();
            _phaseBidding = true;
            _phasePlaying = false;
            _myTurn = false;
            _inputLocked = false;
            SetDeadline(message.DeadlineMs);

            _actionRoot.gameObject.SetActive(false);
            SetBidPanel(message.Seat == _mySeat);

            for (int seat = 0; seat < 3; seat++) _panels[seat].SetHighlight(seat == message.Seat);

            _turnText.text = message.Seat == _mySeat
                ? "轮到你叫地主"
                : SeatName(message.Seat) + " 正在叫地主";

            UpdateActionState();
        }

        public void OnLandlord(LandlordMessage message)
        {
            if (message == null) return;

            CompleteDealAnimation();
            bool firstTime = !_landlordAnnounced;
            _landlordAnnounced = true;
            _landlordSeat = message.Seat;

            var bottomCards = Card.ParseMany(message.BottomCards);
            ShowBottomCards(bottomCards);

            for (int seat = 0; seat < 3; seat++)
            {
                _panels[seat].SetLandlord(seat == _landlordSeat);
                _panels[seat].SetHighlight(false);
            }

            if (firstTime)
            {
                PlayerPanel landlordPanel;
                if (_panels.TryGetValue(message.Seat, out landlordPanel))
                {
                    landlordPanel.SetCount(20);
                }

                if (message.Seat == _mySeat)
                {
                    AddCardsToHand(bottomCards);
                }
            }

            _phaseBidding = false;
            _bidRoot.gameObject.SetActive(false);
            _turnText.text = "地主：" + SeatName(message.Seat);
            _countdownText.text = string.Empty;
            SetDeadline(0);
            UpdateActionState();
        }

        public void OnTurn(TurnMessage message)
        {
            if (message == null) return;

            CompleteDealAnimation();
            _phaseBidding = false;
            _phasePlaying = true;
            _inputLocked = false;
            _newRound = message.NewRound;
            _lastPlay = message.LastPlay;
            _myTurn = message.Seat == _mySeat;
            SetDeadline(message.DeadlineMs);

            if (message.NewRound || message.LastPlay == null)
            {
                ClearAllPlayAreas();
            }
            if (message.LastPlay != null && message.LastPlay.Cards != null && message.LastPlay.Cards.Count > 0)
            {
                ShowPlayedCards(message.LastPlay.Seat, Card.ParseMany(message.LastPlay.Cards));
            }

            for (int seat = 0; seat < 3; seat++) _panels[seat].SetHighlight(seat == message.Seat);

            _bidRoot.gameObject.SetActive(false);
            _turnText.text = _myTurn ? "轮到你出牌" : SeatName(message.Seat) + " 出牌中";
            _hints.Clear();
            _hintsPrepared = false;
            _hintIndex = 0;

            if (message.NewRound) ClearSelectionInternal();

            UpdateActionState();
        }

        public void OnPlayResult(PlayResultMessage message)
        {
            if (message == null) return;

            CompleteDealAnimation();
            if (message.Pass)
            {
                PlayArea area;
                if (_playAreas.TryGetValue(message.Seat, out area)) area.ShowPass();
                _turnText.text = SeatName(message.Seat) + " 不出";

                if (message.Seat == _mySeat)
                {
                    _myTurn = false;
                    _inputLocked = false;
                }
            }
            else
            {
                var cards = Card.ParseMany(message.Cards);
                ShowPlayedCards(message.Seat, cards);

                if (message.Seat == _mySeat)
                {
                    RemoveCardsFromHand(cards);
                    ClearSelectionInternal();
                    _myTurn = false;
                    _inputLocked = false;
                }
                else
                {
                    PlayerPanel panel;
                    if (_panels.TryGetValue(message.Seat, out panel))
                    {
                        panel.SetCount(Mathf.Max(0, panel.Count - cards.Count));
                    }
                }

                string patternName = message.Pattern;
                if (string.IsNullOrEmpty(patternName))
                {
                    patternName = CardPattern.ToProtocolName(CardPattern.Detect(cards).Type);
                }

                string chinese = CardPattern.ToChineseName(patternName);
                _turnText.text = SeatName(message.Seat) + " 出：" + (string.IsNullOrEmpty(chinese) ? "牌" : chinese);
            }

            _hints.Clear();
            _hintsPrepared = false;
            if (message.Seat == _mySeat) _hintText.text = string.Empty;
            UpdateActionState();
        }

        public void OnSettle()
        {
            CompleteDealAnimation();
            _phaseBidding = false;
            _phasePlaying = false;
            _myTurn = false;
            _inputLocked = true;
            SetDeadline(0);

            _bidRoot.gameObject.SetActive(false);
            _actionRoot.gameObject.SetActive(false);
            _countdownText.text = string.Empty;
            _hintText.text = string.Empty;
            _turnText.text = "本局结束";
        }

        /// <summary>牌局结束后，在其他玩家的手牌区域展示其剩余手牌。</summary>
        public void ShowRemainingHands(List<SettleResultEntry> results)
        {
            ClearRevealAreas();
            if (results == null) return;

            for (int i = 0; i < results.Count; i++)
            {
                SettleResultEntry result = results[i];
                if (result == null || result.Seat == _mySeat) continue;
                if (result.Cards == null || result.Cards.Count == 0) continue;

                RevealArea area;
                if (!_revealAreas.TryGetValue(result.Seat, out area)) continue;
                area.Show(Card.ParseMany(result.Cards));
            }
        }

        private void ClearRevealAreas()
        {
            foreach (var area in _revealAreas.Values)
            {
                area.Hide();
            }
        }

        public void ApplySnapshot(SnapshotMessage message)
        {
            if (message == null) return;

            CompleteDealAnimation();
            _mySeat = message.MySeat;
            _landlordSeat = message.LandlordSeat;
            _landlordAnnounced = message.LandlordSeat >= 0;
            _inputLocked = false;
            _hints.Clear();
            _hintsPrepared = false;

            ConfigureSeats(message.MySeat, message.Seats);
            SetHand(Card.ParseMany(message.Hand));
            ClearAllPlayAreas();
            ClearRevealAreas();

            if (message.LastPlay != null && message.LastPlay.Cards != null && message.LastPlay.Cards.Count > 0)
            {
                _lastPlay = message.LastPlay;
                ShowPlayedCards(message.LastPlay.Seat, Card.ParseMany(message.LastPlay.Cards));
            }
            else
            {
                _lastPlay = null;
            }

            _newRound = message.LastPlay == null;
            _phaseBidding = message.Phase == "bidding";
            _phasePlaying = message.Phase == "playing";
            _myTurn = _phasePlaying && message.TurnSeat == _mySeat;
            SetDeadline(message.DeadlineMs);

            for (int seat = 0; seat < 3; seat++)
            {
                _panels[seat].SetLandlord(seat == _landlordSeat);
                _panels[seat].SetHighlight(seat == message.TurnSeat);
            }

            if (message.BottomCards != null && message.BottomCards.Count > 0)
            {
                ShowBottomCards(Card.ParseMany(message.BottomCards));
            }
            else if (_phaseBidding)
            {
                ShowBottomFaceDown();
            }
            else
            {
                _bottomRoot.gameObject.SetActive(false);
                _bottomLabel.gameObject.SetActive(false);
            }

            SetBidPanel(_phaseBidding && message.TurnSeat == _mySeat);

            if (_phaseBidding)
            {
                _turnText.text = message.TurnSeat == _mySeat
                    ? "轮到你叫地主"
                    : SeatName(message.TurnSeat) + " 正在叫地主";
            }
            else if (_phasePlaying)
            {
                _turnText.text = _myTurn ? "轮到你出牌" : SeatName(message.TurnSeat) + " 出牌中";
            }
            else
            {
                _turnText.text = "等待对局开始";
            }

            UpdateActionState();
        }

        public void LockInput()
        {
            _inputLocked = true;
            UpdateActionState();
        }

        public void UnlockInput()
        {
            _inputLocked = false;
            UpdateActionState();
        }

        public void Tick()
        {
            UpdateDealAnimation();

            if (_deadlineMs <= 0)
            {
                return;
            }

            long now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            long remainingMs = _deadlineMs - now;
            int seconds = remainingMs > 0 ? (int)((remainingMs + 999) / 1000) : 0;
            _countdownText.text = "倒计时 " + seconds + " 秒";
        }

        private void UpdateDealAnimation()
        {
            if (!_dealing) return;

            int target = 1 + (int)((Time.unscaledTime - _dealStartTime) / DealInterval);
            if (target > _handViews.Count) target = _handViews.Count;

            while (_revealedCount < target)
            {
                if (_handViews[_revealedCount].Root != null)
                {
                    _handViews[_revealedCount].Root.gameObject.SetActive(true);
                }
                _revealedCount++;
            }

            if (_revealedCount >= _handViews.Count) _dealing = false;
        }

        private void CompleteDealAnimation()
        {
            if (!_dealing) return;

            for (int i = 0; i < _handViews.Count; i++)
            {
                if (_handViews[i].Root != null) _handViews[i].Root.gameObject.SetActive(true);
            }
            _revealedCount = _handViews.Count;
            _dealing = false;
        }

        // ------------------------------------------------------------------
        // 手牌
        // ------------------------------------------------------------------

        private void SetHand(List<Card> cards, bool animateDeal = false)
        {
            CompleteDealAnimation();

            _hand.Clear();
            if (cards != null) _hand.AddRange(cards);
            _hand.Sort();

            _selected.Clear();
            _hints.Clear();
            _hintsPrepared = false;
            _hintIndex = 0;

            RebuildHandViews();
            LayoutHand();

            if (animateDeal && _handViews.Count > 0)
            {
                _dealing = true;
                _dealStartTime = Time.unscaledTime;
                _revealedCount = 0;
                for (int i = 0; i < _handViews.Count; i++) _handViews[i].Root.gameObject.SetActive(false);
            }

            UpdateActionState();
        }

        private void AddCardsToHand(List<Card> cards)
        {
            if (cards == null || cards.Count == 0) return;

            CompleteDealAnimation();
            for (int i = 0; i < cards.Count; i++) _hand.Add(cards[i]);
            _hand.Sort();

            RebuildHandViews();
            LayoutHand();
            UpdateActionState();
        }

        private void RemoveCardsFromHand(List<Card> cards)
        {
            if (cards == null) return;

            CompleteDealAnimation();
            for (int i = 0; i < cards.Count; i++) _hand.Remove(cards[i]);

            RebuildHandViews();
            LayoutHand();
            UpdateActionState();
        }

        private void RebuildHandViews()
        {
            for (int i = 0; i < _handViews.Count; i++)
            {
                if (_handViews[i].Root != null)
                {
                    _handViews[i].Root.gameObject.SetActive(false);
                    UnityEngine.Object.Destroy(_handViews[i].Root.gameObject);
                }
            }
            _handViews.Clear();

            for (int i = 0; i < _hand.Count; i++)
            {
                var view = UIFactory.CreateCardView(_handLayer, "HandCard" + i, new Vector2(100f, 142f), 34);
                view.SetCard(_hand[i], true);
                view.SetInteractable(true);

                var captured = view;
                view.Button.onClick.AddListener(() => OnHandCardClicked(captured));
                _handViews.Add(view);
            }
        }

        private void LayoutHand()
        {
            int count = _handViews.Count;
            if (count == 0) return;

            const float cardWidth = 100f;
            const float cardHeight = 142f;
            const float maxWidth = 1600f;
            float spacing = count <= 1 ? 0f : Mathf.Min(cardWidth + 4f, (maxWidth - cardWidth) / (count - 1));
            float totalWidth = cardWidth + spacing * (count - 1);
            float startX = -totalWidth / 2f + cardWidth / 2f;

            for (int i = 0; i < count; i++)
            {
                var view = _handViews[i];
                bool selected = _selected.Contains(view.Card);
                view.SetSelected(selected);

                float y = -455f + (selected ? 32f : 0f);
                UIFactory.Place(view.Root, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                    new Vector2(startX + i * spacing, y), new Vector2(cardWidth, cardHeight));
                view.Root.SetSiblingIndex(i);
            }
        }

        private void OnHandCardClicked(UIFactory.CardView view)
        {
            if (view == null || !view.FaceUp) return;

            if (_selected.Contains(view.Card)) _selected.Remove(view.Card);
            else _selected.Add(view.Card);

            _hintsPrepared = false;
            _hintIndex = 0;
            LayoutHand();
            UpdateActionState();
        }

        private void ClearSelectionInternal()
        {
            _selected.Clear();
            for (int i = 0; i < _handViews.Count; i++) _handViews[i].SetSelected(false);
            LayoutHand();
        }

        private void OnResetClicked()
        {
            ClearSelectionInternal();
            _hintsPrepared = false;
            _hints.Clear();
            _hintIndex = 0;
            UpdateActionState();
        }

        // ------------------------------------------------------------------
        // 按钮
        // ------------------------------------------------------------------

        private void OnPlayClicked()
        {
            if (!_phasePlaying || !_myTurn || _inputLocked || !_canSubmit) return;

            var cards = new List<Card>();
            for (int i = 0; i < _hand.Count; i++)
            {
                if (_selected.Contains(_hand[i])) cards.Add(_hand[i]);
            }
            if (cards.Count == 0) return;

            _inputLocked = true;
            _hintText.text = "已发送出牌请求，等待服务器…";
            UpdateActionState();
            if (PlayRequested != null) PlayRequested(cards);
        }

        private void OnPassClicked()
        {
            if (!_phasePlaying || !_myTurn || _inputLocked || !MustBeat) return;

            _inputLocked = true;
            _hintText.text = "已发送「不出」，等待服务器…";
            UpdateActionState();
            if (PassRequested != null) PassRequested();
        }

        private void OnHintClicked()
        {
            if (!_phasePlaying || !_myTurn || _inputLocked) return;

            if (!_hintsPrepared)
            {
                var lastCards = MustBeat && _lastPlay != null ? Card.ParseMany(_lastPlay.Cards) : null;
                _hints = HintFinder.FindHints(_hand, lastCards);
                _hintIndex = 0;
                _hintsPrepared = true;
            }

            if (_hints.Count == 0)
            {
                _hintText.text = MustBeat
                    ? "没有能压过的牌，可以选择「不出」"
                    : "没有可出的牌";
                return;
            }

            var hint = _hints[_hintIndex % _hints.Count];
            _hintIndex++;

            ApplySelection(hint);
            var pattern = CardPattern.Detect(hint);
            _hintText.text = "提示 " + _hintIndex + "/" + _hints.Count + "：" + CardPattern.ToChineseName(pattern.Type);
        }

        private void OnCallClicked()
        {
            SendBid(true);
        }

        private void OnNoCallClicked()
        {
            SendBid(false);
        }

        private void SendBid(bool call)
        {
            if (!_phaseBidding || _inputLocked) return;

            _inputLocked = true;
            _callButton.interactable = false;
            _noCallButton.interactable = false;
            _turnText.text = call ? "已叫地主，等待服务器…" : "已选择不叫，等待服务器…";
            if (BidRequested != null) BidRequested(call);
        }

        private void ApplySelection(List<Card> cards)
        {
            _selected.Clear();
            if (cards != null)
            {
                for (int i = 0; i < cards.Count; i++) _selected.Add(cards[i]);
            }

            for (int i = 0; i < _handViews.Count; i++)
            {
                _handViews[i].SetSelected(_selected.Contains(_handViews[i].Card));
            }

            LayoutHand();
            UpdateActionState();
        }

        private void UpdateActionState()
        {
            EvaluateSelection();

            bool playing = _phasePlaying;
            _actionRoot.gameObject.SetActive(playing);

            bool canInteract = playing && _myTurn && !_inputLocked;

            _playButton.interactable = canInteract && _canSubmit;
            _passButton.interactable = canInteract && MustBeat;
            _hintButton.interactable = canInteract;
            _resetButton.interactable = canInteract && _selected.Count > 0;

            if (_phaseBidding && _bidRoot.gameObject.activeSelf)
            {
                _callButton.interactable = !_inputLocked;
                _noCallButton.interactable = !_inputLocked;
            }

            if (!playing)
            {
                return;
            }

            if (!_myTurn)
            {
                _hintText.text = string.Empty;
                return;
            }

            if (_inputLocked)
            {
                return;
            }

            if (_selected.Count == 0)
            {
                _hintText.text = _newRound ? "请选择要出的牌（首家不能不出）" : "请选择要出的牌";
            }
            else if (!_selectedPattern.IsValid)
            {
                _hintText.text = "牌型不合法";
            }
            else if (!_canSubmit)
            {
                _hintText.text = "管不上上家的牌";
            }
            else
            {
                _hintText.text = CardPattern.ToChineseName(_selectedPattern.Type);
            }
        }

        private void EvaluateSelection()
        {
            _selectedPattern = CardPattern.Invalid;
            _canSubmit = false;

            if (_selected.Count == 0) return;

            var cards = new List<Card>();
            for (int i = 0; i < _hand.Count; i++)
            {
                if (_selected.Contains(_hand[i])) cards.Add(_hand[i]);
            }

            var pattern = CardPattern.Detect(cards);
            if (!pattern.IsValid) return;

            if (MustBeat && _lastPlay != null)
            {
                var previous = CardPattern.Detect(Card.ParseMany(_lastPlay.Cards));
                if (!CardPattern.CanBeat(previous, pattern)) return;
            }

            _selectedPattern = pattern;
            _canSubmit = true;
        }

        private bool MustBeat
        {
            get { return _lastPlay != null && !_newRound && _lastPlay.Seat != _mySeat; }
        }

        private void SetBidPanel(bool visible)
        {
            _bidRoot.gameObject.SetActive(visible);
            if (visible)
            {
                _callButton.interactable = true;
                _noCallButton.interactable = true;
            }
        }

        // ------------------------------------------------------------------
        // 桌面展示
        // ------------------------------------------------------------------

        private void SetDeadline(long deadlineOrRemainingMs)
        {
            if (deadlineOrRemainingMs <= 0)
            {
                _deadlineMs = 0;
                _countdownText.text = string.Empty;
                return;
            }

            long now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            // 兼容 Unix 毫秒/秒时间戳，以及服务器下发剩余毫秒数。
            if (deadlineOrRemainingMs >= 1000000000000L)
            {
                _deadlineMs = deadlineOrRemainingMs;
            }
            else if (deadlineOrRemainingMs >= 1000000000L)
            {
                _deadlineMs = deadlineOrRemainingMs * 1000L;
            }
            else
            {
                _deadlineMs = now + deadlineOrRemainingMs;
            }
        }

        private void EnsureBottomViews()
        {
            for (int i = 0; i < _bottomViews.Count; i++)
            {
                if (_bottomViews[i].Root != null)
                {
                    _bottomViews[i].Root.gameObject.SetActive(false);
                    UnityEngine.Object.Destroy(_bottomViews[i].Root.gameObject);
                }
            }
            _bottomViews.Clear();

            float[] positions = { -136f, 0f, 136f };
            for (int i = 0; i < 3; i++)
            {
                var view = UIFactory.CreateCardView(_bottomRoot, "BottomCard" + i, new Vector2(124f, 176f), 32);
                UIFactory.Place(view.Root, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                    new Vector2(positions[i], 0f), new Vector2(124f, 176f));
                view.SetCard(default(Card), false);
                view.SetInteractable(false);
                _bottomViews.Add(view);
            }
        }

        private void ShowBottomFaceDown()
        {
            EnsureBottomViews();
            for (int i = 0; i < _bottomViews.Count; i++) _bottomViews[i].SetCard(default(Card), false);
            _bottomRoot.gameObject.SetActive(true);
            _bottomLabel.gameObject.SetActive(true);
        }

        private void ShowBottomCards(List<Card> cards)
        {
            EnsureBottomViews();
            for (int i = 0; i < _bottomViews.Count; i++)
            {
                if (cards != null && i < cards.Count)
                {
                    _bottomViews[i].SetCard(cards[i], true);
                }
                else
                {
                    _bottomViews[i].SetCard(default(Card), false);
                }
            }
            _bottomRoot.gameObject.SetActive(true);
            _bottomLabel.gameObject.SetActive(true);
        }

        private void ShowPlayedCards(int seat, List<Card> cards)
        {
            PlayArea area;
            if (_playAreas.TryGetValue(seat, out area)) area.ShowCards(cards);
        }

        private void ClearAllPlayAreas()
        {
            foreach (var area in _playAreas.Values) area.Clear();
        }

        private string SeatName(int seat)
        {
            PlayerPanel panel;
            if (_panels.TryGetValue(seat, out panel)) return panel.DisplayName;
            return "玩家" + (seat + 1);
        }

        // ------------------------------------------------------------------
        // 子控件
        // ------------------------------------------------------------------

        private sealed class PlayerPanel
        {
            private readonly Image _background;
            private readonly Text _nameText;
            private readonly Text _infoText;
            private readonly Text _roleText;
            private bool _connected = true;
            private int _count;

            public string DisplayName { get; private set; }
            public int Count { get { return _count; } }

            public PlayerPanel(Transform parent, int seat)
            {
                DisplayName = "玩家" + (seat + 1);

                _background = UIFactory.CreateImage(parent, "GameSeat" + seat, UIFactory.PanelGreen);

                _nameText = UIFactory.CreateText(_background.transform, "Name", DisplayName, 28,
                    TextAnchor.MiddleLeft, UIFactory.TextLight, true);
                UIFactory.Place(_nameText.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f),
                    new Vector2(18f, -10f), new Vector2(235f, 40f));

                _roleText = UIFactory.CreateText(_background.transform, "Role", string.Empty, 24,
                    TextAnchor.MiddleRight, UIFactory.AccentGold, false);
                UIFactory.Place(_roleText.rectTransform, new Vector2(1f, 1f), new Vector2(1f, 1f),
                    new Vector2(-16f, -10f), new Vector2(90f, 40f));

                _infoText = UIFactory.CreateText(_background.transform, "Info", string.Empty, 20,
                    TextAnchor.MiddleLeft, UIFactory.TextMuted, false);
                UIFactory.Place(_infoText.rectTransform, new Vector2(0f, 0f), new Vector2(0f, 0f),
                    new Vector2(18f, 14f), new Vector2(320f, 34f));

                SetPosition(seat);
            }

            public void SetPosition(int relativeSeat)
            {
                Vector2 position;
                switch (relativeSeat)
                {
                    case 1:
                        position = new Vector2(720f, 235f);
                        break;
                    case 2:
                        position = new Vector2(-720f, 235f);
                        break;
                    default:
                        position = new Vector2(-720f, -285f);
                        break;
                }

                UIFactory.Place(_background.rectTransform, new Vector2(0.5f, 0.5f),
                    new Vector2(0.5f, 0.5f), position, new Vector2(360f, 120f));
            }

            public void SetData(SeatInfo info, bool isMe)
            {
                if (info == null)
                {
                    DisplayName = "空位";
                    _nameText.text = "空位";
                    _connected = false;
                    _count = 0;
                    _infoText.text = string.Empty;
                    _roleText.text = string.Empty;
                    return;
                }

                DisplayName = string.IsNullOrEmpty(info.Username) ? "玩家" + (info.Seat + 1) : info.Username;
                _nameText.text = DisplayName + (isMe ? "（我）" : string.Empty);
                _connected = info.Connected;
                _count = info.CardsCount;
                RefreshInfo();
                SetLandlord(info.IsLandlord);
            }

            public void SetCount(int count)
            {
                _count = Mathf.Max(0, count);
                RefreshInfo();
            }

            public void SetLandlord(bool isLandlord)
            {
                _roleText.text = isLandlord ? "地主" : string.Empty;
            }

            public void SetHighlight(bool highlighted)
            {
                _background.color = highlighted ? new Color(0.28f, 0.52f, 0.32f, 0.98f) : UIFactory.PanelGreen;
            }

            private void RefreshInfo()
            {
                _infoText.text = _connected ? "剩余 " + _count + " 张" : "离线";
            }
        }

        /// <summary>其他玩家座位旁的手牌展示区，仅在对局结束后显示剩余手牌。</summary>
        private sealed class RevealArea
        {
            private readonly RectTransform _root;
            private readonly Text _label;
            private readonly List<UIFactory.CardView> _cards = new List<UIFactory.CardView>();

            public RevealArea(Transform parent, int seat)
            {
                _root = UIFactory.CreateRect(parent, "RevealArea" + seat);

                _label = UIFactory.CreateText(_root, "Label", string.Empty, 22,
                    TextAnchor.MiddleCenter, UIFactory.TextMuted, false);
                UIFactory.Place(_label.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
                    new Vector2(0f, -8f), new Vector2(520f, 28f));

                SetPosition(seat);
                _root.gameObject.SetActive(false);
            }

            public void SetPosition(int relativeSeat)
            {
                Vector2 position;
                switch (relativeSeat)
                {
                    case 1:
                        position = new Vector2(680f, -125f);
                        break;
                    case 2:
                        position = new Vector2(-680f, -125f);
                        break;
                    default:
                        _root.gameObject.SetActive(false);
                        return;
                }

                UIFactory.Place(_root, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                    position, new Vector2(540f, 200f));
            }

            public void Show(List<Card> cards)
            {
                Hide();
                if (cards == null || cards.Count == 0) return;

                _root.gameObject.SetActive(true);
                _label.text = "剩余手牌（" + cards.Count + " 张）";

                const float cardWidth = 100f;
                const float cardHeight = 140f;
                const float maxWidth = 520f;
                float spacing = cards.Count <= 1
                    ? 0f
                    : Mathf.Min(cardWidth + 4f, (maxWidth - cardWidth) / (cards.Count - 1));
                float totalWidth = cardWidth + spacing * (cards.Count - 1);
                float startX = -totalWidth / 2f + cardWidth / 2f;

                for (int i = 0; i < cards.Count; i++)
                {
                    var view = UIFactory.CreateCardView(_root, "RevealCard" + i,
                        new Vector2(cardWidth, cardHeight), 30);
                    view.SetCard(cards[i], true);
                    view.SetInteractable(false);
                    UIFactory.Place(view.Root, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                        new Vector2(startX + i * spacing, -32f), new Vector2(cardWidth, cardHeight));
                    _cards.Add(view);
                }
            }

            public void Hide()
            {
                for (int i = 0; i < _cards.Count; i++)
                {
                    if (_cards[i].Root != null)
                    {
                        _cards[i].Root.gameObject.SetActive(false);
                        UnityEngine.Object.Destroy(_cards[i].Root.gameObject);
                    }
                }
                _cards.Clear();
                _root.gameObject.SetActive(false);
            }
        }

        private sealed class PlayArea
        {
            private readonly RectTransform _root;
            private readonly Text _passText;
            private readonly List<UIFactory.CardView> _cards = new List<UIFactory.CardView>();

            public PlayArea(Transform parent, int seat)
            {
                _root = UIFactory.CreateRect(parent, "PlayArea" + seat);

                _passText = UIFactory.CreateText(_root, "PassText", "不出", 26,
                    TextAnchor.MiddleCenter, UIFactory.TextMuted, false);
                UIFactory.Stretch(_passText.rectTransform);
                _passText.gameObject.SetActive(false);

                SetPosition(seat);
            }

            public void SetPosition(int relativeSeat)
            {
                Vector2 position;
                switch (relativeSeat)
                {
                    case 1:
                        position = new Vector2(480f, 60f);
                        break;
                    case 2:
                        position = new Vector2(-480f, 60f);
                        break;
                    default:
                        position = new Vector2(0f, -180f);
                        break;
                }

                UIFactory.Place(_root, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                    position, new Vector2(920f, 160f));
            }

            public void ShowCards(List<Card> cards)
            {
                ClearCards();
                _passText.gameObject.SetActive(false);

                if (cards == null || cards.Count == 0) return;

                const float cardWidth = 100f;
                const float cardHeight = 140f;
                float spacing = cards.Count <= 1
                    ? 0f
                    : Mathf.Min(cardWidth + 4f, (900f - cardWidth) / (cards.Count - 1));
                float totalWidth = cardWidth + spacing * (cards.Count - 1);
                float startX = -totalWidth / 2f + cardWidth / 2f;

                for (int i = 0; i < cards.Count; i++)
                {
                    var view = UIFactory.CreateCardView(_root, "PlayedCard" + i, new Vector2(cardWidth, cardHeight), 28);
                    view.SetCard(cards[i], true);
                    view.SetInteractable(false);
                    UIFactory.Place(view.Root, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                        new Vector2(startX + i * spacing, 0f), new Vector2(cardWidth, cardHeight));
                    _cards.Add(view);
                }
            }

            public void ShowPass()
            {
                ClearCards();
                _passText.text = "不出";
                _passText.gameObject.SetActive(true);
            }

            public void Clear()
            {
                ClearCards();
                _passText.gameObject.SetActive(false);
            }

            private void ClearCards()
            {
                for (int i = 0; i < _cards.Count; i++)
                {
                    if (_cards[i].Root != null)
                    {
                        _cards[i].Root.gameObject.SetActive(false);
                        UnityEngine.Object.Destroy(_cards[i].Root.gameObject);
                    }
                }
                _cards.Clear();
            }
        }
    }
}
