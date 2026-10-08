using UnityEngine;
using UnityEngine.InputSystem;

public class PlayerCounterInput : MonoBehaviour
{
    [SerializeField] private InputActionReference counterAction;
    [SerializeField] private PlayerController playerController;
    private PlayerCounterSystem playerCounterSystem;

    void Awake()
    {
        if (playerController == null) playerController = GetComponent<PlayerController>();
        playerCounterSystem = playerController.PlayerCounterSystem;
    }

    void OnEnable()
    {
        if (counterAction != null) counterAction.action.performed += HandleCounterPressed;
    }

    void OnDisable()
    {
        if (counterAction != null) counterAction.action.performed -= HandleCounterPressed;
    }

    private void HandleCounterPressed(InputAction.CallbackContext ctx)
    {
        if (!playerCounterSystem.IsActive) return;

        playerCounterSystem.TryPress();
    }
}
