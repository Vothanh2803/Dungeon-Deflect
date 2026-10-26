using UnityEngine;

[CreateAssetMenu(fileName = "ComboDataSO", menuName = "Enemy/Combo Data/New Combo Data", order = 0)]
public class ComboDataSO : ScriptableObject {
    [SerializeField] private ComboStep[] comboSteps;
    [Tooltip("Pick weight x this (1 = normal). Bone Knight C4, the lone heavy: lower.")]
    [SerializeField, Min(0f)] private float pickWeight = 1f;
    [Tooltip("Pick weight x this while the enemy's Posture bar is full (1 = no change). The lone heavy: higher - the full "
             + "bar waits for a heavy that can be countered.")]
    [SerializeField, Min(0f)] private float postureFullWeight = 1f;

    public ComboStep[] ComboSteps => comboSteps;
    public float PickWeight => pickWeight;
    public float PostureFullWeight => postureFullWeight;
}