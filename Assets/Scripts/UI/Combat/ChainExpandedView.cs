using System.Collections.Generic;
using DG.Tweening;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

[RequireComponent(typeof(CanvasGroup))]
public class ChainExpandedView : MonoBehaviour
{
    private const int SlotCount = 5;
    private const float CostY = -26f;
    private const float LinkLift = 64f;        // link button over the path, when no card is under it
    private const float LinkMargin = 4f;       // link button / "LINKED" clear of the cards' top edges by this much
    private const float LandingTimeout = 3f;   // real s: a compile whose stars never land still shows as linked
    private static readonly float[] SlotT = { 0.14f, 0.32f, 0.5f, 0.68f, 0.86f };

    [SerializeField] private CombatUISkinSO skin;
    [SerializeField] private PlayerTurnController turn;
    [SerializeField] private PixelHealthBarView enemyHealthBar;
    private EnemyTurnManager enemyTurns;   // the current enemy's shield (HP preview)

    [Header("Path (world offsets from the fighters)")]
    [SerializeField] private Vector3 playerSwordOffset = new Vector3(1.2f, 0.2f, 0f);
    [SerializeField] private Vector3 enemyTargetOffset = new Vector3(-0.4f, 2.6f, 0f);
    [Tooltip("The path ends on the enemy's body, not its face - this high between its feet (0) and the top of its "
             + "head (1, EnemyController head point). Enemies without a measured head use Enemy Target Offset x this.")]
    [SerializeField, Range(0f, 1f)] private float enemyBodyHeight = 0.5f;
    [Tooltip("How high the curve bends (canvas units).")]
    [SerializeField] private float arcHeight = 240f;
    [SerializeField, Range(0f, 1f)] private float cardTilt = 0.5f;
    [SerializeField, Min(8f)] private float dotSpacing = 30f;
    [Tooltip("Lit dots take the border colour of the card they lead to, a little darker (1 = same brightness).")]
    [SerializeField, Range(0.5f, 1.2f)] private float dotBrightness = 0.85f;

    [Header("Compile link that can be linked now")]
    [Tooltip("Colour at the top of the float = the brightest moment (between the lit and a near-white purple).")]
    [SerializeField] private Color linkPeakColor = new Color32(0xD0, 0xAA, 0xFF, 0xFF);
    [Tooltip("Float + glow cycles per second, together: brightest at the top.")]
    [SerializeField, Min(0.05f)] private float linkFloatSpeed = 0.45f;
    [Tooltip("Float height each way, canvas units (4 = 1 art px).")]
    [SerializeField, Min(0f)] private float linkFloatHeight = 4f;

    [Header("Compile link placement (per link: 1-2, 2-3, 3-4, 4-5)")]
    [Tooltip("Extra offset of each link button (and its LINKED), canvas units, in its own tilted frame: x right, y up.")]
    [SerializeField] private Vector2[] linkOffsets = { new Vector2(-10f, -8f), new Vector2(-10f, -8f), Vector2.zero, Vector2.zero };
    [Tooltip("Extra tilt of each link button, degrees, added to the mean angle of its two cards (+ = counter-clockwise).")]
    [SerializeField] private float[] linkExtraTilt = { 6f, 6f, 0f, 0f };

    [Header("Parts (Build Default Layout fills these)")]
    [SerializeField] private Button dimButton;
    [SerializeField] private RectTransform pathRoot;
    [Tooltip("First child of the path: the dots are drawn under the cards and the link buttons.")]
    [SerializeField] private RectTransform dotsRoot;
    [SerializeField] private Image dotTemplate;
    [SerializeField] private RectTransform[] slots = new RectTransform[SlotCount];
    [SerializeField] private CardView[] slotCards = new CardView[SlotCount];
    [SerializeField] private Image[] placeholders = new Image[SlotCount];
    [SerializeField] private TMP_Text[] placeholderTexts = new TMP_Text[SlotCount];
    [SerializeField] private Button[] linkButtons = new Button[SlotCount - 1];
    [SerializeField] private LongPressTrigger[] linkPresses = new LongPressTrigger[SlotCount - 1];
    [SerializeField] private TMP_Text[] linkCosts = new TMP_Text[SlotCount - 1];
    [SerializeField] private Image reticle;
    [SerializeField] private TMP_Text summaryCardsText;
    [SerializeField] private TMP_Text summaryDamageText;
    [SerializeField] private TMP_Text summaryMomentumText;
    [SerializeField] private Button collapseButton;
    [SerializeField] private Button executeButton;

    private readonly List<Image> dots = new List<Image>();
    private readonly List<float> dotT = new List<float>();
    private CanvasGroup group;
    private ChainSystem chain;
    private bool isOpen;
    private Vector2 pathStart, pathControl, pathEnd;
    private readonly Vector2[] linkHome = new Vector2[SlotCount - 1];
    private readonly Vector2[] linkUp = new Vector2[SlotCount - 1];        // the link's own "up" (tilted like its cards)
    private readonly float[] linkLabelY = new float[SlotCount - 1];        // bottom of "LINKED" from the button's centre
    private readonly float[] slotAngles = new float[SlotCount];
    private readonly Dictionary<int, float> linkLanding = new Dictionary<int, float>();   // compiled, stars still flying
    private readonly ChainSystem.LinkState[] linkStates = new ChainSystem.LinkState[SlotCount - 1];

