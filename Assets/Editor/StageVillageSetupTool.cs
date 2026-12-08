using System.Text;
using UnityEditor;
using UnityEngine;

// Stage 1 THE VILLAGE (08/12, claude/STAGE1_FOREST_CONCEPT.md): The Apprentice -> Woodcutter -> Bramble Knight (boss),
// tap deflect only (every hit is Light, no Counter yet), +25% HP after each won fight. On the stage select it sits
// between the tutorial and The Castle:  TUTORIAL (0) -> THE VILLAGE (1) -> THE CASTLE (2, locked until the village).
// Run by Tools > Project D > Setup Everything (after the enemy prefabs exist) or alone (Advanced > 21).
// Everything is created once / only filled while empty: tune the asset freely afterwards.
//   EnsureVillage: Assets/ScriptableObject/Stage/StageVillage.asset; fights 1-2 in the village under the castle
//                  (bg_village), the boss in front of the outer gate (bg_outer_gate), both drawn by claude/s1_bg.py;
//   RelinkCastle:  The Castle, while still locked by the tutorial / numbered 1 / floor 1 -> locked by the village,
//                  numbered 2, floor 2 (a value changed by hand is kept).
// Damage per combo (EnemySetupTool, 100 HP player, 1 combo per Enemy turn, no deflect): Apprentice 18-20 (5-6 turns),
// Woodcutter 22-26 (4-5), Bramble Knight 32-35 (3-4).
public static class StageVillageSetupTool
{
    public const string StagePath = "Assets/ScriptableObject/Stage/StageVillage.asset";
    public const string StageId = "village";
    private const string BackgroundFolder = "Assets/GameAssets/Background";
    private const string VillageBackground = "bg_village";
    private const string GateBackground = "bg_outer_gate";

    // Torch flames (art px from the top-left of the 272 x 140 picture, flame bottom-centre): lantern posts / gate sconces.
    private static readonly Vector2[] VillageTorches = { new Vector2(47f, 58f), new Vector2(243f, 60f) };
    private static readonly Vector2[] GateTorches = { new Vector2(108.5f, 58f), new Vector2(164.5f, 58f) };

    private static readonly (string enemy, string displayName, StageProgressView.RoundKind kind, string room, Vector2[] torches)[] Fights =
    {
        ("Apprentice", "THE APPRENTICE", StageProgressView.RoundKind.Monster, VillageBackground, VillageTorches),
        ("Woodcutter", "WOODCUTTER", StageProgressView.RoundKind.Monster, VillageBackground, VillageTorches),
        ("BrambleKnight", "BRAMBLE KNIGHT", StageProgressView.RoundKind.Boss, GateBackground, GateTorches),
    };

    [MenuItem("Tools/Project D/Advanced/21. Set Up Stage 1 (The Village)", priority = 121)]
    public static void Menu()
    {
        string report = EnsureVillage() + "\n" + RelinkCastle()
                        + "\nRun Setup Everything (or Advanced > 13) to refresh the main menu's stage select.";
        Debug.Log("[Stage Village] " + report);
        EditorUtility.DisplayDialog("Project D - Stage 1 (The Village)", report, "OK");
    }

