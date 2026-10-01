using System;
using UnityEngine;

public class EnemyTurnManager : MonoBehaviour
{
    [SerializeField] private EnemyAttackController currentEnemy;

    public event Action<AttackDataSO> EnemyAttackHit; 
    public event Action EnemyTurnFinished;

    void OnEnable()
    {
        if (currentEnemy == null) return;

        currentEnemy.EnemyComboFinished += HandleComboFinished;
        currentEnemy.AttackHit += HandleAttackHit;
    }

    void OnDisable()
    {
        if (currentEnemy == null) return;

        currentEnemy.EnemyComboFinished -= HandleComboFinished; 
        currentEnemy.AttackHit -= HandleAttackHit;      
    }

    public void StartEnemyTurn()
    {
        if (currentEnemy == null) {
            Debug.LogError($"currentEnemy: {currentEnemy}");
            return;
        }
        
        currentEnemy.PlayRandomCombo();
    }

    private void HandleAttackHit(AttackDataSO attackData)
    {
        Debug.Log($"Enemy Attack hit: {attackData.AttackType} | Damage: {attackData.Damage}");
        EnemyAttackHit?.Invoke(attackData);
    }

    private void HandleComboFinished()
    {
        Debug.Log("Enemy combo finished");
        EnemyTurnFinished?.Invoke();
    }
}
