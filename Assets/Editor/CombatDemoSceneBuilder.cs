using System.Collections.Generic;
using System.Linq;
using Unity.Cinemachine;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.OnScreen;
using UnityEngine.InputSystem.UI;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

// Tools > Project D > 3. Build Combat Demo Scene
// Builds Assets/Scenes/CombatDemo.unity from scratch: camera rig (Cinemachine + impulse), 2D light, dungeon background,
// Player (all combat components + FX layers), Dark Knight, managers, card systems and the whole pixel UI.
// Run "1. Import Art" and "2. Create Card Data" first (or "Build Everything").
public static class CombatDemoSceneBuilder
{
    public const string ScenePath = "Assets/Scenes/CombatDemo.unity";
    private const string PlayerControllerPath = "Assets/Animations/Player/Player.controller";
    private const string DarkKnightPrefabPath = "Assets/Prefab/Enemy/DarkKnight.prefab";
    private const string InputActionsPath = "Assets/Settings/InputSystem_Actions.inputactions";
    private const string PlayerIdlePath = "Assets/GameAssets/Knight 2D Pixel Art/Knight 2D Pixel Art/Sprites/with_outline/IDLE.png";
    private const string SampleScenePath = "Assets/Scenes/SampleScene.unity";   // developer-tuned SlowMotionController
    private const string BackgroundFolder = "Assets/GameAssets/Background";

    // World: 1 art px = 0.09 units (PPU 100 x scale 9). Floor line at 65% of the screen height (mockup).
    private const float WorldScale = 9f;
    private const float ArtPixel = 0.09f;
    private const float FloorY = -1.53f;
    private const float PlayerFeetBelowCenter = 19f * ArtPixel;   // player sprites: pivot center, feet 19 px lower
    private const int BackgroundFloorRow = 96;                     // bg_dungeon: floor line, counted from the top (272 x 140 since 09/11)
    private const float PlayerHomeX = -5.4f;
    private const float EnemyHomeX = 5.45f;         // developer 10/10 (CombatStage tuned in the scene)
    private const float PlayerAttackX = 2.25f;      // developer 10/10

    // Demo tuning (developer 09/10). Set on the scene objects, the prefabs keep their own values.
    private const float DarkKnightMaxHP = 300f;   // DarkKnight.prefab: 500
    private const float ChargeTolerance = 0.5f;   // hold time allowed after the charge bar is full (same as SampleScene)

    private static int missingFields;

    [MenuItem("Tools/Project D/Rebuild Combat Demo Scene (from zero)", priority = 50)]
    public static void BuildMenu()
    {
        if (!EditorUtility.DisplayDialog("Project D - Rebuild Combat Demo Scene",
                "CombatDemo.unity is built again from zero: what you changed by hand in the scene is lost.\n" +
                "To only add what is new, use Tools > Project D > Setup Everything.", "Rebuild", "Cancel")) return;
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        BuildLog.Begin("3. Build Combat Demo Scene");
        string report = "";
        try
        {
            report = Build();
        }
        finally
        {
            BuildLog.Add(report);
            BuildLog.End();
        }
        EditorUtility.DisplayDialog("Project D - Combat Demo", report, "OK");
    }

    [MenuItem("Tools/Project D/Advanced/Build Everything (1 + 2 + 3, rebuilds the scene)", priority = 120)]
    public static void BuildEverything()
    {
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;

        BuildLog.Begin("Build Everything");
        string summary = "";
        try
        {
            ArtImportTool.Import(out string artReport);
            BuildLog.Add($"ART: {artReport}");
            string cardReport = CardDataTool.CreateAll();
            BuildLog.Add($"CARDS: {cardReport}");
            string sceneReport = Build();
            BuildLog.Add($"SCENE: {sceneReport}");
            summary = $"ART\n{artReport}\n\nCARDS\n{cardReport}\nSCENE\n{sceneReport}";
        }
        catch (System.Exception exception)
        {
            Debug.LogException(exception);
            summary = $"FAILED: {exception.Message}\nSee Logs/ProjectD_Build.log";
        }
        finally
        {
            BuildLog.End();
        }
        EditorUtility.DisplayDialog("Project D - Build Everything", summary, "OK");
    }

