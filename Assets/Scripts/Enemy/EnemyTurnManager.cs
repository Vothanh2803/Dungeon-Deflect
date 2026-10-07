using System;
using UnityEngine;

public class EnemyTurnManager : MonoBehaviour
{
    private EnemyController currentEnemy;
    private EnemyAttackController attackController;
    private Health health;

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

    void OnDisable()
    {
        UnsignEvent();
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
