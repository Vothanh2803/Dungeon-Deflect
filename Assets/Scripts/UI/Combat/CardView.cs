using System;
using System.Collections.Generic;
using System.Text;
using DG.Tweening;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

// One card face (36x50 art px): frame by type, 30x20 illustration, name (16 pt, white + shadow), stats with captions
// ("+25%" over POSTURE; 2-3 stats = one "+35% POSTURE" row each) and a keyword line (GUARD BREAK).
// Tap = Tapped, hold (or right click) = LongPressed (open the card details).
// Drag (only when IsDraggable, i.e. hand cards): DragStarted / Dragged / DragEnded; a drag is never a tap.
public class CardView : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IPointerExitHandler,
                        IBeginDragHandler, IDragHandler, IEndDragHandler
{
    // Card face layout in art pixels (from the top-left of the 36x50 frame).
    public static readonly Vector2Int FacePixels = new Vector2Int(36, 50);
    private static readonly RectInt ArtWindow = new RectInt(3, 3, 30, 20);
    private static readonly RectInt CrownArea = new RectInt(14, -3, 8, 5);   // 3-card compile: on the top border, 3 px above it
    private static readonly RectInt NameArea = new RectInt(2, 24, 32, 5);    // dark blue band of the frame, rows 24-28
    private static readonly RectInt StatArea = new RectInt(2, 29, 32, 18);   // dark band, rows 29-46

    // Galmuri7: 16 pt = half an art px per font px (caps 14 px), 32 pt = one art px per font px (caps 28 px).
    private const float NameSize = 16f;
    private const float StatSize = 16f;
    private const float BigValueSize = 32f;
    private const float MidValueSize = 24f;   // a single value too wide for 32 pt
    private const int SingleLinePitch = 19;    // baseline to baseline: 14 px caps + 5 px gap
    private const int RowLinePitch = 18;       // stat rows: 14 px caps + 4 px gap
    private const string CaptionColor = "#9AA0B4";
    private const string KeywordColor = "#FFE08A";
    private const string CurseColor = "#C64524";   // Loop: its curse (dark red), from the card instance
    private const string LoopColor = "#B783FF";    // Loop: "LOOP CHAIN" (momentum purple)
    private static readonly Color NameShadowColor = new Color32(0x13, 0x13, 0x13, 0xFF);
    private static readonly List<CardDataSO.CardStat> StatBuffer = new List<CardDataSO.CardStat>();
    private static readonly StringBuilder StatText = new StringBuilder();

    [SerializeField] private CombatUISkinSO skin;
    [SerializeField] private Image frame;
    [SerializeField] private Image art;
    [SerializeField] private Image highlight;
    [SerializeField] private TMP_Text nameText;
    [Tooltip("Same name 1/2 art px lower, dark (made at runtime when empty).")]
    [SerializeField] private TMP_Text nameShadow;
    [Tooltip("All the stats, captions and the keyword (rich text).")]
    [SerializeField] private TMP_Text valueText;
    [SerializeField] private CanvasGroup group;
    [Tooltip("3-card compile crown (made at runtime when empty).")]
    [SerializeField] private Image crown;
    [SerializeField, Min(0.1f)] private float longPressTime = 0.4f;

    private CardInstance card;
    private CardDataSO data;
    private bool isPressed;
    private bool longPressFired;
    private float pressTime;
    private Tween shakeTween;
    private bool isFaceLaidOut;
    private HoldFillOverlay holdFill;   // hold-to-see-details layer (made on the first hold)
    private HoldFillOverlay flashFill;  // SetFlash: a flat colour over the whole card shape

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

        LayOutFace();
        crown.gameObject.SetActive(CombatUISkinSO.IsCompile3(cardData) && crown.sprite != null);
        string displayName = cardData != null ? cardData.DisplayName : "";
        nameText.text = displayName;
        TextFit.FitOneLine(nameText, NameSize, NameArea.width * skin.artScale);   // longest name 122 of 128 px
        nameShadow.text = displayName;
        nameShadow.fontSize = nameText.fontSize;
        nameShadow.characterSpacing = nameText.characterSpacing;
        valueText.text = BuildStatText(cardData);
    }

    // 1 stat: big value in the type colour, caption under it. 2-3 stats: one "VALUE CAPTION" row each.
    // Keyword (GUARD BREAK) on the last line. Line heights are fixed so the gaps stay whole pixels.
    private string BuildStatText(CardDataSO cardData)
    {
        if (cardData == null) return "";
        cardData.GetStats(StatBuffer);
        if (cardData.CardType == CardType.Buff && cardData.BuffKind == BuffKind.Loop)   // LOOP CHAIN + curse lines
        {
            LoopCurse curse = card != null && card.Data == cardData ? card.Curse : LoopCurse.None;
            return $"<line-height={RowLinePitch}><color={LoopColor}>LOOP CHAIN</color>\n<color={CurseColor}>{LoopCurses.FaceText(curse)}</color>";
        }
        string keyword = cardData.Keyword;
        string keywordColor = KeywordColor;
        string valueColor = "#" + ColorUtility.ToHtmlStringRGB(skin.GetTypeColor(cardData));
        StatText.Clear();

        if (StatBuffer.Count == 1)
        {
            CardDataSO.CardStat stat = StatBuffer[0];
            int size = FitsWidth(stat.Value, BigValueSize) ? (int)BigValueSize : (int)MidValueSize;   // ints: culture-free text
            StatText.Append("<line-height=").Append(SingleLinePitch).Append("><size=").Append(size).Append("><color=")
                    .Append(valueColor).Append('>').Append(stat.Value).Append("</color></size>");
            if (!string.IsNullOrEmpty(stat.Caption))
                StatText.Append("\n<color=").Append(CaptionColor).Append('>').Append(stat.Caption).Append("</color>");
        }
        else
        {
            StatText.Append("<line-height=").Append(RowLinePitch).Append('>');
            for (int i = 0; i < StatBuffer.Count; i++)
            {
                if (i > 0) StatText.Append('\n');
                StatText.Append("<color=").Append(valueColor).Append('>').Append(StatBuffer[i].Value).Append("</color>");
                if (string.IsNullOrEmpty(StatBuffer[i].Caption)) continue;
                StatText.Append("<space=4><color=").Append(CaptionColor).Append('>').Append(StatBuffer[i].Caption).Append("</color>");
            }
        }

        if (!string.IsNullOrEmpty(keyword))
            StatText.Append("\n<color=").Append(keywordColor).Append('>').Append(keyword).Append("</color>");
        return StatText.ToString();
    }

    // Big value at 32 pt only when it keeps 1 art px of room inside the frame on each side ("+0.04s" fits, 108 of 120 px).
    private bool FitsWidth(string value, float size)
    {
        valueText.fontSize = size;
        float width = valueText.GetPreferredValues(value, 9999f, 9999f).x;
        valueText.fontSize = StatSize;
        return width <= (NameArea.width - 2) * skin.artScale;
    }

    private void LayOutFace()
    {
        if (isFaceLaidOut) return;
        isFaceLaidOut = true;
        int s = skin.artScale;

        if (nameShadow == null)
        {
            nameShadow = UIFactory.CreateText("NameShadow", transform, skin, "", NameSize, NameShadowColor);
            nameShadow.transform.SetSiblingIndex(nameText.transform.GetSiblingIndex());   // behind the name
        }
        SetUpLine(nameText, NameArea, 0f, Color.white);
        SetUpLine(nameShadow, NameArea, -0.5f * s, NameShadowColor);   // 1 font px lower

        if (crown == null)
        {
            crown = UIFactory.CreateImage("Crown", transform, skin.iconCrown);
            crown.transform.SetSiblingIndex(frame.transform.GetSiblingIndex() + 1);   // over the frame
        }
        UIFactory.SetSprite(crown, skin.iconCrown);
        crown.raycastTarget = false;
        PlaceArea(crown.rectTransform, CrownArea, s);

        PlaceArea(valueText.rectTransform, StatArea, s);
        valueText.fontSize = StatSize;
        valueText.color = Color.white;   // every part is coloured by rich text
        valueText.richText = true;
        valueText.alignment = TextAlignmentOptions.Midline;
        valueText.textWrappingMode = TextWrappingModes.NoWrap;
        valueText.overflowMode = TextOverflowModes.Overflow;
        valueText.lineSpacing = 0f;
        valueText.margin = Vector4.zero;
        valueText.characterSpacing = 0f;
    }

    private void SetUpLine(TMP_Text label, RectInt area, float offsetY, Color color)
    {
        PlaceArea(label.rectTransform, area, skin.artScale);
        label.rectTransform.anchoredPosition += new Vector2(0f, offsetY);
        label.color = color;
        label.fontSize = NameSize;
        label.alignment = TextAlignmentOptions.Center;   // line metrics: the same baseline with or without y/g
        label.textWrappingMode = TextWrappingModes.NoWrap;
        label.overflowMode = TextOverflowModes.Overflow;
        label.lineSpacing = 0f;
        label.margin = Vector4.zero;
    }

    public void SetHighlighted(bool isHighlighted)
    {
        if (highlight != null) highlight.gameObject.SetActive(isHighlighted);
    }

    // Another border sprite + colour (the chain's compile: card_select_momentum).
    public void SetHighlighted(bool isHighlighted, Sprite sprite, Color color)
    {
        if (highlight != null && sprite != null) highlight.sprite = sprite;
        SetHighlighted(isHighlighted, color);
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
        if (crown != null) crown.color = tint;
    }

    // A flat colour over the whole card shape (alpha 0 = off): the chain's compile merge / split flashes.
    public void SetFlash(Color color)
    {
        if (color.a <= 0f && flashFill == null) return;
        RectTransform face = frame != null && frame.transform.parent is RectTransform parent ? parent : Rect;
        if (flashFill == null) flashFill = new HoldFillOverlay(face, frame, skin != null ? skin.artScale : 4f, art != null ? art.rectTransform : null);
        flashFill.SetColor(color);
        flashFill.Set(color.a > 0f ? 1f : 0f);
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
        SetHoldRing(0f);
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
        bool isHolding = isPressed && !longPressFired && LongPressed != null;
        float held = Time.unscaledTime - pressTime;
        SetHoldRing(isHolding ? HoldFillOverlay.Progress(held, longPressTime) : 0f);
        if (!isPressed || longPressFired || held < longPressTime) return;

        longPressFired = true;
        isPressed = false;
        SetHoldRing(0f);
        LongPressed?.Invoke(this);
    }

    // Holding a card: a light white layer with the card's own shape fills it from the bottom up (HoldFillOverlay) and
    // the details open when it is full, so the player sees that holding does something. progress <= 0 hides it.
    private void SetHoldRing(float progress)
    {
        if (progress <= 0f && holdFill == null) return;
        // On the frame's parent: in the hand that is CardFeel's "Visual", which lifts / tilts / scales the card face.
        RectTransform face = frame != null && frame.transform.parent is RectTransform parent ? parent : Rect;
        // The frame's art window is see-through (the art image fills it): covered as a plain rectangle.
        if (holdFill == null) holdFill = new HoldFillOverlay(face, frame, skin != null ? skin.artScale : 4f, art != null ? art.rectTransform : null);
        holdFill.Set(progress);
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
        SetHoldRing(0f);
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

        crown = UIFactory.CreateImage("Crown", transform, skin.iconCrown);
        crown.raycastTarget = false;

        art = UIFactory.CreateImage("Art", transform, null);
        PlaceArea(art.rectTransform, ArtWindow, s);

        nameShadow = UIFactory.CreateText("NameShadow", transform, skin, "", NameSize, NameShadowColor);
        nameText = UIFactory.CreateText("Name", transform, skin, "Card", NameSize, Color.white);
        valueText = UIFactory.CreateText("Value", transform, skin, "0", StatSize, Color.white);
        isFaceLaidOut = false;
        LayOutFace();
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
