using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

// Main menu + stage select + tutorial in the scenes (21/10). Run by Tools > Project D > Setup Everything, or alone
// (Advanced > 13). Things placed by hand are kept:
//   1. ImportBackgrounds: bg_forest (tutorial) + bg_castle_hall / gallery / gate / throne (art_manifest_backgrounds.json);
//   2. SetupCombatScene (CombatDemo open): StageBackgroundView on the Arena (the background follows the stage's fights),
//      TutorialOverlayView + TutorialDirector (only active in a tutorial stage), pause / result QUIT -> MENU;
//   3. BuildOrUpdateMainMenu: Assets/Scenes/MainMenu.unity built once (dungeon background, PLAY / SETTINGS / QUIT,
//      stage select); when it exists only its stage list is refreshed. Build Settings: MainMenu first, then CombatDemo.
public static class MenuSetupTool
{
    public const string MenuScenePath = "Assets/Scenes/MainMenu.unity";
    public const string BackgroundManifest = "Assets/GameAssets/_Manifests/art_manifest_backgrounds.json";
    private const string BackgroundFolder = "Assets/GameAssets/Background";
    private const string CanvasPrefabPath = "Assets/Prefab/CanvasInAllScene.prefab";
    private const float FloorY = -1.53f;
    private const int FloorRow = 96;          // 09/11: bg_dungeon is 272 x 140 (+32 / +10 px around the old picture)
    private const float ArtPixel = 0.09f;
    private const float WorldScale = 9f;
    private static readonly Vector2[] DungeonTorches = { new Vector2(79.5f, 55f), new Vector2(192.5f, 55f) };

    [MenuItem("Tools/Project D/Advanced/13. Set Up Main Menu + Tutorial", priority = 113)]
    public static void SetupMenu()
    {
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        StringBuilder report = new StringBuilder();
        report.AppendLine(ImportBackgrounds());
        report.AppendLine(StageSetupTool.EnsureStage1());
        report.AppendLine(StageSetupTool.UpdateCastlePresentation());
        report.AppendLine(TutorialSetupTool.EnsureTutorial());
        report.AppendLine(StageVillageSetupTool.EnsureVillage());   // 08/12: Stage 1 THE VILLAGE
        report.AppendLine(StageVillageSetupTool.RelinkCastle());
        if (File.Exists(CombatDemoSceneBuilder.ScenePath))
        {
            EditorSceneManager.OpenScene(CombatDemoSceneBuilder.ScenePath, OpenSceneMode.Single);
            report.AppendLine(SetupCombatScene());
            EditorSceneManager.SaveScene(EditorSceneManager.GetActiveScene());
        }
        report.AppendLine(BuildOrUpdateMainMenu());
        Debug.Log("[Menu] " + report);
        EditorUtility.DisplayDialog("Project D - Main Menu + Tutorial", report.ToString(), "OK");
    }

    [MenuItem("Tools/Project D/Advanced/Reset Stage Progress (lock every stage after Training I again)", priority = 140)]
    public static void ResetProgress()
    {
        StageProgress.Clear(TutorialSetupTool.StageId);
        StageProgress.Clear(StageVillageSetupTool.StageId);
        StageProgress.Clear(TutorialSetupTool.Stage2Id);
        StageProgress.Clear(StageSetupTool.StageId);
        StageProgress.ClearUnlockAll();   // and the unlock-all cheat (UnlockCheat)
        EditorUtility.DisplayDialog("Project D", "Stage progress cleared: Training I is NEW, every later stage is locked again.", "OK");
    }

    public static string ImportBackgrounds()
    {
        if (!File.Exists(BackgroundManifest)) return $"No {BackgroundManifest}: backgrounds not imported.";
        return ArtImportTool.Import(BackgroundManifest, out string importReport)
            ? "Backgrounds imported (forest, village, outer gate + 4 castle rooms)."
            : "Background import had problems:\n" + importReport;
    }

    // ---------- Combat scene (open) ----------

    public const float MinTapWindow = 0.03f;    // deflect spam penalty (22/10)

