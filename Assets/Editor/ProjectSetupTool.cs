using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// Tools > Project D > Setup Everything (18/10): one button for a fresh checkout or after new art / code.
//   1. art (tool 1 + the new Buff cards of 1b), Posture + enemy shield sprites, the 3 new enemies (art, clips, data, prefabs),
//      backgrounds (forest + 4 castle rooms), Stage1 = THE CASTLE (Bone Knight -> Duelist -> Warden -> Dark Knight, one
//      room each, locked until the tutorial), Stage0 = TUTORIAL (tutorial Goblin, TutorialSetupTool);
//   2. card data + UI skin (tool 2);
//   3. opens Assets/Scenes/CombatDemo.unity (builds it with tool 3 only when it doesn't exist) and adds what the scene
//      is missing (Posture bar, EnemyPosture, Counter QTE timing, shield look on the enemy HP bar, StageManager).
//      Nothing placed by hand is moved, except
//      the enemy name / HP texts the first time the Posture bar is added under them;
//      + the background that follows the stage, the tutorial overlay / director, pause / result MENU,
//      + UpgradeDirector (CHOOSE AN UPGRADE after every fight but the last, UpgradeSetupTool: art + UpgradeCatalog);
//   4. saves it, then builds Assets/Scenes/MainMenu.unity once (PLAY / SETTINGS / QUIT + stage select; later runs only
//      refresh its stage list) and puts it first in the Build Settings (MenuSetupTool).
//   5. 09/12: main menu music + button sound in MainMenu.unity (MenuMusicTool, Advanced > 24). The rest of the 09/12
//      changes already run inside the steps above: THE MASTER name (TutorialSetupTool), enemy heads (IntentSetupTool,
//      KnownHeads), compile damage + Buff / Defense / upgrade TAKE sounds (CardDataTool).
// Change the fights: Assets/ScriptableObject/Stage/Stage1.asset. Rebuild the scene from zero: Tools > Project D > Rebuild Combat
// Demo Scene. Single steps: Tools > Project D > Advanced. Report: Logs/ProjectD_Build.log.
public static class ProjectSetupTool
{
    [MenuItem("Tools/Project D/Setup Everything", priority = 0)]
    public static void SetupEverything()
    {
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;

        StringBuilder report = new StringBuilder();
        BuildLog.Begin("Setup Everything");
        try
        {
            ArtImportTool.Import(out string artReport);
            report.AppendLine("ART\n" + artReport);
            if (AssetDatabase.LoadAssetAtPath<TextAsset>(ArtImportTool.NewManifestPath) != null)
                ArtImportTool.Import(ArtImportTool.NewManifestPath, out _);
            report.AppendLine(PostureSetupTool.ImportArt());
            report.AppendLine(ShieldSetupTool.ImportArt());
            report.AppendLine(HeavyMarkSetupTool.ImportArt());
            report.AppendLine(MenuSetupTool.ImportBackgrounds());
            report.AppendLine("ENEMIES\n" + EnemySetupTool.SetupAll());
            report.AppendLine(EnemyBalanceTool.Apply());
            report.AppendLine(StageSetupTool.EnsureStage1());
            report.AppendLine(StageSetupTool.UpdateCastlePresentation());
            report.AppendLine("TUTORIAL\n" + TutorialSetupTool.EnsureTutorial());
            report.AppendLine("STAGE 1 (THE VILLAGE)\n" + StageVillageSetupTool.EnsureVillage());   // 08/12
            report.AppendLine(StageVillageSetupTool.RelinkCastle());
            report.AppendLine("CARDS\n" + CardDataTool.CreateAll());
            report.AppendLine("UPGRADES\n" + UpgradeSetupTool.ImportAndEnsure());
            report.AppendLine("PLAYER SETTINGS\n" + PlayerSettingsTool.Optimize());
            report.AppendLine("ANDROID ICONS\n" + AndroidIconTool.Apply());   // 09/12
            report.AppendLine("PERFORMANCE\n" + PerformanceSetupTool.EnsureSpriteAtlases());   // 08/12

            if (System.IO.File.Exists(CombatDemoSceneBuilder.ScenePath))
            {
                if (EditorSceneManager.GetActiveScene().path != CombatDemoSceneBuilder.ScenePath)
                    EditorSceneManager.OpenScene(CombatDemoSceneBuilder.ScenePath, OpenSceneMode.Single);
                report.AppendLine("SCENE: CombatDemo opened.");
            }
            else report.AppendLine("SCENE (new)\n" + CombatDemoSceneBuilder.Build());

            report.AppendLine("POSTURE\n" + PostureSetupTool.SetupOpenScene());
            report.AppendLine("SHIELD\n" + ShieldSetupTool.SetupOpenScene());
            report.AppendLine("INTENT\n" + IntentSetupTool.MeasureEnemyHeads() + "\n" + IntentSetupTool.SetupOpenScene());
            report.AppendLine("COMPILE CALLOUT\n" + CompileCalloutSetupTool.SetupOpenScene());
            report.AppendLine("HEAVY MARK\n" + HeavyMarkSetupTool.SetupOpenScene());
            report.AppendLine("STAGE\n" + StageSetupTool.SetupOpenScene());
            report.AppendLine("MENU / TUTORIAL (combat scene)\n" + MenuSetupTool.SetupCombatScene());
            report.AppendLine(UpgradeSetupTool.SetupOpenScene());
            report.AppendLine(ButtonTextTool.SoftenOpenScene());
            report.AppendLine(PerformanceSetupTool.SplitCombatCanvas());   // 08/12: last, after every panel exists
            EditorSceneManager.SaveScene(EditorSceneManager.GetActiveScene());
            report.AppendLine("CombatDemo saved.");
            report.AppendLine(MenuSetupTool.BuildOrUpdateMainMenu());
            report.AppendLine("MENU MUSIC\n" + MenuMusicTool.Apply());   // 09/12
            report.AppendLine("Press Play in MainMenu (PLAY > TUTORIAL / THE VILLAGE / THE CASTLE), or in CombatDemo for The Castle directly.");
        }
        catch (System.Exception exception)
        {
            Debug.LogException(exception);
            report.AppendLine($"FAILED: {exception.Message}\nSee the Console / Logs/ProjectD_Build.log");
        }
        finally
        {
            BuildLog.Add(report.ToString());
            BuildLog.End();
        }
        Debug.Log("[Setup Everything] " + report);
        EditorUtility.DisplayDialog("Project D - Setup Everything", Shorten(report.ToString()), "OK");
    }

    // The dialog can't scroll: the whole report is in the Console and the log file.
    private static string Shorten(string text) => text.Length <= 1500 ? text : text.Substring(0, 1500) + "\n... (full report in the Console)";
}
