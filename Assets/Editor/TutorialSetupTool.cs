using System.Text;
using UnityEditor;
using UnityEngine;

// The two tutorials (08/12, claude/TUTORIAL_2STAGES_0812.md; replaces the Goblin tutorial of 21/10 - 05/11).
// Run by Tools > Project D > Setup Everything after the enemy setup (the Master-at-Arms prefab + its AttackData
// C1 = LIGHT, C2 = HEAVY come from EnemySetupTool). Created only when missing / filled only while empty:
//   - ComboData Assets/ScriptableObject/Enemy/MasterAtArms/Tutorial/Tutorial_<name>: Light, Light2, Light3, Heavy,
//     LightLightHeavy, LightHeavy (TutorialDirector plans them; tune the recoveries freely);
//   - Stage0.asset (TRAINING I: THE BASICS, id "tutorial", forest gate, part 1): the old tutorial Goblin is replaced by
//     the Master-at-Arms once (only while the stage still has the Goblin and the old texts);
//   - StageTraining2.asset (TRAINING II: THE HEAVY BLOW, id "tutorial2", outer gate, part 2), locked until The Village.
// The Castle's lock (-> tutorial2) is set by StageVillageSetupTool.RelinkCastle.
public static class TutorialSetupTool
{
    public const string StagePath = "Assets/ScriptableObject/Stage/Stage0.asset";
    public const string StageId = "tutorial";
    public const string Stage2Path = "Assets/ScriptableObject/Stage/StageTraining2.asset";
    public const string Stage2Id = "tutorial2";
    public const string ForestPath = "Assets/GameAssets/Background/bg_forest.png";
    private const string GatePath = "Assets/GameAssets/Background/bg_outer_gate.png";
    private static readonly Vector2[] GateTorches = { new Vector2(108.5f, 58f), new Vector2(164.5f, 58f) };

    private const string Knight = "MasterAtArms";
    private const string KnightName = "THE MASTER";   // 09/12 (developer: "The Master"): was MASTER-AT-ARMS, then MASTER
    private static readonly string[] OldKnightNames = { "MASTER-AT-ARMS", "MASTER" };   // renamed in existing stages
    private const string AttackFolder = "Assets/ScriptableObject/Enemy/MasterAtArms/AttackData";
    private const string ComboFolder = "Assets/ScriptableObject/Enemy/MasterAtArms/Tutorial";
    private const string OldGoblinPrefab = "Assets/Prefab/Enemy/Tutorial/Goblin.prefab";
    private const float PartOneHP = 60f;
    private const float PartTwoHP = 90f;

    public static string ComboPath(string name) => $"{ComboFolder}/Tutorial_{name}.asset";
    public static ComboDataSO LoadCombo(string name) => AssetDatabase.LoadAssetAtPath<ComboDataSO>(ComboPath(name));

    public static string EnsureTutorial()
    {
        StringBuilder report = new StringBuilder();
        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(EnemySetupTool.PrefabPath(Knight));
        EnemyController knight = prefab != null ? prefab.GetComponent<EnemyController>() : null;
        AttackDataSO light = AssetDatabase.LoadAssetAtPath<AttackDataSO>($"{AttackFolder}/C1_{Knight}.asset");
        AttackDataSO heavy = AssetDatabase.LoadAssetAtPath<AttackDataSO>($"{AttackFolder}/C2_{Knight}.asset");
        if (knight == null || light == null || heavy == null)
            return "Tutorial: no Master-at-Arms prefab / AttackData yet (run the enemy setup first): tutorials kept.";

        // recovery = rest after each clip before the next one (the clip itself is 1.33 s LIGHT / 2.33 s HEAVY)
        EnsureCombo("Light", report, (light, 0.35f));
        EnsureCombo("Light2", report, (light, 0.3f), (light, 0.35f));                    // one beat (1.6 s)
        EnsureCombo("Light3", report, (light, 0.2f), (light, 0.2f), (light, 0.35f));
        EnsureCombo("Heavy", report, (heavy, 0.35f));
        EnsureCombo("LightLightHeavy", report, (light, 0.3f), (light, 0.4f), (heavy, 0.35f));
        EnsureCombo("LightHeavy", report, (light, 0.4f), (heavy, 0.35f));

        report.AppendLine(EnsurePartOne(knight));
        report.AppendLine(EnsurePartTwo(knight));
        AssetDatabase.SaveAssets();
        return report.ToString();
    }

