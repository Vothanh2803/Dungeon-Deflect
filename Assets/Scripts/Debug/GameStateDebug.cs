using UnityEngine;

public class GameStateDebug : MonoBehaviour
{
    [SerializeField] private GameStateManager gameStateManager;

    [Header("Health Debug")]
    [SerializeField] private Health playerHealth;
    [SerializeField] private float debugDamage = 5f;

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

    // Gan vao OnClick cua Button, hoac chuot phai component > Deal Debug Damage
    [ContextMenu("Deal Debug Damage")]
    public void DealDebugDamage()
    {
        if (playerHealth == null)
        {
            Debug.LogError("GameStateDebug is missing a Health reference.", this);
            return;
        }

        Debug.Log($"[HealthDebug] TakeDamage({debugDamage})");
        playerHealth.TakeDamage(debugDamage);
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

        if (gameStateManager.CurrentState != GameState.Player)
        {
            return;
        }

        // Chi ket thuc Player Turn; Enemy Turn do EnemyTurnManager tu ket thuc qua event
        gameStateManager.EndPlayerTurn();
    }
}
