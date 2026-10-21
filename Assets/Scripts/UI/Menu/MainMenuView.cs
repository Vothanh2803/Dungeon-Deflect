using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

// Main menu (scene MainMenu, built by Tools > Project D > Setup Everything): PLAY / SETTINGS / QUIT over the dungeon.
//   PLAY     -> stage select (StageSelectView), BACK returns here;
//   SETTINGS -> SettingsPanelView (music / SFX volume);
//   QUIT     -> quits (stops Play mode in the Editor).
// After the tutorial's CONTINUE (StageSession.OpenStageSelectOn) the menu opens straight on the stage select.
// Esc closes the settings, then the stage select.
public class MainMenuView : MonoBehaviour
{
    [Header("Parts (Build Default Layout fills these)")]
    [SerializeField] private CanvasGroup buttonsGroup;
    [SerializeField] private Button playButton;
    [SerializeField] private Button settingsButton;
    [SerializeField] private Button quitButton;
    [SerializeField] private StageSelectView stageSelect;
    [SerializeField] private SettingsPanelView settingsPanel;

    private void Start()
    {
        playButton.onClick.AddListener(OpenStageSelect);
        quitButton.onClick.AddListener(CombatSceneUtility.Quit);
        if (settingsPanel != null) settingsButton.onClick.AddListener(settingsPanel.Open);
        else settingsButton.interactable = false;
        if (stageSelect != null) stageSelect.Closed += ShowButtons;

        if (!string.IsNullOrEmpty(StageSession.OpenStageSelectOn)) OpenStageSelect();
        else ShowButtons();
    }

    private void OnDestroy()
    {
        if (stageSelect != null) stageSelect.Closed -= ShowButtons;
    }

    private void Update()
    {
        if (Keyboard.current == null || !Keyboard.current.escapeKey.wasPressedThisFrame) return;
        if (settingsPanel != null && settingsPanel.IsOpen) settingsPanel.Close();
        else if (stageSelect != null && stageSelect.IsOpen) stageSelect.Close();
    }

    private void OpenStageSelect()
    {
        if (stageSelect == null) return;
        SetButtonsVisible(false);
        stageSelect.Open();
    }

    private void ShowButtons() => SetButtonsVisible(true);

    private void SetButtonsVisible(bool visible)
    {
        buttonsGroup.alpha = visible ? 1f : 0f;
        buttonsGroup.blocksRaycasts = visible;
        buttonsGroup.interactable = visible;
    }

    // ---------- Default layout (editor) ----------

    // Root = full-screen rect under the menu canvas. Buttons only (no title text, developer 21/10).
    public void BuildDefaultLayout(CombatUISkinSO skin, StageDataSO[] stages, string combatScene, AudioClip clickClip)
    {
        UIFactory.DestroyChildren(transform);
        UIFactory.Stretch((RectTransform)transform);

        Image dim = UIFactory.CreateImage("Dim", transform, null, new Color(0.07f, 0.07f, 0.07f, 0.35f));
        UIFactory.Stretch(dim.rectTransform);

        RectTransform buttons = UIFactory.CreateRect("Buttons", transform);
        UIFactory.Stretch(buttons);
        buttonsGroup = buttons.gameObject.AddComponent<CanvasGroup>();
        playButton = UIFactory.CreateButton("PlayButton", buttons, skin, skin.btnTorch, skin.btnTorchPressed, "PLAY", 56f, skin.torchLight, out _);   // 8 px font x 7
        UIFactory.Place((RectTransform)playButton.transform, UIFactory.Center, new Vector2(0f, 100f), new Vector2(440f, 112f));
        settingsButton = UIFactory.CreateButton("SettingsButton", buttons, skin, skin.btnStone, skin.btnStonePressed, "SETTINGS", skin.fontMedium, skin.text, out _);
        UIFactory.Place((RectTransform)settingsButton.transform, UIFactory.Center, new Vector2(0f, -40f), new Vector2(440f, 88f));
        quitButton = UIFactory.CreateButton("QuitButton", buttons, skin, skin.btnStone, skin.btnStonePressed, "QUIT", skin.fontMedium, skin.text, out _);
        UIFactory.Place((RectTransform)quitButton.transform, UIFactory.Center, new Vector2(0f, -156f), new Vector2(440f, 88f));

        RectTransform selectRect = UIFactory.CreateRect("StageSelect", transform);
        stageSelect = selectRect.gameObject.AddComponent<StageSelectView>();
        stageSelect.BuildDefaultLayout(skin, stages, combatScene);

        RectTransform settingsRect = UIFactory.CreateRect("Settings", transform);
        UIFactory.Stretch(settingsRect);
        settingsPanel = settingsRect.gameObject.AddComponent<SettingsPanelView>();
        settingsPanel.BuildDefaultLayout(skin, clickClip);
    }
}