    public static string Build()
    {
        missingFields = 0;
        if (AssetDatabase.LoadAssetAtPath<CardDatabaseSO>(CardDataTool.DatabasePath) == null
            || AssetDatabase.LoadAssetAtPath<CombatUISkinSO>(CardDataTool.SkinPath) == null)
            return "Run '2. Create Card Data + UI Skin' first.";

        // Load the ScriptableObjects AFTER NewScene: NewScene unloads unused assets, and a ScriptableObject
        // loaded before it turns into a destroyed object (== null) -> its references were saved as None.
        Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        CardDatabaseSO database = AssetDatabase.LoadAssetAtPath<CardDatabaseSO>(CardDataTool.DatabasePath);
        CombatUISkinSO skin = AssetDatabase.LoadAssetAtPath<CombatUISkinSO>(CardDataTool.SkinPath);
        if (database == null || skin == null) return "Card Database / UI Skin could not be loaded (see Console).";

        BuildCamera();
        BuildLight();
        BuildBackground(out SpriteRenderer enemyTint, out SpriteRenderer vignette);

        PlayerController player = BuildPlayer();
        GameObject enemy = BuildEnemy();
        if (player == null || enemy == null) return "Player or Dark Knight could not be built (see Console).";

        // Managers
        GameObject managerObject = new GameObject("GameManager");
        GameStateManager gameStateManager = managerObject.AddComponent<GameStateManager>();
        EnemyTurnManager enemyTurnManager = managerObject.GetComponent<EnemyTurnManager>();
        if (enemyTurnManager == null) enemyTurnManager = managerObject.AddComponent<EnemyTurnManager>();
        SetRef(gameStateManager, "enemyTurnManager", enemyTurnManager);
        SetRef(gameStateManager, "playerController", player);
        SetRef(enemyTurnManager, "playerController", player);
        SlowMotionController slowMotion = new GameObject("SlowMotion").AddComponent<SlowMotionController>();

        GameObject stageObject = new GameObject("CombatStage");
        CombatStage stage = stageObject.AddComponent<CombatStage>();
        SetRef(stage, "player", player);
        SetRef(stage, "enemy", enemy.transform);
        SetRef(stage, "enemyTurnManager", enemyTurnManager);
        SetFloat(stage, "playerHomeX", PlayerHomeX);
        SetFloat(stage, "enemyHomeX", EnemyHomeX);
        // Measured from the sprites: player strikes reach 22-56 px, Dark Knight strikes 36-77 px (1 px = 0.09 units).
        SetFloat(stage, "playerAttackX", PlayerAttackX);
        SetFloat(stage, "enemyAttackX", -1.0f);
        ArenaMood mood = stageObject.AddComponent<ArenaMood>();
        mood.Setup(enemyTint, vignette);

        GameObject cardsObject = new GameObject("Cards");
        DeckSystem deck = cardsObject.AddComponent<DeckSystem>();
        SetRef(deck, "database", database);
        ChainSystem chain = cardsObject.AddComponent<ChainSystem>();
        SetRef(chain, "deck", deck);
        SetRef(chain, "momentum", player.GetComponent<MomentumSystem>());
        ChainExecutor executor = cardsObject.AddComponent<ChainExecutor>();
        SetRef(executor, "player", player);
        SetRef(executor, "enemyTurnManager", enemyTurnManager);
        SetRef(executor, "stage", stage);
        SetRef(executor, "slowMotion", slowMotion);
        PlayerTurnController turn = cardsObject.AddComponent<PlayerTurnController>();
        SetRef(turn, "deck", deck);
        SetRef(turn, "chain", chain);
        SetRef(turn, "executor", executor);
        SetRef(turn, "player", player);

        BuildCanvas(skin, turn);
        BuildEventSystem();
        ValidateScene(scene, deck, skin);
        CopySlowMotionTuning(slowMotion);
        Debug.Log("[Combat Demo] " + TempSfxSetupTool.SetupScene());   // CanvasInAllScene + temporary player SFX
        Debug.Log("[Combat Demo] " + StageSetupTool.SetupOpenScene());   // Stage1 fights (when the asset exists)

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene, ScenePath);
        AddToBuildSettings(ScenePath);

