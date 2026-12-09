using DG.Tweening;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

// Visual feedback for the on-screen Deflect button (DOTween). Add to canvas/DeflectButton.
// Reacts to PlayerDeflectInput / PlayerDefense events, so pressing F animates the button too.
//
//  - Not Enemy turn : button dims. Touching it plays a small "denied" shake.
//  - Press          : squish down + brighten.
//  - Charge ready   : turns red and keeps shaking (matches the ChargeBar).
//  - Release/cancel : springs back (OutBack) to normal.
//  - Deflect OK     : white flash + punch.  COUNTER: gold flash + bigger punch.
[RequireComponent(typeof(Image))]
public class DeflectButtonFeedback : MonoBehaviour, IPointerDownHandler
{
    [Header("Scale")]
    [SerializeField] private float pressedScale = 0.88f;
    [SerializeField] private float pressDuration = 0.06f;
    [SerializeField] private float releaseDuration = 0.18f;

    [Header("Colors")]
    [Tooltip("Alpha multiplier when it is not the Enemy turn (button can't be used).")]
    [SerializeField, Range(0f, 1f)] private float disabledAlpha = 0.35f;
    [SerializeField] private Color pressedTint = new Color(1f, 1f, 1f, 1f);
    [SerializeField, Range(0f, 1f)] private float pressedTintAmount = 0.35f;
    [SerializeField] private Color readyColor = new Color(1f, 0.3f, 0.25f, 1f);
    [SerializeField] private Color deflectFlashColor = Color.white;
    [SerializeField] private Color counterFlashColor = new Color(1f, 0.85f, 0.2f, 1f);
    [SerializeField] private float colorDuration = 0.08f;

    [Header("Shake")]
    [SerializeField] private float readyShakeStrength = 6f;
    [SerializeField] private float deniedShakeStrength = 14f;

    private RectTransform rect;
    private Image image;
    private Color normalColor;
    private Vector2 restPosition;

    private PlayerDeflectInput deflectInput;
    private PlayerDefense defense;

    private bool isHeld;
    private bool isReady;
    private bool wasEnemyTurn;

    private Tween scaleTween;
    private Tween colorTween;
    private Tween shakeTween;

    private void Awake()
    {
        rect = (RectTransform)transform;
        image = GetComponent<Image>();
        normalColor = image.color;
        restPosition = rect.anchoredPosition;
    }

    // The hint under the button ("TAP = DEFLECT  ·  HOLD = CHARGE"): where the charged deflect is still locked
    // (Training I, The Village) only its first part shows.
    private void Start()
    {
        StageManager stage = FindAnyObjectByType<StageManager>();
        if (StageProgress.IsChargeDeflectUnlocked(stage != null ? stage.StageData : null) || transform.parent == null) return;
        Transform hint = transform.parent.Find("Hint");
        TMPro.TMP_Text text = hint != null ? hint.GetComponent<TMPro.TMP_Text>() : null;
        if (text == null) return;
        int dot = text.text.IndexOf('·');
        if (dot > 0) text.text = text.text.Substring(0, dot).Trim();
    }

    private void OnEnable()
    {
        PlayerController player = FindAnyObjectByType<PlayerController>();
        if (player == null)
        {
            Debug.LogError("DeflectButtonFeedback can't find PlayerController", this);
            return;
        }

        deflectInput = player.PlayerDeflectInput;
        defense = player.PlayerDefense;

        deflectInput.DeflectTapped += HandlePressed;
        deflectInput.DeflectReleased += HandleReleased;
        deflectInput.ChargeCompleted += HandleChargeReady;
        deflectInput.ChargeCanceled += HandleChargeCanceled;
        defense.Deflected += HandleDeflected;
        defense.CounterTriggered += HandleCounter;

        wasEnemyTurn = IsEnemyTurn();
        image.color = CurrentBaseColor();
    }