    public static string SetupCombatScene()
    {
        StringBuilder report = new StringBuilder();
        CombatUISkinSO skin = AssetDatabase.LoadAssetAtPath<CombatUISkinSO>(CardDataTool.SkinPath);
        if (skin == null) return "No UI skin (run tool 2).";

        // 1. The arena background follows the stage.
        GameObject arena = GameObject.Find("Arena");
        Transform backgroundObject = arena != null ? arena.transform.Find("Background") : null;
        SpriteRenderer background = backgroundObject != null ? backgroundObject.GetComponent<SpriteRenderer>() : null;
        if (background != null)
        {
            StageBackgroundView view = arena.GetComponent<StageBackgroundView>();
            if (view == null) view = Undo.AddComponent<StageBackgroundView>(arena);
            view.EditorSetup(background, ArtImportTool.LoadStripSprites($"{BackgroundFolder}/torch_flame.png"));
            EditorUtility.SetDirty(view);
            report.AppendLine("Arena: background follows the stage (StageBackgroundView).");
        }
        else report.AppendLine("No Arena/Background in the scene: the background stays as it is.");

        // 2. Tutorial overlay (above the hand and the chain, under the card details / pause / result) + director.
        HandView hand = Object.FindAnyObjectByType<HandView>(FindObjectsInactive.Include);
        Canvas canvas = hand != null ? hand.GetComponentInParent<Canvas>().rootCanvas : null;
        if (canvas == null) return report + "No combat canvas: tutorial not added.";

        TutorialOverlayView overlay = Object.FindAnyObjectByType<TutorialOverlayView>(FindObjectsInactive.Include);
        if (overlay == null)
        {
            RectTransform rect = UIFactory.CreateRect("TutorialOverlay", canvas.transform);
            overlay = rect.gameObject.AddComponent<TutorialOverlayView>();
            CardDetailView details = Object.FindAnyObjectByType<CardDetailView>(FindObjectsInactive.Include);
            if (details != null && details.transform.parent == canvas.transform) rect.SetSiblingIndex(details.transform.GetSiblingIndex());
            report.AppendLine("Tutorial overlay added.");
        }
        Undo.RegisterFullObjectHierarchyUndo(overlay.gameObject, "Tutorial Overlay");
        overlay.BuildDefaultLayout(skin);
        EditorUtility.SetDirty(overlay);

        TutorialDirector director = Object.FindAnyObjectByType<TutorialDirector>(FindObjectsInactive.Include);
        if (director == null)
        {
            GameStateManager gameState = Object.FindAnyObjectByType<GameStateManager>(FindObjectsInactive.Include);
            GameObject host = gameState != null ? gameState.gameObject : new GameObject("Tutorial");
            director = Undo.AddComponent<TutorialDirector>(host);
            report.AppendLine("TutorialDirector added (runs only in the tutorial stage).");
        }
        director.EditorSetup(overlay, TutorialSetupTool.LoadCombo("Light"), TutorialSetupTool.LoadCombo("Light2"),   // 08/12: 2 tutorials
                             TutorialSetupTool.LoadCombo("Light3"), TutorialSetupTool.LoadCombo("Heavy"),
                             TutorialSetupTool.LoadCombo("LightLightHeavy"), TutorialSetupTool.LoadCombo("LightHeavy"));
        EditorUtility.SetDirty(director);

        // 2b. Camera feel (22/10): Counter QTE zoom + lens distortion, kill blow (next to the SlowMotionController).
        SlowMotionController slowMotion = Object.FindAnyObjectByType<SlowMotionController>(FindObjectsInactive.Include);
        if (slowMotion != null && Object.FindAnyObjectByType<CombatCameraFx>(FindObjectsInactive.Include) == null)
        {
            Undo.AddComponent<CombatCameraFx>(slowMotion.gameObject);
            report.AppendLine("CombatCameraFx added (Counter QTE zoom, kill blow).");
        }

        // 2b'. Longer finisher (22/10): only a scene still holding the first numbers is changed.
        if (slowMotion != null)
        {
            Undo.RecordObject(slowMotion, "Finisher");
            if (slowMotion.EditorUpgradeKillProfile())
            {
                EditorUtility.SetDirty(slowMotion);
                report.AppendLine("Finisher (Kill profile): longer slow motion (0.18 s hitstop, x0.15 for 1.3 s, 0.7 s recover).");
            }
        }
        CombatCameraFx cameraFx = Object.FindAnyObjectByType<CombatCameraFx>(FindObjectsInactive.Include);
        if (cameraFx != null)
        {
            SerializedObject fx = new SerializedObject(cameraFx);
            SerializedProperty hold = fx.FindProperty("killHoldTime");
            if (hold != null && Mathf.Approximately(hold.floatValue, 0.6f))
            {
                hold.floatValue = 1.4f;
                fx.FindProperty("killInTime").floatValue = 0.12f;
                fx.FindProperty("killOutTime").floatValue = 0.7f;
                fx.FindProperty("killZoom").floatValue = 0.78f;
                fx.FindProperty("flashAlpha").floatValue = 0.7f;
                fx.FindProperty("flashTime").floatValue = 0.25f;
                fx.FindProperty("musicDuck").floatValue = 0.3f;
                fx.FindProperty("musicDuckTime").floatValue = 2.2f;
                fx.ApplyModifiedProperties();
                report.AppendLine("Finisher camera: held 1.4 s, creeps in.");
            }
        }

        // 2c. Spam penalty of the tap deflect (22/10): floor 30 ms (only made harsher, never softer). The step is
        //     PlayerDeflectInput.spamTapsToMin (25/10: 2 spammed taps reach the floor).
        PlayerDeflectInput deflectInput = Object.FindAnyObjectByType<PlayerDeflectInput>(FindObjectsInactive.Include);
        if (deflectInput != null)
        {
            SerializedObject data = new SerializedObject(deflectInput);
            SerializedProperty floor = data.FindProperty("minTapWindow");
            string changed = "";
            if (floor != null && floor.floatValue > MinTapWindow + 0.0001f) { changed += $"minTapWindow {floor.floatValue:0.###} -> {MinTapWindow}  "; floor.floatValue = MinTapWindow; }
            data.ApplyModifiedProperties();
            if (changed.Length > 0) report.AppendLine("Deflect spam: " + changed);
        }

        // 3. QUIT -> MENU on the pause menu and the result screen.
        int renamed = RenameQuit(Object.FindAnyObjectByType<PauseMenuView>(FindObjectsInactive.Include))
                      + RenameQuit(Object.FindAnyObjectByType<ResultView>(FindObjectsInactive.Include));
        if (renamed > 0) report.AppendLine($"{renamed} QUIT button(s) renamed MENU (back to the main menu).");

        EditorSceneManager.MarkSceneDirty(canvas.gameObject.scene);
        return report.ToString();
    }

