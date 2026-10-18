using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// Tools > Project D > 8. Add New Status Chips To Open Scene: adds the chips StatusEffectsView doesn't have yet
// (10/10: the Regen heart of Mending / Renewal) without rebuilding the scene (tool 3 builds them too).
// Existing chips and every other value of the scene are left as they are. Save the scene afterwards.
public static class StatusChipsTool
{
    [MenuItem("Tools/Project D/Advanced/8. Add New Status Chips To Open Scene", priority = 108)]
    public static void AddToOpenScene()
    {
        string report = Setup();
        Debug.Log("[Status Chips] " + report);
        EditorUtility.DisplayDialog("Project D - Status Chips", report, "OK");
    }

    private static string Setup()
    {
        StatusEffectsView view = Object.FindAnyObjectByType<StatusEffectsView>(FindObjectsInactive.Include);
        if (view == null) return "No StatusEffectsView in the scene.";

        CombatUISkinSO skin = AssetDatabase.LoadAssetAtPath<CombatUISkinSO>(CardDataTool.SkinPath);
        if (skin == null) return $"UI skin missing at {CardDataTool.SkinPath} (run tool 2).";

        int before = view.transform.childCount;
        Undo.RecordObject(view, "Add Status Chips");
        view.AddMissingChips(skin);
        EditorUtility.SetDirty(view);
        EditorSceneManager.MarkSceneDirty(view.gameObject.scene);
        int added = view.transform.childCount - before;
        return (added > 0 ? $"{added} chip(s) added (Regen)." : "Nothing to add: the chips are already there.") + "\n\nSave the scene to keep it.";
    }
}
