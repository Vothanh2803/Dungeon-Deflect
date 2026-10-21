using System.Collections.Generic;
using DG.Tweening;
using TMPro;
using UnityEngine;

// "TOTAL DAMAGE" (top-right, under the pause button, behind the enemy).
//   Appears with the first hit and adds the damage of every hit. Every hit: the label and the number bounce
//   (grow, then snap back - UITween.Bounce), the number more than the label.
//   Starts again from 0 when a chain starts and when an Enemy turn starts (a counter makes its own total).
//   Fades out a moment after the last hit, once the chain is over. Real time: it keeps moving in slow motion.
// Punchier (22/10): the number ROLLS up to the new total, flashes white and buzzes 1 art px on every hit, and bounces
// a little higher with every hit of the chain. Display only. (The end-of-chain slam was tried and dropped.)
[RequireComponent(typeof(CanvasGroup))]
public class TotalDamageView : MonoBehaviour
{
    [Header("Parts (Build Default Layout fills these)")]
    [SerializeField] private TMP_Text labelText;
    [SerializeField] private TMP_Text valueText;

    [Header("Feel (real seconds)")]
    [Tooltip("Peak scale of the number on every hit (then it snaps back to 1).")]
    [SerializeField, Min(1f)] private float valueBounceScale = 2f;
    [Tooltip("Peak scale of the TOTAL DAMAGE label on every hit.")]
    [SerializeField, Min(1f)] private float labelBounceScale = 1.5f;
    [Tooltip("Stays on screen this long after the last hit (and after the end of the chain).")]
    [SerializeField, Min(0f)] private float holdTime = 2f;
    [SerializeField, Min(0f)] private float fadeDuration = 0.4f;

    [Header("Punch (real seconds, 22/10)")]
    [Tooltip("The number counts up to the new total in this time.")]
    [SerializeField, Min(0f)] private float rollDuration = 0.25f;
    [Tooltip("White flash of the number on a hit.")]
    [SerializeField, Min(0f)] private float hitFlash = 0.08f;
    [Tooltip("Buzz of the number on a hit (canvas units; 4 = 1 art px).")]
    [SerializeField, Min(0f)] private float hitShake = 4f;
    [SerializeField, Min(0f)] private float hitShakeTime = 0.15f;
    [Tooltip("Number bounce added per hit of the chain, up to Max Bounce Grow.")]
    [SerializeField, Min(0f)] private float bounceGrowPerHit = 0.1f;
    [SerializeField, Min(0f)] private float maxBounceGrow = 0.6f;

    private CanvasGroup group;
    private Health enemyHealth;
    private ChainExecutor executor;
    private GameStateManager gameStateManager;
    private EnemyTurnManager turnManager;   // the stage's next enemy
    private float total;
    private float lastActivityTime = -999f;
    private bool isShown;
    private Tween valueBounce;
    private Tween labelBounce;
    private Tween rollTween;
    private Tween flashTween;
    private Tween shakeTween;
    private float shownTotal;   // what the number shows while it rolls up
    private int hits;           // hits since the total started
    private Color valueColor;
    private Vector2 valueHome;

    private void Awake()
    {
        group = GetComponent<CanvasGroup>();
        group.blocksRaycasts = false;
        group.interactable = false;
        group.alpha = 0f;
    }

    private void Start()
    {
        EnemyController enemy = FindAnyObjectByType<EnemyController>();
        enemyHealth = enemy != null ? enemy.EnemyHealth : null;
        executor = FindAnyObjectByType<ChainExecutor>();
        gameStateManager = GameStateManager.Instance;

        if (enemyHealth != null) enemyHealth.Damaged += HandleEnemyDamaged;
        turnManager = FindAnyObjectByType<EnemyTurnManager>();
        if (turnManager != null) turnManager.EnemyChanged += HandleEnemyChanged;
        if (executor != null)
        {
            executor.ChainStarted += HandleChainStarted;
            executor.ChainFinished += HandleChainFinished;
        }
        if (gameStateManager != null) gameStateManager.StateChanged += HandleStateChanged;
        if (valueText != null)
        {
            valueColor = valueText.color;
            valueHome = valueText.rectTransform.anchoredPosition;
        }
    }

    private void HandleEnemyChanged(EnemyController enemy)
    {
        if (enemyHealth != null) enemyHealth.Damaged -= HandleEnemyDamaged;
        enemyHealth = enemy != null ? enemy.EnemyHealth : null;
        if (enemyHealth != null) enemyHealth.Damaged += HandleEnemyDamaged;
    }

    private void OnDestroy()
    {
        if (turnManager != null) turnManager.EnemyChanged -= HandleEnemyChanged;
        if (enemyHealth != null) enemyHealth.Damaged -= HandleEnemyDamaged;
        if (executor != null)
        {
            executor.ChainStarted -= HandleChainStarted;
            executor.ChainFinished -= HandleChainFinished;
        }
        if (gameStateManager != null) gameStateManager.StateChanged -= HandleStateChanged;
        valueBounce?.Kill();
        labelBounce?.Kill();
        rollTween?.Kill();
        flashTween?.Kill();
        shakeTween?.Kill();
        group.DOKill();
    }

