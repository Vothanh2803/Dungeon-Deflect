using System;
using System.Collections.Generic;
using DG.Tweening;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

// "+N" with N stars when Momentum is gained (deflect, counter, Blade Whirl hit, DISCARD...):
//   1. pops up above the player (or above the DISCARD pile, see SetNextSource) and rises a little,
//   2. the "+N" fades out while the stars fly one after another on a curve into the Momentum flask (top-left),
//   3. every star that lands adds 1 to MomentumOrbView's number, which bounces (it calls Play and counts the stars).
// PlaySpend (developer 08/12): the other way round - stars leave the flask one after another and dive into a compile link.
// Real time: it keeps moving in slow motion / hitstop. Never blocks clicks.
public class MomentumGainFxView : MonoBehaviour
{
    private static MomentumGainFxView instance;

    private class Gain
    {
        public RectTransform root;
        public TMP_Text amount;
        public readonly List<RectTransform> stars = new List<RectTransform>();
        public Vector2 starHome;
    }

    [SerializeField] private RectTransform template;   // children: "Amount" (TMP_Text) + "Star" (Image)

    [Header("Start point")]
    [Tooltip("From the player's position (world units).")]
    [SerializeField] private Vector3 playerOffset = new Vector3(0.6f, 2.9f, 0f);
    [Tooltip("PERFECT! (whole combo deflected, 27/10): the gain of that deflect starts this much lower (world units) so the "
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
    [Tooltip("09/12 (developer): a spend into a COMPILE link sends its stars this many real seconds apart, so each star's "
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

    public static bool Exists => instance != null;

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

        Sequence sequence = DOTween.Sequence().SetUpdate(true).SetLink(gain.root.gameObject);
        sequence.Append(gain.root.DOScale(1f, popTime).SetEase(Ease.OutBack));
        sequence.Join(gain.root.DOLocalMoveY(start.y + rise, riseTime).SetEase(Ease.OutCubic));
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

    // Momentum spent on target (a compile link): amount stars (at most maxStars) fly from the flask into it, one after
    // another, leaving sideways and diving in. Only a show - the Momentum is already spent (the flask drops at once).
    // landed runs one Spend Star Interval after the last star arrives (09/12: the 5th beat).
    public static void PlaySpend(RectTransform target, int amount, Action landed = null)
    {
        if (instance != null && instance.isActiveAndEnabled) instance.Spend(target, amount, landed);
    }

    private void Spend(RectTransform target, int amount, Action landed)
    {
        if (orb == null) orb = FindAnyObjectByType<MomentumOrbView>();
        if (template == null || target == null || orb == null || amount <= 0) return;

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
            });
        }
        // 09/12 (developer): the stars' sounds 1..N one after another, then the 5th beat (one more Spend Star Interval
        // after the last star) closes it: the "level up" run + the link's bounce (landed), not on top of the last star.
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
    }

    // 09/12 (developer): each star that lands on the COMPILE link plays the SAME sound as a star landing in the Momentum
    // flask (UI skin Momentum Gain Sound, MomentumOrbView), 1.5 semitones higher for each next star (max 8 steps).
    // (The crystal Compile Star Sound is no longer used.)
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

    // 09/12 (developer): all the stars are in (+ one beat) - the COMPILE link bounces (ChainExpandedView's landed callback) and the
    // short "level up" run plays with it (UI skin Compile Link Sound, set by tool 2; its last note lands ~70 ms in, on
    // the top of the bounce).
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
