using DG.Tweening;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

// Pause (C6): RESUME / SETTINGS / RESTART / MENU (main menu, or quit without one) over an 85% black screen. SETTINGS opens SettingsPanelView
// (music / SFX volume); Esc closes the settings first, then the pause menu.
// Only during the Player turn while planning: the game never sets timeScale to 0, so pausing in the
// Enemy turn would let the enemy keep attacking. Esc toggles it too.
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

    public void SetPauseButton(Button button) => pauseButton = button;

    private void Awake()
    {
        group = GetComponent<CanvasGroup>();
        SetVisible(false, true);
    }

    private void Start()
    {
        if (turn == null) turn = FindAnyObjectByType<PlayerTurnController>();
        if (pauseButton != null) pauseButton.onClick.AddListener(Open);
        resumeButton.onClick.AddListener(Close);
        restartButton.onClick.AddListener(CombatSceneUtility.Restart);
        quitButton.onClick.AddListener(CombatSceneUtility.BackToMenu);
        if (settingsPanel != null) settingsButton.onClick.AddListener(settingsPanel.Open);
        else settingsButton.interactable = false;   // no settings panel in this scene (tool 6 adds it)
        if (turn != null) turn.PlanningEnded += Close;
    }

    private void OnDestroy()
    {
        if (turn != null) turn.PlanningEnded -= Close;
    }

    private void Update()
    {
        bool canPause = turn != null && turn.IsPlanning;
        if (pauseButton != null) pauseButton.interactable = canPause || isOpen;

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
        if (turn == null || !turn.IsPlanning)
        {
            FloatingTextSpawner.Toast("You can pause during your turn");
            return;
        }

        isOpen = true;
        SetVisible(true, false);
    }

    public void Close()
    {
        if (!isOpen) return;
        isOpen = false;
        if (settingsPanel != null) settingsPanel.Close();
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
