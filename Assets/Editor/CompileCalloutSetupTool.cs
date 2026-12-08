using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// Tools > Project D > Advanced > 19. Add Compile Callout To Open Scene (also run by Setup Everything) (developer 27/10).
// Adds "CompileCallout" (CompileCalloutView, full screen, no raycasts) under the canvas of the player HP bar, right after
// the HUD part that holds that bar, and builds its tab. Its sprites (tab_compile / tab_compile_gold) come from
// art_manifest_new.json and the UI skin (tool 2). Running it again only rebuilds that object; nothing placed by hand moves.
public static class CompileCalloutSetupTool
{
    [MenuItem("Tools/Project D/Advanced/19. Add Compile Callout To Open Scene", priority = 119)]
    public static void Menu()
    {
        string report = SetupOpenScene();
        Debug.Log("[Compile Callout] " + report);
        EditorUtility.DisplayDialog("Project D - Compile Callout", report, "OK");
    }

    public static string SetupOpenScene()
    {
        CombatUISkinSO skin = AssetDatabase.LoadAssetAtPath<CombatUISkinSO>(CardDataTool.SkinPath);
        if (skin == null || skin.tabCompile == null || skin.tabCompileGold == null)
            return "UI skin has no tab_compile / tab_compile_gold (import the new art + run tool 2 first).";
        PixelHealthBarView playerBar = ShieldSetupTool.FindPlayerBar();
        Canvas canvas = playerBar != null ? playerBar.GetComponentInParent<Canvas>() : null;
        if (canvas == null) return "No player HP bar canvas in the open scene.";
        Transform root = canvas.rootCanvas.transform;

        CompileCalloutView view = Object.FindAnyObjectByType<CompileCalloutView>(FindObjectsInactive.Include);
        bool isNew = view == null;
        if (isNew)
        {
            GameObject go = new GameObject("CompileCallout", typeof(RectTransform));
            go.layer = LayerMask.NameToLayer("UI");
            go.transform.SetParent(root, false);
            Transform hud = playerBar.transform;
            while (hud.parent != null && hud.parent != root) hud = hud.parent;
            if (hud.parent == root) go.transform.SetSiblingIndex(hud.GetSiblingIndex() + 1);   // over the HUD, under menus
            Undo.RegisterCreatedObjectUndo(go, "Compile Callout");
            view = go.AddComponent<CompileCalloutView>();
        }
        else Undo.RegisterFullObjectHierarchyUndo(view.gameObject, "Compile Callout");
        view.BuildDefaultLayout(skin);
        EditorUtility.SetDirty(view);
        EditorSceneManager.MarkSceneDirty(view.gameObject.scene);
        return isNew ? "Compile callout added under the HUD canvas." : "Compile callout rebuilt.";
    }
}
