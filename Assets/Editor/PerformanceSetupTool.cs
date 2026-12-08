using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEditor.U2D;
using UnityEngine;
using UnityEngine.U2D;
using UnityEngine.UI;

// Performance setup (08/12, claude/PERF_0812.md). Run by Tools > Project D > Setup Everything, or alone (Advanced > 22).
// Safe to run again; nothing is moved in the scene.
//   1. SPRITE ATLASES: one Sprite Atlas (v2) per character folder (enemies + player): the sliced sheets are switched to
//      Tight sprite meshes and packed tight (the transparent part of every cell is dropped: the sheets are ~3/4 empty),
//      Point filter, no compression (pixel art), no mipmaps, no rotation, padding 2. Clips, prefabs and pivots don't
//      change (they reference the sprites, not the textures). Builds use the atlases; in the Editor they are used in
//      Play mode when Project Settings > Editor > Sprite Packer Mode is "Sprite Atlas V2 - Enabled".
//      Tight meshes also cut the overdraw of the big transparent cells.
//   2. COMBAT CANVAS (open scene): every top-level panel under the combat canvas gets its own nested Canvas (+ a
//      GraphicRaycaster, so its buttons / cards still get clicks). uGUI re-batches a whole canvas when one graphic
//      moves: the bobbing cards / chain links / charge bar used to re-batch all ~180 graphics every frame, now only
//      their own panel. Draw order and click order stay the same (hierarchy order, no override sorting).
public static class PerformanceSetupTool
{
    public const string AtlasFolder = "Assets/GameAssets/_Atlases";
    private static readonly string[] CharacterFolders =
    {
        "BoneKnight", "Duelist", "Warden", "DarkKnight", "Goblin",
        "Apprentice", "Woodcutter", "BrambleKnight", "MasterAtArms", "Player", "Player/FX",
    };

    [MenuItem("Tools/Project D/Advanced/22. Optimize Rendering (sprite atlases + combat canvases)", priority = 122)]
    public static void Menu()
    {
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        string report = EnsureSpriteAtlases() + "\n" + SplitCombatCanvas();
        if (EditorSceneManager.GetActiveScene().isDirty) EditorSceneManager.SaveScene(EditorSceneManager.GetActiveScene());
        Debug.Log("[Performance] " + report);
        EditorUtility.DisplayDialog("Project D - Performance", report, "OK");
    }

    // ---------- 1. Sprite atlases ----------

    public static string EnsureSpriteAtlases()
    {
        StringBuilder report = new StringBuilder();
        ArtImportTool.CreateFolders(AtlasFolder);
        Dictionary<string, List<string>> groups = new Dictionary<string, List<string>>();
        foreach (string folder in CharacterFolders)
        {
            string path = $"Assets/GameAssets/{folder}";
            if (!AssetDatabase.IsValidFolder(path)) continue;
            string atlasName = folder.Split('/')[0];   // Player/FX goes into the Player atlas
            if (!groups.TryGetValue(atlasName, out List<string> sheets)) groups[atlasName] = sheets = new List<string>();
            foreach (string file in Directory.GetFiles(path, "*.png", SearchOption.TopDirectoryOnly))
            {
                string asset = file.Replace('\\', '/');
                TextureImporter importer = AssetImporter.GetAtPath(asset) as TextureImporter;
                if (importer == null || importer.textureType != TextureImporterType.Sprite
                    || importer.spriteImportMode != SpriteImportMode.Multiple) continue;   // sliced sheets only
                sheets.Add(asset);
            }
        }

        int tightened = 0, atlases = 0;
        foreach (KeyValuePair<string, List<string>> group in groups)
        {
            if (group.Value.Count == 0) continue;
            foreach (string sheet in group.Value)
                if (MakeTight(sheet)) tightened++;
            if (SaveAtlas(group.Key, group.Value)) atlases++;
        }
        AssetDatabase.SaveAssets();
        report.AppendLine($"Sprite atlases: {atlases} saved in {AtlasFolder} (tight packing, Point, no compression); " +
                          $"{tightened} sheet(s) switched to Tight sprite meshes.");
        if (EditorSettings.spritePackerMode != SpritePackerMode.SpriteAtlasV2)
            report.AppendLine("Editor Play mode still draws the loose sheets (Sprite Packer Mode is not \"Sprite Atlas V2 - Enabled\"); builds use the atlases.");
        return report.ToString();
    }

