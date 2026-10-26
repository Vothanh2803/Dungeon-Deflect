using DG.Tweening;
using TMPro;
using UnityEngine;

// Counter QTE visuals only, no judging (PlayerCounterSystem decides success / fail).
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

    // ---------- Event handlers ----------

    private void HandleCounterStarted(float approachDuration, float successWindow)
    {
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
