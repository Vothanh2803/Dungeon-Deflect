using System.Collections.Generic;
using DG.Tweening;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

// Card details (C5): dark overlay, big card on the left, info on the right, ADD TO CHAIN / BACK / CLOSE.
// Opened by holding a card (or right click), or by holding a compile link in the chain (OpenData).
// Compile cards never sit in the hand, so the panel shows them as small cards:
//   base card    -> "COMPILES INTO": its compile cards, with the recipe and the link cost
//   compile card -> "MADE FROM": the cards to link
// Tap a small card to read it; BACK returns to the previous card. Tap outside the panel closes it.
[RequireComponent(typeof(CanvasGroup))]
public class CardDetailView : MonoBehaviour
{
    private const int RelatedSlots = 3;
    private const float RelatedStep = 150f;

    private struct Entry
    {
        public CardInstance instance;   // null = a card that is not in the hand (compile, recipe part)
        public CardDataSO data;
        public bool canAdd;
    }

    [SerializeField] private CombatUISkinSO skin;
    [SerializeField] private PlayerTurnController turn;

    [Header("Parts (Build Default Layout fills these)")]
    [SerializeField] private Button backgroundButton;
    [SerializeField] private CardView bigCard;
    [SerializeField] private TMP_Text titleText;
    [SerializeField] private TMP_Text typeText;
    [SerializeField] private TMP_Text bodyText;
    [SerializeField] private TMP_Text relatedLabel;
    [SerializeField] private CardView[] relatedCards = new CardView[RelatedSlots];
    [SerializeField] private TMP_Text[] relatedCaptions = new TMP_Text[RelatedSlots];
    private float captionFontSize = -1f;   // first size seen, the base TextFit shrinks from
    [SerializeField] private Button addButton;
    [SerializeField] private Button backButton;
    [SerializeField] private Button closeButton;

    private readonly Stack<Entry> history = new Stack<Entry>();
    private readonly List<CardDataSO> related = new List<CardDataSO>();
    private CanvasGroup group;
    private Entry current;
    private float bodyFontSize;   // normal size of the description (from the scene)
    private Vector2 relatedLabelBase;   // scene positions of the related section, before ShowBody pushes it down
    private Vector2[] relatedCellBase;
    private bool isOpen;

    public bool IsOpen => isOpen;

    // A card's details were opened (instance: a hand / chain card, null for card data such as a compile card).
    public event System.Action<CardInstance, CardDataSO> Opened;

    private void Awake()
    {
        group = GetComponent<CanvasGroup>();
        SetVisible(false, true);
    }

    private void Start()
    {
        if (turn == null) turn = FindAnyObjectByType<PlayerTurnController>();
        backgroundButton.onClick.AddListener(Close);
        closeButton.onClick.AddListener(Close);
        addButton.onClick.AddListener(HandleAddClicked);
        if (backButton != null) backButton.onClick.AddListener(HandleBackClicked);
        foreach (CardView card in relatedCards)
        {
            if (card == null) continue;
            card.Tapped += HandleRelatedCardTapped;
            card.LongPressed += HandleRelatedCardTapped;
        }
        if (turn != null) turn.PlanningEnded += Close;
    }

    private void OnDestroy()
    {
        if (turn != null) turn.PlanningEnded -= Close;
    }

    // A card of the hand (canAdd: ADD TO CHAIN shown) or of the chain.
    public void Open(CardInstance cardInstance, bool canAdd)
    {
        if (cardInstance == null) return;
        history.Clear();
        ShowEntry(new Entry { instance = cardInstance, data = cardInstance.Data, canAdd = canAdd });
        OpenPanel();
        Opened?.Invoke(cardInstance, cardInstance.Data);
    }

    // Any card data, e.g. a compile card (no ADD TO CHAIN).
    public void OpenData(CardDataSO data)
    {
        if (data == null) return;
        history.Clear();
        ShowEntry(new Entry { data = data });
        OpenPanel();
        Opened?.Invoke(null, data);
    }

    public void Close()
    {
        if (!isOpen) return;
        isOpen = false;
        history.Clear();
        current = default;
        SetVisible(false, false);
    }

    // ---------- Navigation ----------

    private void HandleRelatedCardTapped(CardView view)
    {
        if (!isOpen || view.Data == null || view.Data == current.data) return;
        history.Push(current);
        ShowEntry(new Entry { data = view.Data });
        PopBigCard();
    }

