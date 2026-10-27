using System.Collections.Generic;
using DG.Tweening;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

// Bottom panel (zone A): discard pile (left) · hand (middle, slight fan) · DRAW 1 + deck (right).
//   Tap a card  -> into the Chain (shakes if it can't: chain full / not enough ★ for slot 4-5).
//   Drag a card -> the sword path opens: drop it on a slot to put it there, anywhere above the hand = at the end,
//                  on DISCARD = thrown away (DiscardDropTarget).
//   Hold a card -> CardDetailView.
//   Cards are "alive" (CardFeel, 22/10): lift + tilt when pointed at, breathe in the hand, lag and lean when dragged;
//   the other cards close the gap while one is dragged; a card that can't go in shakes, the Momentum flask flashes.
//   DRAW 1 shows "FULL" while the hand holds the max number of cards (CardDatabaseSO.MaxHandSize).
// The hand is kept from turn to turn. New cards fly in from the deck; cards played fly to the chain bar.
// Reshuffle (27/10): when the discard pile goes back into the deck (empty deck on a draw, or Regroup), card backs fly
// one after another from DISCARD over the hand into the deck, the counts tick with them; cards drawn in the same moment
// wait in the deck until the last one has landed.
// EXECUTE (22/10): the leftover hand, DRAW 1, the deck and the hand-size tab sink away; the panel stays up while
// ChainPlaybackView (built here at runtime) plays the chain cards, then slides away as before.
public class HandView : MonoBehaviour
{
    [SerializeField] private CombatUISkinSO skin;
    [SerializeField] private PlayerTurnController turn;
    [SerializeField] private CardDetailView detailView;
    [Tooltip("Opened while a card is dragged, so it can be dropped on a slot. Found in the scene when empty.")]
    [SerializeField] private ChainExpandedView expandedView;

    [Header("Parts (Build Default Layout fills these)")]
    [SerializeField] private RectTransform cardArea;
    [SerializeField] private CardView cardTemplate;
    [SerializeField] private RectTransform deckAnchor;
    [SerializeField] private RectTransform discardAnchor;
    [SerializeField] private TMP_Text deckCountText;
    [SerializeField] private TMP_Text discardCountText;
    [SerializeField] private Button drawButton;
    [SerializeField] private TMP_Text drawCostText;
    [SerializeField] private Image drawStar;
    [Tooltip("Where cards fly when they join the Chain (the chain bar).")]
    [SerializeField] private RectTransform chainTarget;

    [Header("Layout")]
    [SerializeField] private float cardSpacing = 156f;
    [SerializeField] private float maxHandWidth = 860f;
    [SerializeField] private float fanAngle = 2.5f;
    [SerializeField] private float fanDrop = 6f;
    [SerializeField, Min(0f)] private float moveDuration = 0.18f;
    [Tooltip("Finger movement (millimetres) before a press becomes a drag. Keeps taps working on high-dpi phones.")]
    [SerializeField, Min(0.5f)] private float dragThresholdMm = 2.5f;

    [Header("Reshuffle: discard pile -> deck (real seconds)")]
    [Tooltip("Card backs shown flying; more cards than this share the last flights.")]
    [SerializeField, Min(1)] private int reshuffleMaxCards = 10;
    [SerializeField, Min(0f)] private float reshuffleInterval = 0.05f;
    [SerializeField, Min(0.05f)] private float reshuffleFlyTime = 0.4f;
    [Tooltip("How high the flight arcs over the hand (canvas units).")]
    [SerializeField] private float reshuffleArcHeight = 260f;

    [Header("EXECUTE (real seconds)")]
    [Tooltip("Leftover hand / DRAW / deck fade out this fast when the chain starts.")]
    [SerializeField, Min(0f)] private float hideDuration = 0.15f;
    [Tooltip("How far the leftover hand sinks while it fades (canvas units).")]
    [SerializeField] private float hideDrop = 90f;