    private CardView dragGhost;        // the copy under the finger (on the root canvas, over the hand panel)
    private CardView dragSource;       // its slot card, hidden meanwhile
    private CardInstance draggedCard;
    private Vector3 dragGrabOffset;    // world offset between the finger and the card, kept while dragging
    private Vector3 dragGhostScale;    // the copy's scale on the root canvas = the slot card's size on screen

    public bool IsOpen => isOpen;
    public event System.Action<bool> OpenChanged;   // opened (true) / closed (false): ChainBarView hides meanwhile
    public event System.Action<int> CompileDetailsShown;   // a link was held: the details of its compile card opened

    // Parts the tutorial points at.
    public RectTransform ExecuteButtonRect => executeButton != null ? (RectTransform)executeButton.transform : null;
    public RectTransform SummaryDamageRect => summaryDamageText != null ? summaryDamageText.rectTransform : null;
    public RectTransform SummaryMomentumRect => summaryMomentumText != null ? summaryMomentumText.rectTransform : null;
    public RectTransform GetSlotRect(int index) => index >= 0 && index < slots.Length ? slots[index] : null;
    public RectTransform GetLinkRect(int index) =>
        index >= 0 && index < linkButtons.Length && linkButtons[index] != null ? (RectTransform)linkButtons[index].transform : null;

    // The cost ("4") / LINKED label of a link button.
    public RectTransform GetLinkCostRect(int index) =>
        index >= 0 && index < linkCosts.Length && linkCosts[index] != null ? linkCosts[index].rectTransform : null;

    private void Awake()
    {
        group = GetComponent<CanvasGroup>();
        SetVisible(false, true);
    }

    private void Start()
    {
        if (turn == null) turn = FindAnyObjectByType<PlayerTurnController>();
        if (turn == null) return;

        chain = turn.Chain;
        chain.ChainChanged += Refresh;
        turn.PlanningEnded += Close;
        turn.PlanningStarted += Open;
        turn.ActionFilterChanged += RefreshExecute;
        if (chain.Momentum != null) chain.Momentum.MomentumChanged += HandleMomentumChanged;

        if (collapseButton != null) collapseButton.gameObject.SetActive(false);   // can't be closed by hand
        executeButton.onClick.AddListener(HandleExecuteClicked);
        foreach (TMP_Text cost in linkCosts)
        {
            if (cost == null) continue;
            Vector2 position = cost.rectTransform.anchoredPosition;
            if (Mathf.Approximately(position.y, -34f)) cost.rectTransform.anchoredPosition = new Vector2(position.x, CostY);
        }
        if (turn.IsPlanning) Open();
        for (int i = 0; i < SlotCount; i++)
        {
            slotCards[i].Tapped += HandleSlotCardTapped;
            slotCards[i].LongPressed += HandleSlotCardLongPressed;
            slotCards[i].DragStarted += HandleSlotCardDragStarted;
            slotCards[i].Dragged += HandleSlotCardDragged;
            slotCards[i].DragEnded += HandleSlotCardDragEnded;
        }
        for (int i = 0; i < linkButtons.Length; i++)
        {
            int linkIndex = i;
            linkButtons[i].onClick.AddListener(() => HandleLinkClicked(linkIndex));
            LongPressTrigger press = i < linkPresses.Length ? linkPresses[i] : null;
            if (press != null) press.LongPressed += () => ShowCompileDetails(linkIndex);
        }
    }

    private void OnDestroy()
    {
        if (chain != null)
        {
            chain.ChainChanged -= Refresh;
            if (chain.Momentum != null) chain.Momentum.MomentumChanged -= HandleMomentumChanged;
        }
        if (turn != null)
        {
            turn.PlanningEnded -= Close;
            turn.PlanningStarted -= Open;
            turn.ActionFilterChanged -= RefreshExecute;
        }
        foreach (CardView slotCard in slotCards)
        {
            if (slotCard == null) continue;
            slotCard.DragStarted -= HandleSlotCardDragStarted;
            slotCard.Dragged -= HandleSlotCardDragged;
            slotCard.DragEnded -= HandleSlotCardDragEnded;
        }
        if (dragGhost != null) Destroy(dragGhost.gameObject);   // lives on the root canvas, not under this view
    }

    public void Open()
    {
        if (isOpen || turn == null || !turn.IsPlanning || !turn.Allows(TurnAction.OpenChain)) return;
        isOpen = true;
        BuildPath();
        Refresh();
        SetVisible(true, false);
        OpenChanged?.Invoke(true);
    }

    public void RequestClose() { }

    public void Close()
    {
        EndChainDrag(false);
        if (!isOpen) return;
        isOpen = false;
        linkLanding.Clear();
        if (enemyHealthBar != null) enemyHealthBar.ShowPreviewLoss(0f);
        SetVisible(false, false);
        OpenChanged?.Invoke(false);
    }

