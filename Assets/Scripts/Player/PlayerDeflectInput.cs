using System;
using UnityEngine;
using UnityEngine.InputSystem;

public class PlayerDeflectInput : MonoBehaviour
{
    [SerializeField] private InputActionReference deflectAction;
    [SerializeField] private PlayerController playerController;

    [Header("Deflect Setting")]
    [SerializeField, Min(0f)] private float baseTapWindow = 0.35f;
    [SerializeField, Min(0f)] private float minTapWindow = 0.05f;
    [SerializeField, Min(0f)] private float reducePerSpam = 0.05f;
    [SerializeField, Min(0f)] private float spamResetTime = 0.35f;

    [Header("Charge Setting")]
    [SerializeField, Min(0f)] private float chargeTime = 0.4f;
    [SerializeField, Min(0f)] private float chargeTolerance = 0.15f;
    [SerializeField, Min(0f)] private float chargedWindow = 0.18f;

    private float pressTime = -999f;
    private bool isPressed = false;
    private float currentTapWindow;

    public event Action<float, float> DeflectTapped;
    public event Action<float> DeflectReleased;

    public event Action ChargeCompleted;
    public event Action ChargeCanceled;
    public event Action<float, float> ChargeReleased;

    private bool chargeCompletedNotified = false;

    public float ChargeTime => chargeTime;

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

        if (Time.time - pressTime < spamResetTime)
        {
            currentTapWindow = Mathf.Max(currentTapWindow - reducePerSpam, minTapWindow);
        }
        else
        {
            currentTapWindow = baseTapWindow;
        }

        pressTime = Time.time;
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
        currentTapWindow = baseTapWindow;
        chargeCompletedNotified = false;

        if (!isPressed) return;
        isPressed = false;
        ChargeCanceled?.Invoke();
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
