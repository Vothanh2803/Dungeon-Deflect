using System;
using UnityEngine;
using UnityEngine.InputSystem;

public class PlayerDeflectInput : MonoBehaviour
{
    [SerializeField] private InputActionReference deflectAction;

    [Header("Deflect Setting")]
    [SerializeField, Min(0f)] private float baseTapWindow = 0.35f;
    [SerializeField, Min(0f)] private float minTapWindow = 0.05f;
    [SerializeField, Min(0f)] private float reducePerSpam = 0.05f;
    [SerializeField, Min(0f)] private float spamResetTime = 0.35f;

    
    
    private float pressTime = -999f;
    private bool isPressed = false;
    private float currentTapWindow;

    public event Action<float, float> DeflectTapped;
    public event Action<float> DeflectReleased;

    void Awake()
    {
        currentTapWindow = baseTapWindow;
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
        DeflectTapped?.Invoke(pressTime, currentTapWindow);

        Debug.Log($"Player [Deflect] Press at {pressTime:F2}s");
    }

    void OnReleased(InputAction.CallbackContext ctx)
    {
        if (isPressed == false) return; 

        float heldTime = Time.time - pressTime;
        isPressed = false;
        DeflectReleased?.Invoke(heldTime);

        Debug.Log($"Player [Deflect] Release, held {heldTime:F2}s");
    }
}