    private void HandleExecuteClicked()
    {
        if (!turn.Allows(TurnAction.Execute)) return;
        Close();
        turn.ExecuteChain();
    }

    private void HandleMomentumChanged(int value, int delta) => Refresh();

    private void HandleSlotCardTapped(CardView view)
    {
        if (view.Card == null || turn.TryRemoveFromChain(view.Card)) return;

        view.Shake();
        if (turn.Deck.IsHandFull) FloatingTextSpawner.Toast($"Your hand is full ({turn.Deck.MaxHandSize} cards)");
    }

    private void HandleSlotCardLongPressed(CardView view)
    {
        CardDetailView details = FindAnyObjectByType<CardDetailView>();
        if (details != null && view.Card != null) details.Open(view.Card, false);
    }

    private void HandleSlotCardDragStarted(CardView view, PointerEventData eventData)
    {
        int index = view.Card != null ? chain.IndexOf(view.Card) : -1;
        if (dragGhost != null || index < 0 || !turn.IsPlanning || chain.IsLocked || !turn.Allows(TurnAction.RemoveCard, view.Card, index))
        {
            eventData.pointerDrag = null;   // only while planning, one card at a time
            return;
        }

        Canvas canvas = GetComponentInParent<Canvas>();
        Transform layer = canvas != null ? canvas.rootCanvas.transform : transform;
        dragSource = view;
        draggedCard = view.Card;
        dragGhost = Instantiate(view, view.transform.parent);
        dragGhost.name = "DraggedChainCard";
        dragGhost.transform.SetParent(layer, true);   // same size on screen, drawn over the hand panel (DISCARD)
        dragGhost.transform.SetAsLastSibling();
        dragGhost.IsDraggable = false;
        dragGhost.Group.alpha = 1f;
        dragGhost.Group.blocksRaycasts = false;      // the slot / pile under the finger receives OnDrop
        dragGhostScale = dragGhost.Rect.localScale;
        dragGhost.Rect.DOScale(dragGhostScale * 1.1f, 0.1f).SetUpdate(true).SetLink(dragGhost.gameObject);
        dragGrabOffset = ToWorld(eventData, out Vector3 finger) ? dragGhost.transform.position - finger : Vector3.zero;

        view.Group.alpha = 0f;                       // the slot looks empty while its card is away
        view.Group.blocksRaycasts = false;
    }

    private void HandleSlotCardDragged(CardView view, PointerEventData eventData)
    {
        if (view != dragSource || dragGhost == null || !ToWorld(eventData, out Vector3 finger)) return;
        dragGhost.transform.position = finger + dragGrabOffset;
    }

    // Runs after OnDrop (DiscardDropTarget / ChainDropTarget have already moved the card). Dropped over the hand
    // (and not on DISCARD, which has taken it already): the card goes back to the hand, like a tap on it.
    private void HandleSlotCardDragEnded(CardView view, PointerEventData eventData)
    {
        if (view != dragSource) return;
        CardInstance card = draggedCard;
        if (card == null || !chain.Contains(card) || !IsOverHand(eventData))
        {
            EndChainDrag(true);
            return;
        }
        EndChainDrag(false);   // the hand card flies from the chain on its own
        if (turn.TryRemoveFromChain(card)) return;
        view.Shake();
        if (turn.Deck.IsHandFull) FloatingTextSpawner.Toast($"Your hand is full ({turn.Deck.MaxHandSize} cards)");
    }

    private HandView handView;

    private bool IsOverHand(PointerEventData eventData)
    {
        if (handView == null) handView = FindAnyObjectByType<HandView>();
        return handView != null && RectTransformUtility.RectangleContainsScreenPoint((RectTransform)handView.transform,
                                                                                  eventData.position, eventData.pressEventCamera);
    }

    // The copy flies to the card's slot (still in the chain: put back, or swapped) or shrinks away (thrown on DISCARD),
    // then the slot card shows again. Safe to call twice (Refresh calls it when the card left the chain: its slot card
    // may be switched off, and then it gets no DragEnded).
    private void EndChainDrag(bool animate)
    {
        CardView ghost = dragGhost;
        CardView source = dragSource;
        int index = draggedCard != null && chain != null ? chain.IndexOf(draggedCard) : -1;
        dragGhost = null;
        dragSource = null;
        draggedCard = null;

        if (source != null)
        {
            source.Group.alpha = 1f;
            source.Group.blocksRaycasts = true;
        }
        if (ghost == null) return;

        ghost.Rect.DOKill();
        if (!animate)
        {
            Destroy(ghost.gameObject);
            return;
        }

        Sequence sequence = DOTween.Sequence().SetUpdate(true).SetLink(ghost.gameObject);
        if (index >= 0 && index < slotCards.Length)
        {
            // Back on the path: the slot card stays hidden until the copy lands on it.
            CardView landing = slotCards[index];
            landing.Group.alpha = 0f;
            sequence.Append(ghost.Rect.DOMove(landing.Rect.position, 0.14f).SetEase(Ease.OutCubic));
            sequence.Join(ghost.Rect.DOScale(dragGhostScale, 0.14f));
            sequence.OnComplete(() =>
            {
                if (landing != null && landing != dragSource) landing.Group.alpha = 1f;
                Destroy(ghost.gameObject);
            });
        }
        else
        {
            sequence.Append(ghost.Rect.DOScale(dragGhostScale * 0.5f, 0.15f).SetEase(Ease.InCubic));   // into the pile
            sequence.Join(ghost.Group.DOFade(0f, 0.15f));
            sequence.OnComplete(() => Destroy(ghost.gameObject));
        }
    }

