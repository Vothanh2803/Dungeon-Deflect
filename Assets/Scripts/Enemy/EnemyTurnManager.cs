using System;
using UnityEngine;

public class EnemyTurnManager : MonoBehaviour
{
    [SerializeField] private EnemyAttackController currentEnemy;
    public event Action EnemyTurnFinished;

    void OnEnable()
    {
        if (currentEnemy == null) return;

        currentEnemy.EnemyComboFinished += HandleComboFinished;
    }

    void OnDisable()
    {
        if (currentEnemy == null) return;

        currentEnemy.EnemyComboFinished -= HandleComboFinished;       
    }

    public void StartEnemyTurn()
    {
        if (currentEnemy == null) return;
        
        currentEnemy.PlayRandomCombo();
    }

    private void HandleComboFinished()
    {
        Debug.Log("Enemy combo finished");
        EnemyTurnFinished?.Invoke();
    }
}