    private static void EnsureCombo(string name, StringBuilder report, params (AttackDataSO attack, float recovery)[] steps)
    {
        string path = ComboPath(name);
        if (AssetDatabase.LoadAssetAtPath<ComboDataSO>(path) != null) return;

        ArtImportTool.CreateFolders(ComboFolder);
        ComboDataSO combo = ScriptableObject.CreateInstance<ComboDataSO>();
        AssetDatabase.CreateAsset(combo, path);
        SerializedObject serialized = new SerializedObject(combo);
        SerializedProperty list = serialized.FindProperty("comboSteps");
        list.arraySize = steps.Length;
        for (int i = 0; i < steps.Length; i++)
        {
            SerializedProperty step = list.GetArrayElementAtIndex(i);
            step.FindPropertyRelative("attackData").objectReferenceValue = steps[i].attack;
            step.FindPropertyRelative("recoveryAfterAttack").floatValue = steps[i].recovery;
            step.FindPropertyRelative("canCounter").boolValue = false;   // combo clips: per hit (AttackData comboHits)
        }
        serialized.ApplyModifiedPropertiesWithoutUndo();
        report.AppendLine($"Tutorial: combo {name} created.");
    }

    // TRAINING I at the forest gate. A Stage0 made for the Goblin (the 05/11 tutorial) is switched over once.
    private static string EnsurePartOne(EnemyController knight)
    {
        Sprite forest = AssetDatabase.LoadAssetAtPath<Sprite>(ForestPath);
        StageDataSO stage = AssetDatabase.LoadAssetAtPath<StageDataSO>(StagePath);
        bool isNew = stage == null;
        if (isNew)
        {
            ArtImportTool.CreateFolders("Assets/ScriptableObject/Stage");
            stage = ScriptableObject.CreateInstance<StageDataSO>();
            AssetDatabase.CreateAsset(stage, StagePath);
        }

        GameObject oldGoblin = AssetDatabase.LoadAssetAtPath<GameObject>(OldGoblinPrefab);
        StageDataSO.Encounter fight = stage.Get(0);
        bool hasOldGoblin = fight != null && fight.EnemyPrefab != null && oldGoblin != null
                            && fight.EnemyPrefab.gameObject == oldGoblin;
        string result = "Stage0 (TRAINING I): kept.";
        if (isNew || stage.Count == 0 || fight == null || fight.EnemyPrefab == null || hasOldGoblin)
        {
            stage.EditorSetup(0, new[] { new StageDataSO.Encounter(knight, KnightName, StageProgressView.RoundKind.Monster, PartOneHP) }, 0f);
            result = isNew ? "Stage0 (TRAINING I) created: the Master-at-Arms at the forest gate."
                           : "Stage0: the tutorial Goblin replaced by the Master-at-Arms (TRAINING I).";
        }
        bool hasOldTexts = isNew || stage.StageId == "stage" || string.IsNullOrEmpty(stage.StageId) || stage.DisplayName == "TUTORIAL";
        if (hasOldTexts)
            stage.EditorSetSelect(StageId, "TRAINING I", "T1", stage.Preview != null ? stage.Preview : forest,
                                  new[] { "1 fight - the forest gate", "Learn: Chain, Compile, Deflect", "<color=#ff7a52>The Master</color>" },
                                  "", true);
        else if (stage.Preview == null && forest != null)
            stage.EditorSetSelect(stage.StageId, stage.DisplayName, stage.NumberLabel, forest, stage.DescriptionLines,
                                  stage.LockedUntilCleared, true);
        if (stage.GetBackground(0) == null && forest != null) stage.EditorSetArena(forest, new Vector2[0]);
        if (isNew || hasOldGoblin) stage.EditorSetTutorialPart(1);
        Rename(stage);
        EditorUtility.SetDirty(stage);
        return result;
    }