    private bool ToWorld(PointerEventData eventData, out Vector3 world)
    {
        world = Vector3.zero;
        RectTransform space = dragGhost != null ? (RectTransform)dragGhost.transform.parent : (RectTransform)transform;
        return RectTransformUtility.ScreenPointToWorldPointInRectangle(space, eventData.position, eventData.pressEventCamera, out world);
    }

    private void HandleLinkClicked(int index)
    {
        if (index < linkPresses.Length && linkPresses[index] != null && linkPresses[index].ConsumeLongPress()) return;   // was a hold
        RectTransform link = GetLinkRect(index);
        bool wasLinked = chain.IsLinked(index);
        if (wasLinked) MomentumGainFxView.SetNextSource(link);   // unlink: the refunded stars fly back from the link
        if (turn.TryToggleLink(index))
        {
            if (!wasLinked && link != null)
            {
                // The icon turns "linked" on the bounce, once all the stars are in (Refresh shows it open until then).
                linkLanding[index] = Time.unscaledTime;
                Refresh();
                MomentumGainFxView.PlaySpend(link, chain.LinkCost, () =>
                {
                    linkLanding.Remove(index);
                    Refresh();
                    UITween.Bounce(link, 1.25f);
                });
            }
            return;
        }
        if (chain.GetLinkState(index) != ChainSystem.LinkState.Unaffordable) return;
        FloatingTextSpawner.Toast($"Compile needs {chain.LinkCost} Momentum");
        MomentumOrbView.FlashLackingInScene();
    }

    // Hold a link: details of the compile card it makes (or is part of, once linked).
    private void ShowCompileDetails(int index)
    {
        if (chain == null) return;
        CardDataSO compile = chain.IsLinked(index) ? chain.GetGroupCompile(index) : chain.FindMergedCompile(index);
        CardDetailView details = FindAnyObjectByType<CardDetailView>();
        if (compile != null && details != null)
        {
            details.OpenData(compile);
            CompileDetailsShown?.Invoke(index);
        }
    }

    // ---------- Path ----------

    private void BuildPath()
    {
        RectTransform root = (RectTransform)transform;
        PlayerController player = FindAnyObjectByType<PlayerController>();
        EnemyController enemy = FindAnyObjectByType<EnemyController>();
        Camera cam = Camera.main;

        pathStart = new Vector2(-560f, -60f);
        pathEnd = new Vector2(420f, 40f);
        if (cam != null && player != null) pathStart = WorldToLocal(root, cam, player.transform.position + playerSwordOffset);
        if (cam != null && enemy != null) pathEnd = WorldToLocal(root, cam, EnemyAimPoint(enemy));
        pathControl = (pathStart + pathEnd) * 0.5f + new Vector2(0f, arcHeight);

        for (int i = 0; i < SlotCount; i++)
        {
            float t = SlotT[i];
            slots[i].anchoredPosition = Bezier(t);
            Vector2 tangent = BezierTangent(t);
            float angle = Mathf.Atan2(tangent.y, tangent.x) * Mathf.Rad2Deg * cardTilt;
            slots[i].localRotation = Quaternion.Euler(0f, 0f, angle);
            slotAngles[i] = angle;
        }
        // Each link: centred between its two cards, tilted like them (their mean angle), as low as it can be without
        // covering them; "LINKED" just over it, also clear of the cards (it is wider than the button).
        for (int i = 0; i < linkButtons.Length; i++)
        {
            RectTransform link = (RectTransform)linkButtons[i].transform;
            Quaternion rotation = Quaternion.Euler(0f, 0f, (slotAngles[i] + slotAngles[i + 1]) * 0.5f);
            Vector2 middle = (slots[i].anchoredPosition + slots[i + 1].anchoredPosition) * 0.5f;
            Vector2 size = link.rect.size;
            float iconTop = CardTopUnder(middle, rotation, i, size.x * 0.5f);
            float lift = float.IsNegativeInfinity(iconTop) ? LinkLift : Mathf.Max(LinkLift, iconTop + size.y * 0.5f + LinkMargin);
            Quaternion tilted = rotation * Quaternion.Euler(0f, 0f, linkExtraTilt != null && i < linkExtraTilt.Length ? linkExtraTilt[i] : 0f);
            Vector2 offset = linkOffsets != null && i < linkOffsets.Length ? linkOffsets[i] : Vector2.zero;
            linkUp[i] = tilted * Vector2.up;
            linkHome[i] = middle + (Vector2)(rotation * Vector2.up) * lift + (Vector2)(tilted * offset);
            link.localRotation = tilted;
            link.anchoredPosition = linkHome[i];

            float labelHalf = linkCosts[i].GetPreferredValues("LINKED").x * 0.5f + LinkMargin;
            float labelTop = CardTopUnder(middle, rotation, i, labelHalf);
            float bottom = size.y * 0.5f + LinkMargin;
            if (!float.IsNegativeInfinity(labelTop)) bottom = Mathf.Max(bottom, labelTop + LinkMargin - lift);
            linkLabelY[i] = bottom;
        }

        reticle.rectTransform.anchoredPosition = pathEnd;

        // Dots along the curve (rebuilt each time: the fighters may have moved), under everything else of the path.
        RectTransform dotParent = dotsRoot != null ? dotsRoot : pathRoot;
        if (dotsRoot != null) dotsRoot.SetAsFirstSibling();
        foreach (Image dot in dots) Destroy(dot.gameObject);
        dots.Clear();
        dotT.Clear();
        float length = Vector2.Distance(pathStart, pathControl) + Vector2.Distance(pathControl, pathEnd);
        int count = Mathf.Max(2, Mathf.RoundToInt(length / dotSpacing));
        for (int i = 0; i <= count; i++)
        {
            float t = (float)i / count;
            Image dot = Instantiate(dotTemplate, dotParent);
            dot.gameObject.SetActive(true);
            dot.rectTransform.anchoredPosition = Bezier(t);
            if (dotsRoot == null) dot.transform.SetAsFirstSibling();   // scene built before the Dots layer existed
            dots.Add(dot);
            dotT.Add(t);
        }
    }