    private void HandleBackClicked()
    {
        if (history.Count == 0) return;
        ShowEntry(history.Pop());
        PopBigCard();
    }

    private void HandleAddClicked()
    {
        if (current.instance == null || turn == null) return;
        if (turn.TryAddToChain(current.instance))
        {
            Close();
            return;
        }
        string message = turn.GetAddFailMessage();
        if (message != null) FloatingTextSpawner.Toast(message);
    }

    // ---------- Content ----------

    private void OpenPanel()
    {
        isOpen = true;
        SetVisible(true, false);
        PopBigCard();
    }

    private void PopBigCard()
    {
        bigCard.Rect.DOKill();
        bigCard.Rect.localScale = Vector3.one * 1.6f;
        bigCard.Rect.DOScale(2f, 0.15f).SetEase(Ease.OutBack).SetUpdate(true).SetLink(bigCard.gameObject);
    }

    private void ShowEntry(Entry entry)
    {
        current = entry;
        CardDataSO data = entry.data;

        if (entry.instance != null) bigCard.Show(entry.instance);
        else bigCard.Show(data);
        titleText.text = data.DisplayName;
        typeText.text = CombatUISkinSO.GetTypeName(data);
        typeText.color = skin.GetTypeColor(data);
        ShowBody(data.Description);
        ShowRelatedCards(data);

        bool canAdd = entry.canAdd && entry.instance != null && turn != null && turn.IsPlanning;
        addButton.gameObject.SetActive(canAdd && history.Count == 0);
        if (addButton.gameObject.activeSelf) addButton.interactable = turn.Chain.CanAdd(entry.instance);
        if (backButton != null) backButton.gameObject.SetActive(history.Count > 0);
    }

    // Long descriptions (Immovable) don't fit the text box at the normal size and would run into the related cards:
    // use the small size for them.
    private void ShowBody(string description)
    {
        if (bodyFontSize <= 0f) bodyFontSize = bodyText.fontSize;   // size from the scene
        bodyText.fontSize = bodyFontSize;
        bodyText.text = description;

        RectTransform box = bodyText.rectTransform;
        float height = bodyText.GetPreferredValues(description, box.rect.width, 0f).y;
        if (height > box.rect.height && skin != null)
        {
            bodyText.fontSize = Mathf.Min(bodyFontSize, skin.fontSmall);
            height = bodyText.GetPreferredValues(description, box.rect.width, 0f).y;
        }
        PushRelatedDown(Mathf.Max(0f, height - box.rect.height));
    }

    // Still too long at the small size (Loop and its curse list): move the related section down so the text doesn't
    // run over "THIS CARD DOESN'T COMPILE". Offsets start from the scene positions, so hand-placed layouts are kept.
    private void PushRelatedDown(float overflow)
    {
        if (relatedLabel == null) return;
        if (relatedCellBase == null)
        {
            relatedLabelBase = relatedLabel.rectTransform.anchoredPosition;
            relatedCellBase = new Vector2[relatedCards.Length];
            for (int i = 0; i < relatedCards.Length; i++)
                if (relatedCards[i] != null) relatedCellBase[i] = ((RectTransform)relatedCards[i].Rect.parent).anchoredPosition;
        }

        Vector2 shift = new Vector2(0f, -Mathf.Ceil(overflow));
        relatedLabel.rectTransform.anchoredPosition = relatedLabelBase + shift;
        for (int i = 0; i < relatedCards.Length; i++)
            if (relatedCards[i] != null) ((RectTransform)relatedCards[i].Rect.parent).anchoredPosition = relatedCellBase[i] + shift;
    }