    // 08/12 (developer: "đổi tên kỵ sĩ thành Master") + 09/12 ("The Master"): the HP bar name (also the result / upgrade
    // screens: StageManager.CurrentDisplayName) and the stage select line of an existing stage. True when it changed.
    private static bool Rename(StageDataSO stage)
    {
        if (stage == null) return false;
        bool changed = false;
        StageDataSO.Encounter fight = stage.Get(0);
        if (fight != null && System.Array.IndexOf(OldKnightNames, fight.DisplayName) >= 0)
        {
            fight.EditorSetName(KnightName);
            changed = true;
        }
        string[] lines = stage.DescriptionLines;
        bool linesChanged = false;
        for (int i = 0; i < lines.Length; i++)
            if (lines[i] != null && lines[i].Contains("The Master-at-Arms"))
            {
                lines[i] = lines[i].Replace("The Master-at-Arms", "The Master");
                linesChanged = true;
            }
        if (linesChanged) stage.EditorSetSelect(stage.StageId, stage.DisplayName, stage.NumberLabel, stage.Preview, lines,
                                                stage.LockedUntilCleared, true);
        if (changed || linesChanged) EditorUtility.SetDirty(stage);
        return changed || linesChanged;
    }

    // 09/12: only the two training stages' names (Advanced > 23: no scene is opened or saved).
    public static string RenameTrainingStages()
    {
        StringBuilder report = new StringBuilder();
        foreach (string path in new[] { StagePath, Stage2Path })
        {
            StageDataSO stage = AssetDatabase.LoadAssetAtPath<StageDataSO>(path);
            if (stage == null) continue;
            bool changed = Rename(stage);
            StageDataSO.Encounter fight = stage.Get(0);
            report.AppendLine($"{stage.name}: {(changed ? "renamed" : "kept")} - HP bar name \"{(fight != null ? fight.DisplayName : "-")}\"");
        }
        AssetDatabase.SaveAssets();
        return report.Length > 0 ? report.ToString() : "No training stage yet (run Setup Everything / Advanced > 13 first).";
    }

    // TRAINING II at the outer gate, after The Village.
    private static string EnsurePartTwo(EnemyController knight)
    {
        Sprite gate = AssetDatabase.LoadAssetAtPath<Sprite>(GatePath);
        StageDataSO stage = AssetDatabase.LoadAssetAtPath<StageDataSO>(Stage2Path);
        bool isNew = stage == null;
        if (isNew)
        {
            ArtImportTool.CreateFolders("Assets/ScriptableObject/Stage");
            stage = ScriptableObject.CreateInstance<StageDataSO>();
            AssetDatabase.CreateAsset(stage, Stage2Path);
        }
        string result = "StageTraining2 (TRAINING II): kept.";
        StageDataSO.Encounter fight = stage.Get(0);
        if (isNew || fight == null || fight.EnemyPrefab == null)
        {
            stage.EditorSetup(0, new[] { new StageDataSO.Encounter(knight, KnightName, StageProgressView.RoundKind.Monster, PartTwoHP) }, 0f);
            stage.EditorSetTutorialPart(2);
            result = isNew ? "StageTraining2 created: TRAINING II, the Master-at-Arms at the outer gate."
                           : "StageTraining2: fight filled again.";
        }
        Rename(stage);
        if (isNew || stage.StageId == "stage" || string.IsNullOrEmpty(stage.StageId))
            stage.EditorSetSelect(Stage2Id, "TRAINING II", "T2", gate,
                                  new[] { "1 fight - the outer gate", "Learn: Charged Deflect, Posture,", "Counter" },
                                  StageVillageSetupTool.StageId, true);
        else if (stage.Preview == null && gate != null)
            stage.EditorSetSelect(stage.StageId, stage.DisplayName, stage.NumberLabel, gate, stage.DescriptionLines,
                                  stage.LockedUntilCleared, true);
        if (stage.GetBackground(0) == null && gate != null) stage.EditorSetArena(gate, GateTorches);
        EditorUtility.SetDirty(stage);
        return result;
    }
}
