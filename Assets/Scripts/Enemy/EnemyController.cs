using UnityEngine;

[RequireComponent(typeof(EnemyAttackController), typeof(Health))]
public class EnemyController : MonoBehaviour
{
    [SerializeField] private EnemyAttackController enemyAttackController;
    [SerializeField] private Health enemyHealth;

    public EnemyAttackController EnemyAttackController => enemyAttackController;
    public Health EnemyHealth => enemyHealth;

    void Awake()
    {
        if (enemyAttackController == null) enemyAttackController = GetComponent<EnemyAttackController>();
        if (enemyHealth == null) enemyHealth = GetComponent<Health>();

        EnemyTurnManager enemyTurnManager = FindAnyObjectByType<EnemyTurnManager>();
        if (enemyTurnManager == null) {
            Debug.LogError($"EnemyController on {gameObject.name} can't find EnemyTurnManager", this);
            return;
        }
        
        enemyTurnManager.SignIn(this);
    }
}
