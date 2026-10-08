using DG.Tweening;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

// HP bar for the player or the enemy: fill + delayed "trail" (shows how much was just lost) + "75 / 100" text.
// Listens to Health.HealthChanged, so it never polls.
//
// Setup: create an empty UI GameObject under the Canvas, Add Component > HealthBarUI
//        -> Background / Trail / Fill / Value / Title children are created automatically.
//        Pick Target Source (Player / Enemy) or drag a Health into Target. Anchor it where you like
//        (player: top-left, enemy: top-right) and save the scene.
public class HealthBarUI : MonoBehaviour
{
    public enum TargetSource { Player, Enemy }

    [Header("Target")]
    [Tooltip("Who to show when Target is empty.")]
    [SerializeField] private TargetSource targetSource = TargetSource.Player;
    [Tooltip("Optional. Found automatically from Target Source when empty.")]
    [SerializeField] private Health target;
    [Tooltip("Empty = 'PLAYER' for the player, the enemy GameObject name for the enemy.")]
    [SerializeField] private string titleOverride;

    [Header("References (filled automatically when the component is added)")]
    [SerializeField] private RectTransform fill;
    [SerializeField] private RectTransform trail;
    [SerializeField] private TMP_Text valueText;
    [SerializeField] private TMP_Text titleText;

    [Header("Look")]
    [SerializeField] private Color fillColor = new Color(0.35f, 0.85f, 0.35f, 1f);
    [SerializeField] private Color trailColor = new Color(1f, 0.9f, 0.6f, 1f);
    [SerializeField] private Color backgroundColor = new Color(0f, 0f, 0f, 0.6f);

    [Header("Animation (real seconds)")]
    [SerializeField, Min(0f)] private float fillDuration = 0.1f;
    [SerializeField, Min(0f)] private float trailDelay = 0.35f;
    [SerializeField, Min(0f)] private float trailDuration = 0.4f;
    [SerializeField] private float damagePunch = 0.08f;

    private Tween fillTween;
    private Tween trailTween;
    private Tween punchTween;
    private float shownRatio = 1f;

    private void Start()
    {
        if (target == null) target = FindTarget();
        if (target == null)
        {
            Debug.LogError($"HealthBarUI ({targetSource}) can't find a Health to show", this);
            return;
        }

        if (titleText != null) titleText.text = GetTitle();
        target.HealthChanged += HandleHealthChanged;

        shownRatio = GetRatio();
        SetRatio(fill, shownRatio);
        SetRatio(trail, shownRatio);
        UpdateValueText();
    }

    private void OnDestroy()
    {
        if (target != null) target.HealthChanged -= HandleHealthChanged;
        fillTween?.Kill();
        trailTween?.Kill();
        punchTween?.Kill();
    }

    private void HandleHealthChanged()
    {
        float ratio = GetRatio();
        bool isDamage = ratio < shownRatio;
        shownRatio = ratio;
        UpdateValueText();

        // Fill snaps quickly; the trail waits, then catches up (shows the chunk that was just lost).
        fillTween?.Kill();
        fillTween = TweenRatio(fill, ratio, fillDuration, 0f);

        trailTween?.Kill();
        if (isDamage) trailTween = TweenRatio(trail, ratio, trailDuration, trailDelay);
        else SetRatio(trail, ratio);   // healing: trail follows instantly

        if (isDamage && damagePunch > 0f)
        {
            punchTween?.Kill(true);
            punchTween = transform.DOPunchScale(Vector3.one * damagePunch, 0.2f, 8, 0.5f).SetUpdate(true);
        }
    }

    // ---------- Helpers ----------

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

    private string GetTitle()
    {
        if (!string.IsNullOrEmpty(titleOverride)) return titleOverride;
        if (targetSource == TargetSource.Player) return "PLAYER";
        return target.gameObject.name.Replace("(Clone)", "").Trim();
    }

    private float GetRatio() => target.MaxHP > 0f ? Mathf.Clamp01(target.CurrentHP / target.MaxHP) : 0f;

    private void UpdateValueText()
    {
        if (valueText != null) valueText.text = $"{Mathf.CeilToInt(target.CurrentHP)} / {Mathf.CeilToInt(target.MaxHP)}";
    }

    // The bar width is driven by anchorMax.x (0..1), so no sprite / Image.fillAmount is needed.
    private static void SetRatio(RectTransform bar, float ratio)
    {
        if (bar == null) return;
        bar.anchorMax = new Vector2(ratio, bar.anchorMax.y);
    }

    private static Tween TweenRatio(RectTransform bar, float ratio, float duration, float delay)
    {
        if (bar == null) return null;
        return DOTween.To(() => bar.anchorMax.x, x => SetRatio(bar, x), ratio, duration)
            .SetDelay(delay).SetEase(Ease.OutQuad).SetUpdate(true);   // unscaled: hitstop / slow-mo don't freeze the bar
    }

    // ---------- Default layout ----------

    private void Reset()
    {
        BuildDefaultLayout();
    }

    [ContextMenu("Build Default Layout")]
    private void BuildDefaultLayout()
    {
        RectTransform root = transform as RectTransform;
        if (root == null) return;
        if (root.sizeDelta.x < 10f) root.sizeDelta = new Vector2(320f, 26f);

        if (fill == null)
        {
            CreateBar("Background", backgroundColor);
            trail = CreateBar("Trail", trailColor);
            fill = CreateBar("Fill", fillColor);
        }
        if (valueText == null) valueText = CreateText("Value", 18f, TextAlignmentOptions.Center, Vector2.zero, Vector2.one, Vector2.zero);
        if (titleText == null) titleText = CreateText("Title", 20f, TextAlignmentOptions.BottomLeft,
                                                      new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, 26f));
    }

    private RectTransform CreateBar(string objectName, Color color)
    {
        GameObject go = new GameObject(objectName, typeof(RectTransform), typeof(Image));
        go.transform.SetParent(transform, false);
        RegisterUndo(go);

        Image image = go.GetComponent<Image>();
        image.color = color;
        image.raycastTarget = false;

        RectTransform rect = (RectTransform)go.transform;
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;
        return rect;
    }

    private TMP_Text CreateText(string objectName, float size, TextAlignmentOptions alignment,
                                Vector2 anchorMin, Vector2 anchorMax, Vector2 heightAndOffset)
    {
        GameObject go = new GameObject(objectName, typeof(RectTransform), typeof(TextMeshProUGUI));
        go.transform.SetParent(transform, false);
        RegisterUndo(go);

        TextMeshProUGUI text = go.GetComponent<TextMeshProUGUI>();
        text.fontSize = size;
        text.fontStyle = FontStyles.Bold;
        text.alignment = alignment;
        text.raycastTarget = false;
        text.text = objectName == "Value" ? "100 / 100" : "PLAYER";

        RectTransform rect = text.rectTransform;
        rect.anchorMin = anchorMin;
        rect.anchorMax = anchorMax;
        if (heightAndOffset == Vector2.zero)
        {
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
        }
        else
        {
            // Title: a strip right above the bar.
            rect.pivot = new Vector2(0.5f, 0f);
            rect.sizeDelta = new Vector2(0f, heightAndOffset.y);
            rect.anchoredPosition = new Vector2(0f, 4f);
        }
        return text;
    }

    private static void RegisterUndo(GameObject go)
    {
#if UNITY_EDITOR
        if (!Application.isPlaying) UnityEditor.Undo.RegisterCreatedObjectUndo(go, "Build Health Bar Layout");
#endif
    }
}