    private void Update()
    {
        if (!isShown) return;
        bool isChainRunning = executor != null && executor.IsRunning;
        if (!isChainRunning && Time.unscaledTime - lastActivityTime > holdTime) Hide();
    }

    // ---------- Event handlers ----------

    private void HandleChainStarted(IReadOnlyList<ChainAction> actions) => ResetTotal();

    private void HandleChainFinished() => lastActivityTime = Time.unscaledTime;

    private void HandleStateChanged(GameState state)
    {
        if (state == GameState.Enemy) ResetTotal();
    }

    private void HandleEnemyDamaged(float amount)
    {
        total += amount;
        hits++;
        lastActivityTime = Time.unscaledTime;
        if (valueText == null) return;

        if (!isShown) Show();
        rollTween?.Kill();
        rollTween = DOVirtual.Float(shownTotal, total, rollDuration, value =>
        {
            shownTotal = value;
            if (valueText != null) valueText.text = Mathf.RoundToInt(value).ToString();
        }).SetEase(Ease.OutCubic).SetUpdate(true).SetLink(gameObject);

        float grow = Mathf.Min((hits - 1) * bounceGrowPerHit, maxBounceGrow);
        valueBounce?.Kill();
        valueBounce = UITween.Bounce(valueText.rectTransform, valueBounceScale + grow);
        Flash(hitFlash);
        Shake(hitShake, hitShakeTime);
        if (labelText != null)
        {
            labelBounce?.Kill();
            labelBounce = UITween.Bounce(labelText.rectTransform, labelBounceScale);
        }
    }

    // White, then back to the number's own colour.
    private void Flash(float duration)
    {
        flashTween?.Kill();
        valueText.color = Color.white;
        flashTween = valueText.DOColor(valueColor, duration).SetEase(Ease.InQuad).SetUpdate(true).SetLink(gameObject);
    }

    // Left-right buzz on whole art pixels, fading out.
    private void Shake(float size, float duration)
    {
        shakeTween?.Kill();
        RectTransform rect = valueText.rectTransform;
        shakeTween = DOVirtual.Float(0f, 1f, duration, p =>
        {
            if (rect == null) return;
            int tick = Mathf.FloorToInt(p * duration * 45f);
            float x = (tick % 2 == 0 ? 1f : -1f) * size * (1f - p);
            rect.anchoredPosition = valueHome + new Vector2(Mathf.Round(x / 4f) * 4f, 0f);
        }).SetUpdate(true).SetEase(Ease.Linear).SetLink(gameObject)
          .OnKill(() =>
          {
              if (rect != null) rect.anchoredPosition = valueHome;
          });
    }

    // ---------- Show / hide ----------

    private void ResetTotal()
    {
        total = 0f;
        shownTotal = 0f;
        hits = 0;
        rollTween?.Kill();
        isShown = false;
        group.DOKill();
        group.alpha = 0f;
    }

    private void Show()
    {
        isShown = true;
        group.DOKill();
        group.DOFade(1f, 0.1f).SetUpdate(true).SetLink(gameObject);
    }

    private void Hide()
    {
        isShown = false;
        group.DOKill();
        group.DOFade(0f, fadeDuration).SetUpdate(true).SetLink(gameObject);
    }

    // ---------- Default layout ----------

    // Root: anchored top-right by the scene builder. Texts right-aligned; the number grows from its right edge.
    public void BuildDefaultLayout(CombatUISkinSO skin)
    {
        UIFactory.DestroyChildren(transform);
        RectTransform root = (RectTransform)transform;
        root.sizeDelta = new Vector2(320f, 110f);
        GetComponent<CanvasGroup>().alpha = 0f;

        // Sizes and colours: developer 10/10 (label 32 bold, number 56 orange).
        labelText = UIFactory.CreateText("Label", transform, skin, "TOTAL DAMAGE", 32f, new Color(0.48393556f, 0.55350363f, 0.7075472f, 1f), TextAlignmentOptions.TopRight);
        labelText.fontStyle = FontStyles.Bold;
        UIFactory.Place(labelText.rectTransform, UIFactory.TopRight, Vector2.zero, new Vector2(320f, 34f));
        labelText.textWrappingMode = TextWrappingModes.NoWrap;

        valueText = UIFactory.CreateText("Value", transform, skin, "0", 56f, new Color(1f, 0.5008383f, 0.14509803f, 1f), TextAlignmentOptions.Right);
        UIFactory.Place(valueText.rectTransform, UIFactory.TopRight, new Vector2(1f, 0.5f), new Vector2(0f, -70f), new Vector2(320f, 72f));
        valueText.textWrappingMode = TextWrappingModes.NoWrap;
    }
}
