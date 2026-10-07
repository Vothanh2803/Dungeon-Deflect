using UnityEngine;

[System.Serializable]
public class ComboStep
{
    [SerializeField] private AttackDataSO attackData;
    [SerializeField, Min(0f)] private float recoveryAfterAttack;
    [Tooltip("Heavy only: a charged deflect on this step opens the Counter Attack. Ignored for Light.")]
    [SerializeField] private bool canCounter;

    public AttackDataSO AttackData => attackData;
    public float RecoveryAfterAttack => recoveryAfterAttack;
    public bool CanCounter => canCounter;
}