    // On the body: feet + (head - feet) x enemyBodyHeight, a little toward the player.
    private Vector3 EnemyAimPoint(EnemyController enemy)
    {
        Vector3 feet = enemy.transform.position;
        float height = enemy.TryGetHeadPoint(out Vector3 head) ? head.y - feet.y : enemyTargetOffset.y;
        return feet + new Vector3(enemyTargetOffset.x, height * enemyBodyHeight, 0f);
    }

    private Vector2 Bezier(float t)
    {
        float u = 1f - t;
        return u * u * pathStart + 2f * u * t * pathControl + t * t * pathEnd;
    }

    // Highest point of the top edges of cards index and index + 1 within [-halfWidth, halfWidth] of the frame placed at
    // origin with this rotation (the frame's own up); -infinity when neither card reaches into that width.
    private float CardTopUnder(Vector2 origin, Quaternion rotation, int index, float halfWidth)
    {
        Quaternion inverse = Quaternion.Inverse(rotation);
        float top = float.NegativeInfinity;
        for (int c = index; c <= index + 1; c++)
        {
            Vector2 half = slots[c].rect.size * 0.5f;
            for (int k = 0; k <= 12; k++)
            {
                Vector2 edge = new Vector2(Mathf.Lerp(-half.x, half.x, k / 12f), half.y);
                Vector2 point = inverse * ((Vector2)(slots[c].localRotation * edge) + slots[c].anchoredPosition - origin);
                if (Mathf.Abs(point.x) <= halfWidth && point.y > top) top = point.y;
            }
        }
        return top;
    }

    private Vector2 BezierTangent(float t) => 2f * (1f - t) * (pathControl - pathStart) + 2f * t * (pathEnd - pathControl);

    private static Vector2 WorldToLocal(RectTransform root, Camera cam, Vector3 world)
    {
        Vector2 screen = RectTransformUtility.WorldToScreenPoint(cam, world);
        RectTransformUtility.ScreenPointToLocalPointInRectangle(root, screen, null, out Vector2 local);
        return local;
    }

    // ---------- Content ----------

