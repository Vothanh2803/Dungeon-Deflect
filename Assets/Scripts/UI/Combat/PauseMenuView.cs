using DG.Tweening;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

// Pause (C6): RESUME / SETTINGS / RESTART / MENU (main menu, or quit without one) over an 85% black screen. SETTINGS opens SettingsPanelView
// (music / SFX volume); Esc closes the settings first, then the pause menu.
// 05/11 (developer): any time except while an enemy combo (or the Counter QTE) plays, and not on the result screen.
// The menu freezes the game (SlowMotionController.SetGameFrozen) and unfreezes it on RESUME - unless the game was
// already frozen (tutorial hint, upgrade pick). The pause button gets its own sorting so the always-open chain view
// (its dim covers the arena and the HUD) can't swallow the click. Esc toggles it too.
[RequireComponent(typeof(CanvasGroup))]
public class PauseMenuView : MonoBehaviour
{
    [SerializeField] private PlayerTurnController turn;

    [Header("Parts (Build Default Layout fills these)")]
    [SerializeField] private Button pauseButton;
    [SerializeField] private Button resumeButton;
    [SerializeField] private Button settingsButton;
    [SerializeField] private Button restartButton;
    [SerializeField] private Button quitButton;
    [SerializeField] private SettingsPanelView settingsPanel;

    private CanvasGroup group;
    private bool isOpen;
    private bool frozeGame;   // this menu froze the game (so RESUME unfreezes it)
    private EnemyTurnManager enemyTurns;
    private PlayerController player;

    public void SetPauseButton(Button button) => pauseButton = button;

    private void Awake()
    {
        group = GetComponent<CanvasGroup>();
        SetVisible(false, true);
    }

    private void Start()
    {
        if (turn == null) turn = FindAnyObjectByType<PlayerTurnController>();
        enemyTurns = FindAnyObjectByType<EnemyTurnManager>();
        player = FindAnyObjectByType<PlayerController>();
        if (pauseButton != null)
        {
            pauseButton.onClick.AddListener(Open);
            LiftOverHud(pauseButton.gameObject, 5);
        }
        LiftOverHud(gameObject, 10);   // 05/11: the menu over everything of the combat canvas (buff pick included)
        resumeButton.onClick.AddListener(Close);
        restartButton.onClick.AddListener(() => { Unfreeze(); CombatSceneUtility.Restart(); });
        quitButton.onClick.AddListener(() => { Unfreeze(); CombatSceneUtility.BackToMenu(); });
        if (settingsPanel != null) settingsButton.onClick.AddListener(settingsPanel.Open);
        else settingsButton.interactable = false;   // no settings panel in this scene (tool 6 adds it)
        if (turn != null) turn.PlanningEnded += Close;

        // 09/12 (developer): the main menu's button press sound on the pause button, this menu and its settings panel.
        HandView hand = FindAnyObjectByType<HandView>();
        AudioClip click = hand != null && hand.Skin != null ? hand.Skin.uiButtonSound : null;
        if (click != null && GetComponent<MenuClickSounds>() == null)
            gameObject.AddComponent<MenuClickSounds>().Setup(click, new[]
            {
                transform, pauseButton != null ? pauseButton.transform : null, settingsPanel != null ? settingsPanel.transform : null,
            });
    }

    private void OnDestroy()
    {
        if (turn != null) turn.PlanningEnded -= Close;
        Unfreeze();
    }

    // Not while an enemy combo or the Counter QTE plays, nor once the fight is won / lost.
    private bool CanPause
    {
        get
        {
            GameStateManager state = GameStateManager.Instance;
            if (state != null && (state.CurrentState == GameState.Win || state.CurrentState == GameState.Lose)) return false;
            EnemyController enemy = enemyTurns != null ? enemyTurns.CurrentEnemy : null;
            if (enemy != null && enemy.EnemyAttackController != null && enemy.EnemyAttackController.IsComboRunning) return false;
            return player == null || player.PlayerCounterSystem == null || !player.PlayerCounterSystem.IsActive;
        }
    }

    // Own sorting (over the root canvas, + above): drawn and clicked above the rest of it - the pause button above the
    // chain view's dim (+5), the menu above everything, the buff pick included (+10).
    private static void LiftOverHud(GameObject target, int above)
    {
        Canvas parent = target.transform.parent != null ? target.transform.parent.GetComponentInParent<Canvas>() : null;
        Canvas canvas = target.GetComponent<Canvas>();
        if (canvas == null) canvas = target.AddComponent<Canvas>();
        canvas.overrideSorting = true;
        canvas.sortingOrder = (parent != null ? parent.rootCanvas.sortingOrder : 0) + above;
        if (target.GetComponent<GraphicRaycaster>() == null) target.AddComponent<GraphicRaycaster>();
    }