    private static int RenameQuit(Object view)
    {
        if (view == null) return 0;
        SerializedProperty property = new SerializedObject(view).FindProperty("quitButton");
        Button button = property != null ? property.objectReferenceValue as Button : null;
        TMP_Text label = button != null ? button.GetComponentInChildren<TMP_Text>(true) : null;
        if (label == null || label.text != "QUIT") return 0;
        Undo.RecordObject(label, "Rename QUIT");
        label.text = "MENU";
        EditorUtility.SetDirty(label);
        return 1;
    }

    // ---------- Main menu scene ----------

    public static StageDataSO[] LoadStages()
    {
        return new[] { TutorialSetupTool.StagePath, StageVillageSetupTool.StagePath, TutorialSetupTool.Stage2Path, StageSetupTool.StagePath }   // 08/12
            .Select(AssetDatabase.LoadAssetAtPath<StageDataSO>).Where(stage => stage != null).ToArray();
    }

    public static string BuildOrUpdateMainMenu()
    {
        if (File.Exists(MenuScenePath))
        {
            Scene existing = EditorSceneManager.OpenScene(MenuScenePath, OpenSceneMode.Single);
            StageSelectView select = Object.FindAnyObjectByType<StageSelectView>(FindObjectsInactive.Include);
            if (select != null)
            {
                SerializedObject data = new SerializedObject(select);
                SerializedProperty list = data.FindProperty("stages");
                StageDataSO[] stages = LoadStages();
                list.arraySize = stages.Length;
                for (int i = 0; i < stages.Length; i++) list.GetArrayElementAtIndex(i).objectReferenceValue = stages[i];
                data.ApplyModifiedProperties();
            }
            ButtonTextTool.SoftenOpenScene();
            EditorSceneManager.SaveScene(existing);
            EnsureBuildSettings();
            return "MainMenu: kept, stage list refreshed.";
        }

        // Load the assets AFTER NewScene (it unloads unused assets).
        Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        CombatUISkinSO skin = AssetDatabase.LoadAssetAtPath<CombatUISkinSO>(CardDataTool.SkinPath);
        if (skin == null) return "No UI skin: MainMenu not built.";

        GameObject cameraObject = new GameObject("Main Camera", typeof(Camera), typeof(AudioListener));
        cameraObject.tag = "MainCamera";
        cameraObject.transform.position = new Vector3(0f, 0f, -10f);
        Camera camera = cameraObject.GetComponent<Camera>();
        camera.orthographic = true;
        camera.orthographicSize = 5f;
        camera.clearFlags = CameraClearFlags.SolidColor;
        camera.backgroundColor = CombatUISkinSO.Hex(0x131313);

        Light2D light = new GameObject("Global Light 2D").AddComponent<Light2D>();
        light.lightType = Light2D.LightType.Global;
        light.intensity = 1f;

        BuildBackground();

        GameObject canvasObject = new GameObject("MenuCanvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        canvasObject.layer = LayerMask.NameToLayer("UI");
        canvasObject.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
        CanvasScaler scaler = canvasObject.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
        scaler.matchWidthOrHeight = 0.5f;
        scaler.referencePixelsPerUnit = 100f;
        RectTransform menuRect = UIFactory.CreateRect("MainMenu", canvasObject.transform);
        MainMenuView menu = menuRect.gameObject.AddComponent<MainMenuView>();
        menu.BuildDefaultLayout(skin, LoadStages(), Path.GetFileNameWithoutExtension(CombatDemoSceneBuilder.ScenePath),
                                AssetDatabase.LoadAssetAtPath<AudioClip>(SettingsPanelTool.ClickClipPath));

        GameObject eventSystem = new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));
        eventSystem.GetComponent<InputSystemUIInputModule>().AssignDefaultActions();

