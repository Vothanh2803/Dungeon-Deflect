using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

[RequireComponent(typeof(CanvasGroup))]
public class StageSelectView : MonoBehaviour
{
    private const float CardWidth = 620f;
    private const float CardHeight = 700f;
    private const float CardGap = 80f;
    private const float RouteGap = 104f;
    private const float MaxCardScale = 0.85f;
    private const float MinCardScale = 0.4f;
    private const float FitMargin = 28f;
    private const float ChipRise = 40f;

    private class Card
    {
        public StageDataSO stage;
        public RectTransform root;
        public GameObject ring;
        public TMP_Text number;
        public TMP_Text title;
        public TMP_Text status;   // NEW / CLEARED / LOCKED under the route
        public Image preview;
        public GameObject bigLock;
        public readonly List<Image> nodes = new List<Image>();
    }

    [SerializeField] private CombatUISkinSO skin;
    [SerializeField] private StageDataSO[] stages = new StageDataSO[0];
    [Tooltip("Scene loaded by START (it runs StageSession.Selected).")]
    [SerializeField] private string combatScene = "CombatDemo";

    [Header("Parts (Build Default Layout fills these)")]
    [SerializeField] private RectTransform cardsRoot;
    [SerializeField] private Button backButton;
    [SerializeField] private Button startButton;
    [SerializeField] private TMP_Text startLabel;
    [SerializeField] private TMP_Text selectedText;

    private readonly List<Card> cards = new List<Card>();
    private CanvasGroup group;
    private int selected = -1;
    private bool isOpen;

    public bool IsOpen => isOpen;
    public CombatUISkinSO Skin => skin;   // MainMenuView: the blue PLAY button
    private Sprite StartSprite => skin.btnBlue != null ? skin.btnBlue : skin.btnTorch;
    private Sprite StartPressedSprite => skin.btnBluePressed != null ? skin.btnBluePressed : skin.btnTorchPressed;
    private Color StartTextColor => skin.btnBlue != null ? skin.buttonTextBlue : skin.buttonTextTorch;
    public event Action Closed;   // BACK: the main menu shows its buttons again

    private void Awake()
    {
        group = GetComponent<CanvasGroup>();
        SetVisible(false);
    }

    private void Start()
    {
        ApplyBlueBanner();
        ApplyBlueSword();
        if (backButton != null) backButton.onClick.AddListener(Close);
        if (startButton != null) startButton.onClick.AddListener(StartSelected);
        if (cards.Count == 0) BuildCards();   // Open() may have built them already (menu opened on the stage select)
    }

    private void ApplyBlueBanner()
    {
        if (skin == null || skin.panelBannerBlue == null) return;
        Transform banner = transform.Find("Banner");
        if (banner == null) return;
        Image image = banner.GetComponent<Image>();
        if (image != null) UIFactory.SetSprite(image, skin.panelBannerBlue);
        TMP_Text title = banner.GetComponentInChildren<TMP_Text>(true);
        if (title != null) title.color = skin.buttonTextBlue;
    }

    private void ApplyBlueSword()
    {
        if (skin == null || skin.iconSwordBlue == null || startButton == null) return;
        Transform sword = startButton.transform.Find("Sword");
        Image image = sword != null ? sword.GetComponent<Image>() : null;
        if (image != null) image.sprite = skin.iconSwordBlue;
    }

    public void Open()
    {
        if (cards.Count == 0) BuildCards();
        isOpen = true;
        SetVisible(true);
        Refresh();
        Select(FindDefaultSelection());
        FitCards();
    }

    public void Close()
    {
        if (!isOpen) return;
        isOpen = false;
        SetVisible(false);
        Closed?.Invoke();
    }

    private void SetVisible(bool visible)
    {
        if (group == null) group = GetComponent<CanvasGroup>();
        group.alpha = visible ? 1f : 0f;
        group.blocksRaycasts = visible;
        group.interactable = visible;
    }

    // ---------- Selection ----------

    private int FindDefaultSelection()
    {
        string wanted = StageSession.OpenStageSelectOn;
        StageSession.OpenStageSelectOn = null;
        for (int i = 0; i < cards.Count; i++)
            if (!string.IsNullOrEmpty(wanted) && cards[i].stage.StageId == wanted) return i;
        for (int i = 0; i < cards.Count; i++)   // first open stage not cleared yet
            if (StageProgress.IsUnlocked(cards[i].stage) && !StageProgress.IsCleared(cards[i].stage.StageId)) return i;
        return cards.Count > 0 ? 0 : -1;
    }

    private void HandleCardClicked(int index) => Select(index);   // START plays it

