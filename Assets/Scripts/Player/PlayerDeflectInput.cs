using System;
using UnityEngine;
using UnityEngine.InputSystem;

public class PlayerDeflectInput : MonoBehaviour
{
    [SerializeField] private InputActionReference deflectAction;
    [SerializeField] private PlayerController playerController;

    [Header("Deflect Setting")]
    [SerializeField, Min(0f)] private float baseTapWindow = 0.35f;
    [Tooltip("The tap window never shrinks below this (developer 22/10: 30 ms).")]
    [SerializeField, Min(0f)] private float minTapWindow = 0.03f;
    [Tooltip("Taps within Spam Reset Time of the previous one that bring the window from Base down to Min, in even steps "
             + "(developer 25/10: 2 -> 0.28, 0.155, 0.03).")]
    [SerializeField, Min(1)] private int spamTapsToMin = 2;
    [SerializeField, Min(0f)] private float spamResetTime = 0.35f;

    [Header("Charge Setting")]
    [SerializeField, Min(0f)] private float chargeTime = 0.4f;
    [SerializeField, Min(0f)] private float chargeTolerance = 0.15f;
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
    public float ChargedWindow => AssistChargedWindow > 0f ? AssistChargedWindow : chargedWindow * ChargedWindowScale;
    public float BaseTapWindow => baseTapWindow;
    public float SpamResetTime => spamResetTime;

    // Adaptive Assist (08/12, AdaptiveAssist): x on the tap window (the spam floor Min Tap Window stays), the charged
    // window and the charge tolerance. 1 = as set in the Inspector. A tutorial lesson window (Assist*) still wins.
    public float TapWindowScale { get; set; } = 1f;
    public float ChargedWindowScale { get; set; } = 1f;
    public float ChargeToleranceScale { get; set; } = 1f;

    // Charge Deflect locked in the light-only stages (developer 08/12, StageProgress.IsLightOnly, set in Start): every press is a tap -
    // it ends at once (DeflectReleased(0)), so no charge bar, no charge pose, no charged release.
    public bool IsChargeUnlocked { get; set; } = true;

    // Tutorial lessons (05/11): when above 0 these replace the tap window (no spam penalty) / the charged window.
    public float AssistTapWindow { get; set; }
    public float AssistChargedWindow { get; set; }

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
        float window = AssistTapWindow > 0f ? AssistTapWindow : Mathf.Max(minTapWindow, currentTapWindow * TapWindowScale);
        DeflectTapped?.Invoke(pressTime, window + WindowBonus);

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

    // A deflect landed (PlayerDefense, developer 22/10): that tap was on the beat, not spam. The next tap starts
    // fresh, so multi-hit attacks (Duelist L2, Warden L5: hits 0.25 s apart) keep the full window when tapped right.
    // The hold / charge in progress is not touched.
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
