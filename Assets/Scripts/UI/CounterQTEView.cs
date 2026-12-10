using System.Collections.Generic;
using DG.Tweening;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

// Counter QTE visuals only, no judging (PlayerCounterSystem decides success / fail).
// Pixel art (when the skin has the counter sprites - Setup Everything): a gold disc with a sword, a 2 px pixel ring
// redrawn at whole art-pixel radii (never scaled), flat colours. Without the sprites: the old vector circles below.
//   - a solid white circle (the button)
//   - a thin hollow ring that shrinks linearly: start size -> touches the circle edge (approachDuration)
//     -> keeps shrinking inside the circle -> vanishes (successWindow). Same timing the judge uses.
//   - the ring changes color once it is inside the circle (white on white would be invisible).
// Success: circle flash + punch + "COUNTER!". Fail: red + shake. Then fade out.
// All tweens use UNSCALED time (the game is in slow motion during the QTE).
//
// Setup: create an empty GameObject as the LAST child of the Canvas (drawn on top),
//        Add Component > CounterQTEView -> Solid / Ring / Label children are created automatically.
//        (If they are missing: component's ⋮ menu > "Build Default Layout".)
//        Tweak sizes / colors / positions afterwards and save the scene.
[RequireComponent(typeof(CanvasGroup))]
public class CounterQTEView : MonoBehaviour
{
    [Header("References (Build Default Layout fills these)")]
    [SerializeField] private UICircle solidCircle;
    [SerializeField] private UICircle ring;
    [SerializeField] private TMP_Text label;
    [Tooltip("Optional. Found through the PlayerController in the scene when empty.")]
    [SerializeField] private PlayerCounterSystem counterSystem;
    [Tooltip("Optional. The hand's skin when empty. Its counter sprites switch the QTE to pixel art.")]
    [SerializeField] private CombatUISkinSO skin;

    [Header("Size")]
    [Tooltip("Diameter of the solid circle (canvas units). The ring touches its edge at the perfect moment.")]
    [SerializeField, Min(10f)] private float solidDiameter = 120f;
    [SerializeField, Min(1f)] private float ringThickness = 5f;

    [Header("Colors (placeholders - final colors decided later)")]
    [SerializeField] private Color solidColor = new Color(1f, 1f, 1f, 0.9f);
    [SerializeField] private Color ringOutsideColor = Color.white;
    [Tooltip("Ring color once it is inside the circle (must contrast with the solid circle).")]
    [SerializeField] private Color ringInsideColor = new Color(1f, 0.7f, 0.1f, 1f);
    [SerializeField] private Color successColor = Color.white;
    [SerializeField] private Color failColor = new Color(1f, 0.2f, 0.2f, 1f);

    [Header("Feedback")]
    [SerializeField, Min(0f)] private float appearDuration = 0.08f;
    [SerializeField, Min(0f)] private float successHoldDuration = 0.35f;
    [SerializeField, Min(0f)] private float failDuration = 0.3f;
    [SerializeField, Min(0f)] private float fadeOutDuration = 0.2f;

    private CanvasGroup group;
    private Sequence sequence;

    // ---------- Pixel art ----------
    private const int DiscRadius = 18;   // art px: the ring touches the disc's outer edge (counter_disc is 39 x 39)
    private bool isPixel;
    private bool hasTriedPixel;
    private RectTransform pixelRoot;     // disc + sword + crack (shaken on a miss)
    private Image disc;
    private Image glyph;
    private Image crack;
    private Image pixelRing;
    private Image burst;
    private RectTransform labelRoot;     // label + its 1 art-px outline copies (scaled together)
    private readonly List<TMP_Text> labelOutline = new List<TMP_Text>();
    private readonly Dictionary<int, Sprite> ringSprites = new Dictionary<int, Sprite>();
    private float ringRadius;

    private void Awake()
    {
        group = GetComponent<CanvasGroup>();
        if (solidCircle == null || ring == null || label == null) BuildDefaultLayout();
        HideImmediate();
    }

