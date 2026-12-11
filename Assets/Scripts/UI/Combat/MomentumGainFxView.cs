using System;
using System.Collections.Generic;
using DG.Tweening;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class MomentumGainFxView : MonoBehaviour
{
    private static MomentumGainFxView instance;

    private class Gain
    {
        public RectTransform root;
        public TMP_Text amount;
        public readonly List<RectTransform> stars = new List<RectTransform>();
        public Vector2 starHome;
        public RectTransform highlight;   // tutorial: fitted on the "+N" and its stars while the gain is held
    }

    [SerializeField] private RectTransform template;   // children: "Amount" (TMP_Text) + "Star" (Image)

    [Header("Start point")]
    [Tooltip("From the player's position (world units).")]
    [SerializeField] private Vector3 playerOffset = new Vector3(0.6f, 2.9f, 0f);
    [Tooltip("PERFECT! (whole combo deflected): the gain of that deflect starts this much lower (world units) so the "
             + "stars don't cover the banner above the player's head.")]
    [SerializeField, Min(0f)] private float perfectDrop = 0.8f;
    [Tooltip("Random horizontal spread so quick deflects don't stack on one spot (canvas units).")]
    [SerializeField, Min(0f)] private float xJitter = 24f;

    [Header("Motion (real seconds)")]
    [SerializeField, Min(1f)] private float popScale = 1.5f;
    [SerializeField, Min(0f)] private float popTime = 0.12f;
    [SerializeField] private float rise = 60f;
    [SerializeField, Min(0f)] private float riseTime = 0.3f;
    [SerializeField, Min(0f)] private float amountFadeTime = 0.2f;
    [SerializeField, Min(0.05f)] private float flyTime = 0.45f;
    [Tooltip("Star scale when it reaches the flask.")]
    [SerializeField, Min(0f)] private float arrivalScale = 0.7f;

    [Header("Stars (one per Momentum point)")]
    [Tooltip("Gap between the stars of one gain, in star widths (< 1 = they overlap a little).")]
    [SerializeField, Min(0.1f)] private float starSpacing = 0.8f;
    [Tooltip("The stars leave one after another, this many real seconds apart.")]
    [SerializeField, Min(0f)] private float starInterval = 0.08f;
    [Tooltip("A spend into a COMPILE link sends its stars this many real seconds apart, so each star's "
             + "landing sound is heard on its own (at 0.08 s 4 stars sounded like 2).")]
    [SerializeField, Min(0f)] private float spendStarInterval = 0.15f;
    [Tooltip("More than this: the last star carries the rest (the text still shows the full amount).")]
    [SerializeField, Min(1)] private int maxStars = 10;

    private readonly Stack<Gain> pool = new Stack<Gain>();
    private PlayerController player;
    private MomentumSystem momentum;
    private int perfectFrame = -1;
    private Canvas canvas;
    private RectTransform nextSource;
    private int nextSourceFrame = -1;
    private MomentumOrbView orb;
    private Func<int, bool> holdWhen;
    private Action<RectTransform> onHeld;
    private Sequence heldSequence;

    public static bool Exists => instance != null;

    // Tutorial: the next gain for which when(the frame it started in) is true stops once its "+N" and stars have popped
    // up and risen; onHeld gets a rect framing them. It waits there until ReleaseHeld. Once only; null cancels.
    public static void HoldNextGain(Func<int, bool> when, Action<RectTransform> held)
    {
        if (instance == null) return;
        instance.holdWhen = when;
        instance.onHeld = held;
    }

    public static void ReleaseHeld()
    {
        if (instance == null || instance.heldSequence == null) return;
        Sequence sequence = instance.heldSequence;
        instance.heldSequence = null;
        if (sequence.IsActive()) sequence.Play();
    }

    private void Awake()
    {
        if (instance != null && instance != this)
        {
            Destroy(this);
            return;
        }
        instance = this;
        if (template != null) template.gameObject.SetActive(false);
    }

    private void OnDestroy()
    {
        if (instance == this) instance = null;
        if (momentum != null) momentum.PerfectCombo -= HandlePerfectCombo;
    }

    private void Start()
    {
        player = FindAnyObjectByType<PlayerController>();
        canvas = GetComponentInParent<Canvas>();
        momentum = player != null ? player.MomentumSystem : null;
        if (momentum != null) momentum.PerfectCombo += HandlePerfectCombo;
    }

    // MomentumSystem tells PERFECT before adding the gain (same frame).
    private void HandlePerfectCombo(int bonus) => perfectFrame = Time.frameCount;

    // The next gain in this frame starts from this rect instead of the player (DiscardDropTarget: the pile).
    public static void SetNextSource(RectTransform source)
    {
        if (instance == null) return;
        instance.nextSource = source;
        instance.nextSourceFrame = Time.frameCount;
    }

    // Plays "+amount" with amount stars, then the stars fly one after another to target.
    // starArrived(n) runs as each star lands, n = how much Momentum that star carries (1, or the rest for the last
    // star when amount > maxStars). Not called if this view is destroyed first.
    public void Play(int amount, RectTransform target, Action<int> starArrived)
    {
        if (template == null || target == null || amount <= 0)
        {
            if (amount > 0) starArrived?.Invoke(amount);
            return;
        }

        RectTransform root = (RectTransform)transform;
        Gain gain = GetGain();
        int starCount = Mathf.Clamp(amount, 1, maxStars);
        PrepareStars(gain, starCount);

        // Centre the "+N ★★★" group on the start point.
        float step = gain.stars[0].rect.width * starSpacing;
        Vector3 start = GetStartPoint(root) + Vector3.left * ((starCount - 1) * step * 0.5f);
        nextSource = null;

        gain.root.gameObject.SetActive(true);
        gain.root.SetAsLastSibling();
        gain.root.localPosition = start;
        gain.root.localScale = Vector3.one * popScale;
        gain.amount.text = $"+{amount}";
        gain.amount.alpha = 1f;

        // Landing point: the centre of the flask, in the gain's space once it has risen (all on the same canvas).
        Vector3 landing = root.InverseTransformPoint(target.TransformPoint(target.rect.center));
        Vector3 landingInGain = landing - (start + Vector3.up * rise);
        int startFrame = Time.frameCount;

        Sequence sequence = DOTween.Sequence().SetUpdate(true).SetLink(gain.root.gameObject);
        sequence.Append(gain.root.DOScale(1f, popTime).SetEase(Ease.OutBack));
        sequence.Join(gain.root.DOLocalMoveY(start.y + rise, riseTime).SetEase(Ease.OutCubic));
        sequence.InsertCallback(riseTime, () => TryHold(sequence, gain, starCount, startFrame));
        sequence.Insert(riseTime, gain.amount.DOFade(0f, amountFadeTime));

        // Flights, one star after another: X speeds up, Y slows down -> a curve that leaves upwards and dives in.
        for (int i = 0; i < starCount; i++)
        {
            RectTransform star = gain.stars[i];
            star.anchoredPosition = gain.starHome + Vector2.right * (step * i);
            star.localScale = Vector3.one;
            star.localRotation = Quaternion.identity;

            float flyStart = riseTime + starInterval * i;
            int carried = i < starCount - 1 ? 1 : amount - (starCount - 1);
            sequence.Insert(flyStart, star.DOLocalMoveX(landingInGain.x, flyTime).SetEase(Ease.InQuad));
            sequence.Insert(flyStart, star.DOLocalMoveY(landingInGain.y, flyTime).SetEase(Ease.OutQuad));
            sequence.Insert(flyStart, star.DOScale(arrivalScale, flyTime).SetEase(Ease.InQuad));
            sequence.Insert(flyStart, star.DOLocalRotate(new Vector3(0f, 0f, 360f), flyTime, RotateMode.FastBeyond360).SetEase(Ease.InQuad));
            sequence.InsertCallback(flyStart + flyTime, () =>
            {
                star.gameObject.SetActive(false);   // landed
                starArrived?.Invoke(carried);
            });
        }

        sequence.OnComplete(() =>
        {
            gain.root.gameObject.SetActive(false);
            pool.Push(gain);
        });
    }

    private void TryHold(Sequence sequence, Gain gain, int starCount, int startFrame)
    {
        if (holdWhen == null || heldSequence != null || !holdWhen(startFrame)) return;
        Action<RectTransform> held = onHeld;
        holdWhen = null;
        onHeld = null;
        sequence.Pause();
        heldSequence = sequence;
        gain.amount.alpha = 1f;
        held?.Invoke(FitHighlight(gain, starCount));
    }

    // A rect around the "+N" text and the shown stars (the gain's own rect is wider than what is drawn).
    private static RectTransform FitHighlight(Gain gain, int starCount)
    {
        if (gain.highlight == null)
        {
            gain.highlight = new GameObject("Highlight", typeof(RectTransform)).GetComponent<RectTransform>();
            gain.highlight.SetParent(gain.root, false);
            gain.highlight.anchorMin = gain.highlight.anchorMax = gain.highlight.pivot = new Vector2(0.5f, 0.5f);
        }
        gain.amount.ForceMeshUpdate();
        Bounds text = gain.amount.textBounds;
        Vector2 min = gain.root.InverseTransformPoint(gain.amount.transform.TransformPoint(text.min));
        Vector2 max = gain.root.InverseTransformPoint(gain.amount.transform.TransformPoint(text.max));
        Vector3[] corners = new Vector3[4];
        for (int i = 0; i < starCount && i < gain.stars.Count; i++)
        {
            gain.stars[i].GetWorldCorners(corners);
            foreach (Vector3 corner in corners)
            {
                Vector2 local = gain.root.InverseTransformPoint(corner);
                min = Vector2.Min(min, local);
                max = Vector2.Max(max, local);
            }
        }
        gain.highlight.localPosition = (min + max) * 0.5f;
        gain.highlight.sizeDelta = max - min;
        return gain.highlight;
    }

    // starLanded(n): the n-th star (1, 2 ...) reached the target. Returns false when nothing flies (no FX in the scene).
    public static bool PlaySpend(RectTransform target, int amount, Action landed = null, Action<int> starLanded = null)
    {
        if (instance == null || !instance.isActiveAndEnabled) return false;
        return instance.Spend(target, amount, landed, starLanded);
    }

    private bool Spend(RectTransform target, int amount, Action landed, Action<int> starLanded)
    {
        if (orb == null) orb = FindAnyObjectByType<MomentumOrbView>();
        if (template == null || target == null || orb == null || amount <= 0) return false;

        RectTransform root = (RectTransform)transform;
        RectTransform flask = orb.HighlightRects[0];
        Vector3 start = root.InverseTransformPoint(flask.TransformPoint(flask.rect.center));
        Vector3 landing = root.InverseTransformPoint(target.TransformPoint(target.rect.center));
        start.z = 0f;
        landing.z = 0f;
        Vector3 landingInGain = landing - start;

        Gain gain = GetGain();
        int starCount = Mathf.Clamp(amount, 1, maxStars);
        PrepareStars(gain, starCount);
        gain.root.gameObject.SetActive(true);
        gain.root.SetAsLastSibling();
        gain.root.localPosition = start;
        gain.root.localScale = Vector3.one;
        gain.amount.alpha = 0f;   // no "+N" on a spend

        Sequence sequence = DOTween.Sequence().SetUpdate(true).SetLink(gain.root.gameObject);
        for (int i = 0; i < starCount; i++)
        {
            RectTransform star = gain.stars[i];
            star.localPosition = Vector3.zero;
            star.localScale = Vector3.one;
            star.localRotation = Quaternion.identity;
            star.gameObject.SetActive(false);

            float flyStart = spendStarInterval * i;
            bool isLast = i == starCount - 1;
            int starIndex = i;
            sequence.InsertCallback(flyStart, () => star.gameObject.SetActive(true));
            sequence.Insert(flyStart, star.DOLocalMoveX(landingInGain.x, flyTime).SetEase(Ease.OutQuad));
            sequence.Insert(flyStart, star.DOLocalMoveY(landingInGain.y, flyTime).SetEase(Ease.InQuad));
            sequence.Insert(flyStart, star.DOScale(arrivalScale, flyTime).SetEase(Ease.InQuad));
            sequence.Insert(flyStart, star.DOLocalRotate(new Vector3(0f, 0f, -360f), flyTime, RotateMode.FastBeyond360).SetEase(Ease.InQuad));
            sequence.InsertCallback(flyStart + flyTime, () =>
            {
                star.gameObject.SetActive(false);
                PlaySpendSound(starIndex);
                starLanded?.Invoke(starIndex + 1);
            });
        }
        sequence.AppendInterval(spendStarInterval);
        sequence.AppendCallback(() =>
        {
            PlayLandedSound();
            landed?.Invoke();
        });
        sequence.OnComplete(() =>
        {
            gain.root.gameObject.SetActive(false);
            pool.Push(gain);
        });
        return true;
    }

    private const float SpendSemitoneStep = 1.5f;
    private const int SpendMaxSteps = 8;
    private CombatUISkinSO soundSkin;

    private void PlaySpendSound(int starIndex)
    {
        if (soundSkin == null)
        {
            HandView hand = FindAnyObjectByType<HandView>();
            soundSkin = hand != null ? hand.Skin : null;
        }
        if (soundSkin == null || soundSkin.momentumGainSound == null || AudioManager.Instance == null) return;
        AudioManager.Instance.PlaySFX(soundSkin.momentumGainSound, soundSkin.momentumGainVolume,
                                      Mathf.Pow(2f, Mathf.Min(starIndex, SpendMaxSteps) * SpendSemitoneStep / 12f));
    }

    private void PlayLandedSound()
    {
        if (soundSkin == null)
        {
            HandView hand = FindAnyObjectByType<HandView>();
            soundSkin = hand != null ? hand.Skin : null;
        }
        if (soundSkin == null || soundSkin.compileLinkSound == null || AudioManager.Instance == null) return;
        AudioManager.Instance.PlaySFX(soundSkin.compileLinkSound, soundSkin.compileLinkVolume, 1f);
    }

    // Enough star copies for this gain, only the first starCount shown.
    private static void PrepareStars(Gain gain, int starCount)
    {
        while (gain.stars.Count < starCount)
        {
            RectTransform copy = Instantiate(gain.stars[0], gain.root);
            copy.name = $"Star{gain.stars.Count + 1}";
            gain.stars.Add(copy);
        }
        for (int i = 0; i < gain.stars.Count; i++) gain.stars[i].gameObject.SetActive(i < starCount);
    }

    // ---------- Helpers ----------

    // Local point (this view's space) where the "+N ★" appears.
    private Vector3 GetStartPoint(RectTransform root)
    {
        Vector3 point;
        if (nextSource != null && nextSourceFrame == Time.frameCount)
        {
            point = root.InverseTransformPoint(nextSource.TransformPoint(nextSource.rect.center));
        }
        else
        {
            Camera worldCamera = Camera.main;
            Vector3 world = player != null ? player.transform.position + playerOffset : Vector3.zero;
            if (perfectFrame == Time.frameCount) world.y -= perfectDrop;   // under the PERFECT! banner
            Vector2 screen = worldCamera != null ? RectTransformUtility.WorldToScreenPoint(worldCamera, world) : Vector2.zero;
            Camera uiCamera = canvas != null && canvas.renderMode != RenderMode.ScreenSpaceOverlay ? canvas.worldCamera : null;
            RectTransformUtility.ScreenPointToLocalPointInRectangle(root, screen, uiCamera, out Vector2 local);
            point = local;
        }
        point.x += UnityEngine.Random.Range(-xJitter, xJitter);
        point.z = 0f;
        return point;
    }

    private Gain GetGain()
    {
        if (pool.Count > 0) return pool.Pop();

        RectTransform root = Instantiate(template, transform);
        Gain gain = new Gain
        {
            root = root,
            amount = root.Find("Amount").GetComponent<TMP_Text>(),
        };
        RectTransform firstStar = (RectTransform)root.Find("Star");
        gain.stars.Add(firstStar);
        gain.starHome = firstStar.anchoredPosition;
        return gain;
    }

    // ---------- Default layout ----------

    public void BuildDefaultLayout(CombatUISkinSO skin)
    {
        UIFactory.DestroyChildren(transform);
        UIFactory.Stretch((RectTransform)transform);

        template = UIFactory.CreateRect("GainTemplate", transform);
        UIFactory.Place(template, UIFactory.Center, Vector2.zero, new Vector2(200f, 60f));
        template.pivot = new Vector2(0.5f, 0.5f);

        // "+N" ends just left of the centre, the star starts just right of it.
        TextMeshProUGUI amount = UIFactory.CreateText("Amount", template, skin, "+1", skin.fontLarge, skin.momentumLight, TextAlignmentOptions.Right);
        UIFactory.Place(amount.rectTransform, UIFactory.Center, new Vector2(1f, 0.5f), new Vector2(-4f, 0f), new Vector2(120f, 60f));
        amount.textWrappingMode = TextWrappingModes.NoWrap;

        Vector2 starSize = UIFactory.ArtSize(skin, skin.iconStar, new Vector2(8, 8)) * 1.5f;
        Image star = UIFactory.CreateImage("Star", template, skin.iconStar, skin.iconStar != null ? Color.white : skin.momentumLight);
        UIFactory.Place(star.rectTransform, UIFactory.Center, new Vector2(0.5f, 0.5f), new Vector2(4f + starSize.x * 0.5f, 0f), starSize);

        template.gameObject.SetActive(false);

        CanvasGroup group = GetComponent<CanvasGroup>();
        if (group == null) group = gameObject.AddComponent<CanvasGroup>();
        group.blocksRaycasts = false;
        group.interactable = false;
    }
}
