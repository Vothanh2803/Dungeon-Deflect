using UnityEngine;

[CreateAssetMenu(fileName = "AttackDataSO", menuName = "Enemy/Attack Data/New Attack Data", order = 0)]
public class AttackDataSO : ScriptableObject {
    [SerializeField] private AnimationClip animClip;
    [SerializeField] private AttackType attackType;
    [SerializeField] private float damage;
    [SerializeField] private float hitTime;

    public AnimationClip AnimClip => animClip;
    public AttackType AttackType => attackType;
    public float Damage => damage;
    public float HitTime => hitTime;

    
}