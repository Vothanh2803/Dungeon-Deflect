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
    public float ChargeTolerance => chargeTolerance;   // HeavyMarkView: when the blood mark shows
    public float ChargedWindow => chargedWindow;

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
        DeflectTapped?.Invoke(pressTime, currentTapWindow + WindowBonus);
    }

    void OnReleased(InputAction.CallbackContext ctx)
    {
        if (isPressed == false) return; 

        float heldTime = Time.time - pressTime;
        isPressed = false;

        if (heldTime >= chargeTime && heldTime <= chargeTime + chargeTolerance)
        {
            ChargeReleased?.Invoke(Time.time, chargedWindow + WindowBonus);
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

            if (heldTime > chargeTime + chargeTolerance)
            {
                CancelHold();
            }
        }
    }
}
