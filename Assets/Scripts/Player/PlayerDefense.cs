using System;
using UnityEngine;

public class PlayerDefense : MonoBehaviour
{
    [SerializeField] private PlayerController playerController;
    [SerializeField] private EnemyTurnManager enemyTurnManager;

    private float tapTime = -9999f;
    private float tapWindow;
    private float chargedReleaseTime;
    private float chargeWindow;

    public event Action<AttackDataSO> Deflected;
    public event Action<AttackDataSO> HitTaken;
    public event Action<AttackDataSO> CounterTriggered;
    public event Action<AttackDataSO> ChargedDeflected;   // any attack deflected by a charged release (Light or Heavy)

    void Awake()
    {
        if (playerController == null) playerController = GetComponent<PlayerController>();

        if (enemyTurnManager == null) enemyTurnManager = FindAnyObjectByType<EnemyTurnManager>();
        if (enemyTurnManager == null) Debug.LogError($"PlayerDefense can't find EnemyTurnManager", this);
    }

    void OnEnable()
    {
        if (enemyTurnManager != null) enemyTurnManager.EnemyAttackHit += HandleEnemyAttackHit;
        if (playerController != null) {
            playerController.PlayerDeflectInput.DeflectTapped += HandleDeflectTapped; 
            playerController.PlayerDeflectInput.ChargeReleased += HandleDeflectCharged;
        }
    }

    void OnDisable()
    {
        if (enemyTurnManager != null) enemyTurnManager.EnemyAttackHit -= HandleEnemyAttackHit;
        if (playerController != null) {
            playerController.PlayerDeflectInput.DeflectTapped -= HandleDeflectTapped; 
            playerController.PlayerDeflectInput.ChargeReleased -= HandleDeflectCharged;
        }
    }

    void HandleEnemyAttackHit(ComboStep step)
    {
        AttackDataSO enemyAttackData = step.AttackData;
        float tapElapsed = Time.time - tapTime;
        float chargeElapsed = Time.time - chargedReleaseTime;

        if (enemyAttackData.AttackType == AttackType.Light && tapElapsed <= tapWindow)
        {
            tapTime = -9999f;
            Deflected?.Invoke(enemyAttackData);
        }
        else if (chargeElapsed <= chargeWindow)
        {
            chargedReleaseTime = -9999f;
            Deflected?.Invoke(enemyAttackData);
            ChargedDeflected?.Invoke(enemyAttackData);
            // Counter only on Heavy steps ticked "Can Counter" in the ComboData.
            if (enemyAttackData.AttackType == AttackType.Heavy && step.CanCounter) CounterTriggered?.Invoke(enemyAttackData);
        }
        else
        {
            // Getting hit cancels any hold / charge and clears the tap spam penalty (before Hurt plays).
            playerController.PlayerDeflectInput.InterruptHold();
            playerController.PlayerHealth.TakeDamage(enemyAttackData.Damage);
            HitTaken?.Invoke(enemyAttackData);
        }
    }

    void HandleDeflectTapped(float tapTime, float tapWindow)
    {
        this.tapTime = tapTime;
        this.tapWindow = tapWindow;
    }

    void HandleDeflectCharged(float chargedReleaseTime, float chargeWindow)
    {
        this.chargedReleaseTime = chargedReleaseTime;
        this.chargeWindow = chargeWindow;
    }
}
