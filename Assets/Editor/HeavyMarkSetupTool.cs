using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class HeavyMarkSetupTool
{
    public const string ManifestPath = "Assets/GameAssets/_Manifests/art_manifest_heavy_mark.json";
    public const string StripPath = "Assets/GameAssets/HeavyMark/BLOOD_MARK.png";
    public const string AnchorsPath = "Assets/GameAssets/HeavyMark/heavy_mark_anchors.json";

    [MenuItem("Tools/Project D/Advanced/15. Add Heavy Blood Mark To Open Scene", priority = 115)]
    public static void AddToOpenScene()
    {
        string report = ImportArt() + "\n" + SetupOpenScene() + "\nSave the scene.";
        Debug.Log("[Heavy Mark] " + report);
        EditorUtility.DisplayDialog("Project D - Heavy Blood Mark", report, "OK");
    }

    public static string ImportArt()
    {
        if (!ArtImportTool.Import(ManifestPath, out string importReport))
            return $"Heavy mark art import failed:\n{importReport}";
        return "Heavy blood mark sprites imported.";
    }

    public static string SetupOpenScene()
    {
        Sprite[] frames = ArtImportTool.LoadStripSprites(StripPath);
        TextAsset table = AssetDatabase.LoadAssetAtPath<TextAsset>(AnchorsPath);
        if (frames.Length == 0) return $"No sprites in {StripPath} (run ImportArt first).";
        if (table == null) return $"Missing {AnchorsPath}.";

        EnemyTurnManager turns = Object.FindAnyObjectByType<EnemyTurnManager>(FindObjectsInactive.Include);
        if (turns == null) return "No EnemyTurnManager in the open scene.";

        HeavyMarkView view = turns.GetComponent<HeavyMarkView>();
        if (view == null) view = Undo.AddComponent<HeavyMarkView>(turns.gameObject);
        Undo.RecordObject(view, "Heavy Mark View");

        SerializedObject serialized = new SerializedObject(view);
        serialized.FindProperty("enemyTurnManager").objectReferenceValue = turns;
        PlayerDeflectInput deflect = Object.FindAnyObjectByType<PlayerDeflectInput>(FindObjectsInactive.Include);
        if (deflect != null) serialized.FindProperty("deflectInput").objectReferenceValue = deflect;
        serialized.FindProperty("anchorTable").objectReferenceValue = table;
        SerializedProperty sprites = serialized.FindProperty("markFrames");
        sprites.arraySize = frames.Length;
        for (int i = 0; i < frames.Length; i++) sprites.GetArrayElementAtIndex(i).objectReferenceValue = frames[i];
        serialized.ApplyModifiedProperties();

        EditorUtility.SetDirty(view);
        EditorSceneManager.MarkSceneDirty(turns.gameObject.scene);
        return $"HeavyMarkView on {turns.name}: {frames.Length} mark frames, anchor table set.";
    }
}
