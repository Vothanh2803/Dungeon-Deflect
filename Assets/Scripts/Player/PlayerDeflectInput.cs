using System;
using UnityEngine;
using UnityEngine.InputSystem;

public class PlayerDeflectInput : MonoBehaviour
{
    [SerializeField] private InputActionReference deflectAction;
    [SerializeField] private PlayerController playerController;

    [Header("Deflect Setting")]
    [SerializeField, Min(0f)] private float baseTapWindow = 0.24f;
    [Tooltip("The tap window never shrinks below this (30 ms).")]
    [SerializeField, Min(0f)] private float minTapWindow = 0.03f;
    [Tooltip("The tap window never grows above this, whatever adds to it (Adaptive Assist, Calm Mind and other cards, lessons).")]
    [SerializeField, Min(0.01f)] private float maxTapWindow = 0.45f;
    [Tooltip("Taps within Spam Reset Time of the previous one that bring the window from Base down to Min, in even steps "
             + "(2 -> 0.28, 0.155, 0.03).")]
    [SerializeField, Min(1)] private int spamTapsToMin = 2;
    [SerializeField, Min(0f)] private float spamResetTime = 0.35f;

    [Header("Charge Setting")]
    [SerializeField, Min(0f)] private float chargeTime = 0.4f;
    [SerializeField, Min(0f)] private float chargeTolerance = 0.15f;
    [Tooltip("With Adaptive Assist on, the charged window never goes below its hardest limit (0.20) - that is the start.")]
    [SerializeField, Min(0f)] private float chargedWindow = 0.18f;

    private float pressTime = -999f;
    private float spamPressTime = -999f;   // last tap that counts for the spam penalty (a deflect forgives it)
    private bool isPressed = false;
    private float currentTapWindow;

    public event Action<float, float> DeflectTapped;
    public event Action<float> DeflectReleased;

    public event Action ChargeCompleted;
    public event Action ChargeCanceled;
    public event Action<float, float> ChargeReleased;

    private bool chargeCompletedNotified = false;

    public float ChargeTime => chargeTime;
    public float ChargeTolerance => chargeTolerance * ChargeToleranceScale;   // HeavyMarkView: when the blood mark shows
    // Base x Adaptive Assist scale, kept inside Adaptive Assist's limits (the charged base starts at the hardest limit).
    public float ChargedWindow => Mathf.Clamp(BaseChargedWindow * ChargedWindowScale, ChargedWindowLimits.x, ChargedWindowLimits.y);
    // The tap window before the spam penalty and the card bonus (same rule).
    public float AdaptiveTapWindow => Mathf.Clamp(baseTapWindow * TapWindowScale, TapWindowLimits.x, TapWindowLimits.y);
    public float BaseTapWindow => baseTapWindow;
    public float BaseChargedWindow => Mathf.Max(chargedWindow, ChargedWindowLimits.x);
    public float SpamResetTime => spamResetTime;

    public float TapWindowScale { get; set; } = 1f;
    public float ChargedWindowScale { get; set; } = 1f;
    public float ChargeToleranceScale { get; set; } = 1f;

    public bool IsChargeUnlocked { get; set; } = true;

    // Adaptive Assist's limits (x = hardest, y = easiest); no limit while it is off.
    public Vector2 TapWindowLimits { get; set; } = new Vector2(0f, float.MaxValue);
    public Vector2 ChargedWindowLimits { get; set; } = new Vector2(0f, float.MaxValue);

    // Defense cards (Calm Mind...) widen both windows during the Enemy turn.
    private float WindowBonus
    {
        get
        {
            PlayerCombatModifiers modifiers = playerController != null ? playerController.PlayerCombatModifiers : null;
            return modifiers != null ? modifiers.DeflectWindowBonus : 0f;
        }
    }

    void Awake()
    {
        currentTapWindow = baseTapWindow;
        if (playerController == null) playerController = GetComponent<PlayerController>();
    }

    private void Start()
    {
        StageManager stage = FindAnyObjectByType<StageManager>();
        IsChargeUnlocked = StageProgress.IsChargeDeflectUnlocked(stage != null ? stage.StageData : null);
    }

    void Update()
    {
        UpdateIsPressed();
    }

    private void OnEnable() {
        if (deflectAction != null)
        {
            deflectAction.action.started += OnTapped;
            deflectAction.action.canceled += OnReleased;
        }
        else
        {
            Debug.LogError("PlayerDeflectInput can't find deflectAction", this);
        }
    }

    private void OnDisable() {
        if (deflectAction != null)
        {
            deflectAction.action.started -= OnTapped;
            deflectAction.action.canceled -= OnReleased;
        }
    }

    void OnTapped(InputAction.CallbackContext ctx)
    {
        if (GameStateManager.Instance == null || GameStateManager.Instance.CurrentState != GameState.Enemy) return;
        if (playerController.PlayerCounterSystem.IsActive) return;

        chargeCompletedNotified = false;

        if (Time.time - spamPressTime < spamResetTime)
        {
            float step = (baseTapWindow - minTapWindow) / Mathf.Max(1, spamTapsToMin);
            currentTapWindow = Mathf.Max(currentTapWindow - step, minTapWindow);
        }
        else
        {
            currentTapWindow = baseTapWindow;
        }

        pressTime = Time.time;
        spamPressTime = pressTime;
        isPressed = true;
        // Spam shrinks the window by the same ratio as the base (down to Min, below the adaptive limit).
        float spam = baseTapWindow > 0f ? currentTapWindow / baseTapWindow : 1f;
        float window = Mathf.Max(minTapWindow, AdaptiveTapWindow * spam);
        DeflectTapped?.Invoke(pressTime, Mathf.Min(window + WindowBonus, maxTapWindow));

        if (!IsChargeUnlocked)   // locked: the hold does nothing, the press is over
        {
            isPressed = false;
            DeflectReleased?.Invoke(0f);
        }
    }

    void OnReleased(InputAction.CallbackContext ctx)
    {
        if (isPressed == false) return; 

        float heldTime = Time.time - pressTime;
        isPressed = false;

        if (heldTime >= chargeTime && heldTime <= chargeTime + ChargeTolerance)
        {
            ChargeReleased?.Invoke(Time.time, ChargedWindow + WindowBonus);
        }

        DeflectReleased?.Invoke(heldTime);
    }

    // Called when the player gets hit: drop the current hold / charge and forget the last press,
    // so the next tap starts fresh (no spam penalty on the tap window).
    public void InterruptHold()
    {
        pressTime = -999f;
        spamPressTime = -999f;
        currentTapWindow = baseTapWindow;
        chargeCompletedNotified = false;

        if (!isPressed) return;
        isPressed = false;
        ChargeCanceled?.Invoke();
    }

    public void ForgiveSpam()
    {
        spamPressTime = -999f;
        currentTapWindow = baseTapWindow;
    }

    void CancelHold()
    {
        if (!isPressed) return;
    
        isPressed = false;
        ChargeCanceled?.Invoke();
    }

    void UpdateIsPressed()
    {
        if (isPressed)
        {
            if (GameStateManager.Instance == null || GameStateManager.Instance.CurrentState != GameState.Enemy)
            {
                CancelHold();
                return;
            }

            float heldTime = Time.time - pressTime;

            if (heldTime >= chargeTime && !chargeCompletedNotified)
            {
                ChargeCompleted?.Invoke();
                chargeCompletedNotified = true;
            }

            if (heldTime > chargeTime + ChargeTolerance)
            {
                CancelHold();
            }
        }
    }
}
