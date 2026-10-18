using UnityEngine;

[RequireComponent(typeof(EnemyAttackController), typeof(Health))]
public class EnemyController : MonoBehaviour
{
    [SerializeField] private EnemyAttackController enemyAttackController;
    [SerializeField] private Health enemyHealth;
    [Tooltip("Optional (Posture, 18/10). Without it the old rule applies: every charged deflect of a Heavy ticked " +
             "\"Can Counter\" opens the Counter.")]
    [SerializeField] private EnemyPosture enemyPosture;
    [Tooltip("Optional (Gate Warden). Needed by combo steps whose AttackData has Raises Shield.")]
    [SerializeField] private EnemyShield enemyShield;
    [Tooltip("Attack spot of this enemy = CombatStage Enemy Attack X + this (world units, + = further from the player). " +
             "Enemies differ in body size and reach: the values put every body front at the same distance from the " +
             "player (Dark Knight 0, the spot tuned in the scene).")]
    [SerializeField] private float attackOffsetX;

    public EnemyAttackController EnemyAttackController => enemyAttackController;
    public Health EnemyHealth => enemyHealth;
    public float AttackOffsetX => attackOffsetX;
    public EnemyPosture EnemyPosture
    {
        get
        {
            if (enemyPosture == null) enemyPosture = GetComponent<EnemyPosture>();
            return enemyPosture;
        }
    }
    public EnemyShield EnemyShield   // null for enemies without a shield
    {
        get
        {
            if (enemyShield == null) enemyShield = GetComponent<EnemyShield>();
            return enemyShield;
        }
    }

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
