using UnityEngine;

[CreateAssetMenu(fileName = "ComboDataSO", menuName = "Enemy/Combo Data/New Combo Data", order = 0)]
public class ComboDataSO : ScriptableObject {
    [SerializeField] private ComboStep[] comboSteps;
    [Tooltip("Pick weight x this (1 = normal). Bone Knight C4, the lone heavy: lower.")]
    [SerializeField, Min(0f)] private float pickWeight = 1f;
    [Tooltip("Pick weight x this while the enemy's Posture bar is full (1 = no change). The lone heavy: higher - the full "
             + "bar waits for a heavy that can be countered.")]
    [SerializeField, Min(0f)] private float postureFullWeight = 1f;
    [Tooltip("Every hit of this combo deals its damage x this (rounded, at least 1). 1 = as in the AttackData. "
             + "Cursed Knight Combo05 (18 hits): 0.35 (27/10).")]
    [SerializeField, Min(0f)] private float damageScale = 1f;

    public ComboStep[] ComboSteps => comboSteps;
    public float DamageScale => damageScale;
    public float PickWeight => pickWeight;
    public float PostureFullWeight => postureFullWeight;
}