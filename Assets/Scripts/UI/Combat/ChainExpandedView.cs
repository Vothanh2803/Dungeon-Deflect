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
    [Tooltip("Extra offset of one link button, canvas units, in its own tilted frame: x right, y up (0 = the common rule).")]
    [SerializeField] private Vector2[] linkNudge = { Vector2.zero, Vector2.zero, Vector2.zero, Vector2.zero };
    [Tooltip("Extra tilt of one link button, degrees, added to the mean angle of its two cards (+ = counter-clockwise).")]
    [SerializeField] private float[] linkNudgeTilt = { 0f, 0f, 0f, 0f };
    [Tooltip("Every link button: its bottom this far above the middle of its two cards' top edges (canvas units, 4 = 1 art "
             + "px; minus = lower, into the gap between the cards).")]
    [SerializeField] private float linkHeight = -12f;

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
    private readonly float[] slotAngles = new float[SlotCount];
    private readonly Dictionary<int, float> linkLanding = new Dictionary<int, float>();   // compiled, stars still flying
    private readonly ChainSystem.LinkState[] linkStates = new ChainSystem.LinkState[SlotCount - 1];
    private readonly Vector2[] linkShown = new Vector2[SlotCount - 1];   // where the button is drawn (slides to linkHome)
    private readonly float[] linkAngle = new float[SlotCount - 1];
    private readonly float[] linkShownAngle = new float[SlotCount - 1];
    private bool snapLinks;
    private const float LinkSlideSpeed = 12f;   // the button slides to a new centre (a compile next to it): ~0.25 s
    private const float ChargeStep = 3f;        // each Momentum star that lands pulls the two cards 1 art px together

    // Compiled groups: one bigger card (4 units per art px, the slot cards are 3) in the middle of its slots, the
    // "LINKED" badge on its top (tap = un-compile); hold the card for its details. Made at runtime under the path.
    private const int MaxGroups = 2;
    private const float GroupCardScale = 1f;
    private const float MergeTime = 0.2f;
    private RectTransform[] groupRoots;
    private CardView[] groupCards;
    private Button[] groupBadges;
    private readonly int[] groupStart = new int[MaxGroups];
    private readonly int[] groupLength = new int[MaxGroups];
    private int shownGroups;
    private readonly int[] slotGroup = new int[SlotCount];                            // group drawn over the slot, -1 = none
    private readonly HashSet<int> revealPending = new HashSet<int>();                 // group starts hidden by their merge FX
    private readonly HashSet<int> splitting = new HashSet<int>();                     // slots whose cards fly back (hidden)
    private readonly Dictionary<int, int> linkCharge = new Dictionary<int, int>();    // landing link -> stars landed
    private readonly HashSet<CardView> chargedViews = new HashSet<CardView>();
    private TMP_Text[] slotNumbers;
    private Image[] slotCostIcons;

    private struct Pose
    {
        public Vector2 position;
        public float angle;
        public Vector2 half;
    }

    private CardView dragGhost;        // the copy under the finger (on the root canvas, over the hand panel)
    private CardView dragSource;       // its slot card, hidden meanwhile
    private CardInstance draggedCard;
    private Vector3 dragGrabOffset;    // world offset between the finger and the card, kept while dragging
    private Vector3 dragGhostScale;    // the copy's scale on the root canvas = the slot card's size on screen

    public bool IsOpen => isOpen;

    // The tutorial's first turn: no compile buttons at all (compiling is taught on turn 2).
    public bool AreLinksHidden
    {
        get => areLinksHidden;
        set
        {
            if (areLinksHidden == value) return;
            areLinksHidden = value;
            Refresh();
        }
    }
    private bool areLinksHidden;
    public event System.Action<bool> OpenChanged;   // opened (true) / closed (false): ChainBarView hides meanwhile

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
            // Holding the compile icon no longer shows details (hold the compiled card): no hold layer on it.
            LongPressTrigger press = i < linkPresses.Length ? linkPresses[i] : null;
            if (press != null) press.enabled = false;
        }
        BuildRuntimeParts();
        if (isOpen) Refresh();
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
        snapLinks = true;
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
        linkCharge.Clear();
        revealPending.Clear();
        splitting.Clear();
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

    // A link button only compiles (a compiled group's LINKED badge un-compiles). The Momentum stars fly into it one by
    // one, each pulling the two cards a little closer; when the last is in, the cards merge into the compile card.
    private void HandleLinkClicked(int index)
    {
        if (linkLanding.ContainsKey(index)) return;   // its stars are still flying in
        RectTransform link = GetLinkRect(index);
        if (turn.TryToggleLink(index))
        {
            linkLanding[index] = Time.unscaledTime;
            linkCharge[index] = 0;
            Refresh();
            bool flies = link != null && MomentumGainFxView.PlaySpend(link, chain.LinkCost, () => FinishMerge(index), landed =>
            {
                if (!linkLanding.ContainsKey(index)) return;
                linkCharge[index] = landed;
                Refresh();
            });
            if (!flies) FinishMerge(index);
            return;
        }
        if (chain.GetLinkState(index) != ChainSystem.LinkState.Unaffordable) return;
        FloatingTextSpawner.Toast($"Compile needs {chain.LinkCost} Momentum");
        MomentumOrbView.FlashLackingInScene();
    }

    // ---------- Compiled groups ----------

    private void BuildRuntimeParts()
    {
        if (groupRoots != null || pathRoot == null || skin == null) return;
        int s = skin.artScale;
        int linkSibling = linkButtons.Length > 0 && linkButtons[0] != null ? linkButtons[0].transform.GetSiblingIndex() : pathRoot.childCount;
        Vector2 cardSize = new Vector2(CardView.FacePixels.x, CardView.FacePixels.y) * s * GroupCardScale;
        Vector2 badgeSize = UIFactory.ArtSize(skin, skin.iconLink, new Vector2(12, 12)) * 1.25f;
        groupRoots = new RectTransform[MaxGroups];
        groupCards = new CardView[MaxGroups];
        groupBadges = new Button[MaxGroups];
        for (int g = 0; g < MaxGroups; g++)
        {
            int index = g;
            RectTransform root = UIFactory.CreateRect($"Compiled{g + 1}", pathRoot);
            root.sizeDelta = cardSize;
            root.SetSiblingIndex(linkSibling + g);   // over the slots, under the link buttons
            groupRoots[g] = root;

            GameObject cardObject = new GameObject("Card", typeof(RectTransform));
            cardObject.layer = gameObject.layer;
            cardObject.transform.SetParent(root, false);
            CardView view = cardObject.AddComponent<CardView>();
            view.BuildDefaultLayout(skin);
            view.Rect.localScale = Vector3.one * GroupCardScale;
            view.IsDraggable = false;
            view.LongPressed += _ => ShowGroupDetails(index);
            view.Tapped += tapped => tapped.Shake();
            groupCards[g] = view;

            Button badge = UIFactory.CreateButton("Linked", root, skin, skin.iconLink, null, null, 0f, skin.text, out _);
            UIFactory.Place((RectTransform)badge.transform, UIFactory.Center, Vector2.zero, badgeSize);
            ((Image)badge.targetGraphic).color = skin.momentumLight;
            badge.onClick.AddListener(() => HandleBadgeClicked(index));
            TMP_Text label = UIFactory.CreateText("Text", badge.transform, skin, "LINKED", skin.fontSmall, skin.momentumLight);
            UIFactory.Place(label.rectTransform, UIFactory.Top, new Vector2(0.5f, 0f), new Vector2(0f, LinkMargin), new Vector2(160f, 30f));
            label.raycastTarget = false;
            groupBadges[g] = badge;
            root.gameObject.SetActive(false);
        }

        slotNumbers = new TMP_Text[SlotCount];
        slotCostIcons = new Image[SlotCount];
        Vector2 starSize = UIFactory.ArtSize(skin, skin.iconStar, new Vector2(12, 12)) * 0.75f;   // 3 units per art px
        for (int i = 0; i < SlotCount; i++)
        {
            Transform number = slots[i].Find("Number");
            slotNumbers[i] = number != null ? number.GetComponent<TMP_Text>() : null;
            if (placeholders[i] == null || skin.iconStar == null) continue;
            // A locked slot's price ("10", "15"): the Momentum star under the number.
            Image star = UIFactory.CreateImage("Momentum", placeholders[i].transform, skin.iconStar, Color.white);
            star.raycastTarget = false;
            UIFactory.Place(star.rectTransform, UIFactory.Center, new Vector2(0f, -30f), starSize);
            star.gameObject.SetActive(false);
            slotCostIcons[i] = star;
        }
    }

    private void ShowGroupDetails(int g)
    {
        if (g >= shownGroups) return;
        CardDataSO compile = chain.FindCompileFor(groupStart[g], groupLength[g]);
        CardDetailView details = FindAnyObjectByType<CardDetailView>();
        if (compile != null && details != null) details.OpenData(compile);
    }

    // Groups as drawn: runs of linked cards, a link still landing (its stars flying) counts as not linked yet.
    private void ComputeGroups()
    {
        shownGroups = 0;
        for (int i = 0; i < SlotCount; i++) slotGroup[i] = -1;
        int count = Mathf.Min(SlotCount, chain.Cards.Count);
        for (int i = 0; i < count; i++)
        {
            if (chain.Cards[i] == null || (i > 0 && IsDrawnLinked(i - 1))) continue;
            int length = 1;
            while (i + length < count && IsDrawnLinked(i + length - 1)) length++;
            if (length < 2 || shownGroups >= MaxGroups || chain.FindCompileFor(i, length) == null) continue;
            groupStart[shownGroups] = i;
            groupLength[shownGroups] = length;
            for (int k = i; k < i + length; k++) slotGroup[k] = shownGroups;
            shownGroups++;
        }
    }

    private bool IsDrawnLinked(int link) => chain.IsLinked(link) && !linkLanding.ContainsKey(link);

    private int FindGroup(int start)
    {
        for (int g = 0; g < shownGroups; g++) if (groupStart[g] == start) return g;
        return -1;
    }

    private void GetUnit(int slot, out int start, out int length)
    {
        int g = slot >= 0 && slot < SlotCount ? slotGroup[slot] : -1;
        start = g >= 0 ? groupStart[g] : slot;
        length = g >= 0 ? groupLength[g] : 1;
    }

    private CardView GetUnitView(int slot)
    {
        int g = slot >= 0 && slot < SlotCount ? slotGroup[slot] : -1;
        return g >= 0 ? groupCards[g] : (slot >= 0 && slot < SlotCount ? slotCards[slot] : null);
    }

    private Pose SlotPose(int i) => new Pose { position = slots[i].anchoredPosition, angle = slotAngles[i], half = slots[i].rect.size * 0.5f };

    // A group: on the curve at the mean of its slots, tilted like a card there, bigger.
    private Pose GroupPose(int start, int length)
    {
        float t = 0f;
        for (int k = start; k < start + length; k++) t += SlotT[k];
        t /= length;
        Vector2 tangent = BezierTangent(t);
        Vector2 size = new Vector2(CardView.FacePixels.x, CardView.FacePixels.y) * skin.artScale * GroupCardScale;
        return new Pose { position = Bezier(t), angle = Mathf.Atan2(tangent.y, tangent.x) * Mathf.Rad2Deg * cardTilt, half = size * 0.5f };
    }

    private Pose UnitPose(int slot)
    {
        GetUnit(slot, out int start, out int length);
        return length > 1 ? GroupPose(start, length) : SlotPose(slot);
    }

    // The stars landed: the two units' copies fly together, flash, and the compile card pops out in the middle.
    private void FinishMerge(int link)
    {
        if (!linkLanding.ContainsKey(link)) return;   // undone meanwhile (a card taken out)
        var ghosts = new List<CardView>();
        AddGhost(GetUnitView(link), ghosts);
        AddGhost(GetUnitView(link + 1), ghosts);
        GetUnit(link, out int start, out _);
        GetUnit(link + 1, out int rightStart, out int rightLength);
        int length = rightStart + rightLength - start;
        linkLanding.Remove(link);
        linkCharge.Remove(link);
        revealPending.Add(start);
        Refresh();
        if (!isOpen)
        {
            foreach (CardView ghost in ghosts) Destroy(ghost.gameObject);
            revealPending.Remove(start);
            return;
        }

        Pose target = GroupPose(start, length);
        Vector3 targetWorld = pathRoot.TransformPoint(target.position);
        Sequence sequence = DOTween.Sequence().SetUpdate(true).SetLink(gameObject);
        foreach (CardView ghost in ghosts)
        {
            Glow(ghost, true);
            sequence.Insert(0f, ghost.Rect.DOMove(targetWorld, MergeTime).SetEase(Ease.InCubic));
            sequence.Insert(0f, ghost.Rect.DORotate(new Vector3(0f, 0f, pathRoot.eulerAngles.z + target.angle), MergeTime).SetEase(Ease.InCubic));
        }
        sequence.InsertCallback(MergeTime, () =>
        {
            DestroyGhosts(ghosts);
            Reveal(start);
            SpawnBurst(targetWorld);
        });
        sequence.OnKill(() => DestroyGhosts(ghosts));
    }

    // White, then purple, then the card with a fading white layer and a small hop; the badge pops last.
    private void Reveal(int start)
    {
        revealPending.Remove(start);
        Refresh();
        int g = FindGroup(start);
        if (g < 0) return;
        CardView card = groupCards[g];
        Transform badge = groupBadges[g].transform;
        card.Rect.DOKill();
        badge.DOKill();
        badge.localScale = Vector3.zero;
        card.Rect.anchoredPosition = new Vector2(0f, 12f);
        card.SetFlash(Color.white);
        Sequence sequence = DOTween.Sequence().SetUpdate(true).SetLink(card.gameObject);
        sequence.InsertCallback(0.066f, () => card.SetFlash(skin.momentumLight));
        sequence.Insert(0.133f, DOVirtual.Float(0.8f, 0f, 0.15f, alpha => card.SetFlash(new Color(1f, 1f, 1f, alpha))));
        sequence.Insert(0.133f, card.Rect.DOAnchorPosY(0f, 0.18f).SetEase(Ease.OutQuad));
        sequence.InsertCallback(0.2f, () =>
        {
            badge.localScale = Vector3.one;
            UITween.Bounce(badge, 1.25f);
        });
        sequence.OnKill(() =>
        {
            if (card != null) card.SetFlash(Color.clear);
            if (badge != null) badge.localScale = Vector3.one;
        });
    }

    // Tap LINKED: the compile card cracks and its cards fly back to their slots; the Momentum flies back to the orb.
    private void HandleBadgeClicked(int g)
    {
        if (g >= shownGroups || turn == null || !turn.IsPlanning || chain.IsLocked) return;
        int start = groupStart[g];
        int length = groupLength[g];
        CardView source = groupCards[g];
        if (!turn.Allows(TurnAction.ToggleLink, null, start + length - 2))
        {
            source.Shake();
            return;
        }
        RectTransform badge = (RectTransform)groupBadges[g].transform;
        CardView ghost = MakeGhost(source);
        for (int s = start; s < start + length; s++) splitting.Add(s);
        bool isSplit = false;
        for (int link = start + length - 2; link >= start; link--)
        {
            if (!chain.IsLinked(link)) continue;
            MomentumGainFxView.SetNextSource(badge);   // the refund flies from the badge
            isSplit |= turn.TryToggleLink(link);
        }
        if (!isSplit)
        {
            for (int s = start; s < start + length; s++) splitting.Remove(s);
            Destroy(ghost.gameObject);
            return;
        }
        Refresh();

        Sequence sequence = DOTween.Sequence().SetUpdate(true).SetLink(gameObject);
        sequence.Append(ghost.Rect.DOShakeAnchorPos(0.1f, new Vector2(8f, 0f), 20, 0f, true, true));
        sequence.AppendCallback(() => ghost.SetFlash(Color.white));
        sequence.AppendInterval(0.066f);
        sequence.AppendCallback(() => ghost.SetFlash(skin.momentumLight));
        sequence.AppendInterval(0.066f);
        sequence.AppendCallback(() =>
        {
            Vector3 from = ghost.Rect.position;
            Quaternion fromRotation = ghost.Rect.rotation;
            SpawnChips(from);
            Destroy(ghost.gameObject);
            for (int s = start; s < start + length; s++) FlyBack(s, from, fromRotation);
        });
        sequence.OnKill(() =>
        {
            if (ghost != null) Destroy(ghost.gameObject);
        });
    }

    private void FlyBack(int slot, Vector3 from, Quaternion fromRotation)
    {
        CardView landing = slotCards[slot];
        if (landing == null || !landing.gameObject.activeInHierarchy)
        {
            splitting.Remove(slot);
            return;
        }
        CardView fly = MakeGhost(landing);
        fly.Rect.position = from;
        fly.Rect.rotation = fromRotation;
        Glow(fly, true);
        Sequence sequence = DOTween.Sequence().SetUpdate(true).SetLink(fly.gameObject);
        sequence.Append(fly.Rect.DOMove(landing.Rect.position, 0.3f).SetEase(Ease.OutQuad));
        sequence.Join(fly.Rect.DORotateQuaternion(landing.Rect.rotation, 0.3f).SetEase(Ease.OutQuad));
        sequence.InsertCallback(0.2f, () => Glow(fly, false));
        sequence.OnComplete(() =>
        {
            splitting.Remove(slot);
            if (landing != null) landing.Group.alpha = 1f;
        });
        sequence.OnKill(() =>
        {
            splitting.Remove(slot);
            if (landing != null) landing.Group.alpha = 1f;
            if (fly != null) Destroy(fly.gameObject);
        });
    }

    // A copy of a card on the path, drawn over everything, that ignores the pointer.
    private CardView MakeGhost(CardView view)
    {
        CardView ghost = Instantiate(view, view.transform.parent);
        ghost.name = "CompileFx";
        ghost.transform.SetParent(pathRoot, true);
        ghost.transform.SetAsLastSibling();
        ghost.IsDraggable = false;
        ghost.Group.alpha = 1f;
        ghost.Group.blocksRaycasts = false;
        ghost.SetFlash(Color.clear);
        return ghost;
    }

    private void AddGhost(CardView view, List<CardView> ghosts)
    {
        if (view != null && view.gameObject.activeInHierarchy) ghosts.Add(MakeGhost(view));
    }

    private static void DestroyGhosts(List<CardView> ghosts)
    {
        foreach (CardView ghost in ghosts) if (ghost != null) Destroy(ghost.gameObject);
        ghosts.Clear();
    }

    // Momentum stars bursting out of a new compile card.
    private void SpawnBurst(Vector3 world)
    {
        if (skin.iconStar == null) return;
        Vector2 big = UIFactory.ArtSize(skin, skin.iconStar, new Vector2(12, 12)) * 0.75f;
        for (int k = 0; k < 12; k++)
        {
            Image star = UIFactory.CreateImage("CompileStar", pathRoot, skin.iconStar, Color.white);
            star.raycastTarget = false;
            UIFactory.Place(star.rectTransform, UIFactory.Center, Vector2.zero, k % 3 == 0 ? big : big * 0.67f);
            star.rectTransform.position = world;
            Vector2 start = star.rectTransform.anchoredPosition;
            float angle = (k * 30f + Random.Range(-10f, 10f)) * Mathf.Deg2Rad;
            Vector2 end = start + new Vector2(Mathf.Cos(angle) * 1.25f, Mathf.Sin(angle)) * Random.Range(110f, 190f);
            Sequence sequence = DOTween.Sequence().SetUpdate(true).SetLink(star.gameObject);
            sequence.Append(star.rectTransform.DOAnchorPos(end, 0.45f).SetEase(Ease.OutCubic));
            sequence.Insert(0.25f, star.DOFade(0f, 0.2f));
            sequence.OnComplete(() => Destroy(star.gameObject));
        }
    }

    // Small flat chips off a cracked compile card.
    private void SpawnChips(Vector3 world)
    {
        for (int k = 0; k < 10; k++)
        {
            Image chip = UIFactory.CreateImage("CompileChip", pathRoot, null, k % 3 == 0 ? Color.white : skin.momentumLight);
            chip.raycastTarget = false;
            UIFactory.Place(chip.rectTransform, UIFactory.Center, Vector2.zero, Vector2.one * skin.artScale * 2f);
            chip.rectTransform.position = world;
            Vector2 start = chip.rectTransform.anchoredPosition;
            float angle = Random.Range(0f, Mathf.PI * 2f);
            Vector2 end = start + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * Random.Range(60f, 140f);
            Sequence sequence = DOTween.Sequence().SetUpdate(true).SetLink(chip.gameObject);
            sequence.Append(chip.rectTransform.DOAnchorPos(end, 0.3f).SetEase(Ease.OutQuad));
            sequence.Insert(0.15f, chip.DOFade(0f, 0.15f));
            sequence.OnComplete(() => Destroy(chip.gameObject));
        }
    }

    // Stars landed on a compile still flying in: its two units lean toward each other (and glow from the 2nd star).
    private void ApplyCharge(CardView view, int slotStart, int slotLength)
    {
        if (view == null) return;
        int charge = 0;
        float side = 0f;
        if (linkCharge.TryGetValue(slotStart + slotLength - 1, out int right) && right > 0) { charge = right; side = 1f; }
        else if (linkCharge.TryGetValue(slotStart - 1, out int left) && left > 0) { charge = left; side = -1f; }
        if (charge > 0)
        {
            view.Rect.anchoredPosition = new Vector2(side * charge * ChargeStep, 0f);
            Glow(view, charge >= 2);
            chargedViews.Add(view);
        }
        else if (chargedViews.Remove(view))
        {
            view.Rect.anchoredPosition = Vector2.zero;
            Glow(view, false);
        }
    }

    // The card's selection border in Momentum purple (card_select_momentum; the orange one tinted when it is missing).
    private void Glow(CardView view, bool on)
    {
        if (skin.cardSelectMomentum != null) view.SetHighlighted(on, skin.cardSelectMomentum, Color.white);
        else view.SetHighlighted(on, skin.momentumLight);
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

    // Each link: centred between its two units (cards or compiled groups), tilted like them (their mean angle), as low
    // as it can be without covering them. A link next to a new compile card gets a new centre (the button slides there).
    private void PlaceLink(int i)
    {
        RectTransform link = (RectTransform)linkButtons[i].transform;
        Pose a = UnitPose(i);
        Pose b = UnitPose(i + 1);
        float mean = (a.angle + b.angle) * 0.5f;
        Quaternion rotation = Quaternion.Euler(0f, 0f, mean);
        // The same rule for every link (it follows the slope of the curve): the middle of the two cards' top edges,
        // then the button's half height + the margin + linkHeight above it.
        Vector2 topA = a.position + (Vector2)(Quaternion.Euler(0f, 0f, a.angle) * Vector2.up) * a.half.y;
        Vector2 topB = b.position + (Vector2)(Quaternion.Euler(0f, 0f, b.angle) * Vector2.up) * b.half.y;
        Vector2 middle = (topA + topB) * 0.5f;
        Vector2 size = link.rect.size;
        float lift = size.y * 0.5f + LinkMargin + linkHeight;
        float extra = linkNudgeTilt != null && i < linkNudgeTilt.Length ? linkNudgeTilt[i] : 0f;
        Quaternion tilted = rotation * Quaternion.Euler(0f, 0f, extra);
        Vector2 offset = linkNudge != null && i < linkNudge.Length ? linkNudge[i] : Vector2.zero;
        linkUp[i] = tilted * Vector2.up;
        linkHome[i] = middle + (Vector2)(rotation * Vector2.up) * lift + (Vector2)(tilted * offset);
        linkAngle[i] = mean + extra;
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
        // The dragged card left the chain, or moved to another slot (dropped on an empty slot: its old slot card is
        // switched off below and never gets DragEnded): the copy lands now.
        if (dragGhost != null && (!chain.Contains(draggedCard) || chain.IndexOf(draggedCard) != System.Array.IndexOf(slotCards, dragSource)))
            EndChainDrag(true);

        BuildRuntimeParts();
        ComputeGroups();
        int firstEmpty = chain.FirstEmptySlot;   // where a tap puts the next card
        for (int i = 0; i < SlotCount; i++)
        {
            bool isFilled = i < chain.Cards.Count && chain.Cards[i] != null;
            bool isGrouped = slotGroup[i] >= 0;   // drawn as part of a compile card
            slotCards[i].gameObject.SetActive(isFilled && !isGrouped);
            placeholders[i].gameObject.SetActive(!isFilled);
            if (slotNumbers != null && slotNumbers[i] != null) slotNumbers[i].gameObject.SetActive(!isGrouped);

            if (isFilled)
            {
                if (isGrouped) continue;
                slotCards[i].Show(chain.Cards[i]);
                slotCards[i].IsDraggable = turn.IsPlanning;
                ApplyCharge(slotCards[i], i, 1);
                if (splitting.Contains(i)) slotCards[i].Group.alpha = 0f;   // its copy is flying back here
                continue;
            }

            int cost = chain.GetSlotCost(i);
            bool isNext = i == firstEmpty;
            placeholders[i].sprite = cost >= 15 ? skin.slotLock15 : (cost > 0 ? skin.slotLock10 : skin.slotEmpty);
            placeholders[i].color = isNext ? Color.white : new Color(1f, 1f, 1f, 0.45f);
            placeholderTexts[i].text = cost > 0 ? $"{cost}" : (isNext ? "+" : "");
            placeholderTexts[i].color = cost > 0 ? skin.momentumLight : skin.torchLight;
            placeholderTexts[i].rectTransform.anchoredPosition = new Vector2(0f, cost > 0 && slotCostIcons != null && slotCostIcons[i] != null ? 14f : 0f);
            if (slotCostIcons != null && slotCostIcons[i] != null)
            {
                slotCostIcons[i].gameObject.SetActive(cost > 0);
                slotCostIcons[i].color = placeholders[i].color;
            }
            PixelBob bob = placeholders[i].GetComponent<PixelBob>();
            if (bob != null) bob.enabled = isNext;
        }

        // Compile cards: in the middle of their slots, LINKED on top (clear of a 3-card compile's crown).
        for (int g = 0; groupRoots != null && g < MaxGroups; g++)
        {
            bool isShown = g < shownGroups;
            groupRoots[g].gameObject.SetActive(isShown);
            if (!isShown) continue;
            int start = groupStart[g];
            int length = groupLength[g];
            Pose pose = GroupPose(start, length);
            groupRoots[g].anchoredPosition = pose.position;
            groupRoots[g].localRotation = Quaternion.Euler(0f, 0f, pose.angle);
            CardDataSO compile = chain.FindCompileFor(start, length);
            groupCards[g].Show(compile);
            bool isHidden = revealPending.Contains(start);
            groupCards[g].Group.alpha = isHidden ? 0f : 1f;
            groupCards[g].Group.blocksRaycasts = !isHidden;
            groupBadges[g].gameObject.SetActive(!isHidden);
            RectTransform badge = (RectTransform)groupBadges[g].transform;
            float top = pose.half.y + (CombatUISkinSO.IsCompile3(compile) ? 3f * skin.artScale : 0f);
            badge.anchoredPosition = new Vector2(0f, top + LinkMargin + badge.rect.height * 0.5f);
            ApplyCharge(groupCards[g], start, length);
        }

        // Link buttons: only links that can be compiled (or whose stars are flying in); a compiled one is the badge.
        for (int i = 0; i < linkButtons.Length; i++)
        {
            ChainSystem.LinkState state = chain.GetLinkState(i);
            linkStates[i] = state;
            if (state != ChainSystem.LinkState.Linked)
            {
                linkLanding.Remove(i);
                linkCharge.Remove(i);
            }
            bool isLanding = linkLanding.ContainsKey(i);   // compiled, its stars still flying in: still open
            bool isVisible = !areLinksHidden
                             && (state == ChainSystem.LinkState.Available || state == ChainSystem.LinkState.Unaffordable || isLanding);
            RectTransform link = (RectTransform)linkButtons[i].transform;
            bool wasVisible = linkButtons[i].gameObject.activeSelf;
            linkButtons[i].gameObject.SetActive(isVisible);
            if (!isVisible) continue;

            PlaceLink(i);
            if (!wasVisible || snapLinks)
            {
                linkShown[i] = linkHome[i];
                linkShownAngle[i] = linkAngle[i];
                link.anchoredPosition = linkHome[i];
                link.localRotation = Quaternion.Euler(0f, 0f, linkAngle[i]);
                if (!wasVisible && !snapLinks) UITween.Bounce(link, 1.2f);   // back after an un-compile / a new pair
            }
            Image image = (Image)linkButtons[i].targetGraphic;
            image.sprite = skin.iconLinkOpen != null ? skin.iconLinkOpen : skin.iconLink;
            image.color = isLanding ? skin.momentumLight : (state == ChainSystem.LinkState.Unaffordable ? skin.stone : skin.momentum);
            linkCosts[i].text = isLanding ? "" : $"{chain.LinkCost}";
            linkCosts[i].color = state == ChainSystem.LinkState.Unaffordable ? skin.danger : skin.momentumLight;
            RectTransform costRect = linkCosts[i].rectTransform;
            UIFactory.Place(costRect, UIFactory.Bottom, new Vector2(costRect.anchoredPosition.x, CostY), costRect.sizeDelta);
            costRect.localRotation = Quaternion.identity;
        }
        snapLinks = false;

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
                    FinishMerge(landing.Key);   // the stars never landed: merge now
                    break;
                }
        float slide = 1f - Mathf.Exp(-Time.unscaledDeltaTime * LinkSlideSpeed);
        for (int i = 0; i < linkButtons.Length; i++)
        {
            if (linkButtons[i] == null || !linkButtons[i].gameObject.activeSelf) continue;
            RectTransform rect = (RectTransform)linkButtons[i].transform;
            linkShown[i] = Vector2.Lerp(linkShown[i], linkHome[i], slide);
            linkShownAngle[i] = Mathf.LerpAngle(linkShownAngle[i], linkAngle[i], slide);
            rect.localRotation = Quaternion.Euler(0f, 0f, linkShownAngle[i]);
            if (linkStates[i] != ChainSystem.LinkState.Available || linkLanding.ContainsKey(i))
            {
                rect.anchoredPosition = linkShown[i];
                continue;
            }
            ((Image)linkButtons[i].targetGraphic).color = Color.Lerp(skin.momentum, linkPeakColor, blink);
            rect.anchoredPosition = linkShown[i] + linkUp[i] * bob;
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
