using DG.Tweening;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

// Pixel HP bar (Hollow Knight style iron caps): fill snaps to whole art pixels, the trail catches up after a delay.
// Optional "preview" part shows the HP the current chain would remove (enemy bar, chain expanded view).
// On damage the bar bounces around its centre and the HP number bounces more (UITween, like TOTAL DAMAGE).
public class PixelHealthBarView : MonoBehaviour
{
    public enum TargetSource { Player, Enemy }

    [SerializeField] private TargetSource targetSource = TargetSource.Player;
    [Tooltip("Optional. Found from Target Source when empty.")]
    [SerializeField] private Health target;
    [SerializeField] private string displayName = "";

    [Header("Parts (Build Default Layout fills these)")]
    [SerializeField] private RectTransform fill;
    [SerializeField] private RectTransform trail;
    [SerializeField] private RectTransform preview;
    [SerializeField] private TMP_Text valueText;
    [SerializeField] private TMP_Text nameText;

    [Header("Feel (real seconds)")]
    [Tooltip("Width of the bar in art pixels: the fill moves by whole pixels.")]
    [SerializeField, Min(1)] private int barPixels = 86;
    [SerializeField, Min(0f)] private float trailDelay = 0.35f;
    [SerializeField, Min(0f)] private float trailDuration = 0.4f;
    [Tooltip("Peak scale of the whole bar when HP is lost (then it snaps back to 1). 1 = off.")]
    [SerializeField, Min(1f)] private float barBounceScale = 1.1f;
    [Tooltip("Peak scale of the HP number when HP is lost.")]
    [SerializeField, Min(1f)] private float valueBounceScale = 1.4f;

    private float shownRatio = 1f;
    private PlayerShield playerShield;      // player bar: "+8" after the HP number (27/10)
    private EnemyTurnManager turnManager;   // enemy bar: follows the stage's next enemy
    private Tween trailTween;
    private Tween barBounce;
    private Tween valueBounce;

    public Health Target => target;

    // PostureBarView (developer 08/12): the enemy's Name / Value go back up under this bar when no Posture bar shows.
    public bool IsEnemyBar => targetSource == TargetSource.Enemy;
    public RectTransform NameRect => nameText != null ? nameText.rectTransform : null;
    public RectTransform ValueRect => valueText != null ? valueText.rectTransform : null;

    private void Start()
    {
        if (targetSource == TargetSource.Enemy)
        {
            turnManager = FindAnyObjectByType<EnemyTurnManager>();
            if (turnManager != null) turnManager.EnemyChanged += HandleEnemyChanged;
        }
        if (target == null) target = FindTarget();
        if (target == null)
        {
            Debug.LogError($"PixelHealthBarView ({targetSource}) can't find a Health", this);
            return;
        }

        target.HealthChanged += HandleHealthChanged;
        if (targetSource == TargetSource.Player) playerShield = target.GetComponent<PlayerShield>();
        if (playerShield != null) playerShield.AmountChanged += HandleShieldChanged;
        if (nameText != null && !string.IsNullOrEmpty(displayName)) nameText.text = displayName;

        shownRatio = GetRatio();
        SetRatio(fill, 0f, shownRatio);
        SetRatio(trail, 0f, shownRatio);
        ShowPreviewLoss(0f);
        UpdateValueText();
        ApplyStageName();
    }

    private void OnDestroy()
    {
        if (turnManager != null) turnManager.EnemyChanged -= HandleEnemyChanged;
        if (target != null) target.HealthChanged -= HandleHealthChanged;
        if (playerShield != null) playerShield.AmountChanged -= HandleShieldChanged;
        trailTween?.Kill();
        barBounce?.Kill();
        valueBounce?.Kill();
    }

