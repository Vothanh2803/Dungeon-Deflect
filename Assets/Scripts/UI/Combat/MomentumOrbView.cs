using DG.Tweening;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

// Momentum flask (top-left, Hollow Knight style): the purple level rises with ★. The number sits UNDER the flask
// (inside it was hard to read). Full at MomentumSystem.MaxMomentum (37), the most the player can store.
// To resize it, change the size of this root only (a multiple of 18 keeps the pixels even: 54 = 3 units per art px).
// Back, frame, level mask and fill all follow the root, so the purple always stays inside the glass.
// Gains: with a MomentumGainFxView in the scene, "+N" and N stars fly here first; every star that lands adds 1 to
// the level and the number, and the flask and the number bounce (grow, snap back). Spending shows at once (small shrink).
public class MomentumOrbView : MonoBehaviour
{
    private const int OrbPixels = 18;   // orb_back / orb_fill / orb_frame are 18 x 18 art px

    [Header("Parts (Build Default Layout fills these)")]
    [Tooltip("Centred holder of back / level / frame: the part that bounces (empty = the whole root bounces).")]
    [SerializeField] private RectTransform flask;
    [Tooltip("RectMask2D anchored at the bottom of the flask: its height = the level.")]
    [SerializeField] private RectTransform fillMask;
    [SerializeField] private RectTransform fill;
    [SerializeField] private TMP_Text valueText;

    [Header("Level")]
    [Tooltip("Fallback when the scene has no MomentumSystem; otherwise MomentumSystem.MaxMomentum is used.")]
    [SerializeField, Min(1)] private int fullAt = 37;
    [Tooltip("Rows of liquid in orb_fill (art px): the level moves by whole rows.")]
    [SerializeField, Min(1)] private int levelPixels = 16;
    [Tooltip("Rows of frame under the liquid (art px).")]
    [SerializeField, Min(0)] private int glassBottomPixels = 1;

    [Header("Bounce on gain")]
    [SerializeField, Min(1f)] private float flaskBounceScale = 1.25f;
    [SerializeField, Min(1f)] private float valueBounceScale = 1.5f;

    [Header("Star sound (09/12: UI skin Momentum Gain Sound, set by tool 2)")]
    [Tooltip("Each next star within Streak Time plays this many semitones higher.")]
    [SerializeField, Range(0f, 4f)] private float starSemitoneStep = 1.5f;
    [Tooltip("Highest step (later stars play like it).")]
    [SerializeField, Min(0)] private int starMaxSteps = 8;
    [Tooltip("Real seconds without a star after which the pitch starts low again.")]
    [SerializeField, Min(0.05f)] private float starStreakTime = 0.7f;

    private CombatUISkinSO skin;
    private int starStreak;
    private float lastStarTime = -999f;
    private MomentumSystem momentum;
    private MomentumGainFxView gainFx;
    private int gainInFlight;   // gained, but its star has not reached the flask yet
    private Tween flaskTween;
    private Tween valueTween;
    private Tween levelTween;
    private Tween lackTween;
    private Color valueColor = Color.white;

    private RectTransform Root => (RectTransform)transform;
    private RectTransform BounceTarget => flask != null ? flask : Root;
    // The flask + its number (tutorial frame; the view's own rect is wider).
    public RectTransform[] HighlightRects => valueText != null ? new[] { BounceTarget, valueText.rectTransform } : new[] { BounceTarget };
    private float PixelSize => Root.rect.height / OrbPixels;   // canvas units per art pixel
    private int DisplayedValue => Mathf.Max(0, momentum.Current - gainInFlight);

    private void Start()
    {
        PlayerController player = FindAnyObjectByType<PlayerController>();
        momentum = player != null ? player.MomentumSystem : null;
        if (momentum == null)
        {
            Debug.LogError("MomentumOrbView can't find MomentumSystem", this);
            return;
        }

        fullAt = Mathf.Max(1, momentum.MaxMomentum);
        if (valueText != null) valueColor = valueText.color;
        gainFx = FindAnyObjectByType<MomentumGainFxView>();
        if (fill != null) fill.sizeDelta = Root.rect.size;   // the liquid picture covers exactly the flask
        momentum.MomentumChanged += HandleMomentumChanged;
        Show(momentum.Current, false);
    }

    private void OnDestroy()
    {
        if (momentum != null) momentum.MomentumChanged -= HandleMomentumChanged;
        flaskTween?.Kill();
        valueTween?.Kill();
        levelTween?.Kill();
        lackTween?.Kill();
    }

    // Not enough ★ for what the player tried (22/10): the number blinks red 3 times and the flask shakes.
    public static void FlashLackingInScene()
    {
        MomentumOrbView view = FindAnyObjectByType<MomentumOrbView>();
        if (view != null) view.FlashLacking();
    }

    public void FlashLacking()
    {
        lackTween?.Kill(true);
        Sequence sequence = DOTween.Sequence().SetUpdate(true).SetLink(gameObject);
        if (valueText != null)
        {
            Color red = CombatUISkinSO.Hex(0xff7a52);
            for (int i = 0; i < 3; i++)
            {
                sequence.AppendCallback(() => valueText.color = red);
                sequence.AppendInterval(0.08f);
                sequence.AppendCallback(() => valueText.color = valueColor);
                sequence.AppendInterval(0.07f);
            }
        }
        sequence.Insert(0f, BounceTarget.DOShakeAnchorPos(0.3f, new Vector2(8f, 0f), 18, 0f, true, true));
        sequence.OnKill(() => { if (valueText != null) valueText.color = valueColor; });
        lackTween = sequence;
    }

