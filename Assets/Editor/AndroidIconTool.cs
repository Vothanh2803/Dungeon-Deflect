using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.Build;
using UnityEngine;

public static class AndroidIconTool
{
    private const string Folder = "Assets/GameAssets/Icon/Android";

    [MenuItem("Tools/Project D/Advanced/25. Set Android Icons (adaptive / round / legacy)", priority = 125)]
    public static void Menu()
    {
        string report = Apply();
        Debug.Log("[Android Icons] " + report);
        EditorUtility.DisplayDialog("Project D - Android Icons", report, "OK");
    }

    public static string Apply()
    {
        StringBuilder report = new StringBuilder();
        if (!AssetDatabase.IsValidFolder(Folder)) return "No " + Folder + ": Android icons kept.";
        NamedBuildTarget android = NamedBuildTarget.Android;
        PlatformIconKind[] kinds = PlayerSettings.GetSupportedIconKinds(android);
        if (kinds == null || kinds.Length == 0) return "Android icons: no icon kinds (Android Build Support not installed?).";
        foreach (PlatformIconKind kind in kinds)
        {
            string name = kind.ToString();
            PlatformIcon[] icons = PlayerSettings.GetPlatformIcons(android, kind);
            int set = 0;
            foreach (PlatformIcon icon in icons)
            {
                int size = icon.width;
                if (icon.maxLayerCount >= 2)   // Adaptive: layer 0 = background, layer 1 = foreground
                {
                    Texture2D background = Load($"adaptive_bg_{size}");
                    Texture2D foreground = Load($"adaptive_fg_{size}");
                    if (background == null || foreground == null) continue;
                    icon.SetTextures(background, foreground);
                }
                else
                {
                    Texture2D texture = Load((name.Contains("Round") ? "round_" : "legacy_") + size);
                    if (texture == null) continue;
                    icon.SetTexture(texture);
                }
                set++;
            }
            PlayerSettings.SetPlatformIcons(android, kind, icons);
            report.AppendLine($"{name}: {set} / {icons.Length} sizes set.");
        }
        AssetDatabase.SaveAssets();
        return report.ToString();
    }

    // The icon textures: no compression, no mipmaps, no power-of-two rescale (432, 324... are kept exact).
    private static Texture2D Load(string file)
    {
        string path = $"{Folder}/{file}.png";
        if (!File.Exists(path)) return null;
        TextureImporter importer = AssetImporter.GetAtPath(path) as TextureImporter;
        if (importer != null && (importer.textureType != TextureImporterType.Default || importer.mipmapEnabled
                                 || importer.npotScale != TextureImporterNPOTScale.None
                                 || importer.textureCompression != TextureImporterCompression.Uncompressed))
        {
            importer.textureType = TextureImporterType.Default;
            importer.mipmapEnabled = false;
            importer.npotScale = TextureImporterNPOTScale.None;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.alphaIsTransparency = true;
            importer.SaveAndReimport();
        }
        return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
    }
}
