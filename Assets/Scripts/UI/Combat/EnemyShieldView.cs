using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

// Enemy HP bar while the enemy's shield is up (EnemyShield, Gate Warden; sketch: claude/enemy_shield_bar.py).
// Sits on the enemy PixelHealthBarView object (Tools > Project D > Advanced > 12, or Setup Everything):
//   shield up  : steel ring behind the bar (2 art px around it), the iron frame turns to polished steel, a tower shield
//                is pinned over the LEFT cap;
//   raised     : the shield drops in from 6 art px above and bounces, the frame flashes white for one frame;
//   broken     : the icon becomes fx_shield_break (flash, crack, split, shards fall), frame + ring back to normal from F2;
//   count      : the shields stacked (EnemyShield.Charges, 27/10: max 1 for now), 32 pt white, left of the icon.
// 12 fps, unscaled time (plays during hitstop / slow motion). Follows the stage's next enemy (EnemyTurnManager.EnemyChanged).
public class EnemyShieldView : MonoBehaviour
{
    private const float FrameTime = 1f / 12f;
    // Raise: icon offsets (art px, + = up) and the frame shown on each frame.
    private static readonly int[] RaiseOffsets = { 6, 3, -1, 0 };

    [Header("Parts (Build Default Layout fills these)")]
    [SerializeField] private Image frame;
    [SerializeField] private Image ring;
    [SerializeField] private Image icon;
    [SerializeField] private Image breakFx;
    [SerializeField] private TMP_Text countText;
    [SerializeField] private Sprite normalFrame;
    [SerializeField] private Sprite guardFrame;
    [SerializeField] private Sprite flashFrame;
    [SerializeField] private Sprite[] breakFrames = new Sprite[0];
    [SerializeField] private int artScale = 4;

    private EnemyTurnManager turnManager;
    private EnemyShield shield;
    private Vector2 iconHome;
    private Coroutine playing;

    private void Start()
    {
        if (icon != null) iconHome = icon.rectTransform.anchoredPosition;
        ShowShield(false);

        turnManager = FindAnyObjectByType<EnemyTurnManager>();
        if (turnManager == null) return;
        turnManager.EnemyChanged += HandleEnemyChanged;
        HandleEnemyChanged(turnManager.CurrentEnemy);
    }

    private void OnDestroy()
    {
        if (turnManager != null) turnManager.EnemyChanged -= HandleEnemyChanged;
        Unbind();
    }

    private void HandleEnemyChanged(EnemyController enemy)
    {
        Unbind();
        shield = enemy != null ? enemy.EnemyShield : null;
        if (shield != null)
        {
            shield.Raised += HandleRaised;
            shield.Broken += HandleBroken;
            shield.ChargesChanged += HandleChargesChanged;
        }
        StopPlaying();
        ShowShield(shield != null && shield.IsUp);
    }

    private void Unbind()
    {
        if (shield == null) return;
        shield.Raised -= HandleRaised;
        shield.Broken -= HandleBroken;
        shield.ChargesChanged -= HandleChargesChanged;
        shield = null;
    }

    private void HandleRaised() => Play(RaiseRoutine());
    private void HandleBroken() => Play(BreakRoutine());
    private void HandleChargesChanged(int charges) => SetCount(charges);

    private IEnumerator RaiseRoutine()
    {
        if (breakFx != null) breakFx.gameObject.SetActive(false);
        for (int i = 0; i < RaiseOffsets.Length; i++)
        {
            SetIcon(true, RaiseOffsets[i]);
            bool isLanded = i >= 2;   // F2: the shield hits the bar -> ring on, frame flashes
            SetRing(isLanded);
            SetCountVisible(isLanded);
            SetFrame(i == 2 ? flashFrame : (isLanded ? guardFrame : normalFrame));
            yield return new WaitForSecondsRealtime(FrameTime);
        }
        ShowShield(true);
        playing = null;
    }

    private IEnumerator BreakRoutine()
    {
        SetIcon(false, 0);
        SetCountVisible(false);
        if (breakFx != null && breakFrames.Length > 0)
        {
            breakFx.gameObject.SetActive(true);
            for (int i = 0; i < breakFrames.Length; i++)
            {
                breakFx.sprite = breakFrames[i];
                bool isGuardLook = i < 2;   // F0 flash, F1 crack: still the steel frame
                SetRing(isGuardLook);
                SetFrame(isGuardLook ? guardFrame : normalFrame);
                yield return new WaitForSecondsRealtime(FrameTime);
            }
        }
        ShowShield(shield != null && shield.IsUp);   // more shields left: still up
        playing = null;
    }

