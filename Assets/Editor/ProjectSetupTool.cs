using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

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
            report.AppendLine("STAGE 1 (THE VILLAGE)\n" + StageVillageSetupTool.EnsureVillage());
            report.AppendLine(StageVillageSetupTool.RelinkCastle());
            report.AppendLine("CARDS\n" + CardDataTool.CreateAll());
            report.AppendLine("UPGRADES\n" + UpgradeSetupTool.ImportAndEnsure());
            report.AppendLine("PLAYER SETTINGS\n" + PlayerSettingsTool.Optimize());
            report.AppendLine("ANDROID ICONS\n" + AndroidIconTool.Apply());
            report.AppendLine("PERFORMANCE\n" + PerformanceSetupTool.EnsureSpriteAtlases());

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
            report.AppendLine(BlueButtonTool.ApplyCombatScene());
            report.AppendLine(PerformanceSetupTool.SplitCombatCanvas());
            EditorSceneManager.SaveScene(EditorSceneManager.GetActiveScene());
            report.AppendLine("CombatDemo saved.");
            report.AppendLine(MenuSetupTool.BuildOrUpdateMainMenu());
            report.AppendLine("MENU MUSIC\n" + MenuMusicTool.Apply());
            report.AppendLine(BlueButtonTool.ApplyMainMenu());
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