    private void Select(int index)
    {
        selected = index;
        for (int i = 0; i < cards.Count; i++) cards[i].ring.SetActive(i == index);

        bool playable = IsPlayable(index);
        if (startButton != null)
        {
            startButton.interactable = playable;
            Image image = startButton.targetGraphic as Image;
            if (skin != null && playable) UIFactory.SetButtonSprites(startButton, StartSprite, StartPressedSprite);
            else if (image != null && skin != null) UIFactory.SetSprite(image, skin.btnDisabled);
        }
        if (startLabel != null && skin != null) startLabel.color = playable ? StartTextColor : skin.textDim;
        if (selectedText != null) selectedText.text = index >= 0 ? $"Selected: {cards[index].stage.DisplayName}" : "";
    }

    private bool IsPlayable(int index) => index >= 0 && index < cards.Count && StageProgress.IsUnlocked(cards[index].stage);

    private void StartSelected()
    {
        if (!IsPlayable(selected)) return;
        StageSession.Selected = cards[selected].stage;
        if (SceneController.Instance != null) SceneController.Instance.ChangeScene(combatScene);
        else SceneManager.LoadScene(combatScene);
    }

    // ---------- States (lock, badge, cleared route) ----------

    private void Refresh()
    {
        foreach (Card card in cards)
        {
            bool locked = !StageProgress.IsUnlocked(card.stage);
            bool cleared = StageProgress.IsCleared(card.stage.StageId);

            card.bigLock.SetActive(locked);
            if (card.preview != null) card.preview.color = locked ? new Color(0.3f, 0.3f, 0.32f, 1f) : Color.white;
            card.title.color = locked ? skin.stoneLight : skin.text;
            card.number.color = locked ? skin.textDim : skin.torchLight;
            foreach (Image node in card.nodes) UIFactory.SetSprite(node, cleared ? skin.nodeDone : skin.nodeFuture);

            card.status.text = locked ? "LOCKED" : cleared ? "CLEARED" : "NEW";
            card.status.color = locked ? skin.stoneLight : cleared ? skin.heal : skin.momentumLight;
        }
    }

    // ---------- Fit (phone / PC) ----------

    private void OnRectTransformDimensionsChange()
    {
        if (isOpen) FitCards();
    }

    private void FitCards()
    {
        if (cardsRoot == null) return;
        RectTransform root = (RectTransform)transform;
        float top = root.rect.yMax;
        float bottom = root.rect.yMin;
        RectTransform banner = transform.Find("Banner") as RectTransform;
        if (banner != null) top = Mathf.Min(top, LocalY(banner, false));
        if (selectedText != null) bottom = Mathf.Max(bottom, LocalY(selectedText.rectTransform, true));

        float bandTop = top - FitMargin;
        float bandBottom = bottom + FitMargin;
        float scale = (bandTop - bandBottom) / (CardHeight + ChipRise);
        float rowWidth = cards.Count * CardWidth + Mathf.Max(0, cards.Count - 1) * CardGap;
        if (rowWidth > 0f) scale = Mathf.Min(scale, (root.rect.width - 2f * FitMargin) / rowWidth);
        scale = Mathf.Clamp(scale, MinCardScale, MaxCardScale);
        cardsRoot.localScale = new Vector3(scale, scale, 1f);
        // The block (chip + card) is centred in the band; the card itself sits ChipRise/2 lower.
        float centerY = (bandTop + bandBottom) * 0.5f - ChipRise * scale * 0.5f;
        cardsRoot.anchoredPosition = new Vector2(cardsRoot.anchoredPosition.x, Mathf.Round(centerY));
    }

    // Top (or bottom) edge of a rect in this view's local space.
    private float LocalY(RectTransform rect, bool isTop)
    {
        Vector3[] corners = new Vector3[4];
        rect.GetWorldCorners(corners);
        float a = transform.InverseTransformPoint(corners[0]).y;
        float b = transform.InverseTransformPoint(corners[1]).y;
        return isTop ? Mathf.Max(a, b) : Mathf.Min(a, b);
    }

    // ---------- Cards (runtime) ----------

    private void BuildCards()
    {
        if (cardsRoot == null || skin == null) return;
        UIFactory.DestroyChildren(cardsRoot);
        cards.Clear();

        List<StageDataSO> list = new List<StageDataSO>();
        foreach (StageDataSO stage in stages) if (stage != null) list.Add(stage);
        float total = list.Count * CardWidth + (list.Count - 1) * CardGap;
        for (int i = 0; i < list.Count; i++)
        {
            float x = -total * 0.5f + CardWidth * 0.5f + i * (CardWidth + CardGap);
            cards.Add(BuildCard(list[i], i, x));
        }
    }

