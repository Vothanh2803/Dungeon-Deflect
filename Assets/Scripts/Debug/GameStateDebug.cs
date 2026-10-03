using UnityEngine;
using UnityEngine.UI;

public class GameStateDebug : MonoBehaviour
{
    [SerializeField] private GameStateManager gameStateManager;

    [Header("Health Debug")]
    [SerializeField] private Health playerHealth;

    [Header("Buttons")]
    [Tooltip("Greyed out (not clickable) when it is not the Player turn. Auto-found by name if empty.")]
    [SerializeField] private Button playerAttackButton;

    private void Awake()
    {
        if (playerAttackButton == null)
        {
            GameObject buttonObject = GameObject.Find("Debug_PlayerAttackButton");
            if (buttonObject != null) playerAttackButton = buttonObject.GetComponent<Button>();
        }
    }

    private void OnEnable()
    {
        if (playerHealth == null) return;

        playerHealth.HealthChanged += LogHealthChanged;
        playerHealth.Died += LogDied;
    }

    private void OnDisable()
    {
        if (playerHealth == null) return;

        playerHealth.HealthChanged -= LogHealthChanged;
        playerHealth.Died -= LogDied;
    }

    private void Update()
    {
        // Guard 1: the button can only be clicked during the Player turn.
        if (playerAttackButton != null && gameStateManager != null)
        {
            playerAttackButton.interactable = gameStateManager.CurrentState == GameState.Player;
        }
    }

    private void LogHealthChanged()
    {
        Debug.Log($"[HealthDebug] HealthChanged -> HP = {playerHealth.CurrentHP}");
    }

    private void LogDied()
    {
        Debug.Log("[HealthDebug] Died fired");
    }

    public void SimulatePlayerAttack()
    {
        if (gameStateManager == null)
        {
            Debug.LogError("GameStateDebug is missing a GameStateManager reference.", this);
            return;
        }

        // Guard 2: ignore the call outside the Player turn (e.g. called from code or a second button).
        if (gameStateManager.CurrentState != GameState.Player)
        {
            Debug.LogWarning($"[GameStateDebug] SimulatePlayerAttack ignored: current state is {gameStateManager.CurrentState}");
            return;
        }

        // Chi ket thuc Player Turn; Enemy Turn do EnemyTurnManager tu ket thuc qua event
        gameStateManager.EndPlayerTurn();
    }
}