    private void HandleMomentumChanged(int value, int delta)
    {
        if (delta > 0 && gainFx != null && gainFx.isActiveAndEnabled)
        {
            gainInFlight += delta;
            gainFx.Play(delta, BounceTarget, HandleStarArrived);
            return;
        }

        Show(DisplayedValue, true);
        if (delta > 0) Bounce();
        else Shrink();
    }

    private void HandleStarArrived(int amount)
    {
        gainInFlight = Mathf.Max(0, gainInFlight - amount);
        Show(DisplayedValue, true);
        Bounce();
        PlayStarSound();
    }

    // 09/12 (developer): one soft "tink" per star that lands, a step higher for each next one of a run of gains.
    private void PlayStarSound()
    {
        if (skin == null)
        {
            HandView hand = FindAnyObjectByType<HandView>();
            skin = hand != null ? hand.Skin : null;
        }
        if (skin == null || skin.momentumGainSound == null || AudioManager.Instance == null) return;
        starStreak = Time.unscaledTime - lastStarTime <= starStreakTime ? starStreak + 1 : 0;
        lastStarTime = Time.unscaledTime;
        float pitch = Mathf.Pow(2f, Mathf.Min(starStreak, starMaxSteps) * starSemitoneStep / 12f);
        AudioManager.Instance.PlaySFX(skin.momentumGainSound, skin.momentumGainVolume, pitch);
    }

    private void Bounce()
    {
        flaskTween?.Kill();
        flaskTween = UITween.Bounce(BounceTarget, flaskBounceScale);
        if (valueText == null) return;
        valueTween?.Kill();
        valueTween = UITween.Bounce(valueText.rectTransform, valueBounceScale);
    }

    // Spent: a small squeeze of the flask.
    private void Shrink()
    {
        flaskTween?.Kill();
        BounceTarget.localScale = Vector3.one;
        flaskTween = BounceTarget.DOPunchScale(Vector3.one * -0.1f, 0.25f, 6, 0.5f).SetUpdate(true).SetLink(gameObject);
    }

    private void Show(int value, bool animate)
    {
        if (valueText != null) valueText.text = value.ToString();
        if (fillMask == null) return;

        int pixels = Mathf.RoundToInt(Mathf.Clamp01((float)value / fullAt) * levelPixels);
        if (value > 0 && pixels == 0) pixels = 1;
        float height = pixels > 0 ? (glassBottomPixels + pixels) * PixelSize : 0f;   // whole art pixels, above the ring

        levelTween?.Kill();
        if (!animate) fillMask.sizeDelta = new Vector2(fillMask.sizeDelta.x, height);
        else levelTween = fillMask.DOSizeDelta(new Vector2(fillMask.sizeDelta.x, height), 0.25f).SetEase(Ease.OutQuad).SetUpdate(true).SetLink(gameObject);
    }

    // ---------- Default layout ----------

    // pixelScale: canvas units per art pixel (3 -> a 54 x 54 flask).
    public void BuildDefaultLayout(CombatUISkinSO skin, int pixelScale)
    {
        UIFactory.DestroyChildren(transform);
        Root.sizeDelta = Vector2.one * OrbPixels * pixelScale;
        glassBottomPixels = 1;   // orb_fill: liquid on rows 1..16 (from the bottom) of 18
        levelPixels = 16;

        // Flask: centred pivot so the bounce grows from the middle (the root's pivot is its top-left corner).
        flask = UIFactory.CreateRect("Flask", transform);
        UIFactory.Stretch(flask);

        Image back = UIFactory.CreateImage("Back", flask, skin.orbBack, skin.orbBack != null ? Color.white : skin.shadow);
        UIFactory.Stretch(back.rectTransform);

        // Mask anchored at the bottom: the fill picture keeps the flask size, only the mask height changes.
        fillMask = UIFactory.CreateRect("Level", flask);
        fillMask.anchorMin = new Vector2(0f, 0f);
        fillMask.anchorMax = new Vector2(1f, 0f);
        fillMask.pivot = new Vector2(0.5f, 0f);
        fillMask.anchoredPosition = Vector2.zero;
        fillMask.sizeDelta = Vector2.zero;
        fillMask.gameObject.AddComponent<RectMask2D>();

        Image fillImage = UIFactory.CreateImage("Fill", fillMask, skin.orbFill, skin.orbFill != null ? Color.white : skin.momentum);
        fill = fillImage.rectTransform;
        fill.anchorMin = new Vector2(0.5f, 0f);
        fill.anchorMax = new Vector2(0.5f, 0f);
        fill.pivot = new Vector2(0.5f, 0f);
        fill.anchoredPosition = Vector2.zero;
        fill.sizeDelta = Root.sizeDelta;

        Image frame = UIFactory.CreateImage("Frame", flask, skin.orbFrame, skin.orbFrame != null ? Color.white : Color.clear);
        UIFactory.Stretch(frame.rectTransform);

        // Number under the flask, top-aligned: same line as the HP value of the bar next to it.
        valueText = UIFactory.CreateText("Value", transform, skin, "0", skin.fontMedium, skin.text, TextAlignmentOptions.Top);
        UIFactory.Place(valueText.rectTransform, UIFactory.Bottom, new Vector2(0.5f, 1f), Vector2.zero, new Vector2(120f, 44f));
        valueText.textWrappingMode = TextWrappingModes.NoWrap;
    }
}