    private void OnEnable()
    {
        if (counterSystem == null)
        {
            PlayerController player = FindAnyObjectByType<PlayerController>();
            if (player != null) counterSystem = player.PlayerCounterSystem;
        }
        if (counterSystem == null)
        {
            Debug.LogError("CounterQTEView can't find PlayerCounterSystem", this);
            return;
        }

        counterSystem.CounterStarted += HandleCounterStarted;
        counterSystem.CounterExecuted += HandleCounterExecuted;
        counterSystem.CounterMissed += HandleCounterMissed;
        counterSystem.PausedChanged += HandlePausedChanged;
    }

    private void OnDisable()
    {
        if (counterSystem != null)
        {
            counterSystem.CounterStarted -= HandleCounterStarted;
            counterSystem.CounterExecuted -= HandleCounterExecuted;
            counterSystem.CounterMissed -= HandleCounterMissed;
            counterSystem.PausedChanged -= HandlePausedChanged;
        }
        KillSequence();
        HideImmediate();
    }

    private void OnDestroy()
    {
        foreach (Sprite sprite in ringSprites.Values)
        {
            if (sprite == null) continue;
            Destroy(sprite.texture);
            Destroy(sprite);
        }
        ringSprites.Clear();
    }

    // ---------- Event handlers ----------

    private void HandleCounterStarted(float approachDuration, float successWindow)
    {
        EnsurePixel();
        if (isPixel)
        {
            StartPixel(approachDuration, successWindow);
            return;
        }
        ResetVisuals();

        // Linear shrink: diameter = solid * (1 + timeLeftUntilTouch / successWindow)
        // -> start = solid * (1 + approach / window), touch = solid, vanish = 0.
        float ringStartDiameter = solidDiameter * (1f + approachDuration / successWindow);
        ring.rectTransform.sizeDelta = Vector2.one * ringStartDiameter;

        sequence = DOTween.Sequence().SetUpdate(true);
        sequence.Append(ring.rectTransform.DOSizeDelta(Vector2.zero, approachDuration + successWindow).SetEase(Ease.Linear));
        sequence.Insert(0f, group.DOFade(1f, appearDuration));
        sequence.InsertCallback(approachDuration, () => ring.color = ringInsideColor);
    }

    // Tutorial: the ring stops where it is (fully shown) while the hint is read, then goes on.
    private void HandlePausedChanged(bool paused)
    {
        if (sequence == null) return;
        if (paused)
        {
            sequence.Pause();
            group.alpha = 1f;
        }
        else sequence.Play();
    }

    private void HandleCounterExecuted()
    {
        if (isPixel)
        {
            ExecutedPixel();
            return;
        }
        KillSequence();
        group.alpha = 1f;
        ring.color = Color.clear;
        solidCircle.color = successColor;
        label.alpha = 1f;
        label.rectTransform.localScale = Vector3.one * 0.6f;

        sequence = DOTween.Sequence().SetUpdate(true);
        sequence.Append(solidCircle.rectTransform.DOPunchScale(Vector3.one * 0.35f, 0.25f, 8, 0.5f));
        sequence.Insert(0f, label.rectTransform.DOScale(1f, 0.15f).SetEase(Ease.OutBack));
        sequence.AppendInterval(successHoldDuration);
        sequence.Append(group.DOFade(0f, fadeOutDuration));
        sequence.OnComplete(HideImmediate);
    }

    private void HandleCounterMissed()
    {
        if (isPixel)
        {
            MissedPixel();
            return;
        }
        KillSequence();
        group.alpha = 1f;
        ring.color = failColor;
        solidCircle.color = Color.Lerp(solidColor, failColor, 0.6f);

        sequence = DOTween.Sequence().SetUpdate(true);
        sequence.Append(solidCircle.rectTransform.DOShakeAnchorPos(failDuration, 10f, 25));
        sequence.Join(ring.rectTransform.DOSizeDelta(ring.rectTransform.sizeDelta * 1.25f, failDuration).SetEase(Ease.OutQuad));
        sequence.Append(group.DOFade(0f, fadeOutDuration));
        sequence.OnComplete(HideImmediate);
    }

