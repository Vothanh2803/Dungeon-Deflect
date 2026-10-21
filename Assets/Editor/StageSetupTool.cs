using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// Stage 1 (18/10): Bone Knight -> Hollow Duelist -> Gate Warden -> Dark Knight in one scene (StageManager), +25% HP
// after each won fight. Run by Tools > Project D > Setup Everything (after the enemy prefabs exist) and by tool 3.
//   EnsureStage1: Assets/ScriptableObject/Stage/Stage1.asset (created once; edit the order / names / HP freely, it is
//                 only filled again when an encounter has lost its prefab);
//   SetupOpenScene: StageManager on the GameStateManager object, wired to Stage1, GameStateManager, CombatStage;
//                   the stage progress bar gets the UI skin (it is rebuilt at runtime from the stage).
public static class StageSetupTool
{
    public const string StagePath = "Assets/ScriptableObject/Stage/Stage1.asset";
    public const string StageId = "castle";
    private const string BackgroundFolder = "Assets/GameAssets/Background";

    // 21/10: one castle room per fight (claude/castle_bg.py) + its torches (art px from the top-left, flame bottom-centre).
    private static readonly (string enemy, string room, Vector2[] torches)[] Rooms =
    {
        ("BoneKnight", "bg_castle_hall", new[] { new Vector2(74.5f, 46f), new Vector2(134.5f, 46f) }),
        ("Duelist", "bg_castle_gallery", new[] { new Vector2(104.5f, 44f), new Vector2(10.5f, 44f), new Vector2(198.5f, 44f) }),
        ("Warden", "bg_castle_gate", new[] { new Vector2(60.5f, 44f), new Vector2(149.5f, 44f) }),
        ("DarkKnight", "bg_castle_throne", new[] { new Vector2(34.5f, 46f), new Vector2(174.5f, 46f) }),
    };

    // Stage select texts (THE CASTLE, locked until the tutorial) + a room per fight. Only what is still empty is filled:
    // a stage id already set, or a fight that already has a background, is kept.
    public static string UpdateCastlePresentation()
    {
        StageDataSO stage = AssetDatabase.LoadAssetAtPath<StageDataSO>(StagePath);
        if (stage == null) return "Stage1 missing: castle presentation skipped.";
        StringBuilder report = new StringBuilder();
        Sprite throne = AssetDatabase.LoadAssetAtPath<Sprite>($"{BackgroundFolder}/bg_castle_throne.png");
        if (stage.StageId == "stage" || string.IsNullOrEmpty(stage.StageId) || stage.Preview == null)
        {
            bool isUnset = stage.StageId == "stage" || string.IsNullOrEmpty(stage.StageId);
            stage.EditorSetSelect(isUnset ? StageId : stage.StageId, isUnset ? "THE CASTLE" : stage.DisplayName, isUnset ? "1" : stage.NumberLabel,
                                  stage.Preview != null ? stage.Preview : throne,
                                  isUnset ? new[] { "4 fights in a row", "Heal 25% between fights", "<color=#ff7a52>Boss: CURSED KNIGHT</color>" } : stage.DescriptionLines,
                                  isUnset ? TutorialSetupTool.StageId : stage.LockedUntilCleared, false);
            report.AppendLine("Stage1: stage select = THE CASTLE (throne room), locked until the tutorial.");
        }
        int rooms = 0;
        for (int i = 0; i < stage.Count; i++)
        {
            StageDataSO.Encounter encounter = stage.Get(i);
            if (encounter == null || encounter.Background != null || encounter.EnemyPrefab == null) continue;
            foreach ((string enemy, string room, Vector2[] torches) in Rooms)
            {
                if (encounter.EnemyPrefab.name != enemy) continue;
                Sprite sprite = AssetDatabase.LoadAssetAtPath<Sprite>($"{BackgroundFolder}/{room}.png");
                if (sprite == null) break;
                encounter.EditorSetBackground(sprite, torches);
                rooms++;
                break;
            }
        }
        if (rooms > 0) report.AppendLine($"Stage1: {rooms} fight(s) got their castle room.");
        EditorUtility.SetDirty(stage);
        AssetDatabase.SaveAssets();
        return report.Length > 0 ? report.ToString() : "Stage1 presentation: kept.";
    }
    private const float DarkKnightHP = 300f;   // demo value (CombatDemoSceneBuilder), the prefab has 500