        string warning = missingFields > 0 ? $"\n{missingFields} field(s) not found - see Console." : "";
        return $"Saved {ScenePath} (added to Build Settings).\nPress Play. Game view: 1920x1080 or any 16:9.{warning}";
    }

    // ---------- World ----------

    private static void BuildCamera()
    {
        GameObject cameraObject = new GameObject("Main Camera", typeof(Camera), typeof(AudioListener), typeof(CinemachineBrain));
        cameraObject.tag = "MainCamera";
        cameraObject.transform.position = new Vector3(0f, 0f, -10f);
        Camera camera = cameraObject.GetComponent<Camera>();
        camera.orthographic = true;
        camera.orthographicSize = 5f;
        camera.clearFlags = CameraClearFlags.SolidColor;
        camera.backgroundColor = CombatUISkinSO.Hex(0x131313);
        cameraObject.GetComponent<CinemachineBrain>().IgnoreTimeScale = true;

        GameObject virtualCamera = new GameObject("CinemachineCamera", typeof(CinemachineCamera), typeof(CinemachineImpulseListener));
        virtualCamera.transform.position = new Vector3(0f, 0f, -10f);
        CinemachineCamera cinemachineCamera = virtualCamera.GetComponent<CinemachineCamera>();
        LensSettings lens = cinemachineCamera.Lens;
        lens.OrthographicSize = 5f;
        lens.NearClipPlane = 0.3f;
        lens.FarClipPlane = 100f;
        cinemachineCamera.Lens = lens;
    }

    private static void BuildLight()
    {
        GameObject lightObject = new GameObject("Global Light 2D");
        Light2D light = lightObject.AddComponent<Light2D>();
        light.lightType = Light2D.LightType.Global;
        light.intensity = 1f;
        light.color = Color.white;
    }

    private static void BuildBackground(out SpriteRenderer enemyTint, out SpriteRenderer vignette)
    {
        enemyTint = null;
        vignette = null;

        Sprite background = LoadSprite($"{BackgroundFolder}/bg_dungeon.png");
        if (background == null)
        {
            Debug.LogWarning("[Combat Demo] bg_dungeon.png not found: no background.");
            return;
        }

        // Floor row of the background on FloorY.
        float centerY = FloorY + (BackgroundFloorRow - background.rect.height * 0.5f) * ArtPixel;
        Vector3 center = new Vector3(0f, centerY, 0f);
        GameObject root = new GameObject("Arena");
        CreateSprite("Background", root.transform, background, center, -100);

        Sprite tint = LoadSprite($"{BackgroundFolder}/bg_enemy_tint.png");
        if (tint != null)
        {
            enemyTint = CreateSprite("EnemyTurnTint", root.transform, tint, center, -99);
            enemyTint.color = new Color(1f, 1f, 1f, 0f);
        }

        Sprite edges = LoadSprite($"{BackgroundFolder}/bg_vignette.png");
        if (edges != null) vignette = CreateSprite("Vignette", root.transform, edges, center, 40);

        // Torches: positions (art px from the top-left of the background) listed in the art manifest.
        Sprite[] flames = ArtImportTool.LoadStripSprites($"{BackgroundFolder}/torch_flame.png");
        if (flames.Length == 0) return;
        foreach (Vector2 torch in LoadTorchPositions())
        {
            Vector3 position = center + new Vector3((torch.x - background.rect.width * 0.5f) * ArtPixel,
                                                    (background.rect.height * 0.5f - torch.y) * ArtPixel, 0f);
            SpriteRenderer flame = CreateSprite("TorchFlame", root.transform, flames[0], position, -95);
            flame.gameObject.AddComponent<SpriteFlipbook>().SetFrames(flames, 8f);
        }
    }

    private static IEnumerable<Vector2> LoadTorchPositions()
    {
        TextAsset manifest = AssetDatabase.LoadAssetAtPath<TextAsset>(ArtImportTool.ManifestPath);
        if (manifest == null) yield break;
        SceneLayout layout = JsonUtility.FromJson<SceneLayout>(manifest.text);
        if (layout?.torches == null) yield break;
        for (int i = 0; i + 1 < layout.torches.Length; i += 2) yield return new Vector2(layout.torches[i], layout.torches[i + 1]);
    }

    [System.Serializable]
    private class SceneLayout
    {
        public float[] torches = new float[0];   // x0, y0, x1, y1 ... (torch_flame pivot, art px from the top-left)
    }

    private static PlayerController BuildPlayer()
    {
        RuntimeAnimatorController controller = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(PlayerControllerPath);
        Sprite idle = ArtImportTool.LoadStripSprites(PlayerIdlePath).FirstOrDefault();
        if (controller == null) Debug.LogError($"[Combat Demo] Missing {PlayerControllerPath}");

        GameObject playerObject = new GameObject("Player");
        playerObject.transform.position = new Vector3(PlayerHomeX, FloorY + PlayerFeetBelowCenter, 0f);
        playerObject.transform.localScale = Vector3.one * WorldScale;

        SpriteRenderer spriteRenderer = playerObject.AddComponent<SpriteRenderer>();
        spriteRenderer.sprite = idle;
        spriteRenderer.sortingOrder = 10;
        Animator animator = playerObject.AddComponent<Animator>();
        animator.runtimeAnimatorController = controller;

        // FX layers animated by the card clips (behind / in front of the knight).
        CreateChildSprite(playerObject.transform, "FX_Back", 9);
        CreateChildSprite(playerObject.transform, "FX_Front", 11);

        Health health = playerObject.AddComponent<Health>();
        SetFloat(health, "maxHP", 100f);
        PlayerController player = playerObject.AddComponent<PlayerController>();   // RequireComponent adds the rest
        PlayerCombatModifiers modifiers = playerObject.AddComponent<PlayerCombatModifiers>();
        MomentumSystem momentum = playerObject.AddComponent<MomentumSystem>();
        SetRef(player, "playerCombatModifiers", modifiers);
        SetRef(player, "momentumSystem", momentum);
        SetRef(momentum, "playerController", player);

        PlayerDeflectInput deflectInput = playerObject.GetComponent<PlayerDeflectInput>();
        SetRef(deflectInput, "deflectAction", FindAction("Deflect"));
        SetRef(deflectInput, "playerController", player);
        // "Trung bình" preset (PROJECT_CONTEXT §2), charge tolerance from SampleScene.
        SetFloat(deflectInput, "baseTapWindow", 0.28f);
        SetFloat(deflectInput, "minTapWindow", MenuSetupTool.MinTapWindow);       // 22/10: harsher spam penalty
        SetFloat(deflectInput, "spamResetTime", 0.45f);
        SetFloat(deflectInput, "chargeTime", 0.35f);
        SetFloat(deflectInput, "chargeTolerance", ChargeTolerance);
        SetFloat(deflectInput, "chargedWindow", 0.2f);

        // 18/10: easier QTE (the Counter only opens on a full Posture bar), same values as tool 10.
        PlayerCounterSystem counterSystem = playerObject.GetComponent<PlayerCounterSystem>();
        SetFloat(counterSystem, "approachDuration", PostureSetupTool.CounterApproach);
        SetFloat(counterSystem, "successWindow", PostureSetupTool.CounterSuccessWindow);
        SetFloat(counterSystem, "earlyTolerance", PostureSetupTool.CounterEarlyTolerance);

        PlayerCounterInput counterInput = playerObject.GetComponent<PlayerCounterInput>();
        SetRef(counterInput, "counterAction", FindAction("Counter"));
        SetRef(counterInput, "playerController", player);

        PlayerAnimationController animationController = playerObject.GetComponent<PlayerAnimationController>();
        SetRef(animationController, "animator", animator);
        SetRef(animationController, "playerController", player);

        ChargeBar chargeBar = playerObject.AddComponent<ChargeBar>();
        SetRef(chargeBar, "deflectInput", deflectInput);
        SetVector3(chargeBar, "offset", new Vector3(0f, 2.4f, 0f));
        return player;
    }

    private static GameObject BuildEnemy()
    {
        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(DarkKnightPrefabPath);
        if (prefab == null)
        {
            Debug.LogError($"[Combat Demo] Missing {DarkKnightPrefabPath}");
            return null;
        }

        GameObject enemy = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
        enemy.name = "DarkKnight";   // EnemyAttackController builds state names from it (Idle_DarkKnight...)
        enemy.transform.position = new Vector3(EnemyHomeX, FloorY, 0f);
        enemy.transform.localScale = Vector3.one * WorldScale;
        SpriteRenderer spriteRenderer = enemy.GetComponent<SpriteRenderer>();
        if (spriteRenderer != null) spriteRenderer.sortingOrder = 5;
        Health health = enemy.GetComponent<Health>();
        if (health != null) SetFloat(health, "maxHP", DarkKnightMaxHP);   // prefab override in this scene only
        EnemyPosture posture = enemy.GetComponent<EnemyPosture>();
        if (posture == null) posture = enemy.AddComponent<EnemyPosture>();
        posture.EditorSetMax(PostureSetupTool.MaxPostureFor(enemy.name));
        return enemy;
    }

    // ---------- UI ----------

    private static void BuildCanvas(CombatUISkinSO skin, PlayerTurnController turn)
    {
        GameObject canvasObject = new GameObject("CombatCanvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        canvasObject.layer = LayerMask.NameToLayer("UI");
        Canvas canvas = canvasObject.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        CanvasScaler scaler = canvasObject.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
        scaler.matchWidthOrHeight = 0.5f;
        scaler.referencePixelsPerUnit = 100f;
        Transform root = canvasObject.transform;

        // Sibling order = draw order (later = on top).
        RectTransform hud = Stretched("HUD", root);
        ChainBarView chainBar = CreateView<ChainBarView>("ChainBar", root);
        CounterQTEView qte = CreateView<CounterQTEView>("CounterQTE", root);
        ChainExpandedView chainExpanded = CreateView<ChainExpandedView>("ChainExpanded", root);
        HandView hand = CreateView<HandView>("HandPanel", root);
        RectTransform deflectPanel = CreateRect("DeflectPanel", root);
        FloatingTextSpawner floating = CreateView<FloatingTextSpawner>("FloatingTexts", root);
        MomentumGainFxView momentumFx = CreateView<MomentumGainFxView>("MomentumGainFx", root);   // "+N ★" flying into the flask
        CardDetailView details = CreateView<CardDetailView>("CardDetail", root);
        PauseMenuView pause = CreateView<PauseMenuView>("PauseMenu", root);
        ResultView result = CreateView<ResultView>("Result", root);

        // HUD: player (top-left)
        MomentumOrbView orb = CreateView<MomentumOrbView>("MomentumOrb", hud);
        // Layout from the developer's edit (09/10): smaller flask (3 units per art px = 54) with the number under it,
        // HP bar right next to it; the Momentum number and the HP value share one line.
        orb.BuildDefaultLayout(skin, 3);
        UIFactory.Place((RectTransform)orb.transform, UIFactory.TopLeft, new Vector2(30f, -12f), ((RectTransform)orb.transform).sizeDelta);

        PixelHealthBarView playerBar = CreateView<PixelHealthBarView>("PlayerHealth", hud);
        playerBar.BuildDefaultLayout(skin, PixelHealthBarView.TargetSource.Player, "", false);
        UIFactory.Place((RectTransform)playerBar.transform, UIFactory.TopLeft, new Vector2(102f, -24f), ((RectTransform)playerBar.transform).sizeDelta);
        if (skin.iconEnemyShield != null) ShieldSetupTool.AddPlayerView(playerBar, skin);   // 27/10 player Shield

        StatusEffectsView status = CreateView<StatusEffectsView>("StatusEffects", hud);
        status.BuildDefaultLayout(skin);
        UIFactory.Place((RectTransform)status.transform, UIFactory.TopLeft, new Vector2(102f, -116f), ((RectTransform)status.transform).sizeDelta);

        // HUD: middle (floor progress hidden in the Enemy turn) + turn icons
        StageProgressView progress = CreateView<StageProgressView>("FloorProgress", hud);
        progress.BuildDefaultLayout(skin);
        UIFactory.Place((RectTransform)progress.transform, UIFactory.Top, new Vector2(0f, -18f), ((RectTransform)progress.transform).sizeDelta);
        progress.gameObject.AddComponent<ContextPanel>().Configure(true, false, true, true, new Vector2(0f, 160f));   // shown in the Enemy turn too (22/10)

        TurnIndicatorView turnIndicator = CreateView<TurnIndicatorView>("TurnIndicator", hud);
        turnIndicator.BuildDefaultLayout(skin);
        UIFactory.Place((RectTransform)turnIndicator.transform, UIFactory.Top, new Vector2(0f, -98f), ((RectTransform)turnIndicator.transform).sizeDelta);

        // HUD: enemy (top-right) + pause
        PixelHealthBarView enemyBar = CreateView<PixelHealthBarView>("EnemyHealth", hud);
        enemyBar.BuildDefaultLayout(skin, PixelHealthBarView.TargetSource.Enemy, "CURSED KNIGHT", true);
        UIFactory.Place((RectTransform)enemyBar.transform, UIFactory.TopRight, new Vector2(-128f, -27f), ((RectTransform)enemyBar.transform).sizeDelta);
        // Posture bar right under it (18/10); its sprites come from tool 10 (art_manifest_posture.json).
        if (skin.postureFrame != null) PostureSetupTool.AddBar(enemyBar, skin);
        else Debug.LogWarning("[Combat Demo] No posture sprites in the UI skin: run Tools > Project D > 10 to add the Posture bar.");
        // Enemy shield look (Gate Warden, 18/10); sprites from tool 12 (art_manifest_shield.json).
        if (skin.iconEnemyShield != null) ShieldSetupTool.AddView(enemyBar, skin);

        Button pauseButton = UIFactory.CreateButton("PauseButton", hud, skin, skin.btnStone, skin.btnStonePressed, null, 0f, skin.text, out _);
        UIFactory.Place((RectTransform)pauseButton.transform, UIFactory.TopRight, new Vector2(-28f, -24f), new Vector2(72f, 72f));
        Image pauseIcon = UIFactory.CreateImage("Icon", pauseButton.transform, skin.iconPause);
        UIFactory.Place(pauseIcon.rectTransform, UIFactory.Center, Vector2.zero, UIFactory.ArtSize(skin, skin.iconPause, new Vector2(12, 12)));

        // TOTAL DAMAGE: under the pause button, behind the enemy (position, sizes, bounce: developer 10/10).
        TotalDamageView totalDamage = CreateView<TotalDamageView>("TotalDamage", hud);
        totalDamage.BuildDefaultLayout(skin);
        UIFactory.Place((RectTransform)totalDamage.transform, UIFactory.TopRight, new Vector2(-71f, -177f), ((RectTransform)totalDamage.transform).sizeDelta);

        // Chain (compact bar under the fighters + expanded sword path)
        chainExpanded.BuildDefaultLayout(skin, turn, enemyBar);
        chainBar.BuildDefaultLayout(skin, turn, chainExpanded);
        // 272 -> 300 (10/10): the hand panel is 16 higher and its hand-size tab needs ~2.5 art px below the slot costs.
        // Developer's scene edit (10/10): y 293.88, size 709.18 x 82.12 (the chips keep their own positions).
        UIFactory.Place((RectTransform)chainBar.transform, UIFactory.Bottom, new Vector2(0f, 293.88f), new Vector2(709.1787f, 82.1154f));
        chainBar.gameObject.AddComponent<ContextPanel>().Configure(true, false, false, false, new Vector2(0f, -140f));

        // Counter QTE (existing view): between the fighters, above their heads.
        RectTransform qteRect = (RectTransform)qte.transform;
        UIFactory.Place(qteRect, UIFactory.Center, new Vector2(0f, 230f), new Vector2(300f, 300f));
        qteRect.pivot = new Vector2(0.5f, 0.5f);
        // Its "COUNTER!" label is created with the TMP default font: use the pixel font like every other text.
        foreach (TMPro.TMP_Text label in qte.GetComponentsInChildren<TMPro.TMP_Text>(true))
        {
            if (skin.font == null) break;
            label.font = skin.font;
            label.fontStyle = TMPro.FontStyles.Normal;
            label.fontSize = skin.fontLarge;   // whole font pixels
        }

        // Hand panel (zone A)
        details.BuildDefaultLayout(skin, turn);
        hand.BuildDefaultLayout(skin, turn, details, chainExpanded);
        hand.SetChainTarget(chainBar.ChipsCenter);
        hand.gameObject.AddComponent<ContextPanel>().Configure(true, true, false, false, new Vector2(0f, -300f));

        BuildDeflectPanel(skin, deflectPanel);

        floating.BuildDefaultLayout(skin);
        momentumFx.BuildDefaultLayout(skin);
        pause.BuildDefaultLayout(skin, turn, pauseButton, AssetDatabase.LoadAssetAtPath<AudioClip>(SettingsPanelTool.ClickClipPath));
        result.BuildDefaultLayout(skin);
    }

    // DEFLECT disc (Enemy turn): on-screen button that presses F (same input as the keyboard).
    private static void BuildDeflectPanel(CombatUISkinSO skin, RectTransform panel)
    {
        UIFactory.Place(panel, UIFactory.BottomRight, new Vector2(-60f, 56f), new Vector2(300f, 320f));

        Image disc = UIFactory.CreateImage("DeflectButton", panel, skin.deflectDisc, skin.deflectDisc != null ? Color.white : skin.defense, true);
        UIFactory.Place(disc.rectTransform, UIFactory.Top, Vector2.zero, UIFactory.ArtSize(skin, skin.deflectDisc, new Vector2(56, 56)));
        disc.rectTransform.pivot = new Vector2(0.5f, 0.5f);
        disc.rectTransform.anchoredPosition = new Vector2(0f, -disc.rectTransform.sizeDelta.y * 0.5f);

        Image icon = UIFactory.CreateImage("Icon", disc.transform, skin.deflectIcon);
        UIFactory.Place(icon.rectTransform, UIFactory.Center, Vector2.zero, UIFactory.ArtSize(skin, skin.deflectIcon, new Vector2(20, 20)));

        OnScreenButton onScreen = disc.gameObject.AddComponent<OnScreenButton>();
        onScreen.controlPath = "<Keyboard>/f";
        disc.gameObject.AddComponent<DeflectButtonFeedback>();

        TMPro.TextMeshProUGUI hint = UIFactory.CreateText("Hint", panel, skin, "TAP = DEFLECT  ·  HOLD = CHARGE", skin.fontSmall, skin.textDim);
        UIFactory.Place(hint.rectTransform, UIFactory.BottomRight, Vector2.zero, new Vector2(420f, 32f));
        hint.alignment = TMPro.TextAlignmentOptions.Right;

        panel.gameObject.AddComponent<CanvasGroup>();
        panel.gameObject.AddComponent<ContextPanel>().Configure(false, false, true, false, new Vector2(420f, 0f));
    }

    private static void BuildEventSystem()
    {
        GameObject eventSystem = new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));
        eventSystem.GetComponent<InputSystemUIInputModule>().AssignDefaultActions();
    }

    // ---------- Helpers ----------

    private static T CreateView<T>(string name, Transform parent) where T : Component
    {
        RectTransform rect = CreateRect(name, parent);
        return rect.gameObject.AddComponent<T>();
    }

    private static RectTransform CreateRect(string name, Transform parent)
    {
        GameObject go = new GameObject(name, typeof(RectTransform));
        go.layer = LayerMask.NameToLayer("UI");
        go.transform.SetParent(parent, false);
        return (RectTransform)go.transform;
    }

    private static RectTransform Stretched(string name, Transform parent)
    {
        RectTransform rect = CreateRect(name, parent);
        UIFactory.Stretch(rect);
        return rect;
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

    private static void CreateChildSprite(Transform parent, string name, int order)
    {
        GameObject go = new GameObject(name);
        go.transform.SetParent(parent, false);
        SpriteRenderer renderer = go.AddComponent<SpriteRenderer>();
        renderer.sortingOrder = order;
    }

    private static Sprite LoadSprite(string path) => ArtImportTool.LoadStripSprites(path).FirstOrDefault();

    private static InputActionReference FindAction(string actionName)
    {
        foreach (Object asset in AssetDatabase.LoadAllAssetsAtPath(InputActionsPath))
        {
            if (asset is InputActionReference reference && reference.action != null && reference.action.name == actionName
                && reference.action.actionMap != null && reference.action.actionMap.name == "Player")
                return reference;
        }
        Debug.LogError($"[Combat Demo] Input action Player/{actionName} not found in {InputActionsPath}");
        return null;
    }

    private static SerializedProperty Find(Object target, string field, out SerializedObject serialized)
    {
        serialized = new SerializedObject(target);
        SerializedProperty property = serialized.FindProperty(field);
        if (property == null)
        {
            missingFields++;
            Debug.LogError($"[Combat Demo] {target.GetType().Name} has no serialized field '{field}'", target);
        }
        return property;
    }

    private static void SetRef(Object target, string field, Object value)
    {
        SerializedProperty property = Find(target, field, out SerializedObject serialized);
        if (property == null) return;
        property.objectReferenceValue = value;
        serialized.ApplyModifiedPropertiesWithoutUndo();
    }

    private static void SetFloat(Object target, string field, float value)
    {
        SerializedProperty property = Find(target, field, out SerializedObject serialized);
        if (property == null) return;
        property.floatValue = value;
        serialized.ApplyModifiedPropertiesWithoutUndo();
    }

    private static void SetVector3(Object target, string field, Vector3 value)
    {
        SerializedProperty property = Find(target, field, out SerializedObject serialized);
        if (property == null) return;
        property.vector3Value = value;
        serialized.ApplyModifiedPropertiesWithoutUndo();
    }

    // Catches references that did not survive the build (they would otherwise only show up as errors in Play).
    // Hitstop / slow motion / shake values the developer tuned in SampleScene (the demo would otherwise use the
    // script defaults). Read from a preview scene: nothing changes in the Hierarchy.
    private static void CopySlowMotionTuning(SlowMotionController target)
    {
        if (AssetDatabase.LoadAssetAtPath<SceneAsset>(SampleScenePath) == null)
        {
            Debug.LogWarning($"[Combat Demo] {SampleScenePath} not found: SlowMotionController keeps its default values.");
            return;
        }

        Scene sample = EditorSceneManager.OpenPreviewScene(SampleScenePath);
        try
        {
            SlowMotionController source = sample.GetRootGameObjects()
                .SelectMany(root => root.GetComponentsInChildren<SlowMotionController>(true))
                .FirstOrDefault();
            if (source == null)
            {
                Debug.LogWarning("[Combat Demo] SampleScene has no SlowMotionController: default values kept.");
                return;
            }

            SerializedObject from = new SerializedObject(source);
            SerializedObject to = new SerializedObject(target);
            SerializedProperty property = from.GetIterator();
            bool enterChildren = true;
            while (property.NextVisible(enterChildren))
            {
                enterChildren = false;
                if (property.propertyPath != "m_Script") to.CopyFromSerializedProperty(property);
            }
            to.ApplyModifiedPropertiesWithoutUndo();
            BuildLog.Add("SlowMotionController: values copied from SampleScene.");
        }
        finally
        {
            EditorSceneManager.ClosePreviewScene(sample);
        }
    }

    private static void ValidateScene(Scene scene, DeckSystem deck, CombatUISkinSO skin)
    {
        if (deck.Database == null)
        {
            missingFields++;
            Debug.LogError("[Combat Demo] DeckSystem has no CardDatabaseSO after the build.");
        }

        if (skin.font == null) return;
        int wrongFont = scene.GetRootGameObjects()
            .SelectMany(root => root.GetComponentsInChildren<TMPro.TextMeshProUGUI>(true))
            .Count(text => text.font != skin.font);
        if (wrongFont > 0) Debug.LogWarning($"[Combat Demo] {wrongFont} text(s) do not use the UI Skin font ({skin.font.name}).");
    }

    private static void AddToBuildSettings(string path)
    {
        List<EditorBuildSettingsScene> scenes = EditorBuildSettings.scenes.ToList();
        if (scenes.Any(scene => scene.path == path)) return;
        scenes.Add(new EditorBuildSettingsScene(path, true));
        EditorBuildSettings.scenes = scenes.ToArray();
    }
}
