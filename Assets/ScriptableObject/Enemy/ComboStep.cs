using UnityEngine;

[System.Serializable]
public class ComboStep
{
    [SerializeField] private AttackDataSO attackData;
    [SerializeField, Min(0f)] private float recoveryAfterAttack;

    public AttackDataSO AttackData => attackData;
    public float RecoveryAfterAttack => recoveryAfterAttack;
}
