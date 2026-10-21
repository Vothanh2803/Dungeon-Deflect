using System;
using DG.Tweening;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

// One card face (36x50 art px): frame by type, 30x20 illustration, name, big value.
// Tap = Tapped, hold (or right click) = LongPressed (open the card details).
// Drag (only when IsDraggable, i.e. hand cards): DragStarted / Dragged / DragEnded; a drag is never a tap.
public class CardView : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IPointerExitHandler,
                        IBeginDragHandler, IDragHandler, IEndDragHandler
{
    // Card face layout in art pixels (from the top-left of the 36x50 frame).
    public static readonly Vector2Int FacePixels = new Vector2Int(36, 50);
    private static readonly RectInt ArtWindow = new RectInt(3, 3, 30, 20);
    private static readonly RectInt NameArea = new RectInt(2, 24, 32, 12);
    private static readonly RectInt ValueArea = new RectInt(2, 36, 32, 12);

    [SerializeField] private CombatUISkinSO skin;
    [SerializeField] private Image frame;
    [SerializeField] private Image art;
    [SerializeField] private Image highlight;
    [SerializeField] private TMP_Text nameText;
    [SerializeField] private TMP_Text valueText;
    [SerializeField] private CanvasGroup group;
    [SerializeField, Min(0.1f)] private float longPressTime = 0.4f;

    private CardInstance card;
    private CardDataSO data;
    private bool isPressed;
    private bool longPressFired;
    private float pressTime;
    private Tween shakeTween;
    private float valueFontSize;   // normal size of the value (from the scene)

    public CardInstance Card => card;
    public CardDataSO Data => data;
    public RectTransform Rect => (RectTransform)transform;
    public CanvasGroup Group => group;
    public bool IsDraggable { get; set; }

    public event Action<CardView> Tapped;
    public event Action<CardView> LongPressed;
    public event Action<CardView, PointerEventData> DragStarted;
    public event Action<CardView, PointerEventData> Dragged;
    public event Action<CardView, PointerEventData> DragEnded;

    // A card of the deck (hand, chain).
    public void Show(CardInstance cardInstance)
    {
        card = cardInstance;
        ShowData(cardInstance != null ? cardInstance.Data : null);
    }

    // Card data only (compile cards, recipe parts in the details panel).
    public void Show(CardDataSO cardData)
    {
        card = null;
        ShowData(cardData);
    }

    private void ShowData(CardDataSO cardData)
    {
        data = cardData;
        if (skin == null) return;

        UIFactory.SetSprite(frame, skin.GetCardFrame(cardData));
        frame.color = frame.sprite != null ? Color.white : skin.GetTypeColor(cardData) * 0.5f;

        art.sprite = cardData != null ? cardData.Art : null;
        art.enabled = art.sprite != null;

        nameText.text = cardData != null ? cardData.DisplayName : "";
        FitName();
        valueText.text = cardData != null ? cardData.ValueLabel : "";
        valueText.color = skin.GetTypeColor(cardData);
        FitValue();
    }

    // A one-word name a bit wider than the name area ("Immovable", "Whetstone", "Heavenfall") would be cut in the
    // middle of the word. Let that word use the whole width inside the frame (1 art px each side), and squeeze the
    // letters by a fraction of a pixel only if it still doesn't fit.
    private void FitName()
    {
        nameText.margin = Vector4.zero;
        nameText.characterSpacing = 0f;

        string longestWord = "";
        float longestWidth = 0f;
        foreach (string word in nameText.text.Split(' '))
        {
            float width = nameText.GetPreferredValues(word, 9999f, 9999f).x;
            if (width <= longestWidth) continue;
            longestWord = word;
            longestWidth = width;
        }

        float areaWidth = nameText.rectTransform.rect.width;
        if (longestWidth <= areaWidth || longestWord.Length == 0) return;

        float maxWidth = Rect.rect.width - 2f * skin.artScale;   // inside the 1 px frame
        float extra = Mathf.Max(0f, Mathf.Min(longestWidth, maxWidth) - areaWidth);
        nameText.margin = new Vector4(-extra * 0.5f, 0f, -extra * 0.5f, 0f);
        if (longestWidth > maxWidth)
        {
            nameText.characterSpacing = -(longestWidth - maxWidth) / longestWord.Length / nameText.fontSize * 100f;
        }
    }

    // A long value ("+0.04s", "+30%+5") would run out of the frame: step down through whole-pixel font sizes
    // (TextFit) until it fits inside the frame with 1 art px of room on each side.
    private void FitValue()
    {
        if (valueFontSize <= 0f) valueFontSize = valueText.fontSize;   // size from the scene
        valueText.margin = Vector4.zero;
        float maxWidth = Rect.rect.width - 4f * skin.artScale;          // 1 px frame + 1 px gap, both sides
        TextFit.FitOneLine(valueText, valueFontSize, maxWidth);
    }

    public void SetHighlighted(bool isHighlighted)
    {
        if (highlight != null) highlight.gameObject.SetActive(isHighlighted);
    }

    // Glow in a colour (ChainPlaybackView: the running card glows in its type colour).
    public void SetHighlighted(bool isHighlighted, Color color)
    {
        if (highlight != null) highlight.color = color;
        SetHighlighted(isHighlighted);
    }

    public void SetDimmed(bool isDimmed)
    {
        Color tint = isDimmed ? new Color(0.55f, 0.55f, 0.6f, 1f) : Color.white;
        frame.color = frame.sprite != null ? tint : frame.color;
        art.color = tint;
    }

    public void Shake()
    {
        shakeTween?.Kill(true);
        shakeTween = Rect.DOShakeAnchorPos(0.25f, new Vector2(10f, 0f), 20, 0f, true, true).SetUpdate(true).SetLink(gameObject);
    }

    private void OnDisable()
    {
        isPressed = false;
        shakeTween?.Kill(true);
    }

    // ---------- Input ----------

    public void OnPointerDown(PointerEventData eventData)
    {
        if (eventData.button == PointerEventData.InputButton.Right)
        {
            LongPressed?.Invoke(this);
            return;
        }
        if (eventData.button != PointerEventData.InputButton.Left) return;

        isPressed = true;
        longPressFired = false;
        pressTime = Time.unscaledTime;
    }

    public void OnPointerUp(PointerEventData eventData)
    {
        if (!isPressed) return;
        isPressed = false;
        if (!longPressFired) Tapped?.Invoke(this);
    }

    public void OnPointerExit(PointerEventData eventData)
    {
        isPressed = false;   // dragged off the card: cancel
    }

    private void Update()
    {
        if (!isPressed || longPressFired || Time.unscaledTime - pressTime < longPressTime) return;

        longPressFired = true;
        isPressed = false;
        LongPressed?.Invoke(this);
    }

    // ---------- Drag ----------

    public void OnBeginDrag(PointerEventData eventData)
    {
        // Not draggable, details already opened by a long press, or not the left button: cancel the whole drag.
        if (!IsDraggable || longPressFired || eventData.button != PointerEventData.InputButton.Left)
        {
            eventData.pointerDrag = null;
            return;
        }

        isPressed = false;   // a drag is not a tap
        DragStarted?.Invoke(this, eventData);
    }

    public void OnDrag(PointerEventData eventData) => Dragged?.Invoke(this, eventData);

    public void OnEndDrag(PointerEventData eventData) => DragEnded?.Invoke(this, eventData);

    // ---------- Default layout ----------

    public void BuildDefaultLayout(CombatUISkinSO uiSkin)
    {
        skin = uiSkin;
        UIFactory.DestroyChildren(transform);
        int s = skin.artScale;

        RectTransform root = (RectTransform)transform;
        root.sizeDelta = new Vector2(FacePixels.x * s, FacePixels.y * s);
        group = GetComponent<CanvasGroup>();
        if (group == null) group = gameObject.AddComponent<CanvasGroup>();

        highlight = UIFactory.CreateImage("Highlight", transform, skin.cardSelect, skin.cardSelect != null ? Color.white : skin.torchLight);
        Vector2 highlightSize = skin.cardSelect != null ? UIFactory.ArtSize(skin, skin.cardSelect, Vector2.zero) : root.sizeDelta + new Vector2(2 * s, 2 * s);
        UIFactory.Place(highlight.rectTransform, UIFactory.Center, Vector2.zero, highlightSize);
        highlight.gameObject.SetActive(false);

        frame = UIFactory.CreateImage("Frame", transform, skin.cardAtk, Color.white, true);
        UIFactory.Stretch(frame.rectTransform);

        art = UIFactory.CreateImage("Art", transform, null);
        PlaceArea(art.rectTransform, ArtWindow, s);

        nameText = UIFactory.CreateText("Name", transform, skin, "Card", skin.fontSmall, skin.text);
        PlaceArea(nameText.rectTransform, NameArea, s);
        nameText.lineSpacing = -20f;

        valueText = UIFactory.CreateText("Value", transform, skin, "0", skin.fontLarge, skin.torch);
        PlaceArea(valueText.rectTransform, ValueArea, s);
        valueText.textWrappingMode = TextWrappingModes.NoWrap;
    }

    private static void PlaceArea(RectTransform rect, RectInt area, int scale)
    {
        rect.anchorMin = UIFactory.TopLeft;
        rect.anchorMax = UIFactory.TopLeft;
        rect.pivot = UIFactory.TopLeft;
        rect.anchoredPosition = new Vector2(area.x * scale, -area.y * scale);
        rect.sizeDelta = new Vector2(area.width * scale, area.height * scale);
    }
}
