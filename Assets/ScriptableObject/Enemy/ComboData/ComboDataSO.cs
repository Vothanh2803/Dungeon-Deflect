using UnityEngine;

[CreateAssetMenu(fileName = "ComboDataSO", menuName = "Enemy/Combo Data/New Combo Data", order = 0)]
public class ComboDataSO : ScriptableObject {
    [SerializeField] private ComboStep[] comboSteps;
    public ComboStep[] ComboSteps => comboSteps;
}