    private readonly Dictionary<CardInstance, CardView> views = new Dictionary<CardInstance, CardView>();
    private readonly List<CardInstance> removed = new List<CardInstance>();
    private readonly HashSet<CardInstance> cardsInChain = new HashSet<CardInstance>();   // taken back from the chain -> fly from it
    private DeckSystem deck;
    private CardView draggedView;
    private Vector2 dragOffset;
    private bool isExpandedByDrag;
    private readonly List<CanvasGroup> planningParts = new List<CanvasGroup>();   // hidden while the chain cards play
    private Vector2 cardAreaHome;
    private float reshuffleEndTime = -999f;        // unscaled time the last card back lands
    private int shownDeckCount, shownDiscardCount;
    private readonly HashSet<CardView> waitingViews = new HashSet<CardView>();   // drawn during a reshuffle: wait
    private Tween deckBounce;

    private bool IsReshuffling => Time.unscaledTime < reshuffleEndTime;

    public event System.Action CardDenied;   // a tap / DRAW 1 that can't be done (CombatUISFXController: a dull "bup")

    public void SetChainTarget(RectTransform target) => chainTarget = target;
    public RectTransform DiscardRect => discardAnchor;
    public RectTransform DrawButtonRect => drawButton != null ? (RectTransform)drawButton.transform : null;

    // The view of a hand card (tutorial arrows). Null when it is not in the hand.
    public RectTransform GetCardRect(CardInstance card) => card != null && views.TryGetValue(card, out CardView view) ? view.Rect : null;

    private void Start()
    {
        if (turn == null) turn = FindAnyObjectByType<PlayerTurnController>();
        if (turn == null || turn.Deck == null || turn.Chain == null)
        {
            Debug.LogError("HandView can't find PlayerTurnController / DeckSystem / ChainSystem", this);
            return;
        }
        if (expandedView == null) expandedView = FindAnyObjectByType<ChainExpandedView>();

        deck = turn.Deck;
        cardTemplate.gameObject.SetActive(false);
        deck.HandChanged += RefreshHand;
        deck.PilesChanged += RefreshPiles;
        deck.DeckReshuffled += PlayReshuffle;
        MatchDiscardToDeck();
        turn.DrawOneChanged += RefreshDrawButton;
        turn.ActionFilterChanged += RefreshDimming;
        turn.Chain.ChainChanged += ForgetPlayedCards;
        turn.ChainExecuted += HidePlanningParts;
        turn.PlanningStarted += ShowPlanningParts;
        if (drawButton != null) drawButton.onClick.AddListener(HandleDrawClicked);
        SetDragThreshold();
        BuildChainPlayback();

        RefreshHand();
        RefreshPiles();
        RefreshDrawButton();
    }

    private void OnDestroy()
    {
        if (deck != null)
        {
            deck.HandChanged -= RefreshHand;
            deck.PilesChanged -= RefreshPiles;
            deck.DeckReshuffled -= PlayReshuffle;
        }
        deckBounce?.Kill();
        if (turn != null)
        {
            turn.DrawOneChanged -= RefreshDrawButton;
            turn.ActionFilterChanged -= RefreshDimming;
            turn.ChainExecuted -= HidePlanningParts;
            turn.PlanningStarted -= ShowPlanningParts;
            if (turn.Chain != null) turn.Chain.ChainChanged -= ForgetPlayedCards;
        }
        if (drawButton != null) drawButton.onClick.RemoveListener(HandleDrawClicked);
    }

    // The default 10 px is a tiny finger move on a phone: taps would start drags.
    private void SetDragThreshold()
    {
        EventSystem eventSystem = EventSystem.current;
        if (eventSystem == null) return;
        float dpi = Screen.dpi > 0f ? Screen.dpi : 160f;
        int pixels = Mathf.RoundToInt(dragThresholdMm / 25.4f * dpi);
        eventSystem.pixelDragThreshold = Mathf.Max(eventSystem.pixelDragThreshold, pixels);
    }

    // ---------- Hand ----------

