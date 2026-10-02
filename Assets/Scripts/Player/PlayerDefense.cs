using System;
using UnityEngine;

public class PlayerDefense : MonoBehaviour
{
    [SerializeField] private PlayerController playerController;
    [SerializeField] private EnemyTurnManager enemyTurnManager;

    private float tapTime = -9999f;
    private float tapWindow;

    public event Action<AttackDataSO> Deflected;
    public event Action<AttackDataSO> HitTaken;

    void Awake()
    {
        if (playerController == null) playerController = GetComponent<PlayerController>();

        if (enemyTurnManager == null) enemyTurnManager = FindAnyObjectByType<EnemyTurnManager>();
        if (enemyTurnManager == null) Debug.LogError($"PlayerDefense can't find EnemyTurnManager", this);
    }

    void OnEnable()
    {
        if (enemyTurnManager != null) enemyTurnManager.EnemyAttackHit += HandleEnemyAttackHit;
        if (playerController != null) playerController.PlayerDeflectInput.DeflectTapped += HandleDeflectTapped; 
    }

    void OnDisable()
    {
        if (enemyTurnManager != null) enemyTurnManager.EnemyAttackHit -= HandleEnemyAttackHit;
        if (playerController != null) playerController.PlayerDeflectInput.DeflectTapped -= HandleDeflectTapped; 
    }

    void HandleEnemyAttackHit(AttackDataSO enemyAttackData)
    {
        float elapsed = Time.time - tapTime;
        if (enemyAttackData.AttackType == AttackType.Light && elapsed <= tapWindow)
        {
            tapTime = -9999f;
            Deflected?.Invoke(enemyAttackData);

            Debug.Log($"DEFLECT SUCCED | {enemyAttackData.AttackType} | elapsed {elapsed:F3}s / window {tapWindow:F3}s");
        }
        else
        {
            playerController.PlayerHealth.TakeDamage(enemyAttackData.Damage);
            HitTaken?.Invoke(enemyAttackData);

            Debug.Log($"DEFLECT FAILED | {enemyAttackData.AttackType} | elapsed {elapsed:F3}s / window {tapWindow:F3}s");
        }
    }

    void HandleDeflectTapped(float tapTime, float tapWindow)
    {
        this.tapTime = tapTime;
        this.tapWindow = tapWindow;
    }
}
