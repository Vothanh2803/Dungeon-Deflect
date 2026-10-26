using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// Tools > Project D > Advanced > 12. Add Enemy Shield To Open Scene (also run by Setup Everything) (18/10, Gate Warden
// shield, claude/WARDEN_CONCEPT.md §7). Nothing placed by hand in the scene moves:
//   1. imports the shield sprites (art_manifest_shield.json: PPU 25, Point, no compression; the break fx is sliced 20 x 24)
//      and fills their fields in the CombatUISkin (hpbarFrameGuard, hpbarFrameGuardFlash, hpbarGuardRing, iconEnemyShield);
//   2. adds EnemyShieldView to the enemy HP bar and builds its parts (ring, icon, break fx, 27/10 shield count) and
//      PlayerShieldView on the player bar (27/10: Shield rows on the HP bar) (ring behind the bar, icon over the left cap,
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
        string player = "";
        PixelHealthBarView playerBar = FindPlayerBar();
        if (playerBar != null)
        {
            AddPlayerView(playerBar, skin);
            player = "\nPlayer Shield view built on the player HP bar.";
        }
        EditorSceneManager.MarkSceneDirty(enemyBar.gameObject.scene);
        return "Shield view built on the enemy HP bar." + player;
    }

    // 27/10: the player's Shield (Bulwark...) as a 2nd bar on the player HP bar (PlayerShieldView). Adds parts only.
    public static PlayerShieldView AddPlayerView(PixelHealthBarView playerBar, CombatUISkinSO skin)
    {
        Undo.RegisterFullObjectHierarchyUndo(playerBar.gameObject, "Player Shield View");
        PlayerShieldView view = playerBar.GetComponent<PlayerShieldView>();
        if (view == null) view = Undo.AddComponent<PlayerShieldView>(playerBar.gameObject);
        view.BuildDefaultLayout(skin);
        EditorUtility.SetDirty(view);
        return view;
    }

    public static PixelHealthBarView FindPlayerBar()
    {
        foreach (PixelHealthBarView view in Object.FindObjectsByType<PixelHealthBarView>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            SerializedProperty source = new SerializedObject(view).FindProperty("targetSource");
            if (source != null && source.enumValueIndex == (int)PixelHealthBarView.TargetSource.Player) return view;
        }
        return null;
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