    private void Play(IEnumerator routine)
    {
        StopPlaying();
        if (isActiveAndEnabled) playing = StartCoroutine(routine);
        else ShowShield(shield != null && shield.IsUp);
    }

    private void StopPlaying()
    {
        if (playing != null) StopCoroutine(playing);
        playing = null;
    }

    // Still state (no animation).
    private void ShowShield(bool isUp)
    {
        SetIcon(isUp, 0);
        SetRing(isUp);
        SetFrame(isUp ? guardFrame : normalFrame);
        SetCount(shield != null ? shield.Charges : 0);
        SetCountVisible(isUp);
        if (breakFx != null) breakFx.gameObject.SetActive(false);
    }

    private void SetCount(int charges)
    {
        if (countText != null && charges > 0) countText.text = charges.ToString();
    }

    private void SetCountVisible(bool isVisible)
    {
        if (countText != null) countText.gameObject.SetActive(isVisible);
    }

    private void SetIcon(bool isVisible, int offsetPixels)
    {
        if (icon == null) return;
        icon.gameObject.SetActive(isVisible);
        icon.rectTransform.anchoredPosition = iconHome + new Vector2(0f, offsetPixels * artScale);
    }

    private void SetRing(bool isVisible)
    {
        if (ring != null) ring.gameObject.SetActive(isVisible);
    }

    private void SetFrame(Sprite sprite)
    {
        if (frame != null && sprite != null) frame.sprite = sprite;
    }

    // ---------- Default layout ----------

    // Adds the shield parts to the enemy HP bar (this object = its 92 x 9 art px frame, built by PixelHealthBarView).
    // Parts made by an earlier run are replaced; nothing else of the bar is touched.
    public void BuildDefaultLayout(CombatUISkinSO skin, Sprite[] fxFrames)
    {
        foreach (string part in new[] { "ShieldRing", "ShieldIcon", "ShieldBreakFx", "ShieldCount" })
        {
            Transform old = transform.Find(part);
            if (old == null) continue;
            if (Application.isPlaying) Destroy(old.gameObject);
            else DestroyImmediate(old.gameObject);
        }

        artScale = skin.artScale;
        breakFrames = fxFrames ?? new Sprite[0];
        Transform frameObject = transform.Find("Frame");
        frame = frameObject != null ? frameObject.GetComponent<Image>() : null;
        normalFrame = skin.hpbarFrame != null ? skin.hpbarFrame : (frame != null ? frame.sprite : null);
        guardFrame = skin.hpbarFrameGuard != null ? skin.hpbarFrameGuard : normalFrame;
        flashFrame = skin.hpbarFrameGuardFlash != null ? skin.hpbarFrameGuardFlash : guardFrame;

        // Ring: behind the bar, 2 art px past it on every side (96 x 13).
        ring = UIFactory.CreateImage("ShieldRing", transform, skin.hpbarGuardRing);
        UIFactory.Stretch(ring.rectTransform, -2 * artScale);
        ring.transform.SetAsFirstSibling();

        // Icon 13 x 16 over the left cap: its left edge 7 art px left of the bar, centred on the bar's height.
        icon = UIFactory.CreateImage("ShieldIcon", transform, skin.iconEnemyShield);
        UIFactory.Place(icon.rectTransform, UIFactory.Left, UIFactory.Center, new Vector2(-0.5f * artScale, 0f),
                        UIFactory.ArtSize(skin, skin.iconEnemyShield, new Vector2(13, 16)));

        // Break fx 20 x 24: the icon sits at (3, 2) in its first frame.
        breakFx = UIFactory.CreateImage("ShieldBreakFx", transform, breakFrames.Length > 0 ? breakFrames[0] : null);
        UIFactory.Place(breakFx.rectTransform, UIFactory.Left, UIFactory.Center, new Vector2(0f, -2f * artScale),
                        new Vector2(20, 24) * artScale);

        // Count: right edge 2 art px left of the icon (its left edge is 7 art px left of the bar).
        countText = UIFactory.CreateText("ShieldCount", transform, skin, "1", skin.fontMedium, Color.white, TextAlignmentOptions.Right);
        UIFactory.Place(countText.rectTransform, UIFactory.Left, new Vector2(1f, 0.5f), new Vector2(-9f * artScale, 0f), new Vector2(120f, 40f));
        countText.textWrappingMode = TextWrappingModes.NoWrap;

        ring.gameObject.SetActive(false);
        icon.gameObject.SetActive(false);
        breakFx.gameObject.SetActive(false);
        countText.gameObject.SetActive(false);
        if (frame != null && normalFrame != null) frame.sprite = normalFrame;
    }
}
