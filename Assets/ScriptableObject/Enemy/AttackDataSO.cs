using System;
using UnityEngine;

// One hit of a COMBO CLIP (27/10): a whole combo drawn as one animation clip (Bone Knight C1-C4). Each hit has its own
// type, damage and Can Counter; the clip's own Attack Type / Damage are only the overview.
[Serializable]
public class ComboHit
{
    [Tooltip("Seconds into the clip (frame / 12).")]
    [SerializeField, Min(0f)] private float time;
    [SerializeField] private AttackType attackType;
    [SerializeField, Min(0f)] private float damage;
    [Tooltip("Heavy only: a charged deflect on this hit opens the Counter (Posture full).")]
    [SerializeField] private bool canCounter;

    public float Time => time;
    public AttackType AttackType => attackType;
    public float Damage => damage;
    public bool CanCounter => canCounter;
}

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
    [Tooltip("COMBO CLIP (27/10): the clip is a whole combo, one entry per hit in order. Not empty = Hit Time / Extra Hit "
             + "Times / Attack Type / Damage above are ignored at runtime (EnemyAttackController plays the hits from here). "
             + "Empty = a normal attack.")]
    [SerializeField] private ComboHit[] comboHits = new ComboHit[0];

    public AnimationClip AnimClip => animClip;
    public AttackType AttackType => attackType;
    public float Damage => damage;
    public float HitTime => hitTime;
    public float ChainOutTime => chainOutTime;
    public int HitCount => 1 + (extraHitTimes != null ? extraHitTimes.Length : 0);
    public bool RaisesShield => raisesShield;
    public bool IsComboClip => comboHits != null && comboHits.Length > 0;
    public int ComboHitCount => comboHits != null ? comboHits.Length : 0;
    public ComboHit GetComboHit(int index) => comboHits[index];

    // Runtime hit data only (CreateComboHit, 27/10): the combo-clip AttackData it was made from and its hit index (-1 = a
    // normal attack). Lets a per-hit listener (EnemyTargetFx: Duelist C3's Dia Kiem) recognise "hit N of combo clip X".
    [System.NonSerialized] private AttackDataSO comboSource;
    [System.NonSerialized] private int comboHitIndex = -1;
    public AttackDataSO ComboSource => comboSource;
    public int ComboHitIndex => comboHitIndex;
    // This attack is `asset` itself (hitIndex < 0), or hit hitIndex of the combo clip `asset`.
    public bool Is(AttackDataSO asset, int hitIndex) =>
        hitIndex < 0 ? this == asset : comboSource == asset && comboHitIndex == hitIndex;

    // A runtime AttackData for one hit of a combo clip, so every listener of AttackStarted / AttackHit / Deflected keeps
    // reading AttackType / Damage / HitTime as for a normal attack. hitTime = lead: seconds from the moment its
    // AttackStarted is sent (the previous hit, or the clip start) to the hit. Not saved (DontSave); destroy it when done.
    public static AttackDataSO CreateComboHit(AttackDataSO clip, int index, float lead)
    {
        ComboHit hit = clip.comboHits[index];
        AttackDataSO data = CreateInstance<AttackDataSO>();
        data.name = $"{clip.name}_hit{index + 1}";
        data.hideFlags = HideFlags.DontSave;
        data.animClip = clip.animClip;
        data.attackType = hit.AttackType;
        data.damage = hit.Damage;
        data.hitTime = lead;
        data.comboSource = clip;
        data.comboHitIndex = index;
        return data;
    }

    // Hit 0 = Hit Time, then the extra hits in order.
    public float GetHitTime(int index) => index <= 0 || extraHitTimes == null || index > extraHitTimes.Length
        ? hitTime : extraHitTimes[index - 1];
}