    private Card BuildCard(StageDataSO stage, int index, float x)
    {
        int scale = skin.artScale;
        Card card = new Card { stage = stage };

        Image panel = UIFactory.CreateImage($"Stage_{stage.StageId}", cardsRoot, skin.panelStone, true);
        card.root = panel.rectTransform;
        UIFactory.Place(card.root, UIFactory.Center, UIFactory.Center, new Vector2(x, 0f), new Vector2(CardWidth, CardHeight));
        Button button = panel.gameObject.AddComponent<Button>();
        button.transition = Selectable.Transition.None;
        Navigation navigation = button.navigation;
        navigation.mode = Navigation.Mode.None;
        button.navigation = navigation;
        button.onClick.AddListener(() => HandleCardClicked(index));

        // Gold selection ring, 2 art px outside the panel.
        RectTransform ring = UIFactory.CreateRect("SelectRing", card.root);
        UIFactory.Stretch(ring, -2 * scale);
        float t = 2 * scale;
        foreach ((Vector2 min, Vector2 max, Vector2 offMin, Vector2 offMax) in new[]
                 {
                     (new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, -t), Vector2.zero),
                     (new Vector2(0f, 0f), new Vector2(1f, 0f), Vector2.zero, new Vector2(0f, t)),
                     (new Vector2(0f, 0f), new Vector2(0f, 1f), Vector2.zero, new Vector2(t, 0f)),
                     (new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(-t, 0f), Vector2.zero),
                 })
        {
            Image side = UIFactory.CreateImage("Side", ring, null, skin.torchLight);
            side.rectTransform.anchorMin = min;
            side.rectTransform.anchorMax = max;
            side.rectTransform.offsetMin = offMin;
            side.rectTransform.offsetMax = offMax;
        }
        card.ring = ring.gameObject;

        Image chip = UIFactory.CreateImage("Chip", card.root, skin.panelDark);
        UIFactory.Place(chip.rectTransform, UIFactory.Top, UIFactory.Center, Vector2.zero, new Vector2(80f, 80f));
        card.number = UIFactory.CreateText("Number", chip.transform, skin, stage.NumberLabel, skin.fontLarge, skin.torchLight);
        UIFactory.Stretch(card.number.rectTransform);
        card.title = UIFactory.CreateText("Name", card.root, skin, stage.DisplayName, skin.fontLarge, skin.text, TextAlignmentOptions.Center);
        UIFactory.Place(card.title.rectTransform, UIFactory.Top, UIFactory.Center, new Vector2(0f, -86f), new Vector2(CardWidth - 64f, 60f));
        card.title.textWrappingMode = TextWrappingModes.NoWrap;

        // Picture well: the stage background x3, rows 10-100 and columns 11-193 (2 art px frame of the dark panel).
        Image well = UIFactory.CreateImage("Well", card.root, skin.panelDark);
        UIFactory.Place(well.rectTransform, UIFactory.TopLeft, new Vector2(32f, -148f), new Vector2(CardWidth - 64f, 280f));
        RectTransform mask = UIFactory.CreateRect("Mask", well.transform);
        UIFactory.Stretch(mask, 5f);
        mask.gameObject.AddComponent<RectMask2D>();
        if (stage.Preview != null)
        {
            card.preview = UIFactory.CreateImage("Preview", mask, stage.Preview);
            Vector2 size = stage.Preview.rect.size * 3f;
            UIFactory.Place(card.preview.rectTransform, UIFactory.TopLeft, new Vector2(-33f, 30f), size);
        }
        Image bigLock = UIFactory.CreateImage("Lock", well.transform, skin.iconLock);
        UIFactory.Place(bigLock.rectTransform, UIFactory.Center, Vector2.zero, UIFactory.ArtSize(skin, skin.iconLock, new Vector2(12, 12)) * 2.5f);
        card.bigLock = bigLock.gameObject;

