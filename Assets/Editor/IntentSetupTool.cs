using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// Tools > Project D > Advanced > 18. Add Enemy Intent To Open Scene (also run by Setup Everything) (developer 27/10).
// Adds "EnemyIntent" (EnemyIntentView, full screen, no raycasts) under the canvas of the enemy HP bar, behind the other
// HUD parts, and builds its icon + number. Its sprites (icon_intent_light / heavy) come from art_manifest_new.json and
// the UI skin (tool 2). Running it again only rebuilds that object; nothing placed by hand moves.
// It also measures every enemy prefab's head (EnemyController.headOffset): the top opaque row of its idle sprite and
// the centre of its top 6 rows, from the sprite's pivot - the intent sits right above it.
// 09/12: only heads still at (0, 0) are filled - a head set by hand (Inspector) or measured before is kept; enemies whose
// top pixel is not the head (a raised axe, a plume, a bow) use KnownHeads.
public static class IntentSetupTool
{
    // Head of the idle frame in art px of its cell: x = centre of the head (pixel edges, from the cell's left), y = top
    // row of the head (from the cell's top). Checked on the idle sheets 09/12.
    private static readonly Dictionary<string, Vector2> KnownHeads = new Dictionary<string, Vector2>
    {
        { "Woodcutter", new Vector2(69.5f, 57f) },      // the skull, not the raised axe (row 52)
        { "MasterAtArms", new Vector2(79f, 59f) },      // the helmet, not its plume (row 56)
        { "Apprentice", new Vector2(63f, 43f) },        // the hood, not the bow on his back (row 41)
        { "BrambleKnight", new Vector2(95.5f, 64f) },   // the thorn crown, not the mace's haft (row 59)
    };

    [MenuItem("Tools/Project D/Advanced/18. Add Enemy Intent To Open Scene", priority = 118)]
    public static void Menu()
    {
        string report = MeasureEnemyHeads() + "\n" + SetupOpenScene();
        Debug.Log("[Intent] " + report);
        EditorUtility.DisplayDialog("Project D - Enemy Intent", report, "OK");
    }

    // 09/12: data only - no scene is opened, changed or saved: the training stages' enemy name (THE MASTER) and the heads
    // of the enemy prefabs still at (0, 0) (the intent sits on them).
    [MenuItem("Tools/Project D/Advanced/23. Rename The Master + Enemy Heads (data only)", priority = 123)]
    public static void DataMenu()
    {
        string report = TutorialSetupTool.RenameTrainingStages() + "\n" + MeasureEnemyHeads();
        Debug.Log("[Data] " + report);
        EditorUtility.DisplayDialog("Project D - The Master + enemy heads", report, "OK");
    }

    public static string MeasureEnemyHeads()
    {
        StringBuilder report = new StringBuilder();
        foreach (string guid in AssetDatabase.FindAssets("t:Prefab", new[] { "Assets/Prefab/Enemy" }))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            GameObject root = PrefabUtility.LoadPrefabContents(path);
            try
            {
                EnemyController enemy = root.GetComponent<EnemyController>();
                SpriteRenderer body = enemy != null ? enemy.BodySprite : null;
                if (body == null || body.sprite == null) continue;
                SerializedObject so = new SerializedObject(enemy);
                SerializedProperty head = so.FindProperty("headOffset");
                if (head == null || head.vector2Value != Vector2.zero) continue;   // set by hand / measured before: kept
                Vector2 offset;
                if (KnownHeads.TryGetValue(Path.GetFileNameWithoutExtension(path), out Vector2 artPixels))
                    offset = FromArtPixels(body.sprite, artPixels);
                else if (!TryMeasureHead(body.sprite, out offset)) continue;
                head.vector2Value = offset;
                so.ApplyModifiedPropertiesWithoutUndo();
                PrefabUtility.SaveAsPrefabAsset(root, path);
                report.AppendLine($"{root.name}: head at ({offset.x:0.000}, {offset.y:0.000})");
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }
        return report.Length > 0 ? "Enemy heads set:\n" + report : "Enemy heads: all set already (kept).";
    }

