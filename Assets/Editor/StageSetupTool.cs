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
    // 09/11: the rooms are 272 x 140 now (claude/castle_bg_wide.py: +32 px left/right, +10 top/bottom, same picture in
    // the middle) so the camera never sees past them when it zooms / shakes: the torches moved by WidePadding.
    private static readonly Vector2 WidePadding = new Vector2(32f, 10f);
    private static readonly (string enemy, string room, Vector2[] torches)[] Rooms =
    {
        ("BoneKnight", "bg_castle_hall", new[] { new Vector2(106.5f, 56f), new Vector2(166.5f, 56f) }),
        ("Duelist", "bg_castle_gallery", new[] { new Vector2(136.5f, 54f), new Vector2(42.5f, 54f), new Vector2(230.5f, 54f) }),
        ("Warden", "bg_castle_gate", new[] { new Vector2(92.5f, 54f), new Vector2(181.5f, 54f) }),
        ("DarkKnight", "bg_castle_throne", new[] { new Vector2(66.5f, 56f), new Vector2(206.5f, 56f) }),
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
        int moved = 0;
        for (int i = 0; i < stage.Count; i++)
        {
            StageDataSO.Encounter encounter = stage.Get(i);
            if (encounter != null && MoveOldTorches(encounter)) moved++;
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
        if (moved > 0) report.AppendLine($"Stage1: torches of {moved} fight(s) moved to the wide castle rooms (+32, +10 px).");
        EditorUtility.SetDirty(stage);
        AssetDatabase.SaveAssets();
        return report.Length > 0 ? report.ToString() : "Stage1 presentation: kept.";
    }
    // A fight still showing one of the castle rooms with the torches of the old 208 x 120 picture: same torches, moved
    // into the wide picture. A room or torches changed by hand are kept.
    private static bool MoveOldTorches(StageDataSO.Encounter encounter)
    {
        if (encounter.Background == null) return false;
        foreach ((string _, string room, Vector2[] torches) in Rooms)
        {
            if (encounter.Background.name != room) continue;
            Vector2[] current = encounter.Torches;
            if (current.Length != torches.Length) return false;
            for (int i = 0; i < torches.Length; i++)
                if ((current[i] - (torches[i] - WidePadding)).sqrMagnitude > 0.01f) return false;
            encounter.EditorSetBackground(encounter.Background, torches);
            return true;
        }
        return false;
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
