using System.Collections.Generic;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// Upgrades between fights (21/10, claude/UPGRADE_DESIGN.md). Run by Tools > Project D > Setup Everything, or alone
// (Advanced > 14):
//   1. imports Assets/GameAssets/UI/Upgrade/*.png (art_manifest_upgrade.json: UI sprites, PPU 25);
//   2. Assets/ScriptableObject/Upgrade/UpgradeCatalog.asset: created with the design numbers / texts when missing
//      (tune it freely afterwards), the sprites are re-linked every run;
//   3. the open combat scene gets UpgradeDirector on the GameManager (it builds its views at runtime).
public static class UpgradeSetupTool
{
    public const string ManifestPath = "Assets/GameAssets/_Manifests/art_manifest_upgrade.json";
    public const string ArtFolder = "Assets/GameAssets/UI/Upgrade";
    public const string CatalogPath = "Assets/ScriptableObject/Upgrade/UpgradeCatalog.asset";

    private const string Star = "<color=#b783ff>★</color>";

    private class Design
    {
        public UpgradeKind kind; public string file, title; public float[] percents; public string[] values, descriptions;
    }

    private static readonly Design[] Designs =
    {
        new Design { kind = UpgradeKind.MaxHP, file = "hp", title = "MAX HP", percents = new[] { 0.1f, 0.2f, 0.3f },
                     values = new string[3], descriptions = Same("MAX HP") },
        new Design { kind = UpgradeKind.Attack, file = "atk", title = "ATTACK", percents = new[] { 0.1f, 0.2f, 0.3f },
                     values = new string[3], descriptions = Same("ATTACK DAMAGE") },
        new Design { kind = UpgradeKind.Posture, file = "posture", title = "POSTURE", percents = new[] { 0.15f, 0.3f, 0.5f },
                     values = new string[3], descriptions = Same("POSTURE BUILD") },
        new Design { kind = UpgradeKind.Counter, file = "counter", title = "COUNTER", percents = new[] { 0.2f, 0.4f, 0.6f },
                     values = new string[3], descriptions = Same("COUNTER DAMAGE") },
        new Design { kind = UpgradeKind.Momentum, file = "momentum", title = "MOMENTUM", percents = new[] { 0f, 0f, 0f },
                     values = new[] { $"-1{Star}", $"-1{Star}", $"-2 / -3{Star}" },
                     descriptions = new[] { $"DRAW 1 COSTS 2{Star}", $"LINK COSTS 3{Star}", $"SLOTS 8{Star} / 12{Star}" } },
    };

    private static string[] Same(string text) => new[] { text, text, text };

    [MenuItem("Tools/Project D/Advanced/14. Set Up Upgrades (art, catalog, combat scene)", priority = 114)]
    public static void SetupMenu()
    {
        string report = ImportAndEnsure() + "\n" + SetupOpenScene() + "\nSave the scene.";
        Debug.Log("[Upgrades] " + report);
        EditorUtility.DisplayDialog("Project D - Upgrades", report, "OK");
    }

    public static string ImportAndEnsure()
    {
        StringBuilder report = new StringBuilder();
        if (AssetDatabase.LoadAssetAtPath<TextAsset>(ManifestPath) == null) return $"No {ManifestPath}: upgrade art not imported.";
        if (!ArtImportTool.Import(ManifestPath, out string importReport)) report.AppendLine("Upgrade art import had problems:\n" + importReport);

        UpgradeCatalogSO catalog = AssetDatabase.LoadAssetAtPath<UpgradeCatalogSO>(CatalogPath);
        bool isNew = catalog == null;
        if (isNew)
        {
            ArtImportTool.CreateFolders("Assets/ScriptableObject/Upgrade");
            catalog = ScriptableObject.CreateInstance<UpgradeCatalogSO>();
            AssetDatabase.CreateAsset(catalog, CatalogPath);
        }

        List<UpgradeCatalogSO.Entry> entries = new List<UpgradeCatalogSO.Entry>(catalog.EditorEntries ?? new UpgradeCatalogSO.Entry[0]);
        int added = 0;
        foreach (Design design in Designs)
        {
            UpgradeCatalogSO.Entry entry = catalog.Get(design.kind);
            Sprite art = Load($"upgrade_art_{design.file}");
            Sprite[] chips = { Load($"upgrade_chip_{design.file}_1"), Load($"upgrade_chip_{design.file}_2"), Load($"upgrade_chip_{design.file}_3") };
            if (entry == null)
            {
                entry = new UpgradeCatalogSO.Entry(design.kind);
                entry.EditorSetup(design.title, art, chips, design.percents, design.values, design.descriptions);
                entries.Add(entry);
                added++;
            }
            else entry.EditorSetArt(art, chips);
        }
        catalog.EditorEntries = entries.ToArray();
        catalog.EditorSetArt(new[] { Load("upgrade_frame_bronze"), Load("upgrade_frame_silver"), Load("upgrade_frame_gold") },
                             Load("upgrade_select"));
        EditorUtility.SetDirty(catalog);
        AssetDatabase.SaveAssets();

        report.Append(isNew ? "UpgradeCatalog created" : "UpgradeCatalog checked");
        report.Append(added > 0 && !isNew ? $" ({added} upgrades added)" : "");
        report.Append(Load("upgrade_frame_bronze") == null ? " - frames missing (check Assets/GameAssets/UI/Upgrade)." : ".");
        return report.ToString();
    }

    public static string SetupOpenScene()
    {
        UpgradeCatalogSO catalog = AssetDatabase.LoadAssetAtPath<UpgradeCatalogSO>(CatalogPath);
        CombatUISkinSO skin = AssetDatabase.LoadAssetAtPath<CombatUISkinSO>(CardDataTool.SkinPath);
        if (catalog == null || skin == null) return "No UpgradeCatalog / UI skin: upgrades not added to the scene.";

        UpgradeDirector director = Object.FindAnyObjectByType<UpgradeDirector>(FindObjectsInactive.Include);
        string report = "UpgradeDirector checked.";
        if (director == null)
        {
            GameStateManager gameState = Object.FindAnyObjectByType<GameStateManager>(FindObjectsInactive.Include);
            if (gameState == null) return "No GameStateManager in the open scene: upgrades not added.";
            director = Undo.AddComponent<UpgradeDirector>(gameState.gameObject);
            report = "UpgradeDirector added (pick an upgrade after every fight but the last).";
        }
        director.EditorSetup(catalog, skin);
        EditorUtility.SetDirty(director);
        EditorSceneManager.MarkSceneDirty(director.gameObject.scene);
        return report;
    }

    private static Sprite Load(string name) => AssetDatabase.LoadAssetAtPath<Sprite>($"{ArtFolder}/{name}.png");
}
