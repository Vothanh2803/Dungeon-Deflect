using System.Collections.Generic;
using System.Text;
using UnityEditor;
using UnityEngine;

// Tutorial data (21/10, claude/TUTORIAL_SCRIPT.md). Run by Tools > Project D > Setup Everything. Everything is created
// only when missing (tune the assets freely afterwards):
//   - AttackData L1 / L2 / H1 of the tutorial Goblin: copies of the Goblin's (same clips and hit times), low damage 3 / 3 / 5;
//   - ComboData: Tutorial_Light (L1), Tutorial_Heavy (H1, no counter), Tutorial_Counter (H1, counter): one attack per
//     try, the Goblin repeats it until the player gets it right (bản 4; Tutorial_Tap / Tutorial_Charge are no longer used),
//     Tutorial_Free01 / 02 (after the lessons, if the Counter did not finish the Goblin);
//   - prefab Assets/Prefab/Enemy/Tutorial/Goblin.prefab: the Goblin art on a child (its sprites are centred: the child
//     sits 20 art px up, so the root is at the feet like every other enemy), x9, HP 80, Posture 60, speed 0.8;
//   - Assets/ScriptableObject/Stage/Stage0.asset: TUTORIAL, the forest gate (bg_forest), that Goblin.
public static class TutorialSetupTool
{
    public const string StagePath = "Assets/ScriptableObject/Stage/Stage0.asset";
    public const string StageId = "tutorial";
    public const string PrefabPath = "Assets/Prefab/Enemy/Tutorial/Goblin.prefab";
    private const string DataFolder = "Assets/ScriptableObject/Enemy/GoblinTutorial";
    private const string GoblinData = "Assets/ScriptableObject/Enemy/Goblin/AttackData";
    private const string GoblinPrefab = "Assets/Prefab/Enemy/Goblin.prefab";
    public const string ForestPath = "Assets/GameAssets/Background/bg_forest.png";

    private const float MaxHP = 80f;
    private const int MaxPosture = 60;
    private const float Speed = 0.8f;
    private const float Recovery = 0.35f;

    public static string ComboPath(string name) => $"{DataFolder}/ComboData/Tutorial_{name}.asset";

    public static string EnsureTutorial()
    {
        StringBuilder report = new StringBuilder();
        Dictionary<string, AttackDataSO> attacks = new Dictionary<string, AttackDataSO>
        {
            ["L1"] = EnsureAttack("L1", 3f, report),
            ["L2"] = EnsureAttack("L2", 3f, report),
            ["H1"] = EnsureAttack("H1", 5f, report),
        };
        foreach (AttackDataSO attack in attacks.Values)
            if (attack == null) return report + "Tutorial: the Goblin's L1 / L2 / H1 AttackData are missing.";

        ComboDataSO free1 = EnsureCombo("Free01", report, (attacks["L1"], false), (attacks["H1"], true));
        ComboDataSO free2 = EnsureCombo("Free02", report, (attacks["L2"], false), (attacks["L1"], false), (attacks["H1"], true));
        EnsureCombo("Light", report, (attacks["L1"], false));
        EnsureCombo("Heavy", report, (attacks["H1"], false));
        EnsureCombo("Counter", report, (attacks["H1"], true));

        EnemyController prefab = EnsurePrefab(new[] { free1, free2 }, report);
        if (prefab == null) return report.ToString();
        report.AppendLine(EnsureStage(prefab));
        AssetDatabase.SaveAssets();
        return report.ToString();
    }

    private static AttackDataSO EnsureAttack(string id, float damage, StringBuilder report)
    {
        string path = $"{DataFolder}/AttackData/{id}_GoblinTutorial.asset";
        AttackDataSO data = AssetDatabase.LoadAssetAtPath<AttackDataSO>(path);
        if (data != null) return data;

        AttackDataSO original = AssetDatabase.LoadAssetAtPath<AttackDataSO>($"{GoblinData}/{id}_Goblin.asset");
        if (original == null) return null;
        ArtImportTool.CreateFolders($"{DataFolder}/AttackData");
        data = Object.Instantiate(original);
        AssetDatabase.CreateAsset(data, path);
        SerializedObject serialized = new SerializedObject(data);
        serialized.FindProperty("damage").floatValue = damage;
        serialized.ApplyModifiedPropertiesWithoutUndo();
        report.AppendLine($"Tutorial: {id}_GoblinTutorial created (damage {damage}).");
        return data;
    }

    private static ComboDataSO EnsureCombo(string name, StringBuilder report, params (AttackDataSO attack, bool canCounter)[] steps)
    {
        string path = ComboPath(name);
        ComboDataSO combo = AssetDatabase.LoadAssetAtPath<ComboDataSO>(path);
        if (combo != null) return combo;

        ArtImportTool.CreateFolders($"{DataFolder}/ComboData");
        combo = ScriptableObject.CreateInstance<ComboDataSO>();
        AssetDatabase.CreateAsset(combo, path);
        SerializedObject serialized = new SerializedObject(combo);
        SerializedProperty list = serialized.FindProperty("comboSteps");
        list.arraySize = steps.Length;
        for (int i = 0; i < steps.Length; i++)
        {
            SerializedProperty step = list.GetArrayElementAtIndex(i);
            step.FindPropertyRelative("attackData").objectReferenceValue = steps[i].attack;
            step.FindPropertyRelative("recoveryAfterAttack").floatValue = Recovery;
            step.FindPropertyRelative("canCounter").boolValue = steps[i].canCounter;
        }
        serialized.ApplyModifiedPropertiesWithoutUndo();
        report.AppendLine($"Tutorial: combo {name} created.");
        return combo;
    }