        // Route: one node per fight, icon by kind.
        int count = Mathf.Max(1, stage.Count);
        float routeX0 = CardWidth * 0.5f - RouteGap * (count - 1) * 0.5f;
        for (int i = 0; i < count - 1; i++)
        {
            Image line = UIFactory.CreateImage("Line", card.root, skin.nodeLine, skin.stone);
            UIFactory.Place(line.rectTransform, UIFactory.TopLeft, UIFactory.Left,
                            new Vector2(routeX0 + i * RouteGap + 28f, -480f), new Vector2(RouteGap - 56f, 2 * scale));
        }
        for (int i = 0; i < count; i++)
        {
            Image node = UIFactory.CreateImage("Node", card.root, skin.nodeFuture);
            UIFactory.Place(node.rectTransform, UIFactory.TopLeft, UIFactory.Center, new Vector2(routeX0 + i * RouteGap, -480f),
                            UIFactory.ArtSize(skin, skin.nodeFuture, new Vector2(14, 14)));
            card.nodes.Add(node);
            StageDataSO.Encounter encounter = stage.Get(i);
            Sprite icon = encounter == null ? skin.iconSword : encounter.Kind switch
            {
                StageProgressView.RoundKind.Boss => skin.iconSkullCrown,
                StageProgressView.RoundKind.MiniBoss => skin.iconSkull,
                StageProgressView.RoundKind.Unknown => skin.iconQuestion,
                _ => skin.iconSword,
            };
            Image iconImage = UIFactory.CreateImage("Icon", node.transform, icon);
            UIFactory.Place(iconImage.rectTransform, UIFactory.Center, Vector2.zero, UIFactory.ArtSize(skin, icon, new Vector2(12, 12)) * 0.75f);
        }

        // State in big letters under the route.
        card.status = UIFactory.CreateText("Status", card.root, skin, "", skin.fontLarge, skin.text);
        UIFactory.Place(card.status.rectTransform, UIFactory.Top, UIFactory.Center, new Vector2(0f, -590f), new Vector2(CardWidth - 40f, 64f));
        card.status.textWrappingMode = TextWrappingModes.NoWrap;
        return card;
    }

    // ---------- Default layout (editor) ----------

    public void BuildDefaultLayout(CombatUISkinSO uiSkin, StageDataSO[] stageList, string sceneToPlay)
    {
        skin = uiSkin;
        stages = stageList ?? new StageDataSO[0];
        combatScene = sceneToPlay;
        UIFactory.DestroyChildren(transform);
        RectTransform root = (RectTransform)transform;
        UIFactory.Stretch(root);

        Image dim = UIFactory.CreateImage("Dim", transform, null, new Color(0.07f, 0.07f, 0.07f, 0.45f), true);
        UIFactory.Stretch(dim.rectTransform);

        Image banner = UIFactory.CreateImage("Banner", transform, skin.panelBannerBlue != null ? skin.panelBannerBlue : skin.panelBanner);
        UIFactory.Place(banner.rectTransform, UIFactory.Top, UIFactory.Center, new Vector2(0f, -96f), new Vector2(640f, 112f));
        TMP_Text title = UIFactory.CreateText("Title", banner.transform, skin, "SELECT STAGE", skin.fontLarge,
                                              skin.panelBannerBlue != null ? skin.buttonTextBlue : skin.buttonTextTorch);
        UIFactory.Stretch(title.rectTransform);

        cardsRoot = UIFactory.CreateRect("Cards", transform);
        UIFactory.Place(cardsRoot, UIFactory.Center, new Vector2(0f, -10f), new Vector2(1600f, CardHeight));

        backButton = UIFactory.CreateButton("BackButton", transform, skin, skin.btnStone, skin.btnStonePressed, "BACK", skin.fontMedium, skin.text, out _);
        UIFactory.Place((RectTransform)backButton.transform, UIFactory.BottomLeft, UIFactory.Center, new Vector2(220f, 104f), new Vector2(300f, 88f));

        startButton = UIFactory.CreateButton("StartButton", transform, skin, StartSprite, StartPressedSprite, null, 0f, skin.text, out _);
        UIFactory.Place((RectTransform)startButton.transform, UIFactory.BottomRight, UIFactory.Center, new Vector2(-240f, 104f), new Vector2(340f, 96f));
        Image sword = UIFactory.CreateImage("Sword", startButton.transform, skin.iconSwordBlue != null ? skin.iconSwordBlue : skin.iconSwordGold);
        UIFactory.Place(sword.rectTransform, UIFactory.Center, new Vector2(-92f, 2f), UIFactory.ArtSize(skin, skin.iconSwordGold, new Vector2(12, 12)));
        startLabel = UIFactory.CreateText("Label", startButton.transform, skin, "START", skin.fontLarge, StartTextColor);
        UIFactory.Place(startLabel.rectTransform, UIFactory.Center, new Vector2(28f, 0f), new Vector2(220f, 80f));

        selectedText = UIFactory.CreateText("Selected", transform, skin, "", skin.fontSmall, skin.textDim);
        UIFactory.Place(selectedText.rectTransform, UIFactory.Bottom, UIFactory.Center, new Vector2(0f, 104f), new Vector2(700f, 40f));
    }
}