    private void Refresh()
    {
        if (!isOpen || chain == null) return;
        if (dragGhost != null && !chain.Contains(draggedCard)) EndChainDrag(true);

        int firstEmpty = chain.FirstEmptySlot;   // where a tap puts the next card
        for (int i = 0; i < SlotCount; i++)
        {
            bool isFilled = i < chain.Cards.Count && chain.Cards[i] != null;
            slotCards[i].gameObject.SetActive(isFilled);
            placeholders[i].gameObject.SetActive(!isFilled);

            if (isFilled)
            {
                slotCards[i].Show(chain.Cards[i]);
                slotCards[i].IsDraggable = turn.IsPlanning;
                chain.GetGroup(i, out int start, out int length);
                slotCards[i].SetHighlighted(length > 1);
                continue;
            }

            int cost = chain.GetSlotCost(i);
            bool isNext = i == firstEmpty;
            placeholders[i].sprite = cost >= 15 ? skin.slotLock15 : (cost > 0 ? skin.slotLock10 : skin.slotEmpty);
            placeholders[i].color = isNext ? Color.white : new Color(1f, 1f, 1f, 0.45f);
            placeholderTexts[i].text = cost > 0 ? $"{cost}" : (isNext ? "+" : "");
            placeholderTexts[i].color = cost > 0 ? skin.momentumLight : skin.torchLight;
            PixelBob bob = placeholders[i].GetComponent<PixelBob>();
            if (bob != null) bob.enabled = isNext;
        }

        for (int i = 0; i < linkButtons.Length; i++)
        {
            ChainSystem.LinkState state = chain.GetLinkState(i);
            linkStates[i] = state;
            bool isVisible = state == ChainSystem.LinkState.Available || state == ChainSystem.LinkState.Unaffordable || state == ChainSystem.LinkState.Linked;
            linkButtons[i].gameObject.SetActive(isVisible);
            if (!isVisible) continue;

            Image image = (Image)linkButtons[i].targetGraphic;
            if (state != ChainSystem.LinkState.Linked) linkLanding.Remove(i);
            bool isLanding = linkLanding.ContainsKey(i);   // compiled, but its stars are still flying in: still open
            bool isLinked = state == ChainSystem.LinkState.Linked && !isLanding;
            image.sprite = isLinked || skin.iconLinkOpen == null ? skin.iconLink : skin.iconLinkOpen;
            image.color = isLinked ? skin.momentumLight : (state == ChainSystem.LinkState.Unaffordable ? skin.stone : skin.momentum);
            linkCosts[i].text = isLinked ? "LINKED" : $"{chain.LinkCost}";
            linkCosts[i].color = state == ChainSystem.LinkState.Unaffordable ? skin.danger : skin.momentumLight;
            // The cost sits under the button; "LINKED" just over it, clear of the cards (the button is tilted with them).
            RectTransform costRect = linkCosts[i].rectTransform;
            float x = costRect.anchoredPosition.x;
            if (isLinked) UIFactory.Place(costRect, UIFactory.Center, new Vector2(0.5f, 0f), new Vector2(x, linkLabelY[i]), costRect.sizeDelta);
            else UIFactory.Place(costRect, UIFactory.Bottom, new Vector2(x, CostY), costRect.sizeDelta);
            costRect.localRotation = Quaternion.identity;
        }

        // Dots: lit up to the last card. Each stretch takes the colour of the card at its end:
        //   sword -> card 1 = card 1's colour, card 1 -> card 2 = card 2's colour ...
        int lastFilled = chain.LastFilledSlot;
        float litUntil = lastFilled >= 0 ? SlotT[lastFilled] : 0f;
        for (int i = 0; i < dots.Count; i++)
        {
            bool isLit = dotT[i] <= litUntil + 0.001f;
            dots[i].sprite = isLit && skin.dotLit != null ? skin.dotLit : (skin.dotDim != null ? skin.dotDim : dots[i].sprite);
            dots[i].color = isLit ? GetDotColor(GetSlotAhead(dotT[i])) : skin.stoneLight;
        }

        // Preview (enemy HP bar) + summary.
        int actionCount = chain.BuildActions().Count;
        if (enemyTurns == null) enemyTurns = FindAnyObjectByType<EnemyTurnManager>();
        EnemyShield shield = enemyTurns != null && enemyTurns.CurrentEnemy != null ? enemyTurns.CurrentEnemy.EnemyShield : null;
        int damage = chain.PreviewDamage(out _, shield != null && shield.IsUp);
        if (enemyHealthBar != null) enemyHealthBar.ShowPreviewLoss(damage);

        int momentumNow = chain.Momentum != null ? chain.Momentum.Current : 0;
        int momentumBefore = momentumNow + chain.GetSpentMomentum();
        summaryCardsText.text = actionCount == 1 ? "1 ACTION" : $"{actionCount} ACTIONS";
        summaryDamageText.text = damage > 0 ? $"-{damage} HP" : "0 HP";
        summaryMomentumText.text = $"{momentumBefore} > {momentumNow}";
        RefreshExecute();
    }

    private CanvasGroup executeGroup;

    private void RefreshExecute()
    {
        if (executeButton == null || turn == null) return;
        bool isAllowed = turn.Allows(TurnAction.Execute);
        executeButton.interactable = turn.IsPlanning && isAllowed;
        if (executeGroup == null) executeGroup = executeButton.GetComponent<CanvasGroup>();
        if (executeGroup == null && isAllowed) return;   // nothing blocked yet: leave the button as it is
        if (executeGroup == null) executeGroup = executeButton.gameObject.AddComponent<CanvasGroup>();
        executeGroup.alpha = isAllowed ? 1f : 0.35f;
    }

    // Links that can be compiled now: soft blink (normal <-> lit colour) and a small bob, real time.
    private void Update()
    {
        if (!isOpen || chain == null) return;
        float wave = Mathf.Sin(Time.unscaledTime * linkFloatSpeed * Mathf.PI * 2f);
        float blink = 0.5f + 0.5f * wave;     // brightest at the top of the float
        float bob = wave * linkFloatHeight;   // smooth (not snapped to art px)
        if (linkLanding.Count > 0)
            foreach (KeyValuePair<int, float> landing in linkLanding)
                if (Time.unscaledTime - landing.Value > LandingTimeout)
                {
                    linkLanding.Remove(landing.Key);   // no stars came (no gain FX): show it linked now
                    Refresh();
                    break;
                }
        for (int i = 0; i < linkButtons.Length; i++)
        {
            if (linkButtons[i] == null || !linkButtons[i].gameObject.activeSelf) continue;
            RectTransform rect = (RectTransform)linkButtons[i].transform;
            if (linkStates[i] != ChainSystem.LinkState.Available)
            {
                if (rect.anchoredPosition != linkHome[i]) rect.anchoredPosition = linkHome[i];
                continue;
            }
            ((Image)linkButtons[i].targetGraphic).color = Color.Lerp(skin.momentum, linkPeakColor, blink);
            rect.anchoredPosition = linkHome[i] + linkUp[i] * bob;
        }
    }