    private void ShowRelatedCards(CardDataSO data)
    {
        related.Clear();
        if (relatedLabel == null) return;   // scene built before this section existed: run tool 3 again
        CardDatabaseSO database = turn != null && turn.Deck != null ? turn.Deck.Database : null;
        int linkCost = turn != null && turn.Chain != null ? turn.Chain.LinkCost : 4;

        if (database == null) relatedLabel.text = "";
        else if (data.IsCompile)
        {
            // The base cards of the recipe (1, 2, 3...).
            foreach (int number in data.Components)
            {
                CardDataSO part = FindBaseCard(database, data.CardType, number);
                if (part != null) related.Add(part);
            }
            relatedLabel.text = $"MADE FROM  ·  LINK COST {(data.Components.Length - 1) * linkCost}★";
        }
        else if (data.CanCompile)
        {
            foreach (CardDataSO other in database.Cards)
            {
                if (other == null || !other.IsCompile || other.CardType != data.CardType) continue;
                if (System.Array.IndexOf(other.Components, data.BaseNumber) >= 0) related.Add(other);
            }
            relatedLabel.text = related.Count > 0 ? "COMPILES INTO" : "";
        }
        else relatedLabel.text = "THIS CARD DOESN'T COMPILE";

        for (int i = 0; i < relatedCards.Length; i++)
        {
            if (relatedCards[i] == null) continue;
            bool isUsed = i < related.Count;
            relatedCards[i].gameObject.SetActive(isUsed);
            if (relatedCaptions[i] != null) relatedCaptions[i].gameObject.SetActive(isUsed && !data.IsCompile);
            if (!isUsed) continue;

            CardDataSO card = related[i];
            relatedCards[i].Show(card);
            if (relatedCaptions[i] != null && !data.IsCompile)
            {
                TMP_Text caption = relatedCaptions[i];
                if (captionFontSize <= 0f) captionFontSize = caption.fontSize;   // size from the scene
                caption.text = $"{GetRecipeText(database, card, data)} · {(card.Components.Length - 1) * linkCost}★";
                TextFit.FitOneLine(caption, captionFontSize, caption.rectTransform.rect.width);
            }
        }
    }

    // "1+2" for Attack / Defense. Buff numbers mean nothing to the player: "+ MENDING" (the other card of the recipe).
    private static string GetRecipeText(CardDatabaseSO database, CardDataSO compile, CardDataSO shown)
    {
        if (compile.CardType != CardType.Buff) return string.Join("+", compile.Components);
        List<string> others = new List<string>();
        foreach (int number in compile.Components)
        {
            if (number == shown.BaseNumber) continue;
            CardDataSO part = FindBaseCard(database, compile.CardType, number);
            if (part != null) others.Add(part.DisplayName.ToUpperInvariant());
        }
        return "+ " + string.Join(" + ", others);
    }

    private static CardDataSO FindBaseCard(CardDatabaseSO database, CardType type, int number)
    {
        foreach (CardDataSO card in database.Cards)
            if (card != null && !card.IsCompile && card.CardType == type && card.BaseNumber == number) return card;
        return null;
    }

    private void SetVisible(bool visible, bool instant)
    {
        if (group == null) group = GetComponent<CanvasGroup>();
        group.blocksRaycasts = visible;
        group.interactable = visible;
        group.DOKill();
        if (instant) group.alpha = visible ? 1f : 0f;
        else group.DOFade(visible ? 1f : 0f, 0.12f).SetUpdate(true).SetLink(gameObject);
    }

    // ---------- Default layout ----------