    // ---------- Pixel art ----------

    private int Scale => skin != null ? Mathf.Max(1, skin.artScale) : 4;

    // Built once, at the first counter (the skin may only be set after Awake).
    private void EnsurePixel()
    {
        if (hasTriedPixel) return;
        hasTriedPixel = true;
        if (skin == null)
        {
            HandView hand = FindAnyObjectByType<HandView>();
            if (hand != null) skin = hand.Skin;
        }
        if (skin == null || skin.counterDisc == null || skin.counterDiscLit == null || skin.counterGlyph == null) return;
        isPixel = true;

        burst = CreatePixelImage("Burst", transform, null);
        pixelRoot = UIFactory.CreateRect("Pixel", transform);
        UIFactory.Place(pixelRoot, UIFactory.Center, Vector2.zero, Vector2.zero);
        disc = CreatePixelImage("Disc", pixelRoot, skin.counterDisc);
        glyph = CreatePixelImage("Sword", pixelRoot, skin.counterGlyph);
        crack = CreatePixelImage("Crack", pixelRoot, skin.counterCrack);
        pixelRing = CreatePixelImage("PixelRing", transform, null);
        if (solidCircle != null) solidCircle.enabled = false;
        if (ring != null) ring.enabled = false;

        if (label != null)
        {
            // The label moves into a holder at its place, with 4 dark copies around it (1 art px outline).
            RectTransform labelRect = label.rectTransform;
            labelRoot = UIFactory.CreateRect("LabelGroup", transform);
            UIFactory.Place(labelRoot, UIFactory.Center, labelRect.anchoredPosition, labelRect.sizeDelta);
            Vector2[] offsets = { new Vector2(-1, 0), new Vector2(1, 0), new Vector2(0, -1), new Vector2(0, 1) };
            foreach (Vector2 offset in offsets)
            {
                TMP_Text copy = UIFactory.CreateText("Outline", labelRoot, skin, "", skin.fontLarge, skin.shadow);
                copy.textWrappingMode = TextWrappingModes.NoWrap;
                UIFactory.Stretch(copy.rectTransform);
                copy.rectTransform.anchoredPosition = offset * Scale;
                labelOutline.Add(copy);
            }
            labelRect.SetParent(labelRoot, false);
            UIFactory.Stretch(labelRect);
            labelRect.localScale = Vector3.one;
            if (skin.font != null) label.font = skin.font;
            label.fontStyle = FontStyles.Normal;
            label.fontSize = skin.fontLarge;
            label.textWrappingMode = TextWrappingModes.NoWrap;
        }
    }

    private Image CreatePixelImage(string objectName, Transform parent, Sprite sprite)
    {
        Image image = UIFactory.CreateImage(objectName, parent, sprite, Color.white);
        image.raycastTarget = false;
        SetSprite(image, sprite);
        return image;
    }

    // Native pixel size (art px x artScale), centred.
    private void SetSprite(Image image, Sprite sprite)
    {
        image.sprite = sprite;
        image.enabled = sprite != null;
        Vector2 size = sprite != null ? sprite.rect.size * Scale : Vector2.zero;
        UIFactory.Place(image.rectTransform, UIFactory.Center, Vector2.zero, size);
    }

    private void SetLabel(string text, Color colour)
    {
        if (label == null) return;
        label.text = text;
        label.color = colour;
        foreach (TMP_Text copy in labelOutline) copy.text = text;
        SetLabelAlpha(0f);
    }

    private void SetLabelAlpha(float alpha)
    {
        if (label == null) return;
        label.alpha = alpha;
        foreach (TMP_Text copy in labelOutline) copy.alpha = alpha;
    }

    // The ring at a radius (art px), rounded to whole pixels: the sprite is swapped, never scaled.
    private void SetRingRadius(float radius)
    {
        ringRadius = radius;
        int r = Mathf.RoundToInt(radius);
        if (r < 2)
        {
            pixelRing.enabled = false;
            return;
        }
        SetSprite(pixelRing, GetRingSprite(r));
    }