        GameObject canvasPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(CanvasPrefabPath);
        if (canvasPrefab != null) PrefabUtility.InstantiatePrefab(canvasPrefab);   // scene flash, audio, SceneController

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene, MenuScenePath);
        EnsureBuildSettings();
        return $"MainMenu built ({MenuScenePath}), first scene of the build.";
    }

    // Same framing as the combat arena: floor row 86 of the background on FloorY, x9.
    private static void BuildBackground()
    {
        Sprite background = ArtImportTool.LoadStripSprites($"{BackgroundFolder}/bg_dungeon.png").FirstOrDefault();
        if (background == null) return;
        GameObject root = new GameObject("Arena");
        Vector3 center = new Vector3(0f, FloorY + (FloorRow - background.rect.height * 0.5f) * ArtPixel, 0f);
        CreateSprite("Background", root.transform, background, center, -100);
        Sprite vignette = ArtImportTool.LoadStripSprites($"{BackgroundFolder}/bg_vignette.png").FirstOrDefault();
        if (vignette != null) CreateSprite("Vignette", root.transform, vignette, center, 40);

        Sprite[] flames = ArtImportTool.LoadStripSprites($"{BackgroundFolder}/torch_flame.png");
        if (flames.Length == 0) return;
        foreach (Vector2 torch in DungeonTorches)
        {
            Vector3 position = center + new Vector3((torch.x - background.rect.width * 0.5f) * ArtPixel,
                                                    (background.rect.height * 0.5f - torch.y) * ArtPixel, 0f);
            SpriteRenderer flame = CreateSprite("TorchFlame", root.transform, flames[0], position, -95);
            flame.gameObject.AddComponent<SpriteFlipbook>().SetFrames(flames, 8f);
        }
    }

    private static SpriteRenderer CreateSprite(string name, Transform parent, Sprite sprite, Vector3 position, int order)
    {
        GameObject go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.position = position;
        go.transform.localScale = Vector3.one * WorldScale;
        SpriteRenderer renderer = go.AddComponent<SpriteRenderer>();
        renderer.sprite = sprite;
        renderer.sortingOrder = order;
        return renderer;
    }

    private static void EnsureBuildSettings()
    {
        List<EditorBuildSettingsScene> scenes = EditorBuildSettings.scenes.ToList();
        scenes.RemoveAll(entry => entry.path == MenuScenePath);
        scenes.Insert(0, new EditorBuildSettingsScene(MenuScenePath, true));
        if (!scenes.Any(entry => entry.path == CombatDemoSceneBuilder.ScenePath) && File.Exists(CombatDemoSceneBuilder.ScenePath))
            scenes.Add(new EditorBuildSettingsScene(CombatDemoSceneBuilder.ScenePath, true));
        EditorBuildSettings.scenes = scenes.ToArray();
    }
}