    public void BuildDefaultLayout(CombatUISkinSO uiSkin, PlayerTurnController turnController)
    {
        skin = uiSkin;
        turn = turnController;
        UIFactory.DestroyChildren(transform);
        UIFactory.Stretch((RectTransform)transform);

        Image background = UIFactory.CreateImage("Background", transform, null, new Color(0f, 0f, 0f, 0.9372549f), true);
        UIFactory.Stretch(background.rectTransform);
        backgroundButton = background.gameObject.AddComponent<Button>();
        backgroundButton.transition = Selectable.Transition.None;

        bigCard = CreateCard("BigCard", transform);
        UIFactory.Place(bigCard.Rect, UIFactory.Center, new Vector2(-340f, 30f), bigCard.Rect.sizeDelta);
        bigCard.Rect.pivot = new Vector2(0.5f, 0.5f);
        bigCard.Rect.localScale = Vector3.one * 2f;

        // Info panel 760 x 680: title, type, text, related cards, buttons.
        Image panel = UIFactory.CreateImage("Info", transform, skin.panelStone, skin.panelStone != null ? Color.white : new Color(0.1f, 0.1f, 0.15f, 0.95f), true);
        UIFactory.Place(panel.rectTransform, UIFactory.Center, new Vector2(300f, 30f), new Vector2(760f, 680f));
        panel.rectTransform.pivot = new Vector2(0.5f, 0.5f);

        titleText = UIFactory.CreateText("Title", panel.transform, skin, "Card", skin.fontLarge, skin.text, TextAlignmentOptions.TopLeft);
        UIFactory.Place(titleText.rectTransform, UIFactory.TopLeft, new Vector2(36f, -28f), new Vector2(690f, 66f));
        typeText = UIFactory.CreateText("Type", panel.transform, skin, "ATTACK", skin.fontSmall, skin.torch, TextAlignmentOptions.TopLeft);
        UIFactory.Place(typeText.rectTransform, UIFactory.TopLeft, new Vector2(36f, -96f), new Vector2(690f, 34f));
        bodyText = UIFactory.CreateText("Body", panel.transform, skin, "", skin.fontMedium, skin.text, TextAlignmentOptions.TopLeft);
        UIFactory.Place(bodyText.rectTransform, UIFactory.TopLeft, new Vector2(36f, -136f), new Vector2(690f, 140f));

        relatedLabel = UIFactory.CreateText("RelatedLabel", panel.transform, skin, "", skin.fontSmall, skin.momentumLight, TextAlignmentOptions.TopLeft);
        UIFactory.Place(relatedLabel.rectTransform, UIFactory.TopLeft, new Vector2(36f, -286f), new Vector2(690f, 34f));
        relatedLabel.textWrappingMode = TextWrappingModes.NoWrap;

        // Small cards (3 art units per px, like the chain path) + "1+2 · 4★" under each.
        Vector2 cardSize = new Vector2(CardView.FacePixels.x, CardView.FacePixels.y) * skin.artScale * 0.75f;
        relatedCards = new CardView[RelatedSlots];
        relatedCaptions = new TMP_Text[RelatedSlots];
        for (int i = 0; i < RelatedSlots; i++)
        {
            RectTransform cell = UIFactory.CreateRect($"Related{i + 1}", panel.transform);
            UIFactory.Place(cell, UIFactory.TopLeft, new Vector2(36f + i * RelatedStep, -326f), new Vector2(RelatedStep, cardSize.y + 40f));

            relatedCards[i] = CreateCard("Card", cell);
            UIFactory.Place(relatedCards[i].Rect, UIFactory.Top, new Vector2(0.5f, 0.5f), new Vector2(0f, -cardSize.y * 0.5f), relatedCards[i].Rect.sizeDelta);
            relatedCards[i].Rect.localScale = Vector3.one * 0.75f;
            relatedCards[i].gameObject.SetActive(false);

            relatedCaptions[i] = UIFactory.CreateText("Caption", cell, skin, "", skin.fontSmall, skin.momentumLight, TextAlignmentOptions.Top);
            UIFactory.Place(relatedCaptions[i].rectTransform, UIFactory.Bottom, Vector2.zero, new Vector2(RelatedStep, 34f));
            relatedCaptions[i].textWrappingMode = TextWrappingModes.NoWrap;
            relatedCaptions[i].gameObject.SetActive(false);
        }

        addButton = UIFactory.CreateButton("AddButton", panel.transform, skin, skin.btnTorch, skin.btnTorchPressed, "ADD TO CHAIN", skin.fontMedium, skin.torchLight, out _);
        UIFactory.Place((RectTransform)addButton.transform, UIFactory.BottomLeft, new Vector2(36f, 28f), new Vector2(330f, 80f));
        backButton = UIFactory.CreateButton("BackButton", panel.transform, skin, skin.btnStone, skin.btnStonePressed, "BACK", skin.fontMedium, skin.text, out _);
        UIFactory.Place((RectTransform)backButton.transform, UIFactory.BottomLeft, new Vector2(36f, 28f), new Vector2(240f, 80f));
        backButton.gameObject.SetActive(false);
        closeButton = UIFactory.CreateButton("CloseButton", panel.transform, skin, skin.btnStone, skin.btnStonePressed, "CLOSE", skin.fontMedium, skin.text, out _);
        UIFactory.Place((RectTransform)closeButton.transform, UIFactory.BottomRight, new Vector2(-36f, 28f), new Vector2(240f, 80f));
    }

    private CardView CreateCard(string name, Transform parent)
    {
        GameObject cardObject = new GameObject(name, typeof(RectTransform));
        cardObject.layer = LayerMask.NameToLayer("UI");
        cardObject.transform.SetParent(parent, false);
        UIFactory.RegisterUndo(cardObject);
        CardView card = cardObject.AddComponent<CardView>();
        card.BuildDefaultLayout(skin);
        return card;
    }
}
