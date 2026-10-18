using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// Tools > Project D > Setup Everything (18/10): one button for a fresh checkout or after new art / code.
//   1. art (tool 1 + the new Buff cards of 1b), Posture + enemy shield sprites, the 3 new enemies (art, clips, data, prefabs),
//      Stage1 (Bone Knight -> Duelist -> Warden -> Dark Knight, StageSetupTool);
//   2. card data + UI skin (tool 2);
//   3. opens Assets/Scenes/CombatDemo.unity (builds it with tool 3 only when it doesn't exist) and adds what the scene
//      is missing (Posture bar, EnemyPosture, Counter QTE timing, shield look on the enemy HP bar, StageManager).
//      Nothing placed by hand is moved, except
//      the enemy name / HP texts the first time the Posture bar is added under them;
//   4. saves the scene.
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
            report.AppendLine("ENEMIES\n" + EnemySetupTool.SetupAll());
            report.AppendLine(StageSetupTool.EnsureStage1());
            report.AppendLine("CARDS\n" + CardDataTool.CreateAll());

            if (System.IO.File.Exists(CombatDemoSceneBuilder.ScenePath))
            {
                if (EditorSceneManager.GetActiveScene().path != CombatDemoSceneBuilder.ScenePath)
                    EditorSceneManager.OpenScene(CombatDemoSceneBuilder.ScenePath, OpenSceneMode.Single);
                report.AppendLine("SCENE: CombatDemo opened.");
            }
            else report.AppendLine("SCENE (new)\n" + CombatDemoSceneBuilder.Build());

            report.AppendLine("POSTURE\n" + PostureSetupTool.SetupOpenScene());
            report.AppendLine("SHIELD\n" + ShieldSetupTool.SetupOpenScene());
            report.AppendLine("STAGE\n" + StageSetupTool.SetupOpenScene());
            EditorSceneManager.SaveScene(EditorSceneManager.GetActiveScene());
            report.AppendLine("Scene saved. Press Play.");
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
