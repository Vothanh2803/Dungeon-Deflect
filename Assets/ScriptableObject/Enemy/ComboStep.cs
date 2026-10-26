using UnityEngine;

[System.Serializable]
public class ComboStep
{
    [SerializeField] private AttackDataSO attackData;
    [SerializeField, Min(0f)] private float recoveryAfterAttack;
    [Tooltip("Heavy only: a charged deflect on this step opens the Counter Attack. Ignored for Light.")]
    [SerializeField] private bool canCounter;

    public ComboStep() { }

    // Combo clips (27/10): EnemyAttackController builds one step per hit at runtime.
    public ComboStep(AttackDataSO attackData, float recoveryAfterAttack, bool canCounter)
    {
        this.attackData = attackData;
        this.recoveryAfterAttack = recoveryAfterAttack;
        this.canCounter = canCounter;
    }

    public AttackDataSO AttackData => attackData;
    public float RecoveryAfterAttack => recoveryAfterAttack;
    public bool CanCounter => canCounter;
}
