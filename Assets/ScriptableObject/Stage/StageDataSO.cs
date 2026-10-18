using System;
using UnityEngine;

// One stage = fights in a row in the same scene (StageManager): kill the enemy -> heal a little -> the next one walks in.
// The stage progress bar (StageProgressView) shows these encounters. Stage 1 (18/10): Bone Knight -> Hollow Duelist ->
// Gate Warden -> Dark Knight. Made by Tools > Project D > Setup Everything (Assets/ScriptableObject/Stage/Stage1.asset).
[CreateAssetMenu(fileName = "StageData", menuName = "Stage/Stage Data", order = 0)]
public class StageDataSO : ScriptableObject
{
    [Serializable]
    public class Encounter
    {
        [SerializeField] private EnemyController enemyPrefab;
        [Tooltip("Name on the enemy HP bar.")]
        [SerializeField] private string displayName;
        [Tooltip("Icon on the stage progress bar.")]
        [SerializeField] private StageProgressView.RoundKind kind = StageProgressView.RoundKind.Monster;
        [Tooltip("0 = the prefab's max HP.")]
        [SerializeField, Min(0f)] private float maxHPOverride;

        public EnemyController EnemyPrefab => enemyPrefab;
        public string DisplayName => displayName;
        public StageProgressView.RoundKind Kind => kind;
        public float MaxHPOverride => maxHPOverride;

        public Encounter(EnemyController prefab, string name, StageProgressView.RoundKind roundKind, float hpOverride = 0f)
        {
            enemyPrefab = prefab;
            displayName = name;
            kind = roundKind;
            maxHPOverride = hpOverride;
        }
    }

    [SerializeField, Min(1)] private int floor = 1;
    [SerializeField] private Encounter[] encounters = new Encounter[0];
    [Tooltip("Part of the player's MAX HP healed after each won fight except the last (0.25 = 25%). HP is never refilled.")]
    [SerializeField, Range(0f, 1f)] private float healOnClear = 0.25f;

    public int Floor => floor;
    public int Count => encounters != null ? encounters.Length : 0;
    public float HealOnClear => healOnClear;
    public Encounter Get(int index) => index >= 0 && index < Count ? encounters[index] : null;

#if UNITY_EDITOR
    public void EditorSetup(int floorNumber, Encounter[] list, float heal)
    {
        floor = floorNumber;
        encounters = list ?? new Encounter[0];
        healOnClear = heal;
    }
#endif
}
