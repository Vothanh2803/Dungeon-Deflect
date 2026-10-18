using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// Tools > Project D > Advanced > 12. Add Enemy Shield To Open Scene (also run by Setup Everything) (18/10, Gate Warden
// shield, claude/WARDEN_CONCEPT.md §7). Nothing placed by hand in the scene moves:
//   1. imports the shield sprites (art_manifest_shield.json: PPU 25, Point, no compression; the break fx is sliced 20 x 24)
//      and fills their fields in the CombatUISkin (hpbarFrameGuard, hpbarFrameGuardFlash, hpbarGuardRing, iconEnemyShield);
//   2. adds EnemyShieldView to the enemy HP bar and builds its 3 parts (ring behind the bar, icon over the left cap,
//      break fx). Running it again only rebuilds those parts.
// The shield itself (EnemyShield on the Warden prefab, the Raise Shield step in its combos) comes from tool 11.
public static class ShieldSetupTool
{
    public const string ManifestPath = "Assets/GameAssets/_Manifests/art_manifest_shield.json";
    public const string BreakFxPath = "Assets/GameAssets/UI/fx_shield_break.png";

    [MenuItem("Tools/Project D/Advanced/12. Add Enemy Shield To Open Scene", priority = 112)]
    public static void AddToOpenScene()
    {
        string report = ImportArt() + "\n" + SetupOpenScene() + "\nSave the scene.";
        Debug.Log("[Shield] " + report);
        EditorUtility.DisplayDialog("Project D - Enemy Shield", report, "OK");
    }

    public static string ImportArt()
    {
        if (!ArtImportTool.Import(ManifestPath, out string importReport))
            return $"Shield art import failed:\n{importReport}";
        CombatUISkinSO skin = CardDataTool.CreateSkin(new StringBuilder());
        AssetDatabase.SaveAssets();
        return skin != null && skin.iconEnemyShield != null ? "Shield sprites imported, UI skin updated."
                                                            : "UI skin has no icon_enemy_shield sprite: check Assets/GameAssets/UI.";
    }

    public static string SetupOpenScene()
    {
        CombatUISkinSO skin = AssetDatabase.LoadAssetAtPath<CombatUISkinSO>(CardDataTool.SkinPath);
        if (skin == null || skin.iconEnemyShield == null) return "UI skin has no shield sprites (run ImportArt first).";

        PixelHealthBarView enemyBar = PostureSetupTool.FindEnemyBar();
        if (enemyBar == null) return "No enemy PixelHealthBarView in the open scene.";

        AddView(enemyBar, skin);
        EditorSceneManager.MarkSceneDirty(enemyBar.gameObject.scene);
        return "Shield view built on the enemy HP bar.";
    }

    public static EnemyShieldView AddView(PixelHealthBarView enemyBar, CombatUISkinSO skin)
    {
        Undo.RegisterFullObjectHierarchyUndo(enemyBar.gameObject, "Enemy Shield View");
        EnemyShieldView view = enemyBar.GetComponent<EnemyShieldView>();
        if (view == null) view = Undo.AddComponent<EnemyShieldView>(enemyBar.gameObject);
        view.BuildDefaultLayout(skin, ArtImportTool.LoadStripSprites(BreakFxPath));
        EditorUtility.SetDirty(view);
        return view;
    }
}