    // Index of the first slot at or after this point of the curve.
    private static int GetSlotAhead(float t)
    {
        for (int i = 0; i < SlotCount; i++)
        {
            if (t <= SlotT[i] + 0.001f) return i;
        }
        return SlotCount - 1;
    }

    private Color GetDotColor(int slotIndex)
    {
        if (slotIndex < 0 || slotIndex >= chain.Cards.Count || chain.Cards[slotIndex] == null) return skin.torch;
        Color.RGBToHSV(skin.GetTypeColor(chain.Cards[slotIndex].Data), out float hue, out float saturation, out float value);
        return Color.HSVToRGB(hue, saturation, Mathf.Clamp01(value * dotBrightness));
    }

    private void SetVisible(bool visible, bool instant)
    {
        if (group == null) group = GetComponent<CanvasGroup>();
        group.blocksRaycasts = visible;
        group.interactable = visible;
        group.DOKill();
        if (instant) group.alpha = visible ? 1f : 0f;
        else group.DOFade(visible ? 1f : 0f, 0.15f).SetUpdate(true).SetLink(gameObject);
    }

    // ---------- Default layout ----------

    // Root: stretched over the arena (zone B, above the hand panel).
    public void BuildDefaultLayout(CombatUISkinSO uiSkin, PlayerTurnController turnController, PixelHealthBarView enemyBar)
    {
        skin = uiSkin;
        turn = turnController;
        enemyHealthBar = enemyBar;
        UIFactory.DestroyChildren(transform);
        int s = skin.artScale;

        RectTransform root = (RectTransform)transform;
        UIFactory.Stretch(root);
        root.offsetMin = new Vector2(0f, 258f);   // above the hand panel

        // Dim = close on tap, and dropping a dragged card here puts it at the end of the chain.
        Image dim = UIFactory.CreateImage("Dim", transform, null, new Color(0f, 0f, 0f, 0.45f), true);
        UIFactory.Stretch(dim.rectTransform);
        dimButton = dim.gameObject.AddComponent<Button>();
        dimButton.transition = Selectable.Transition.None;
        dim.gameObject.AddComponent<ChainDropTarget>().Setup(turnController, -1);

        pathRoot = UIFactory.CreateRect("Path", transform);
        UIFactory.Place(pathRoot, UIFactory.Center, Vector2.zero, Vector2.zero);

        dotsRoot = UIFactory.CreateRect("Dots", pathRoot);   // first child = drawn first (under the cards)
        UIFactory.Place(dotsRoot, UIFactory.Center, Vector2.zero, Vector2.zero);
        dotTemplate = UIFactory.CreateImage("DotTemplate", dotsRoot, skin.dotDim, skin.stoneLight);
        dotTemplate.rectTransform.sizeDelta = UIFactory.ArtSize(skin, skin.dotDim, new Vector2(2, 2));
        dotTemplate.gameObject.SetActive(false);

        reticle = UIFactory.CreateImage("Reticle", pathRoot, skin.reticle, skin.reticle != null ? Color.white : Color.clear);
        reticle.rectTransform.sizeDelta = UIFactory.ArtSize(skin, skin.reticle, new Vector2(16, 16));
        reticle.gameObject.AddComponent<BlinkGraphic>();

        Vector2 miniCard = new Vector2(CardView.FacePixels.x, CardView.FacePixels.y) * s * 0.75f;   // 3 units per art px
        slots = new RectTransform[SlotCount];
        slotCards = new CardView[SlotCount];
        placeholders = new Image[SlotCount];
        placeholderTexts = new TMP_Text[SlotCount];
        for (int i = 0; i < SlotCount; i++)
        {
            slots[i] = UIFactory.CreateRect($"Slot{i + 1}", pathRoot);
            slots[i].sizeDelta = miniCard;
            slots[i].gameObject.AddComponent<ChainDropTarget>().Setup(turnController, i);

            // Raycast target: an empty slot catches the dropped card.
            placeholders[i] = UIFactory.CreateImage("Placeholder", slots[i], skin.slotEmpty, skin.slotEmpty != null ? Color.white : skin.stoneDark, true);
            UIFactory.Place(placeholders[i].rectTransform, UIFactory.Center, Vector2.zero, miniCard);
            placeholders[i].gameObject.AddComponent<PixelBob>();
            placeholderTexts[i] = UIFactory.CreateText("Text", placeholders[i].transform, skin, "+", skin.fontLarge, skin.torchLight);
            UIFactory.Stretch(placeholderTexts[i].rectTransform);

            GameObject cardObject = new GameObject("Card", typeof(RectTransform));
            cardObject.layer = LayerMask.NameToLayer("UI");
            cardObject.transform.SetParent(slots[i], false);
            UIFactory.RegisterUndo(cardObject);
            slotCards[i] = cardObject.AddComponent<CardView>();
            slotCards[i].BuildDefaultLayout(skin);
            slotCards[i].Rect.localScale = Vector3.one * 0.75f;
            cardObject.SetActive(false);

            TextMeshProUGUI number = UIFactory.CreateText("Number", slots[i], skin, (i + 1).ToString(), skin.fontSmall, skin.torchLight);
            UIFactory.Place(number.rectTransform, UIFactory.TopLeft, new Vector2(-18f, 18f), new Vector2(30f, 30f));
        }

        // Link buttons after the slots: drawn over the cards.
        linkButtons = new Button[SlotCount - 1];
        linkPresses = new LongPressTrigger[SlotCount - 1];
        linkCosts = new TMP_Text[SlotCount - 1];
        for (int i = 0; i < SlotCount - 1; i++)
        {
            linkButtons[i] = UIFactory.CreateButton($"Link{i + 1}", pathRoot, skin, skin.iconLink, null, null, 0f, skin.text, out _);
            ((RectTransform)linkButtons[i].transform).sizeDelta = UIFactory.ArtSize(skin, skin.iconLink, new Vector2(12, 12)) * 1.25f;
            linkPresses[i] = linkButtons[i].gameObject.AddComponent<LongPressTrigger>();
            linkCosts[i] = UIFactory.CreateText("Cost", linkButtons[i].transform, skin, "4", skin.fontSmall, skin.momentumLight);
            UIFactory.Place(linkCosts[i].rectTransform, UIFactory.Bottom, new Vector2(0f, CostY), new Vector2(120f, 30f));
            linkButtons[i].gameObject.SetActive(false);
        }

        // Action bar (bottom of the arena): collapse · summary · EXECUTE
        RectTransform bar = UIFactory.CreateRect("ActionBar", transform);
        UIFactory.Place(bar, UIFactory.Bottom, new Vector2(0f, 16f), new Vector2(1200f, 92f));

        collapseButton = UIFactory.CreateButton("Collapse", bar, skin, skin.btnStone, skin.btnStonePressed, null, 0f, skin.text, out _);
        UIFactory.Place((RectTransform)collapseButton.transform, UIFactory.Left, Vector2.zero, new Vector2(92f, 88f));
        Image chevron = UIFactory.CreateImage("Icon", collapseButton.transform, skin.iconChevronDown);
        UIFactory.Place(chevron.rectTransform, UIFactory.Center, Vector2.zero, UIFactory.ArtSize(skin, skin.iconChevronDown, new Vector2(12, 12)));

        // Summary: 3 columns sized for the Galmuri7 text at 32 (4 units per font px): "3 ACTIONS" 164, "-130 HP" 124, "37 > 37" 120.
        Image summary = UIFactory.CreateImage("Summary", bar, skin.panelDark, skin.panelDark != null ? Color.white : new Color(0f, 0f, 0f, 0.7f));
        UIFactory.Place(summary.rectTransform, UIFactory.Left, new Vector2(112f, 0f), new Vector2(780f, 88f));
        summaryCardsText = CreateSummaryColumn(summary.transform, skin.iconSword, 24f, 230f, skin.text);
        summaryDamageText = CreateSummaryColumn(summary.transform, skin.iconSkullRed, 300f, 220f, skin.dangerLight);
        summaryMomentumText = CreateSummaryColumn(summary.transform, skin.iconStar, 540f, 226f, skin.momentumLight);

        executeButton = UIFactory.CreateButton("Execute", bar, skin, skin.btnTorch, skin.btnTorchPressed, null, 0f, skin.text, out _);
        UIFactory.Place((RectTransform)executeButton.transform, UIFactory.Right, Vector2.zero, new Vector2(290f, 88f));
        Image sword = UIFactory.CreateImage("Sword", executeButton.transform, skin.iconSwordGold);
        UIFactory.Place(sword.rectTransform, UIFactory.Left, new Vector2(24f, 0f), UIFactory.ArtSize(skin, skin.iconSwordGold, new Vector2(12, 12)));
        TextMeshProUGUI executeLabel = UIFactory.CreateText("Label", executeButton.transform, skin, "EXECUTE", skin.fontMedium, skin.torchLight);
        UIFactory.Place(executeLabel.rectTransform, UIFactory.Right, new Vector2(-20f, 0f), new Vector2(200f, 60f));
    }

    // Icon (36 units) + text, both centred on the bar's middle line. The text never spills into the next column.
    private TMP_Text CreateSummaryColumn(Transform parent, Sprite icon, float x, float width, Color color)
    {
        Image image = UIFactory.CreateImage("Icon", parent, icon);
        UIFactory.Place(image.rectTransform, UIFactory.Left, new Vector2(x, 0f), UIFactory.ArtSize(skin, icon, new Vector2(12, 12)) * 0.75f);
        TextMeshProUGUI text = UIFactory.CreateText("Text", parent, skin, "", skin.fontMedium, color, TextAlignmentOptions.Left);
        UIFactory.Place(text.rectTransform, UIFactory.Left, new Vector2(x + 46f, 0f), new Vector2(width - 46f, 60f));
        text.textWrappingMode = TextWrappingModes.NoWrap;
        text.overflowMode = TextOverflowModes.Ellipsis;
        return text;
    }
}
