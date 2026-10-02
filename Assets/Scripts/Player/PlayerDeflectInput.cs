using System;
using UnityEngine;
using UnityEngine.InputSystem;

public class PlayerDeflectInput : MonoBehaviour
{
    [SerializeField] private InputActionReference deflectAction;
    
    private float pressTime = -999f;
    private bool isPressed = false;

    public event Action<float> DeflectPressed;
    public event Action<float> DeflectReleased;

    private void OnEnable() {
        if (deflectAction != null)
        {
            deflectAction.action.started += OnPressed;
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
            deflectAction.action.started -= OnPressed;
            deflectAction.action.canceled -= OnReleased;
        }
    }

    void OnPressed(InputAction.CallbackContext ctx)
    {
        if (GameStateManager.Instance == null || GameStateManager.Instance.CurrentState != GameState.Enemy) return;

        pressTime = Time.time;
        isPressed = true;
        DeflectPressed?.Invoke(pressTime);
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
