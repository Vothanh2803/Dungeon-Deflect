using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// Tools > Project D > Advanced > 10. Add Posture To Open Scene (also run by Setup Everything) (18/10, claude/POSTURE_DESIGN.md), without rebuilding the scene
// (tool 3 builds the same). Everything the developer placed by hand stays where it is:
//   1. imports the posture sprites (art_manifest_posture.json: PPU 25, Point, no compression; the break fx is sliced
//      120 x 36) and fills their fields in the CombatUISkin (same as tool 2 does for the other UI sprites);
//   2. adds EnemyPosture to the enemy if it has none (max Posture from the enemy's name, see MaxPostureFor);
//   3. builds the Posture bar right under the enemy HP bar (same right edge, 1 art px gap). The first time only, the
//      enemy name + HP value under the HP bar move down by the bar's height + gap; running it again only rebuilds the bar;
//   4. Counter QTE easier (Counter is rarer now): approach 0.8 s, success window 0.45 s, early tolerance 0.08 s
//      (only values below these are raised).
// Save the scene afterwards. Card numbers (Posture % instead of Counter +) come from tool 2.
public static class PostureSetupTool
{
    public const string ManifestPath = "Assets/GameAssets/_Manifests/art_manifest_posture.json";
    public const string BreakFxPath = "Assets/GameAssets/UI/fx_posture_break.png";
    private const float GapUnits = 4f;   // 1 art px between the HP bar and the Posture bar

    public const float CounterApproach = 0.8f;
    public const float CounterSuccessWindow = 0.45f;
    public const float CounterEarlyTolerance = 0.08f;

    [MenuItem("Tools/Project D/Advanced/10. Add Posture To Open Scene", priority = 110)]
    public static void AddToOpenScene()
    {
        string report = ImportArt() + "\n" + SetupOpenScene() + "\nSave the scene. Run tool 2 to update the 4 Defense cards (Posture %).";
        Debug.Log("[Posture] " + report);
        EditorUtility.DisplayDialog("Project D - Posture", report, "OK");
    }

    // Posture sprites (PPU 25, Point, no compression, break fx sliced 120 x 36) + their fields in the CombatUISkin.
    public static string ImportArt()
    {
        if (!ArtImportTool.Import(ManifestPath, out string importReport))
            return $"Posture art import failed:\n{importReport}";
        CombatUISkinSO skin = CardDataTool.CreateSkin(new StringBuilder());
        AssetDatabase.SaveAssets();
        return skin != null && skin.postureFrame != null ? "Posture sprites imported, UI skin updated."
                                                         : "UI skin has no posture_frame sprite: check Assets/GameAssets/UI.";
    }

    // Open scene: EnemyPosture on the enemy, Posture bar under the enemy HP bar, easier Counter QTE.
    public static string SetupOpenScene()
    {
        StringBuilder report = new StringBuilder();
        CombatUISkinSO skin = AssetDatabase.LoadAssetAtPath<CombatUISkinSO>(CardDataTool.SkinPath);
        if (skin == null || skin.postureFrame == null) return "UI skin has no posture sprites (run ImportArt first).";

        EnemyController enemy = Object.FindAnyObjectByType<EnemyController>(FindObjectsInactive.Include);
        if (enemy == null) return "No EnemyController in the open scene.";
        EnemyPosture posture = enemy.GetComponent<EnemyPosture>();
        if (posture == null)
        {
            posture = Undo.AddComponent<EnemyPosture>(enemy.gameObject);
            posture.EditorSetMax(MaxPostureFor(enemy.name));
            EditorUtility.SetDirty(posture);
            report.AppendLine($"EnemyPosture added to {enemy.name} (max {posture.Max}).");
        }
        else report.AppendLine($"{enemy.name} already has EnemyPosture (max {posture.Max}).");

        PixelHealthBarView enemyBar = FindEnemyBar();
        if (enemyBar == null) return report + "No enemy PixelHealthBarView in the open scene.";

        PostureBarView bar = Object.FindAnyObjectByType<PostureBarView>(FindObjectsInactive.Include);
        bool isNew = bar == null;
        AddBar(enemyBar, skin, bar);
        report.AppendLine(isNew ? "Posture bar built under the enemy HP bar; name + HP value moved down." : "Posture bar rebuilt (texts kept).");

        PlayerCounterSystem counter = Object.FindAnyObjectByType<PlayerCounterSystem>(FindObjectsInactive.Include);
        if (counter != null) report.Append(RaiseCounterTiming(counter));

        EditorSceneManager.MarkSceneDirty(enemy.gameObject.scene);
        return report.ToString();
    }

