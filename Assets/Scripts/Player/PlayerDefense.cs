using UnityEngine;

[RequireComponent(typeof(Health))]
public class PlayerDefense : MonoBehaviour
{
    private Health playerHealth;
    [SerializeField] private EnemyTurnManager enemyTurnManager;

    void Awake()
    {
        if (playerHealth == null) playerHealth = GetComponent<Health>();

        if (enemyTurnManager == null) enemyTurnManager = FindAnyObjectByType<EnemyTurnManager>();
        if (enemyTurnManager == null) Debug.LogError($"PlayerDefense can't find EnemyTurnManager", this);
    }

    void OnEnable()
    {
        if (enemyTurnManager != null) enemyTurnManager.EnemyAttackHit += HandleEnemyAttackHit;
    }

    void OnDisable()
    {
        if (enemyTurnManager != null) enemyTurnManager.EnemyAttackHit -= HandleEnemyAttackHit;
    }

    void HandleEnemyAttackHit(AttackDataSO enemyAttackData)
    {
        playerHealth.TakeDamage(enemyAttackData.Damage);
    }
}