    private void RefreshHand()
    {
        // 1. Cards that left the hand (into the chain).
        removed.Clear();
        foreach (KeyValuePair<CardInstance, CardView> pair in views)
            if (!deck.HandContains(pair.Key)) removed.Add(pair.Key);

        foreach (CardInstance card in removed)
        {
            CardView view = views[card];
            views.Remove(card);
            bool toChain = turn.Chain.Contains(card);
            if (toChain) cardsInChain.Add(card);
            FlyAwayAndDestroy(view, toChain ? chainTarget : discardAnchor, toChain);
        }

        // 2. New cards: fly in from the deck (or from the chain when a card is taken back).
        IReadOnlyList<CardInstance> hand = deck.Hand;
        for (int i = 0; i < hand.Count; i++)
        {
            if (views.ContainsKey(hand[i])) continue;
            bool isReturning = cardsInChain.Remove(hand[i]);
            views[hand[i]] = CreateView(hand[i], isReturning ? chainTarget : deckAnchor);
        }

        LayOutHand();
        RefreshDimming();
    }

    // Tutorial: cards that may not go into the chain right now are dimmed.
    private void RefreshDimming()
    {
        foreach (KeyValuePair<CardInstance, CardView> pair in views)
            pair.Value.SetDimmed(turn.ActionFilter != null && !turn.Allows(TurnAction.AddCard, pair.Key)
                                 && !turn.Allows(TurnAction.DiscardCard, pair.Key));   // the tutorial's card to throw away stays lit
    }

    // Hand order with a slight fan. A dragged card stays under the finger, on top.
    private void LayOutHand()
    {
        IReadOnlyList<CardInstance> hand = deck.Hand;
        List<CardView> laid = new List<CardView>(hand.Count);
        foreach (CardInstance card in hand)
            if (views.TryGetValue(card, out CardView handView) && handView != draggedView) laid.Add(handView);   // the dragged one leaves a gap no more
        int count = laid.Count;
        float step = count > 1 ? Mathf.Min(cardSpacing, maxHandWidth / (count - 1)) : 0f;
        float middle = (count - 1) * 0.5f;
        for (int i = 0; i < count; i++)
        {
            CardView view = laid[i];
            float offset = i - middle;
            Vector2 target = new Vector2(offset * step, -offset * offset * fanDrop);
            view.Rect.SetSiblingIndex(i);
            view.Rect.DOKill();
            float delay = GetWaitDelay(view);   // drawn during a reshuffle: leaves the deck once the last card is in
            view.Rect.DOAnchorPos(target, moveDuration).SetEase(Ease.OutCubic).SetDelay(delay).SetUpdate(true).SetLink(view.gameObject);
            view.Rect.DOLocalRotate(new Vector3(0f, 0f, -offset * fanAngle), moveDuration).SetDelay(delay).SetUpdate(true).SetLink(view.gameObject);
            view.Rect.DOScale(1f, moveDuration).SetDelay(delay).SetUpdate(true).SetLink(view.gameObject);
        }
        if (draggedView != null) draggedView.Rect.SetAsLastSibling();
    }

    // Cards that left the chain without coming back (played -> discard pile) are no longer "in the chain".
    private void ForgetPlayedCards() => cardsInChain.RemoveWhere(card => !turn.Chain.Contains(card));

    private CardView CreateView(CardInstance card, RectTransform from)
    {
        CardView view = Instantiate(cardTemplate, cardArea);
        view.name = $"Card_{card.Data.CardId}_{card.Id}";
        view.gameObject.SetActive(true);
        view.Show(card);
        view.IsDraggable = true;
        view.gameObject.AddComponent<CardFeel>().Setup(skin != null ? skin.artScale : 4);
        view.Tapped += HandleCardTapped;
        view.LongPressed += HandleCardLongPressed;
        view.DragStarted += HandleCardDragStarted;
        view.Dragged += HandleCardDragged;
        view.DragEnded += HandleCardDragEnded;

        // Start on the deck (or the chain), small. Hidden in the deck while the discard pile is still flying back.
        view.Rect.position = from != null ? from.position : view.Rect.position;
        view.Rect.localScale = Vector3.one * 0.5f;
        if (from == deckAnchor && IsReshuffling)
        {
            waitingViews.Add(view);
            view.Group.alpha = 0f;
        }
        return view;
    }

