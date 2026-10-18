using UnityEngine;

[CreateAssetMenu(fileName = "AttackDataSO", menuName = "Enemy/Attack Data/New Attack Data", order = 0)]
public class AttackDataSO : ScriptableObject {
    [SerializeField] private AnimationClip animClip;
    [SerializeField] private AttackType attackType;
    [SerializeField] private float damage;
    [SerializeField] private float hitTime;
    [Tooltip("Seconds into the clip where the recovery starts. When the combo has a next attack, it starts here " +
             "(+ the step's Recovery After Attack) instead of after the whole clip + Idle: the attacks chain. " +
             "0 = off (wait for the clip end, like before). Tools > Project D > 7 fills it from the clips.")]
    [SerializeField, Min(0f)] private float chainOutTime;
    [Tooltip("Attacks with several hits in one clip (Bone Knight L3, Duelist L2, Warden L5): the 2nd, 3rd... hit, seconds " +
             "into the clip, after Hit Time. Each hit is deflected on its own. Empty = one hit.")]
    [SerializeField] private float[] extraHitTimes = new float[0];
    [Tooltip("Not an attack: a \"Raise Shield\" combo step (Gate Warden). No hit, no warning, no deflect; the enemy's " +
             "EnemyShield goes up at Hit Time (the moment the shield is raised in the clip). Damage / type are ignored.")]
    [SerializeField] private bool raisesShield;

    public AnimationClip AnimClip => animClip;
    public AttackType AttackType => attackType;
    public float Damage => damage;
    public float HitTime => hitTime;
    public float ChainOutTime => chainOutTime;
    public int HitCount => 1 + (extraHitTimes != null ? extraHitTimes.Length : 0);
    public bool RaisesShield => raisesShield;

    // Hit 0 = Hit Time, then the extra hits in order.
    public float GetHitTime(int index) => index <= 0 || extraHitTimes == null || index > extraHitTimes.Length
        ? hitTime : extraHitTimes[index - 1];
}