    public static string EnsureVillage()
    {
        StringBuilder report = new StringBuilder();
        StageDataSO stage = AssetDatabase.LoadAssetAtPath<StageDataSO>(StagePath);
        bool isNew = stage == null;

        if (isNew || !IsComplete(stage))
        {
            StageDataSO.Encounter[] encounters = new StageDataSO.Encounter[Fights.Length];
            for (int i = 0; i < Fights.Length; i++)
            {
                GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(EnemySetupTool.PrefabPath(Fights[i].enemy));
                EnemyController enemy = prefab != null ? prefab.GetComponent<EnemyController>() : null;
                if (enemy == null) return $"Stage Village: no {Fights[i].enemy} prefab (run the enemy setup first).";
                encounters[i] = new StageDataSO.Encounter(enemy, Fights[i].displayName, Fights[i].kind);
            }
            if (isNew)
            {
                ArtImportTool.CreateFolders("Assets/ScriptableObject/Stage");
                stage = ScriptableObject.CreateInstance<StageDataSO>();
                AssetDatabase.CreateAsset(stage, StagePath);
            }
            stage.EditorSetup(1, encounters, 0.25f);
            report.AppendLine(isNew ? "StageVillage created: The Apprentice -> Woodcutter -> Bramble Knight."
                                    : "StageVillage: fights filled again (a prefab was missing).");
        }

        Sprite village = LoadRoom(VillageBackground);
        if (stage.StageId == "stage" || string.IsNullOrEmpty(stage.StageId))
        {
            stage.EditorSetSelect(StageId, "THE VILLAGE", "1", village,
                                  new[] { "3 fights in a row", "Heal 25% between fights", "<color=#ff7a52>Boss: BRAMBLE KNIGHT</color>" },
                                  TutorialSetupTool.StageId, false);
            report.AppendLine("StageVillage: stage select = THE VILLAGE (1), locked until the tutorial.");
        }
        else if (stage.Preview == null && village != null)
        {
            stage.EditorSetSelect(stage.StageId, stage.DisplayName, stage.NumberLabel, village, stage.DescriptionLines,
                                  stage.LockedUntilCleared, stage.IsTutorial);
        }

        // A fight with no background gets its room (the PNGs may be imported after the first run).
        int rooms = 0;
        for (int i = 0; i < stage.Count; i++)
        {
            StageDataSO.Encounter encounter = stage.Get(i);
            if (encounter == null || encounter.Background != null || encounter.EnemyPrefab == null) continue;
            foreach (var fight in Fights)
            {
                if (encounter.EnemyPrefab.name != fight.enemy) continue;
                Sprite room = LoadRoom(fight.room);
                if (room != null)
                {
                    encounter.EditorSetBackground(room, fight.torches);
                    rooms++;
                }
                break;
            }
        }
        if (rooms > 0) report.AppendLine($"StageVillage: {rooms} fight(s) got their background.");

        EditorUtility.SetDirty(stage);
        AssetDatabase.SaveAssets();
        return report.Length > 0 ? report.ToString() : "StageVillage: kept.";
    }

    // The Castle becomes stage 2: locked until the village is cleared. Only values still equal to the old setup change.
    public static string RelinkCastle()
    {
        StageDataSO castle = AssetDatabase.LoadAssetAtPath<StageDataSO>(StageSetupTool.StagePath);
        if (castle == null) return "Stage1 (castle) missing: not relinked.";
        if (AssetDatabase.LoadAssetAtPath<StageDataSO>(StagePath) == null) return "No StageVillage: The Castle kept.";

        StringBuilder report = new StringBuilder();
        string lockedUntil = castle.LockedUntilCleared;
        string number = castle.NumberLabel;
        // 08/12: Training II sits between The Village and The Castle (it is locked by the village itself).
        bool hasTraining2 = AssetDatabase.LoadAssetAtPath<StageDataSO>(TutorialSetupTool.Stage2Path) != null;
        string wanted = hasTraining2 ? TutorialSetupTool.Stage2Id : StageId;
        if (lockedUntil == TutorialSetupTool.StageId || (hasTraining2 && lockedUntil == StageId)) lockedUntil = wanted;
        if (number == "1") number = "2";
        if (lockedUntil != castle.LockedUntilCleared || number != castle.NumberLabel)
        {
            castle.EditorSetSelect(castle.StageId, castle.DisplayName, number, castle.Preview, castle.DescriptionLines,
                                   lockedUntil, castle.IsTutorial);
            report.AppendLine($"The Castle: stage {number}, locked until '{lockedUntil}'.");
        }
        if (castle.Floor == 1)
        {
            StageDataSO.Encounter[] fights = new StageDataSO.Encounter[castle.Count];
            for (int i = 0; i < fights.Length; i++) fights[i] = castle.Get(i);
            castle.EditorSetup(2, fights, castle.HealOnClear);
            report.AppendLine("The Castle: floor 2.");
        }
        EditorUtility.SetDirty(castle);
        AssetDatabase.SaveAssets();
        return report.Length > 0 ? report.ToString() : "The Castle: already stage 2.";
    }

    private static bool IsComplete(StageDataSO stage)
    {
        if (stage.Count == 0) return false;
        for (int i = 0; i < stage.Count; i++) if (stage.Get(i) == null || stage.Get(i).EnemyPrefab == null) return false;
        return true;
    }

    private static Sprite LoadRoom(string name) => AssetDatabase.LoadAssetAtPath<Sprite>($"{BackgroundFolder}/{name}.png");
}
