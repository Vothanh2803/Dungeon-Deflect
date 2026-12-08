using System;
using UnityEngine;

// One stage = fights in a row in the same scene (StageManager): kill the enemy -> heal a little -> the next one walks in.
// The stage progress bar (StageProgressView) shows these encounters. Made by Tools > Project D > Setup Everything:
//   Stage0 (Assets/ScriptableObject/Stage/Stage0.asset): TRAINING I, the forest gate, the Master-at-Arms (TutorialDirector,
//          part 1); StageTraining2.asset: TRAINING II at the outer gate (part 2, after The Village) - 08/12;
//   Stage1 (Stage1.asset): THE CASTLE, Bone Knight -> Hollow Duelist -> Gate Warden -> Dark Knight, locked until the
//          tutorial is cleared (StageProgress, PlayerPrefs).
// The main menu's stage select (StageSelectView) shows the "Stage select" part; each fight can have its own background
// (Arena: StageBackgroundView), else the stage's background, else the scene keeps its own.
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
        [Tooltip("Background of this fight (208 x 120, floor on row 86). Empty = the stage's background.")]
        [SerializeField] private Sprite background;
        [Tooltip("Torch flames on this background: flame bottom-centre in art px from the top-left of the background.")]
        [SerializeField] private Vector2[] torches = new Vector2[0];

        public EnemyController EnemyPrefab => enemyPrefab;
        public string DisplayName => displayName;
        public StageProgressView.RoundKind Kind => kind;
        public float MaxHPOverride => maxHPOverride;
        public Sprite Background => background;
        public Vector2[] Torches => torches ?? new Vector2[0];

        public void EditorSetName(string name) => displayName = name;   // 08/12: tool renames (Master-at-Arms -> MASTER)

        public Encounter(EnemyController prefab, string name, StageProgressView.RoundKind roundKind, float hpOverride = 0f)
        {
            enemyPrefab = prefab;
            displayName = name;
            kind = roundKind;
            maxHPOverride = hpOverride;
        }

#if UNITY_EDITOR
        public void EditorSetBackground(Sprite sprite, Vector2[] torchPositions)
        {
            background = sprite;
            torches = torchPositions ?? new Vector2[0];
        }
#endif
    }

    [Header("Stage select (main menu)")]
    [Tooltip("Save key: cleared stages are stored in PlayerPrefs under it (StageProgress).")]
    [SerializeField] private string stageId = "stage";
    [SerializeField] private string displayName = "STAGE";
    [Tooltip("Shown in the chip of the stage card (0 = tutorial).")]
    [SerializeField] private string numberLabel = "1";
    [Tooltip("Picture of the stage card (a background, 208 x 120).")]
    [SerializeField] private Sprite preview;
    [Tooltip("Lines under the route on the stage card. The first one is bright, the others dim; TMP rich text works.")]
    [SerializeField] private string[] descriptionLines = new string[0];
    [Tooltip("Stage id that must be cleared before this one opens. Empty = always open.")]
    [SerializeField] private string lockedUntilCleared = "";
    [Tooltip("Runs the step-by-step tutorial (TutorialDirector in the combat scene).")]
    [SerializeField] private bool isTutorial;
    [Tooltip("Which tutorial script TutorialDirector runs (08/12): 1 = the basics (Light, tap deflect), 2 = the heavy blow " +
             "(charged deflect, Posture, Counter).")]
    [SerializeField, Min(1)] private int tutorialPart = 1;

    [Header("Fights")]
    [SerializeField, Min(0)] private int floor = 1;
    [SerializeField] private Encounter[] encounters = new Encounter[0];
    [Tooltip("Part of the player's MAX HP healed after each won fight except the last (0.25 = 25%). HP is never refilled.")]
    [SerializeField, Range(0f, 1f)] private float healOnClear = 0.25f;

    [Header("Arena")]
    [Tooltip("Background of every fight that has none of its own. Empty = the scene keeps its background.")]
    [SerializeField] private Sprite background;
    [SerializeField] private Vector2[] backgroundTorches = new Vector2[0];
    [Tooltip("Strength of the dark edges (bg_vignette) in this stage: 1 = as ArenaMood sets them, 0.5 = half as dark " +
             "(developer 21/10: the forest and the castle read too dark at the edges).")]
    [SerializeField, Range(0f, 1f)] private float vignetteScale = 0.5f;

    public string StageId => stageId;
    public string DisplayName => displayName;
    public string NumberLabel => numberLabel;
    public Sprite Preview => preview;
    public string[] DescriptionLines => descriptionLines ?? new string[0];
    public string LockedUntilCleared => lockedUntilCleared;
    public bool IsTutorial => isTutorial;
    public int TutorialPart => tutorialPart;

    public int Floor => floor;
    public int Count => encounters != null ? encounters.Length : 0;
    public float HealOnClear => healOnClear;
    public float VignetteScale => vignetteScale;
    public Encounter Get(int index) => index >= 0 && index < Count ? encounters[index] : null;

    // Background of a fight: its own, else the stage's (null = keep the scene's).
    public Sprite GetBackground(int index)
    {
        Encounter encounter = Get(index);
        return encounter != null && encounter.Background != null ? encounter.Background : background;
    }

    public Vector2[] GetTorches(int index)
    {
        Encounter encounter = Get(index);
        if (encounter != null && encounter.Background != null) return encounter.Torches;
        return backgroundTorches ?? new Vector2[0];
    }

#if UNITY_EDITOR
    public void EditorSetup(int floorNumber, Encounter[] list, float heal)
    {
        floor = floorNumber;
        encounters = list ?? new Encounter[0];
        healOnClear = heal;
    }

    public void EditorSetSelect(string id, string name, string number, Sprite picture, string[] lines, string lockedUntil, bool tutorial)
    {
        stageId = id;
        displayName = name;
        numberLabel = number;
        preview = picture;
        descriptionLines = lines ?? new string[0];
        lockedUntilCleared = lockedUntil ?? "";
        isTutorial = tutorial;
    }

    public void EditorSetTutorialPart(int part) => tutorialPart = Mathf.Max(1, part);

    public void EditorSetArena(Sprite sprite, Vector2[] torchPositions)
    {
        background = sprite;
        backgroundTorches = torchPositions ?? new Vector2[0];
    }
#endif
}