    // Values from claude/POSTURE_DESIGN.md §2 (Goblin and Dark Knight: proposed).
    public static int MaxPostureFor(string enemyName)
    {
        string name = enemyName.ToLowerInvariant().Replace(" ", "");
        if (name.Contains("darkknight")) return 180;
        if (name.Contains("warden")) return 140;
        if (name.Contains("duelist")) return 100;    // 27/10: 60 -> 100 (4-hit combo clips filled it in ~1 turn)
        if (name.Contains("boneknight")) return 120; // 27/10: 80 -> 120
        if (name.Contains("goblin")) return 60;
        return 80;   // Bone Knight and anything else
    }

    // Builds (or rebuilds) the Posture bar under the enemy HP bar. A new bar also moves the HP bar's Name / Value
    // texts down by its height + gap (they sit under the HP bar).
    public static PostureBarView AddBar(PixelHealthBarView enemyBar, CombatUISkinSO skin, PostureBarView existing = null)
    {
        RectTransform hpRect = (RectTransform)enemyBar.transform;
        PostureBarView bar = existing;
        bool isNew = bar == null;
        if (isNew)
        {
            RectTransform rect = UIFactory.CreateRect("EnemyPosture", hpRect.parent);
            rect.SetSiblingIndex(hpRect.GetSiblingIndex() + 1);
            bar = rect.gameObject.AddComponent<PostureBarView>();
        }
        else Undo.RegisterFullObjectHierarchyUndo(bar.gameObject, "Rebuild Posture Bar");

        bar.BuildDefaultLayout(skin, ArtImportTool.LoadStripSprites(BreakFxPath));

        RectTransform barRect = (RectTransform)bar.transform;
        Vector2 size = barRect.sizeDelta;
        barRect.anchorMin = hpRect.anchorMin;
        barRect.anchorMax = hpRect.anchorMax;
        barRect.pivot = hpRect.pivot;
        float hpBottom = hpRect.anchoredPosition.y - hpRect.pivot.y * hpRect.rect.height;
        float y = hpBottom - GapUnits - (1f - hpRect.pivot.y) * size.y;
        float hpRight = hpRect.anchoredPosition.x + (1f - hpRect.pivot.x) * hpRect.rect.width;
        float x = hpRight - (1f - hpRect.pivot.x) * size.x;
        barRect.anchoredPosition = new Vector2(x, y);
        barRect.sizeDelta = size;

        if (isNew)
        {
            float shift = size.y + GapUnits;
            foreach (string child in new[] { "Name", "Value" })
            {
                Transform text = hpRect.Find(child);
                if (text == null) continue;
                RectTransform textRect = (RectTransform)text;
                Undo.RecordObject(textRect, "Move Enemy Bar Text");
                textRect.anchoredPosition += new Vector2(0f, -shift);
            }
        }
        EditorUtility.SetDirty(bar);
        return bar;
    }

    public static PixelHealthBarView FindEnemyBar()
    {
        foreach (PixelHealthBarView view in Object.FindObjectsByType<PixelHealthBarView>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            SerializedProperty source = new SerializedObject(view).FindProperty("targetSource");
            if (source != null && source.enumValueIndex == (int)PixelHealthBarView.TargetSource.Enemy) return view;
        }
        return null;
    }

    private static string RaiseCounterTiming(PlayerCounterSystem counter)
    {
        SerializedObject data = new SerializedObject(counter);
        StringBuilder report = new StringBuilder();
        Raise(data, "approachDuration", CounterApproach, report);
        Raise(data, "successWindow", CounterSuccessWindow, report);
        Raise(data, "earlyTolerance", CounterEarlyTolerance, report);
        data.ApplyModifiedProperties();
        return report.Length > 0 ? "Counter QTE: " + report + "\n" : "Counter QTE timing already at least the new values: kept.\n";
    }

    private static void Raise(SerializedObject data, string field, float value, StringBuilder report)
    {
        SerializedProperty property = data.FindProperty(field);
        if (property == null || property.floatValue >= value - 0.0001f) return;
        report.Append($"{field} {property.floatValue:0.###} -> {value:0.###}  ");
        property.floatValue = value;
    }
}