    // Art px of the cell (x from the left, y = row from the top) -> offset from the sprite's pivot, in its local units.
    private static Vector2 FromArtPixels(Sprite sprite, Vector2 artPixels) =>
        new Vector2(artPixels.x - sprite.pivot.x, sprite.rect.height - artPixels.y - sprite.pivot.y) / sprite.pixelsPerUnit;

    // The PNG is read from disk (the texture itself is not readable): sprite rect + pivot in pixels, bottom-left origin.
    private static bool TryMeasureHead(Sprite sprite, out Vector2 offset)
    {
        offset = Vector2.zero;
        string path = AssetDatabase.GetAssetPath(sprite.texture);
        if (string.IsNullOrEmpty(path) || !File.Exists(path)) return false;
        Texture2D texture = new Texture2D(2, 2);
        try
        {
            if (!texture.LoadImage(File.ReadAllBytes(path))) return false;
            Rect rect = sprite.rect;
            int x0 = Mathf.RoundToInt(rect.x), y0 = Mathf.RoundToInt(rect.y);
            int width = Mathf.RoundToInt(rect.width), height = Mathf.RoundToInt(rect.height);
            int top = -1;
            for (int y = height - 1; y >= 0 && top < 0; y--)
                for (int x = 0; x < width; x++)
                    if (texture.GetPixel(x0 + x, y0 + y).a > 0.5f) { top = y; break; }
            if (top < 0) return false;
            int minX = width, maxX = -1;
            for (int y = Mathf.Max(0, top - 5); y <= top; y++)
                for (int x = 0; x < width; x++)
                    if (texture.GetPixel(x0 + x, y0 + y).a > 0.5f) { minX = Mathf.Min(minX, x); maxX = Mathf.Max(maxX, x); }
            float centreX = (minX + maxX + 1) * 0.5f;
            offset = new Vector2(centreX - sprite.pivot.x, top + 1 - sprite.pivot.y) / sprite.pixelsPerUnit;
            return true;
        }
        finally
        {
            Object.DestroyImmediate(texture);
        }
    }

    public static string SetupOpenScene()
    {
        CombatUISkinSO skin = AssetDatabase.LoadAssetAtPath<CombatUISkinSO>(CardDataTool.SkinPath);
        if (skin == null || skin.iconIntentHeavy == null || skin.iconIntentLight == null)
            return "UI skin has no icon_intent_light / icon_intent_heavy (import the new art + run tool 2 first).";
        PixelHealthBarView enemyBar = PostureSetupTool.FindEnemyBar();
        Canvas canvas = enemyBar != null ? enemyBar.GetComponentInParent<Canvas>() : null;
        if (canvas == null) return "No enemy HP bar canvas in the open scene.";
        Canvas root = canvas.rootCanvas;

        EnemyIntentView view = Object.FindAnyObjectByType<EnemyIntentView>(FindObjectsInactive.Include);
        bool isNew = view == null;
        if (isNew)
        {
            GameObject go = new GameObject("EnemyIntent", typeof(RectTransform));
            go.layer = LayerMask.NameToLayer("UI");
            go.transform.SetParent(root.transform, false);
            go.transform.SetAsFirstSibling();   // behind the HUD
            Undo.RegisterCreatedObjectUndo(go, "Enemy Intent");
            view = go.AddComponent<EnemyIntentView>();
        }
        else Undo.RegisterFullObjectHierarchyUndo(view.gameObject, "Enemy Intent");
        view.BuildDefaultLayout(skin);
        EditorUtility.SetDirty(view);
        EditorSceneManager.MarkSceneDirty(view.gameObject.scene);
        return isNew ? "Enemy intent added under the HUD canvas." : "Enemy intent rebuilt.";
    }
}