    private float GetWaitDelay(CardView view)
    {
        if (!waitingViews.Contains(view)) return 0f;
        float delay = Mathf.Max(0f, reshuffleEndTime - Time.unscaledTime);
        view.Group.DOKill();
        if (delay <= 0f)
        {
            waitingViews.Remove(view);
            view.Group.alpha = 1f;
        }
        else view.Group.DOFade(1f, 0.01f).SetDelay(delay).SetUpdate(true).SetLink(view.gameObject)
                 .OnComplete(() => waitingViews.Remove(view));
        return delay;
    }

    // DISCARD as big as DECK (developer 27/10; scenes built before had it at 3/4). Only the size: it grows around its
    // centre, so a pile placed by hand stays where it is.
    private void MatchDiscardToDeck()
    {
        if (discardAnchor == null || deckAnchor == null) return;
        discardAnchor.sizeDelta = deckAnchor.rect.size;
    }

    // ---------- Reshuffle ----------

    // count cards went from the discard pile into the deck: card backs fly over the hand, one after another.
    private void PlayReshuffle(int count)
    {
        if (count <= 0 || discardAnchor == null || deckAnchor == null) return;
        int flights = Mathf.Min(count, reshuffleMaxCards);
        float start = Mathf.Max(Time.unscaledTime, reshuffleEndTime);   // a second reshuffle waits for the first
        float lead = start - Time.unscaledTime;
        reshuffleEndTime = start + (flights - 1) * reshuffleInterval + reshuffleFlyTime;

        if (lead <= 0f)
        {
            shownDiscardCount = count;
            shownDeckCount = Mathf.Max(0, deck.DrawPileCount - count);
        }
        else shownDiscardCount += count;
        ShowCounts();

        RectTransform root = (RectTransform)transform;
        Vector3 from = root.InverseTransformPoint(discardAnchor.position);
        Vector3 to = root.InverseTransformPoint(deckAnchor.position);
        Vector2 fromSize = discardAnchor.rect.size, toSize = deckAnchor.rect.size;
        float peak = Mathf.Max(from.y, to.y) + reshuffleArcHeight;

        for (int i = 0; i < flights; i++)
        {
            int carried = i < flights - 1 ? 1 : count - (flights - 1);
            Image back = UIFactory.CreateImage("ReshuffleCard", transform, skin != null ? skin.cardBack : null);
            back.raycastTarget = false;
            RectTransform rect = back.rectTransform;
            rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.sizeDelta = fromSize;
            rect.localPosition = from;
            rect.SetAsLastSibling();
            back.gameObject.SetActive(false);

            float delay = lead + i * reshuffleInterval;
            float half = reshuffleFlyTime * 0.5f;
            Sequence flight = DOTween.Sequence().SetUpdate(true).SetLink(back.gameObject);
            flight.AppendInterval(delay);
            flight.AppendCallback(() =>
            {
                back.gameObject.SetActive(true);
                shownDiscardCount -= carried;
                ShowCounts();
            });
            flight.Append(rect.DOLocalMoveX(to.x, reshuffleFlyTime).SetEase(Ease.InOutSine));
            flight.Join(rect.DOSizeDelta(toSize, reshuffleFlyTime).SetEase(Ease.InQuad));
            flight.Join(rect.DOLocalRotate(new Vector3(0f, 0f, -360f), reshuffleFlyTime, RotateMode.FastBeyond360).SetEase(Ease.InOutSine));
            flight.Join(rect.DOLocalMoveY(peak, half).SetEase(Ease.OutQuad));            // up over the hand...
            flight.Insert(delay + half, rect.DOLocalMoveY(to.y, half).SetEase(Ease.InQuad));   // ...and down into the deck
            flight.OnComplete(() =>
            {
                shownDeckCount += carried;
                ShowCounts();
                deckBounce?.Kill(true);
                deckBounce = UITween.Bounce(deckAnchor, 1.08f);
                Destroy(back.gameObject);
                if (!IsReshuffling) RefreshPiles();   // the last one: the real counts (cards drawn meanwhile)
            });
        }
    }

