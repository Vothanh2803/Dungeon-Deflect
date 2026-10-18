using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

// Tools > Project D > 4. Create CanvasInAllScene Prefab
//   Assets/Prefab/CanvasInAllScene.prefab = the jam game's "CanvasInAllScene": overlay canvas (sorting 9999) with
//   AudioManager (music + pooled SFX), SceneController and SceneTransition + a full-screen black "MapFlash" image.
//   Drop one in EVERY scene (the first one loaded survives scene changes, the others destroy themselves).
//   Safe to run again: it rebuilds the prefab (scenes keep their instances).
public static class CanvasInAllSceneTool
{
    private const string PrefabFolder = "Assets/Prefab";
    private const string PrefabPath = PrefabFolder + "/CanvasInAllScene.prefab";

    [MenuItem("Tools/Project D/Advanced/4. Create CanvasInAllScene Prefab", priority = 104)]
    public static void CreatePrefab()
    {
        if (!AssetDatabase.IsValidFolder(PrefabFolder)) AssetDatabase.CreateFolder("Assets", "Prefab");

        GameObject root = new GameObject("CanvasInAllScene", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        try
        {
            root.layer = LayerMask.NameToLayer("UI");
            Canvas canvas = root.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 9999;
            CanvasScaler scaler = root.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;

            GameObject flash = new GameObject("MapFlash", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            flash.layer = root.layer;
            flash.transform.SetParent(root.transform, false);
            RectTransform flashRect = (RectTransform)flash.transform;
            flashRect.anchorMin = Vector2.zero;
            flashRect.anchorMax = Vector2.one;
            flashRect.offsetMin = Vector2.zero;
            flashRect.offsetMax = Vector2.zero;
            Image flashImage = flash.GetComponent<Image>();
            flashImage.color = new Color(0f, 0f, 0f, 0f);
            flashImage.raycastTarget = false;

            AudioSource music = root.AddComponent<AudioSource>();
            music.playOnAwake = false;
            AudioManager audioManager = root.AddComponent<AudioManager>();
            root.AddComponent<SceneController>();
            SceneTransition transition = root.AddComponent<SceneTransition>();

            SerializedObject audioData = new SerializedObject(audioManager);
            audioData.FindProperty("musicSource").objectReferenceValue = music;
            audioData.ApplyModifiedPropertiesWithoutUndo();
            SerializedObject transitionData = new SerializedObject(transition);
            transitionData.FindProperty("flashImage").objectReferenceValue = flashImage;
            transitionData.ApplyModifiedPropertiesWithoutUndo();

            PrefabUtility.SaveAsPrefabAsset(root, PrefabPath, out bool success);
            Debug.Log(success ? $"[CanvasInAllScene] Saved {PrefabPath}" : $"[CanvasInAllScene] FAILED to save {PrefabPath}");
            if (success) EditorGUIUtility.PingObject(AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath));
        }
        finally
        {
            Object.DestroyImmediate(root);
        }
    }
}