    // Stage: the next enemy walked in. The bar shows its full HP at once (no trail, no bounce).
    private void HandleEnemyChanged(EnemyController enemy)
    {
        if (enemy == null) return;
        if (target != null) target.HealthChanged -= HandleHealthChanged;
        target = enemy.EnemyHealth;
        target.HealthChanged += HandleHealthChanged;

        trailTween?.Kill();
        shownRatio = GetRatio();
        SetRatio(fill, 0f, shownRatio);
        SetRatio(trail, 0f, shownRatio);
        ShowPreviewLoss(0f);
        UpdateValueText();
        ApplyStageName();
    }

    // Enemy name from the stage (StageDataSO encounter), else the Display Name of this bar.
    private void ApplyStageName()
    {
        if (targetSource != TargetSource.Enemy || nameText == null) return;
        StageManager stage = FindAnyObjectByType<StageManager>();
        if (stage != null && !string.IsNullOrEmpty(stage.CurrentDisplayName)) nameText.text = stage.CurrentDisplayName;
    }

    private void HandleHealthChanged()
    {
        float ratio = GetRatio();
        bool isDamage = ratio < shownRatio;
        shownRatio = ratio;
        UpdateValueText();
        SetRatio(fill, 0f, ratio);
        ShowPreviewLoss(0f);

        trailTween?.Kill();
        if (isDamage)
        {
            float trailRatio = trail != null ? trail.anchorMax.x : ratio;
            trailTween = DOTween.To(() => trailRatio, x => { trailRatio = x; SetRatio(trail, 0f, x); }, ratio, trailDuration)
                .SetDelay(trailDelay).SetEase(Ease.OutQuad).SetUpdate(true).SetLink(gameObject);

            if (barBounceScale > 1f)
            {
                barBounce?.Kill();
                barBounce = UITween.BounceAroundCenter((RectTransform)transform, barBounceScale);
            }
            if (valueText != null && valueBounceScale > 1f)
            {
                valueBounce?.Kill();
                valueBounce = UITween.Bounce(valueText.rectTransform, valueBounceScale);
            }
        }
        else SetRatio(trail, 0f, ratio);
    }

    // Striped part = HP the chain would remove. 0 hides it.
    public void ShowPreviewLoss(float damage)
    {
        if (preview == null || target == null) return;

        bool visible = damage > 0f && !target.IsDead;
        preview.gameObject.SetActive(visible);
        if (!visible) return;

        float to = GetRatio();
        float from = Mathf.Max(0f, (target.CurrentHP - damage) / target.MaxHP);
        SetRatio(preview, Quantize(from), to);
    }

    private Health FindTarget()
    {
        if (targetSource == TargetSource.Player)
        {
            PlayerController player = FindAnyObjectByType<PlayerController>();
            return player != null ? player.PlayerHealth : null;
        }

        EnemyController enemy = FindAnyObjectByType<EnemyController>();
        return enemy != null ? enemy.EnemyHealth : null;
    }

    private float GetRatio() => target.MaxHP > 0f ? Quantize(Mathf.Clamp01(target.CurrentHP / target.MaxHP)) : 0f;

    // Round to whole art pixels, but never show an empty bar while alive.
    private float Quantize(float ratio)
    {
        float pixels = Mathf.Round(ratio * barPixels);
        if (ratio > 0f && pixels < 1f) pixels = 1f;
        return pixels / barPixels;
    }

    private void UpdateValueText()
    {
        if (valueText == null) return;
        string shield = playerShield != null && playerShield.Amount > 0 ? $" <color=#FFFFFF>+{playerShield.Amount}</color>" : "";
        valueText.text = $"{Mathf.CeilToInt(target.CurrentHP)}<color=#657392>/{Mathf.CeilToInt(target.MaxHP)}</color>{shield}";
    }

    private void HandleShieldChanged(int oldAmount, int newAmount) => UpdateValueText();