    private void ShowCounts()
    {
        if (deckCountText != null) deckCountText.text = Mathf.Max(0, shownDeckCount).ToString();
        if (discardCountText != null) discardCountText.text = Mathf.Max(0, shownDiscardCount).ToString();
    }

    private void FlyAwayAndDestroy(CardView view, RectTransform target, bool toChain)
    {
        view.Tapped -= HandleCardTapped;
        view.LongPressed -= HandleCardLongPressed;
        view.DragStarted -= HandleCardDragStarted;
        view.Dragged -= HandleCardDragged;
        // DragEnded stays: when a card is dropped into the chain, its drag ends after it left the hand.
        view.IsDraggable = false;
        view.Group.blocksRaycasts = false;
        view.Rect.DOKill();

        Vector3 targetPosition = target != null ? target.position : view.Rect.position + Vector3.down * 300f;
        Sequence sequence = DOTween.Sequence().SetUpdate(true).SetLink(view.gameObject);
        sequence.Append(view.Rect.DOMove(targetPosition, 0.22f).SetEase(Ease.InCubic));
        sequence.Join(view.Rect.DOScale(toChain ? 0.35f : 0.45f, 0.22f));
        sequence.Join(view.Group.DOFade(0f, 0.22f).SetEase(Ease.InQuad));
        sequence.OnComplete(() => Destroy(view.gameObject));
    }

    private void HandleCardTapped(CardView view)
    {
        if (turn.TryAddToChain(view.Card)) return;

        view.Shake();
        CardDenied?.Invoke();
        bool isMomentumShort = !turn.Chain.IsFull && turn.Chain.Momentum != null && !turn.Chain.Momentum.CanAfford(turn.Chain.NextSlotCost);
        if (turn.IsPlanning && isMomentumShort) MomentumOrbView.FlashLackingInScene();
        string message = turn.GetAddFailMessage();
        if (message != null) FloatingTextSpawner.Toast(message);
    }

    private void HandleCardLongPressed(CardView view)
    {
        if (detailView != null) detailView.Open(view.Card, true);
    }

    // ---------- Drag & drop (drop targets: ChainDropTarget) ----------

    private void HandleCardDragStarted(CardView view, PointerEventData eventData)
    {
        if (!turn.IsPlanning || draggedView != null)
        {
            eventData.pointerDrag = null;   // only while planning, one card at a time
            return;
        }

        draggedView = view;
        view.Group.blocksRaycasts = false;   // the slot under the finger receives OnDrop
        view.Rect.DOKill();
        view.Rect.SetAsLastSibling();
        view.Rect.DOScale(1.1f, 0.1f).SetUpdate(true).SetLink(view.gameObject);
        view.Rect.DOLocalRotate(Vector3.zero, 0.1f).SetUpdate(true).SetLink(view.gameObject);
        dragOffset = ToCardArea(eventData, out Vector2 local) ? view.Rect.anchoredPosition - local : Vector2.zero;
        CardFeel feel = view.GetComponent<CardFeel>();
        if (feel != null) feel.BeginDrag();
        LayOutHand();   // the others close the gap

        if (expandedView != null && !expandedView.IsOpen)
        {
            expandedView.Open();
            isExpandedByDrag = expandedView.IsOpen;
        }
    }

    private void HandleCardDragged(CardView view, PointerEventData eventData)
    {
        if (view != draggedView || !ToCardArea(eventData, out Vector2 local)) return;
        CardFeel feel = view.GetComponent<CardFeel>();
        if (feel != null) feel.SetDragTarget(local + dragOffset);   // follows a little late, leans with the speed
        else view.Rect.anchoredPosition = local + dragOffset;
    }