    public static string EnsureStage1()
    {
        StageDataSO stage = AssetDatabase.LoadAssetAtPath<StageDataSO>(StagePath);
        if (stage != null && IsComplete(stage)) return "Stage1: kept.";

        StageDataSO.Encounter[] encounters =
        {
            Encounter("BoneKnight", "BONE KNIGHT", StageProgressView.RoundKind.Monster),
            Encounter("Duelist", "HOLLOW DUELIST", StageProgressView.RoundKind.Monster),
            Encounter("Warden", "GATE WARDEN", StageProgressView.RoundKind.MiniBoss),
            Encounter("DarkKnight", "CURSED KNIGHT", StageProgressView.RoundKind.Boss, DarkKnightHP),
        };
        foreach (StageDataSO.Encounter encounter in encounters)
            if (encounter.EnemyPrefab == null) return "Stage1: enemy prefabs missing (run the enemy setup first).";

        bool isNew = stage == null;
        if (isNew)
        {
            ArtImportTool.CreateFolders("Assets/ScriptableObject/Stage");
            stage = ScriptableObject.CreateInstance<StageDataSO>();
            AssetDatabase.CreateAsset(stage, StagePath);
        }
        stage.EditorSetup(1, encounters, 0.25f);
        EditorUtility.SetDirty(stage);
        AssetDatabase.SaveAssets();
        return isNew ? "Stage1 created: Bone Knight -> Hollow Duelist -> Gate Warden -> Dark Knight." : "Stage1 filled again.";
    }

    private static bool IsComplete(StageDataSO stage)
    {
        if (stage.Count == 0) return false;
        for (int i = 0; i < stage.Count; i++) if (stage.Get(i) == null || stage.Get(i).EnemyPrefab == null) return false;
        return true;
    }

    private static StageDataSO.Encounter Encounter(string enemyName, string displayName, StageProgressView.RoundKind kind, float hp = 0f)
    {
        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(EnemySetupTool.PrefabPath(enemyName));
        EnemyController enemy = prefab != null ? prefab.GetComponent<EnemyController>() : null;
        return new StageDataSO.Encounter(enemy, displayName, kind, hp);
    }

    public static string SetupOpenScene()
    {
        StringBuilder report = new StringBuilder();
        StageDataSO stage = AssetDatabase.LoadAssetAtPath<StageDataSO>(StagePath);
        if (stage == null) return "No Stage1 asset: the scene keeps its single enemy.";

        GameStateManager gameState = Object.FindAnyObjectByType<GameStateManager>(FindObjectsInactive.Include);
        if (gameState == null) return "No GameStateManager in the open scene.";

        StageManager manager = Object.FindAnyObjectByType<StageManager>(FindObjectsInactive.Include);
        if (manager == null)
        {
            manager = Undo.AddComponent<StageManager>(gameState.gameObject);
            report.AppendLine("StageManager added (GameManager).");
        }
        else report.AppendLine("StageManager already in the scene.");

        SerializedObject managerData = new SerializedObject(manager);
        managerData.FindProperty("stageData").objectReferenceValue = stage;
        managerData.FindProperty("enemyTurnManager").objectReferenceValue = Object.FindAnyObjectByType<EnemyTurnManager>(FindObjectsInactive.Include);
        managerData.FindProperty("combatStage").objectReferenceValue = Object.FindAnyObjectByType<CombatStage>(FindObjectsInactive.Include);
        managerData.ApplyModifiedProperties();

        SerializedObject stateData = new SerializedObject(gameState);
        stateData.FindProperty("stageManager").objectReferenceValue = manager;
        stateData.ApplyModifiedProperties();

        CombatUISkinSO skin = AssetDatabase.LoadAssetAtPath<CombatUISkinSO>(CardDataTool.SkinPath);
        foreach (StageProgressView progress in Object.FindObjectsByType<StageProgressView>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            Undo.RecordObject(progress, "Stage Progress Skin");
            progress.EditorSetSkin(skin);
            EditorUtility.SetDirty(progress);
        }

        EditorSceneManager.MarkSceneDirty(gameState.gameObject.scene);
        report.AppendLine("The enemy placed in the scene is only a stand-in: Play spawns the stage's enemies at its spot.");
        return report.ToString();
    }
}