    private static EnemyController EnsurePrefab(ComboDataSO[] freeCombos, StringBuilder report)
    {
        GameObject existing = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
        if (existing != null) return existing.GetComponent<EnemyController>();

        GameObject goblin = AssetDatabase.LoadAssetAtPath<GameObject>(GoblinPrefab);
        Animator goblinAnimator = goblin != null ? goblin.GetComponentInChildren<Animator>() : null;
        RuntimeAnimatorController controller = goblinAnimator != null ? goblinAnimator.runtimeAnimatorController : null;
        if (controller == null)
        {
            report.AppendLine($"Tutorial: no Animator controller on {GoblinPrefab}: tutorial Goblin not made.");
            return null;
        }
        Sprite idle = ArtImportTool.LoadStripSprites("Assets/GameAssets/Goblin/GOBLIN_IDLE.png") is { Length: > 0 } frames ? frames[0] : null;

        // Root name = "Goblin": EnemyAttackController builds its Animator state names from it (Idle_Goblin...).
        GameObject root = new GameObject("Goblin");
        try
        {
            root.transform.localScale = Vector3.one * 9f;
            GameObject body = new GameObject("Body");
            body.transform.SetParent(root.transform, false);
            body.transform.localPosition = new Vector3(0f, 0.2f, 0f);   // 20 art px: centred sprites, feet on the root
            SpriteRenderer sprite = body.AddComponent<SpriteRenderer>();
            sprite.sprite = idle;
            sprite.sortingOrder = 5;
            Animator animator = body.AddComponent<Animator>();
            animator.runtimeAnimatorController = controller;

            Health health = root.AddComponent<Health>();
            EnemyAttackController attackController = root.AddComponent<EnemyAttackController>();
            EnemyController enemyController = root.AddComponent<EnemyController>();
            EnemyPosture posture = root.AddComponent<EnemyPosture>();
            posture.EditorSetMax(MaxPosture);

            SerializedObject healthData = new SerializedObject(health);
            healthData.FindProperty("maxHP").floatValue = MaxHP;
            healthData.ApplyModifiedPropertiesWithoutUndo();

            SerializedObject attackData = new SerializedObject(attackController);
            attackData.FindProperty("animator").objectReferenceValue = animator;
            attackData.FindProperty("animationSpeed").floatValue = Speed;
            SerializedProperty list = attackData.FindProperty("comboDataList");
            list.arraySize = freeCombos.Length;
            for (int i = 0; i < freeCombos.Length; i++) list.GetArrayElementAtIndex(i).objectReferenceValue = freeCombos[i];
            attackData.ApplyModifiedPropertiesWithoutUndo();

            SerializedObject controllerData = new SerializedObject(enemyController);
            controllerData.FindProperty("enemyAttackController").objectReferenceValue = attackController;
            controllerData.FindProperty("enemyHealth").objectReferenceValue = health;
            controllerData.FindProperty("enemyPosture").objectReferenceValue = posture;
            controllerData.FindProperty("attackOffsetX").floatValue = -0.3f;   // body front 28 art px vs the Dark Knight's 31
            controllerData.ApplyModifiedPropertiesWithoutUndo();

            ArtImportTool.CreateFolders("Assets/Prefab/Enemy/Tutorial");
            GameObject saved = PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
            report.AppendLine("Tutorial: Goblin prefab created (HP 80, Posture 60, speed 0.8).");
            return saved != null ? saved.GetComponent<EnemyController>() : null;
        }
        finally
        {
            Object.DestroyImmediate(root);
        }
    }

    private static string EnsureStage(EnemyController goblin)
    {
        Sprite forest = AssetDatabase.LoadAssetAtPath<Sprite>(ForestPath);
        StageDataSO stage = AssetDatabase.LoadAssetAtPath<StageDataSO>(StagePath);
        bool isNew = stage == null;
        if (isNew)
        {
            ArtImportTool.CreateFolders("Assets/ScriptableObject/Stage");
            stage = ScriptableObject.CreateInstance<StageDataSO>();
            AssetDatabase.CreateAsset(stage, StagePath);
            stage.EditorSetup(0, new[] { new StageDataSO.Encounter(goblin, "GATE GOBLIN", StageProgressView.RoundKind.Monster) }, 0f);
            stage.EditorSetSelect(StageId, "TUTORIAL", "0", forest,
                                  new[] { "1 fight - the forest gate", "Learn: Chain, Compile, Deflect,", "Charged Deflect, Counter" }, "", true);
            stage.EditorSetArena(forest, new Vector2[0]);
        }
        else
        {
            if (stage.Preview == null || stage.GetBackground(0) == null)
            {
                stage.EditorSetSelect(stage.StageId, stage.DisplayName, stage.NumberLabel, stage.Preview != null ? stage.Preview : forest,
                                      stage.DescriptionLines, stage.LockedUntilCleared, stage.IsTutorial);
                if (stage.GetBackground(0) == null) stage.EditorSetArena(forest, new Vector2[0]);
            }
        }
        EditorUtility.SetDirty(stage);
        return isNew ? "Stage0 (TUTORIAL) created." : "Stage0: kept.";
    }

    public static ComboDataSO LoadCombo(string name) => AssetDatabase.LoadAssetAtPath<ComboDataSO>(ComboPath(name));
}