    // Runs after OnDrop: a card dropped into the chain has already left the hand (and is flying to the chain bar).
    private void HandleCardDragEnded(CardView view, PointerEventData eventData)
    {
        if (draggedView == view) draggedView = null;
        CardFeel feel = view.GetComponent<CardFeel>();
        if (feel != null) feel.EndDrag();

        bool isInHand = view.Card != null && views.TryGetValue(view.Card, out CardView handView) && handView == view;
        if (isInHand)
        {
            view.Group.blocksRaycasts = true;
            LayOutHand();   // not dropped on the chain: back to its place in the hand
        }

        if (isExpandedByDrag && expandedView != null) expandedView.Close();
        isExpandedByDrag = false;
    }

    private bool ToCardArea(PointerEventData eventData, out Vector2 local) =>
        RectTransformUtility.ScreenPointToLocalPointInRectangle(cardArea, eventData.position, eventData.pressEventCamera, out local);

    // ---------- EXECUTE: the chain cards take the panel ----------

    private void BuildChainPlayback()
    {
        if (cardArea == null) return;
        cardAreaHome = cardArea.anchoredPosition;
        planningParts.Clear();
        AddPlanningPart(cardArea);
        if (drawButton != null) AddPlanningPart(drawButton.transform);
        if (deckAnchor != null) AddPlanningPart(deckAnchor);
        Transform pips = transform.Find("HandPips");
        if (pips != null) AddPlanningPart(pips);

        // Same place as the hand cards, drawn over them.
        RectTransform rect = UIFactory.CreateRect("ChainPlayback", transform);
        rect.anchorMin = cardArea.anchorMin;
        rect.anchorMax = cardArea.anchorMax;
        rect.pivot = cardArea.pivot;
        rect.anchoredPosition = cardArea.anchoredPosition;
        rect.sizeDelta = cardArea.sizeDelta;
        rect.SetSiblingIndex(cardArea.GetSiblingIndex() + 1);
        rect.gameObject.AddComponent<ChainPlaybackView>().Setup(skin, turn, cardTemplate, discardAnchor, GetComponent<ContextPanel>());
    }

    private void AddPlanningPart(Transform part)
    {
        CanvasGroup group = part.GetComponent<CanvasGroup>();
        if (group == null) group = part.gameObject.AddComponent<CanvasGroup>();
        planningParts.Add(group);
    }

    private void HidePlanningParts()
    {
        foreach (CanvasGroup part in planningParts)
        {
            if (part == null) continue;
            part.DOKill();
            part.blocksRaycasts = false;
            part.DOFade(0f, hideDuration).SetEase(Ease.InQuad).SetUpdate(true).SetLink(part.gameObject);
        }
        if (cardArea == null) return;
        cardArea.DOKill();
        cardArea.DOAnchorPos(cardAreaHome + Vector2.down * hideDrop, hideDuration).SetEase(Ease.InQuad).SetUpdate(true).SetLink(cardArea.gameObject);
    }

    // Next Player turn: the panel slides back in with the hand as it was.
    private void ShowPlanningParts()
    {
        foreach (CanvasGroup part in planningParts)
        {
            if (part == null) continue;
            part.DOKill();
            part.alpha = 1f;
            part.blocksRaycasts = true;
        }
        if (cardArea == null) return;
        cardArea.DOKill();
        cardArea.anchoredPosition = cardAreaHome;
    }

    // ---------- Piles / DRAW 1 ----------

    private void RefreshPiles()
    {
        if (IsReshuffling) return;   // the flying card backs count it themselves, then call this
        if (deckCountText != null) deckCountText.text = deck.DrawPileCount.ToString();
        if (discardCountText != null) discardCountText.text = deck.DiscardPileCount.ToString();
    }