    // White 2 px ring with a 1 px dark line inside and out (tinted by the Image colour). Made once per radius.
    private Sprite GetRingSprite(int r)
    {
        if (ringSprites.TryGetValue(r, out Sprite cached)) return cached;
        int size = 2 * r + 5;
        int centre = size / 2;
        var texture = new Texture2D(size, size, TextureFormat.RGBA32, false)
        {
            filterMode = FilterMode.Point,
            wrapMode = TextureWrapMode.Clamp,
            name = $"CounterRing{r}"
        };
        Color32 clear = new Color32(0, 0, 0, 0);
        Color32 core = new Color32(255, 255, 255, 255);
        Color32 edge = skin != null ? (Color32)skin.shadow : new Color32(19, 19, 19, 255);
        var pixels = new Color32[size * size];
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                int band = Mathf.RoundToInt(Mathf.Sqrt((x - centre) * (x - centre) + (y - centre) * (y - centre)));
                pixels[y * size + x] = band == r || band == r - 1 ? core : band == r - 2 || band == r + 1 ? edge : clear;
            }
        texture.SetPixels32(pixels);
        texture.Apply(false, true);
        Sprite sprite = Sprite.Create(texture, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f);
        sprite.name = texture.name;
        ringSprites[r] = sprite;
        return sprite;
    }

    private void ResetPixel()
    {
        KillSequence();
        group.alpha = 0f;
        pixelRoot.anchoredPosition = Vector2.zero;
        pixelRoot.localScale = Vector3.one;
        SetSprite(disc, skin.counterDisc);
        SetSprite(glyph, skin.counterGlyph);
        crack.enabled = false;
        burst.enabled = false;
        pixelRing.color = skin.text;
        if (labelRoot != null) labelRoot.localScale = Vector3.one;
        SetLabelAlpha(0f);
    }

    // Same timing as the judge: the ring shrinks linearly, touches the disc's edge after approachDuration, reaches 0 at
    // the end of the window. Inside the disc: white ring, lit rim.
    private void StartPixel(float approachDuration, float successWindow)
    {
        ResetPixel();
        float startRadius = DiscRadius * (1f + approachDuration / successWindow);
        SetRingRadius(startRadius);
        sequence = DOTween.Sequence().SetUpdate(true);
        sequence.Append(DOVirtual.Float(startRadius, 0f, approachDuration + successWindow, SetRingRadius).SetEase(Ease.Linear));
        sequence.Insert(0f, group.DOFade(1f, appearDuration));
        sequence.InsertCallback(approachDuration, () =>
        {
            pixelRing.color = Color.white;
            SetSprite(disc, skin.counterDiscLit);
        });
    }

    private void ExecutedPixel()
    {
        KillSequence();
        group.alpha = 1f;
        pixelRing.enabled = false;
        SetSprite(disc, skin.counterDiscHit != null ? skin.counterDiscHit : skin.counterDiscLit);   // success = green
        SetSprite(glyph, skin.counterGlyph);
        SetLabel("COUNTER!", skin.heal);
        SetLabelAlpha(1f);
        if (labelRoot != null) labelRoot.localScale = Vector3.one * 0.6f;

        sequence = DOTween.Sequence().SetUpdate(true);
        sequence.Append(pixelRoot.DOPunchScale(Vector3.one * 0.2f, 0.25f, 8, 0.5f));
        if (labelRoot != null) sequence.Insert(0f, labelRoot.DOScale(1f, 0.15f).SetEase(Ease.OutBack));
        Sprite[] frames = { skin.counterBurst0, skin.counterBurst1, skin.counterBurst2 };
        for (int i = 0; i < frames.Length; i++)
        {
            Sprite frame = frames[i];
            sequence.InsertCallback(i * 0.06f, () => SetSprite(burst, frame));
        }
        sequence.InsertCallback(frames.Length * 0.06f + 0.04f, () => burst.enabled = false);
        sequence.AppendInterval(successHoldDuration);
        sequence.Append(group.DOFade(0f, fadeOutDuration));
        sequence.OnComplete(HideImmediate);
    }

    private void MissedPixel()
    {
        KillSequence();
        group.alpha = 1f;
        if (skin.counterDiscFail != null) SetSprite(disc, skin.counterDiscFail);
        if (skin.counterGlyphFail != null) SetSprite(glyph, skin.counterGlyphFail);
        if (skin.counterCrack != null) SetSprite(crack, skin.counterCrack);
        pixelRing.color = skin.dangerLight;
        SetLabel("MISS", skin.dangerLight);
        SetLabelAlpha(1f);
        float from = Mathf.Max(ringRadius, DiscRadius * 0.6f);

        sequence = DOTween.Sequence().SetUpdate(true);
        sequence.Append(pixelRoot.DOShakeAnchorPos(failDuration, 10f, 25));
        sequence.Join(DOVirtual.Float(from, from * 1.3f, failDuration, SetRingRadius).SetEase(Ease.OutQuad));
        sequence.Append(group.DOFade(0f, fadeOutDuration));
        sequence.OnComplete(HideImmediate);
    }

    // ---------- Helpers ----------

    private void ResetVisuals()
    {
        KillSequence();
        group.alpha = 0f;

        solidCircle.color = solidColor;
        solidCircle.rectTransform.sizeDelta = Vector2.one * solidDiameter;
        solidCircle.rectTransform.anchoredPosition = Vector2.zero;
        solidCircle.rectTransform.localScale = Vector3.one;

        ring.Thickness = ringThickness;
        ring.color = ringOutsideColor;

        label.alpha = 0f;
        label.rectTransform.localScale = Vector3.one;
    }

    private void HideImmediate()
    {
        if (group == null) group = GetComponent<CanvasGroup>();
        group.alpha = 0f;
        group.blocksRaycasts = false;   // never swallow clicks: the QTE press is read by PlayerCounterInput
        group.interactable = false;
    }

    private void KillSequence()
    {
        sequence?.Kill();
        sequence = null;
    }

    // ---------- Default layout ----------

    // Called by Unity when the component is added in the Editor (or via the component menu > Reset):
    // builds the children right away so they get saved in the scene.
    private void Reset()
    {
        BuildDefaultLayout();
    }

    [ContextMenu("Build Default Layout")]
    private void BuildDefaultLayout()
    {
        if (solidCircle == null) solidCircle = CreateCircle("Solid", 0f, solidDiameter);
        if (ring == null) ring = CreateCircle("Ring", ringThickness, solidDiameter);   // created after Solid -> drawn on top
        if (label == null) label = CreateLabel();
    }

    private UICircle CreateCircle(string objectName, float strokeThickness, float diameter)
    {
        GameObject go = new GameObject(objectName, typeof(RectTransform), typeof(UICircle));
        go.transform.SetParent(transform, false);
        RegisterUndo(go);

        UICircle circle = go.GetComponent<UICircle>();
        circle.raycastTarget = false;
        circle.Thickness = strokeThickness;
        circle.rectTransform.sizeDelta = Vector2.one * diameter;
        return circle;
    }

    private TMP_Text CreateLabel()
    {
        GameObject go = new GameObject("Label", typeof(RectTransform), typeof(TextMeshProUGUI));
        go.transform.SetParent(transform, false);
        RegisterUndo(go);

        TextMeshProUGUI text = go.GetComponent<TextMeshProUGUI>();
        text.text = "COUNTER!";
        text.fontSize = 40f;
        text.fontStyle = FontStyles.Bold;
        text.alignment = TextAlignmentOptions.Center;
        text.raycastTarget = false;
        text.rectTransform.sizeDelta = new Vector2(320f, 60f);
        text.rectTransform.anchoredPosition = new Vector2(0f, solidDiameter * 0.5f + 40f);
        return text;
    }

    private static void RegisterUndo(GameObject go)
    {
#if UNITY_EDITOR
        if (!Application.isPlaying) UnityEditor.Undo.RegisterCreatedObjectUndo(go, "Build Counter QTE Layout");
#endif
    }
}