    private static void SetRatio(RectTransform bar, float from, float to)
    {
        if (bar == null) return;
        bar.anchorMin = new Vector2(from, 0f);
        bar.anchorMax = new Vector2(Mathf.Max(from, to), 1f);
        bar.offsetMin = Vector2.zero;
        bar.offsetMax = Vector2.zero;
    }

    // ---------- Default layout ----------

    // Root = the iron frame (hpbar_frame). alignRight: enemy bar (texts under the right end).
    public void BuildDefaultLayout(CombatUISkinSO skin, TargetSource source, string barName, bool alignRight)
    {
        targetSource = source;
        displayName = barName;
        UIFactory.DestroyChildren(transform);

        RectTransform root = (RectTransform)transform;
        int scale = skin.artScale;
        root.sizeDelta = UIFactory.ArtSize(skin, skin.hpbarFrame, new Vector2(92, 9));

        // Inner bar: 86 x 5 art px, 3 px from the left/right caps, 2 px from the top.
        RectTransform inner = UIFactory.CreateRect("Bar", transform);
        UIFactory.Stretch(inner);
        inner.offsetMin = new Vector2(3 * scale, 2 * scale);
        inner.offsetMax = new Vector2(-3 * scale, -2 * scale);
        barPixels = 86;

        Image back = UIFactory.CreateImage("Back", inner, skin.hpBack, skin.hpBack != null ? Color.white : skin.shadow);
        UIFactory.Stretch(back.rectTransform);
        trail = UIFactory.CreateImage("Trail", inner, skin.hpTrail, skin.hpTrail != null ? Color.white : CombatUISkinSO.Hex(0xe69c69)).rectTransform;
        preview = UIFactory.CreateImage("Preview", inner, skin.hpTrail, new Color(1f, 0.95f, 0.8f, 0.85f)).rectTransform;
        fill = UIFactory.CreateImage("Fill", inner, skin.hpFill, skin.hpFill != null ? Color.white : skin.danger).rectTransform;
        SetRatio(trail, 0f, 1f);
        SetRatio(fill, 0f, 1f);
        SetRatio(preview, 0.8f, 1f);
        preview.gameObject.SetActive(false);
        preview.gameObject.AddComponent<BlinkGraphic>();

        Image frame = UIFactory.CreateImage("Frame", transform, skin.hpbarFrame, skin.hpbarFrame != null ? Color.white : Color.clear);
        UIFactory.Stretch(frame.rectTransform);

        TextAlignmentOptions alignment = alignRight ? TextAlignmentOptions.TopRight : TextAlignmentOptions.TopLeft;
        Vector2 corner = alignRight ? UIFactory.BottomRight : UIFactory.BottomLeft;
        // Enemy bar: name + value share the line under the bar, so both use the small size (Galmuri7: 180 + 102 units).
        float valueSize = alignRight ? skin.fontSmall : skin.fontMedium;
        valueText = UIFactory.CreateText("Value", transform, skin, "100/100", valueSize, skin.text, alignment);
        UIFactory.Place(valueText.rectTransform, corner, new Vector2(corner.x, 1f), new Vector2(alignRight ? -8f : 8f, -6f), new Vector2(alignRight ? 150f : 260f, 40f));
        valueText.textWrappingMode = TextWrappingModes.NoWrap;

        if (!string.IsNullOrEmpty(barName))
        {
            TextAlignmentOptions nameAlignment = alignRight ? TextAlignmentOptions.TopLeft : TextAlignmentOptions.TopRight;
            nameText = UIFactory.CreateText("Name", transform, skin, barName, skin.fontSmall, skin.dangerLight, nameAlignment);
            Vector2 otherCorner = alignRight ? UIFactory.BottomLeft : UIFactory.BottomRight;
            UIFactory.Place(nameText.rectTransform, otherCorner, new Vector2(otherCorner.x, 1f), new Vector2(alignRight ? 8f : -8f, -6f), new Vector2(200f, 40f));
            nameText.textWrappingMode = TextWrappingModes.NoWrap;
        }
    }
}