    private void RefreshDrawButton()
    {
        if (drawButton == null) return;
        drawButton.interactable = turn.CanDrawOne;

        bool isHandFull = deck.IsHandFull;
        if (drawCostText != null)
        {
            drawCostText.text = isHandFull ? "FULL" : $"-{turn.DrawOneCost}";
            drawCostText.alignment = isHandFull ? TextAlignmentOptions.Center : TextAlignmentOptions.Right;
            if (skin != null) drawCostText.color = isHandFull ? skin.textDim : skin.momentumLight;
        }
        if (drawStar != null) drawStar.enabled = !isHandFull;
    }

    private void HandleDrawClicked()
    {
        if (turn.TryDrawOne()) return;

        CardDenied?.Invoke();
        if (deck.IsHandFull) FloatingTextSpawner.Toast($"Your hand is full ({deck.MaxHandSize} cards)");
        else if (deck.CanDraw)
        {
            FloatingTextSpawner.Toast("Not enough Momentum");
            MomentumOrbView.FlashLackingInScene();
        }
        else FloatingTextSpawner.Toast("No cards left");
    }

    // ---------- Default layout ----------

    // Root: full-width strip at the bottom of the canvas (height 258 = zone A).
    public void BuildDefaultLayout(CombatUISkinSO uiSkin, PlayerTurnController turnController, CardDetailView details,
                                   ChainExpandedView chainExpanded)
    {
        skin = uiSkin;
        turn = turnController;
        detailView = details;
        expandedView = chainExpanded;
        UIFactory.DestroyChildren(transform);
        int s = skin.artScale;

        RectTransform root = (RectTransform)transform;
        root.anchorMin = new Vector2(0f, 0f);
        root.anchorMax = new Vector2(1f, 0f);
        root.pivot = new Vector2(0.5f, 0f);
        root.anchoredPosition = Vector2.zero;
        root.sizeDelta = new Vector2(0f, PanelHeight);

        Image panel = UIFactory.CreateImage("Panel", transform, skin.panelDark, skin.panelDark != null ? Color.white : new Color(0.07f, 0.07f, 0.07f, 0.92f));
        UIFactory.Stretch(panel.rectTransform);
        panel.rectTransform.offsetMax = new Vector2(0f, -10f);

        BuildHandPips(skin, turnController);

        // Discard pile (left)
        Image discard = UIFactory.CreateImage("Discard", transform, skin.slotEmpty, skin.slotEmpty != null ? Color.white : skin.stoneDark, true);
        discard.gameObject.AddComponent<DiscardDropTarget>().Setup(turnController);   // drop a hand card here = throw it away
        Vector2 discardSize = new Vector2(FacePixels(s).x, FacePixels(s).y);   // as big as the deck (27/10)
        // Pivot in the middle: it grows from its centre while a card is dragged over it.
        UIFactory.Place(discard.rectTransform, UIFactory.BottomLeft, new Vector2(0.5f, 0.5f), new Vector2(56f, 46f) + discardSize * 0.5f, discardSize);
        discardAnchor = discard.rectTransform;
        TextMeshProUGUI discardLabel = UIFactory.CreateText("Label", discard.transform, skin, "DISCARD", skin.fontSmall, skin.textDim);
        UIFactory.Place(discardLabel.rectTransform, UIFactory.Top, new Vector2(0f, -18f), new Vector2(130f, 32f));
        discardCountText = UIFactory.CreateText("Count", discard.transform, skin, "0", skin.fontLarge, skin.text);
        UIFactory.Place(discardCountText.rectTransform, UIFactory.Center, new Vector2(0f, -14f), new Vector2(110f, 60f));

        // Hand area (middle)
        cardArea = UIFactory.CreateRect("Cards", transform);
        UIFactory.Place(cardArea, UIFactory.Bottom, new Vector2(0f, 128f), new Vector2(10f, 10f));
        cardArea.pivot = new Vector2(0.5f, 0.5f);

        // Template lives outside the card area (inactive); HandView clones it into the card area.
        GameObject templateObject = new GameObject("CardTemplate", typeof(RectTransform));
        templateObject.layer = LayerMask.NameToLayer("UI");
        templateObject.transform.SetParent(transform, false);
        UIFactory.RegisterUndo(templateObject);
        cardTemplate = templateObject.AddComponent<CardView>();
        cardTemplate.BuildDefaultLayout(skin);
        templateObject.SetActive(false);

        // Deck (right)
        Image deckImage = UIFactory.CreateImage("Deck", transform, skin.cardBack, skin.cardBack != null ? Color.white : skin.momentum);
        UIFactory.Place(deckImage.rectTransform, UIFactory.BottomRight, new Vector2(-40f, 30f), new Vector2(FacePixels(s).x, FacePixels(s).y));
        deckAnchor = deckImage.rectTransform;
        deckCountText = UIFactory.CreateText("Count", deckImage.transform, skin, "18", skin.fontLarge, skin.text);
        UIFactory.Place(deckCountText.rectTransform, UIFactory.Center, new Vector2(0f, 10f), new Vector2(120f, 60f));
        TextMeshProUGUI deckLabel = UIFactory.CreateText("Label", deckImage.transform, skin, "DECK", skin.fontSmall, skin.text);
        UIFactory.Place(deckLabel.rectTransform, UIFactory.Center, new Vector2(0f, -36f), new Vector2(120f, 32f));

        // DRAW 1 button (left of the deck)
        drawButton = UIFactory.CreateButton("DrawButton", transform, skin, skin.btnPurple, skin.btnPurplePressed, null, 0f, skin.text, out _);
        UIFactory.Place((RectTransform)drawButton.transform, UIFactory.BottomRight, new Vector2(-232f, 70f), new Vector2(176f, 100f));
        TextMeshProUGUI drawLabel = UIFactory.CreateText("Label", drawButton.transform, skin, "DRAW 1", skin.fontMedium, skin.text);
        UIFactory.Place(drawLabel.rectTransform, UIFactory.Top, new Vector2(0f, -10f), new Vector2(170f, 40f));
        drawCostText = UIFactory.CreateText("Cost", drawButton.transform, skin, "-3", skin.fontMedium, skin.momentumLight, TextAlignmentOptions.Right);
        UIFactory.Place(drawCostText.rectTransform, UIFactory.Bottom, new Vector2(-14f, 10f), new Vector2(80f, 40f));
        drawStar = UIFactory.CreateImage("Star", drawButton.transform, skin.iconStar);
        UIFactory.Place(drawStar.rectTransform, UIFactory.Bottom, new Vector2(46f, 14f), UIFactory.ArtSize(skin, skin.iconStar, new Vector2(8, 8)) * 0.75f);
    }

