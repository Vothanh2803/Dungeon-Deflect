using System;
using UnityEngine;

public class EnemyTurnManager : MonoBehaviour
{
    private EnemyController currentEnemy;
    private EnemyAttackController attackController;
    private Health health;

    [Tooltip("Optional. Found in the scene when empty.")]
    [SerializeField] private PlayerController playerController;
    private PlayerCounterSystem counterSystem;
    private PlayerAnimationController playerAnimation;
    private bool isCounterHitPending;   // QTE succeeded, waiting for the CounterAttack hit frame

    public event Action<ComboStep> EnemyAttackHit;
    public event Action EnemyTurnFinished;
    public event Action EnemyDied;

    public void SignIn(EnemyController newEnemy)
    {
        if (newEnemy == currentEnemy) return;

        UnsignEvent();

        currentEnemy = newEnemy;
        attackController = currentEnemy.EnemyAttackController;
        health = currentEnemy.EnemyHealth;

        attackController.EnemyComboFinished += HandleComboFinished;
        attackController.AttackHit += HandleAttackHit;
        health.Died += HandleEnemyDied;
    }

    void UnsignEvent()
    {
        if (attackController != null)
        {
            attackController.EnemyComboFinished -= HandleComboFinished;
            attackController.AttackHit -= HandleAttackHit; 
        }  

        if (health != null) health.Died -= HandleEnemyDied;
    }

    void OnEnable()
    {
        if (playerController == null) playerController = FindAnyObjectByType<PlayerController>();
        if (playerController == null)
        {
            Debug.LogError("EnemyTurnManager can't find PlayerController", this);
            return;
        }

        counterSystem = playerController.PlayerCounterSystem;
        playerAnimation = playerController.PlayerAnimationController;

        if (counterSystem != null)
        {
            counterSystem.CounterStarted += HandleCounterStarted;
            counterSystem.CounterExecuted += HandleCounterExecuted;
            counterSystem.CounterMissed += HandleCounterMissed;
        }
        if (playerAnimation != null) playerAnimation.CounterHitFrame += HandleCounterHitFrame;
    }

    void OnDisable()
    {
        UnsignEvent();

        if (counterSystem != null)
        {
            counterSystem.CounterStarted -= HandleCounterStarted;
            counterSystem.CounterExecuted -= HandleCounterExecuted;
            counterSystem.CounterMissed -= HandleCounterMissed;
        }
        if (playerAnimation != null) playerAnimation.CounterHitFrame -= HandleCounterHitFrame;
    }

    // ---------- Counter QTE ----------

    private void HandleCounterStarted(float approachDuration, float successWindow)
    {
        isCounterHitPending = false;
        if (attackController != null) attackController.HoldForCounter();
    }

    private void HandleCounterMissed()
    {
        isCounterHitPending = false;
        if (attackController != null) attackController.ResumeAfterCounterMissed();
    }

    private void HandleCounterExecuted()
    {
        isCounterHitPending = true;
        if (attackController != null) attackController.EndComboByCounter();
    }

    // Animation Event on the player's CounterAttack clip (hit frame).
    private void HandleCounterHitFrame()
    {
        if (!isCounterHitPending || health == null || health.IsDead) return;
        isCounterHitPending = false;

        health.TakeDamage(counterSystem.CounterDamage);
        attackController.PlayHurt(health.IsDead);
    }

    public void StartEnemyTurn()
    {
        if (attackController == null) {
            Debug.LogError("EnemyTurnManager can't find attackController", this);
            return;
        }
        
        attackController.PlayRandomCombo();
    }

    public void StopEnemyTurn()
    {
        if (attackController != null) attackController.StopCombo();
    }

    private void HandleAttackHit(ComboStep step)
    {
        AttackDataSO attackData = step.AttackData;
        Debug.Log($"Enemy Attack hit: {attackData.AttackType} | Damage: {attackData.Damage} | CanCounter: {step.CanCounter}");
        EnemyAttackHit?.Invoke(step);
    }

    private void HandleComboFinished()
    {
        Debug.Log("Enemy combo finished");
        EnemyTurnFinished?.Invoke();
    }

    private void HandleEnemyDied()
    {
        EnemyDied?.Invoke();
    }
}