    private static bool MakeTight(string sheet)
    {
        TextureImporter importer = AssetImporter.GetAtPath(sheet) as TextureImporter;
        if (importer == null) return false;
        TextureImporterSettings settings = new TextureImporterSettings();
        importer.ReadTextureSettings(settings);
        if (settings.spriteMeshType == SpriteMeshType.Tight) return false;
        settings.spriteMeshType = SpriteMeshType.Tight;
        importer.SetTextureSettings(settings);
        importer.SaveAndReimport();
        return true;
    }

    private static bool SaveAtlas(string name, List<string> sheets)
    {
        string path = $"{AtlasFolder}/{name}.spriteatlasv2";
        List<Object> packables = new List<Object>();
        foreach (string sheet in sheets)
        {
            Texture2D texture = AssetDatabase.LoadAssetAtPath<Texture2D>(sheet);
            if (texture != null) packables.Add(texture);
        }
        if (packables.Count == 0) return false;

        SpriteAtlasAsset atlas = new SpriteAtlasAsset();
        atlas.Add(packables.ToArray());
        SpriteAtlasAsset.Save(atlas, path);
        AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);

        SpriteAtlasImporter importer = AssetImporter.GetAtPath(path) as SpriteAtlasImporter;
        if (importer == null) return false;
        importer.packingSettings = new SpriteAtlasPackingSettings
        {
            blockOffset = 1,
            enableRotation = false,      // pixel art + flipped sprites: never rotate
            enableTightPacking = true,
            enableAlphaDilation = false,
            padding = 2,
        };
        importer.textureSettings = new SpriteAtlasTextureSettings
        {
            readable = false,
            generateMipMaps = false,
            sRGB = true,
            filterMode = FilterMode.Point,
            anisoLevel = 0,
        };
        importer.SetPlatformSettings(new TextureImporterPlatformSettings
        {
            name = "DefaultTexturePlatform",
            maxTextureSize = 4096,
            format = TextureImporterFormat.RGBA32,
            textureCompression = TextureImporterCompression.Uncompressed,
            crunchedCompression = false,
        });
        importer.includeInBuild = true;
        importer.SaveAndReimport();
        return true;
    }

    // ---------- 2. Combat canvas ----------

    public static string SplitCombatCanvas()
    {
        HandView hand = Object.FindAnyObjectByType<HandView>(FindObjectsInactive.Include);
        Canvas root = hand != null ? hand.GetComponentInParent<Canvas>(true) : null;
        if (root != null) root = root.rootCanvas;
        if (root == null) return "Combat canvas: not in the open scene (open CombatDemo), skipped.";

        int added = 0, kept = 0;
        foreach (Transform child in root.transform)
        {
            if (!(child is RectTransform)) continue;
            if (child.GetComponent<Canvas>() != null)
            {
                kept++;
                continue;
            }
            Canvas canvas = Undo.AddComponent<Canvas>(child.gameObject);
            canvas.overrideSorting = false;                                   // same draw order as before
            canvas.additionalShaderChannels = root.additionalShaderChannels;   // TextMeshPro needs the same channels
            if (child.GetComponent<GraphicRaycaster>() == null) Undo.AddComponent<GraphicRaycaster>(child.gameObject);
            EditorUtility.SetDirty(child.gameObject);
            added++;
        }
        if (added > 0) EditorSceneManager.MarkSceneDirty(root.gameObject.scene);
        return added > 0 ? $"Combat canvas: {added} panel(s) got their own nested canvas ({kept} already had one)."
                         : $"Combat canvas: already split ({kept} nested canvases).";
    }
}