    // 10/10: 258 + 4 art px of headroom for the hand-size tab (HandPipsView) on the panel's top edge.
    public const float PanelHeight = 274f;
    public const float PanelTopInset = 10f;   // the Panel image stops this far below the root's top

    // The hand-size tab, centred on the panel's top edge, drawn over the panel and under the cards.
    public HandPipsView BuildHandPips(CombatUISkinSO uiSkin, PlayerTurnController turnController)
    {
        Transform old = transform.Find("HandPips");
        if (old != null)
        {
            if (Application.isPlaying) Destroy(old.gameObject);
            else DestroyImmediate(old.gameObject);
        }

        RectTransform tab = UIFactory.CreateRect("HandPips", transform);
        Transform panel = transform.Find("Panel");
        tab.SetSiblingIndex(panel != null ? panel.GetSiblingIndex() + 1 : 0);
        HandPipsView pipsView = tab.gameObject.AddComponent<HandPipsView>();
        pipsView.BuildDefaultLayout(uiSkin, turnController);
        UIFactory.Place(tab, UIFactory.Top, new Vector2(0.5f, 0.5f), new Vector2(0f, -PanelTopInset), tab.sizeDelta);
        return pipsView;
    }

    private static Vector2 FacePixels(int scale) => new Vector2(CardView.FacePixels.x * scale, CardView.FacePixels.y * scale);
}