    private void OnDisable()
    {
        if (deflectInput != null)
        {
            deflectInput.DeflectTapped -= HandlePressed;
            deflectInput.DeflectReleased -= HandleReleased;
            deflectInput.ChargeCompleted -= HandleChargeReady;
            deflectInput.ChargeCanceled -= HandleChargeCanceled;
        }
        if (defense != null)
        {
            defense.Deflected -= HandleDeflected;
            defense.CounterTriggered -= HandleCounter;
        }

        KillAll();
        rect.localScale = Vector3.one;
        rect.anchoredPosition = restPosition;
        isHeld = false;
        isReady = false;
    }

    private void Update()
    {
        // Dim / undim when the turn changes.
        bool enemyTurn = IsEnemyTurn();
        if (enemyTurn != wasEnemyTurn)
        {
            wasEnemyTurn = enemyTurn;
            TweenToBaseColor();
        }
    }

    // ---------- Event handlers ----------

    private void HandlePressed(float pressTime, float window)
    {
        isHeld = true;
        isReady = false;
        StopShake();

        KillTween(ref scaleTween);
        scaleTween = rect.DOScale(pressedScale, pressDuration).SetEase(Ease.OutQuad).SetLink(gameObject);
        TweenToBaseColor();
    }

    private void HandleReleased(float heldTime) => SpringBack();
    private void HandleChargeCanceled() => SpringBack();

    private void HandleChargeReady()
    {
        isReady = true;
        TweenToBaseColor();

        StopShake();
        shakeTween = rect.DOShakeAnchorPos(0.3f, readyShakeStrength, 30, 90f, false, false)
            .SetLoops(-1)
            .SetLink(gameObject);
    }

    private void HandleDeflected(AttackDataSO attack) => Flash(deflectFlashColor, 0.15f);
    private void HandleCounter(AttackDataSO attack) => Flash(counterFlashColor, 0.3f);

    // Touching the button when deflect isn't allowed (OnScreenButton still sends F, but input ignores it).
    public void OnPointerDown(PointerEventData eventData)
    {
        if (IsEnemyTurn()) return;

        StopShake();
        shakeTween = rect.DOShakeAnchorPos(0.25f, new Vector2(deniedShakeStrength, 0f), 20, 0f, false, true)
            .OnComplete(() => rect.anchoredPosition = restPosition)
            .SetLink(gameObject);
    }

    // ---------- Helpers ----------

    private void SpringBack()
    {
        isHeld = false;
        isReady = false;
        StopShake();

        KillTween(ref scaleTween);
        scaleTween = rect.DOScale(1f, releaseDuration).SetEase(Ease.OutBack).SetLink(gameObject);
        TweenToBaseColor();
    }

    private void Flash(Color flashColor, float punch)
    {
        KillTween(ref colorTween);
        colorTween = DOTween.Sequence()
            .Append(image.DOColor(flashColor, 0.04f))
            .Append(image.DOColor(CurrentBaseColor(), 0.15f))
            .SetLink(gameObject);

        // Punch on top of whatever scale the button has now (pressed or normal).
        rect.DOPunchScale(Vector3.one * punch, 0.2f, 8, 0.6f).SetLink(gameObject);
    }

    private void TweenToBaseColor()
    {
        KillTween(ref colorTween);
        colorTween = image.DOColor(CurrentBaseColor(), colorDuration).SetLink(gameObject);
    }

    private Color CurrentBaseColor()
    {
        if (!IsEnemyTurn())
        {
            Color dimmed = normalColor;
            dimmed.a *= disabledAlpha;
            return dimmed;
        }
        if (isReady) return readyColor;
        if (isHeld) return Color.Lerp(normalColor, pressedTint, pressedTintAmount);
        return normalColor;
    }

    private static bool IsEnemyTurn()
    {
        return GameStateManager.Instance != null && GameStateManager.Instance.CurrentState == GameState.Enemy;
    }

    private void StopShake()
    {
        KillTween(ref shakeTween);
        rect.anchoredPosition = restPosition;
    }

    private static void KillTween(ref Tween tween)
    {
        if (tween != null && tween.IsActive()) tween.Kill();
        tween = null;
    }

    private void KillAll()
    {
        KillTween(ref scaleTween);
        KillTween(ref colorTween);
        KillTween(ref shakeTween);
        rect.DOKill();
        image.DOKill();
    }
}
