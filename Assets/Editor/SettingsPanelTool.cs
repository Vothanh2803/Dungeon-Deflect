using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// Tools > Project D > 6. Add Settings Panel To Open Scene: builds the SETTINGS screen (music / SFX volume sliders)
// inside the PauseMenu of the open scene, without rebuilding the rest of the scene (tool 3 builds it too).
// Run again = the "Settings" child is rebuilt. Save the scene afterwards.
public static class SettingsPanelTool
{
    public const string ClickClipPath = "Assets/GameAssets/Audio/SFX/UI/sfx_ui_click.wav";

    [MenuItem("Tools/Project D/Advanced/6. Add Settings Panel To Open Scene", priority = 106)]
    public static void AddToOpenScene()
    {
        string report = Setup();
        Debug.Log("[Settings Panel] " + report);
        EditorUtility.DisplayDialog("Project D - Settings Panel", report, "OK");
    }

    private static string Setup()
    {
        PauseMenuView pause = Object.FindAnyObjectByType<PauseMenuView>(FindObjectsInactive.Include);
        if (pause == null) return "No PauseMenuView in the scene.";

        CombatUISkinSO skin = AssetDatabase.LoadAssetAtPath<CombatUISkinSO>(CardDataTool.SkinPath);
        if (skin == null) return $"UI skin missing at {CardDataTool.SkinPath} (run tool 2).";

        AudioClip click = AssetDatabase.LoadAssetAtPath<AudioClip>(ClickClipPath);
        Undo.RegisterFullObjectHierarchyUndo(pause.gameObject, "Add Settings Panel");
        pause.BuildSettingsPanel(skin, click);
        EditorUtility.SetDirty(pause);
        EditorSceneManager.MarkSceneDirty(pause.gameObject.scene);
        return "Settings panel built in PauseMenu (MUSIC / SFX sliders + BACK)." +
               (click == null ? $"\nPreview click missing at {ClickClipPath}." : "") + "\n\nSave the scene to keep it.";
    }
}