    private void Unfreeze()
    {
        if (!frozeGame) return;
        frozeGame = false;
        SlowMotionController.SetGameFrozen(false);
    }

    private void Update()
    {
        if (pauseButton != null) pauseButton.interactable = CanPause || isOpen;

        if (Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame)
        {
            if (isOpen && settingsPanel != null && settingsPanel.IsOpen) settingsPanel.Close();
            else if (isOpen) Close();
            else Open();
        }
    }

    public void Open()
    {
        if (isOpen) return;
        if (!CanPause)
        {
            FloatingTextSpawner.Toast("Can't pause during the enemy's attack");
            return;
        }

        isOpen = true;
        SlowMotionController slowMotion = FindAnyObjectByType<SlowMotionController>();
        bool wasFrozen = slowMotion != null ? slowMotion.IsFrozen : Mathf.Approximately(Time.timeScale, 0f);
        if (!wasFrozen)
        {
            SlowMotionController.SetGameFrozen(true);
            frozeGame = true;
        }
        SetVisible(true, false);
    }

    public void Close()
    {
        if (!isOpen) return;
        isOpen = false;
        if (settingsPanel != null) settingsPanel.Close();
        Unfreeze();
        SetVisible(false, false);
    }

    private void SetVisible(bool visible, bool instant)
    {
        if (group == null) group = GetComponent<CanvasGroup>();
        group.blocksRaycasts = visible;
        group.interactable = visible;
        group.DOKill();
        if (instant) group.alpha = visible ? 1f : 0f;
        else group.DOFade(visible ? 1f : 0f, 0.12f).SetUpdate(true).SetLink(gameObject);
    }

    // ---------- Default layout ----------

    public void BuildDefaultLayout(CombatUISkinSO skin, PlayerTurnController turnController, Button hudPauseButton, AudioClip clickClip)
    {
        turn = turnController;
        pauseButton = hudPauseButton;
        UIFactory.DestroyChildren(transform);
        UIFactory.Stretch((RectTransform)transform);

        Image background = UIFactory.CreateImage("Background", transform, null, new Color(0f, 0f, 0f, 0.85f), true);
        UIFactory.Stretch(background.rectTransform);

        Image skull = UIFactory.CreateImage("Skull", transform, skin.iconSkullDim, new Color(1f, 1f, 1f, 0.25f));
        UIFactory.Place(skull.rectTransform, UIFactory.Center, new Vector2(0f, 300f), UIFactory.ArtSize(skin, skin.iconSkullDim, new Vector2(12, 12)) * 2f);

        TextMeshProUGUI title = UIFactory.CreateText("Title", transform, skin, "PAUSED", skin.fontHuge, skin.text);
        UIFactory.Place(title.rectTransform, UIFactory.Center, new Vector2(0f, 180f), new Vector2(800f, 120f));

        resumeButton = CreateMenuButton(skin, "RESUME", 40f, skin.btnTorch, skin.btnTorchPressed, skin.torchLight);
        settingsButton = CreateMenuButton(skin, "SETTINGS", -70f, skin.btnStone, skin.btnStonePressed, skin.text);
        restartButton = CreateMenuButton(skin, "RESTART", -180f, skin.btnStone, skin.btnStonePressed, skin.text);
        quitButton = CreateMenuButton(skin, "MENU", -290f, skin.btnStone, skin.btnStonePressed, skin.dangerLight);
        BuildSettingsPanel(skin, clickClip);
    }

    // The SETTINGS screen as the last child (drawn over the buttons). Also used alone by tool 6 on an existing scene:
    // replaces an old "Settings" child and makes the SETTINGS label normal (it was greyed out).
    public void BuildSettingsPanel(CombatUISkinSO skin, AudioClip clickClip)
    {
        Transform old = transform.Find("Settings");
        if (old != null)
        {
            if (Application.isPlaying) Destroy(old.gameObject);
            else DestroyImmediate(old.gameObject);
        }

        RectTransform rect = UIFactory.CreateRect("Settings", transform);
        settingsPanel = rect.gameObject.AddComponent<SettingsPanelView>();
        settingsPanel.BuildDefaultLayout(skin, clickClip);

        TMP_Text settingsLabel = settingsButton != null ? settingsButton.GetComponentInChildren<TMP_Text>() : null;
        if (settingsLabel != null) settingsLabel.color = skin.text;
    }

    private Button CreateMenuButton(CombatUISkinSO skin, string text, float y, Sprite normal, Sprite pressed, Color textColor)
    {
        Button button = UIFactory.CreateButton(text, transform, skin, normal, pressed, text, skin.fontMedium, textColor, out _);
        UIFactory.Place((RectTransform)button.transform, UIFactory.Center, new Vector2(0f, y), new Vector2(420f, 88f));
        return button;
    }
}
