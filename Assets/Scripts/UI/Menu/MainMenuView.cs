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

    [Header("Music (Tools > Project D > Advanced > 24 fills it)")]
    [Tooltip("Main menu buttons: one of these, picked at random (then the other, and so on).")]
    [SerializeField] private SceneBGM.BGMTrack[] titleMusic = new SceneBGM.BGMTrack[0];
    [Tooltip("Stage select: played over and over while it is open.")]
    [SerializeField] private SceneBGM.BGMTrack[] stageSelectMusic = new SceneBGM.BGMTrack[0];
    [Tooltip("The button press sound (sfx_ui_button, tool 24). Empty = the card click of the settings panel.")]
    [SerializeField] private AudioClip buttonSound;

    private void Start()
    {
        playButton.onClick.AddListener(OpenStageSelect);
        quitButton.onClick.AddListener(CombatSceneUtility.Quit);
        // Web: a page can't close itself (QUIT would do nothing), so there is no QUIT button.
        if (Application.platform == RuntimePlatform.WebGLPlayer) quitButton.gameObject.SetActive(false);
        if (settingsPanel != null) settingsButton.onClick.AddListener(settingsPanel.Open);
        else settingsButton.interactable = false;
        if (stageSelect != null) stageSelect.Closed += ShowButtons;
        if (GetComponent<MenuClickSounds>() == null)
            gameObject.AddComponent<MenuClickSounds>().Setup(buttonSound != null ? buttonSound
                                                             : settingsPanel != null ? settingsPanel.ClickClip : null);

        ApplyBluePlayButton();
        FitTitleWidth();

        if (!string.IsNullOrEmpty(StageSession.OpenStageSelectOn)) OpenStageSelect();
        else ShowButtons();
    }

    private void FitTitleWidth()
    {
        Transform title = buttonsGroup != null ? buttonsGroup.transform.Find("Title") : null;
        Image image = title != null ? title.GetComponent<Image>() : null;
        if (image == null || image.sprite == null || image.sprite.rect.height <= 0f) return;
        RectTransform rect = image.rectTransform;
        float scale = rect.sizeDelta.y / image.sprite.rect.height;
        rect.sizeDelta = new Vector2(image.sprite.rect.width * scale, rect.sizeDelta.y);
    }

    private void ApplyBluePlayButton()
    {
        CombatUISkinSO skin = stageSelect != null ? stageSelect.Skin : null;
        if (skin == null || skin.btnBlue == null || playButton == null) return;
        UIFactory.SetButtonSprites(playButton, skin.btnBlue, skin.btnBluePressed);
        TMPro.TMP_Text label = playButton.GetComponentInChildren<TMPro.TMP_Text>(true);
        if (label != null) label.color = skin.buttonTextBlue;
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
        PlayMenuMusic(stageSelectMusic);
    }

    private void ShowButtons()
    {
        SetButtonsVisible(true);
        PlayMenuMusic(titleMusic);
    }

    // An empty list keeps whatever plays.
    private static void PlayMenuMusic(SceneBGM.BGMTrack[] tracks)
    {
        if (AudioManager.Instance != null && tracks != null && tracks.Length > 0) AudioManager.Instance.PlayMusic(tracks);
    }

    private void SetButtonsVisible(bool visible)
    {
        buttonsGroup.alpha = visible ? 1f : 0f;
        buttonsGroup.blocksRaycasts = visible;
        buttonsGroup.interactable = visible;
    }

    // ---------- Default layout (editor) ----------

    public void BuildDefaultLayout(CombatUISkinSO skin, StageDataSO[] stages, string combatScene, AudioClip clickClip)
    {
        UIFactory.DestroyChildren(transform);
        UIFactory.Stretch((RectTransform)transform);

        Image dim = UIFactory.CreateImage("Dim", transform, null, new Color(0.07f, 0.07f, 0.07f, 0.35f));
        UIFactory.Stretch(dim.rectTransform);

        RectTransform buttons = UIFactory.CreateRect("Buttons", transform);
        UIFactory.Stretch(buttons);
        buttonsGroup = buttons.gameObject.AddComponent<CanvasGroup>();
        bool hasBlue = skin.btnBlue != null;
        playButton = UIFactory.CreateButton("PlayButton", buttons, skin, hasBlue ? skin.btnBlue : skin.btnTorch,
                                            hasBlue ? skin.btnBluePressed : skin.btnTorchPressed, "PLAY", 48f,
                                            hasBlue ? skin.buttonTextBlue : skin.torchLight, out _);   // 8 px font x 6
        UIFactory.Place((RectTransform)playButton.transform, UIFactory.Center, new Vector2(0f, -30f), new Vector2(376f, 96f));
        settingsButton = UIFactory.CreateButton("SettingsButton", buttons, skin, skin.btnStone, skin.btnStonePressed, "SETTINGS", skin.fontMedium, skin.text, out _);
        UIFactory.Place((RectTransform)settingsButton.transform, UIFactory.Center, new Vector2(0f, -150f), new Vector2(376f, 76f));
        quitButton = UIFactory.CreateButton("QuitButton", buttons, skin, skin.btnStone, skin.btnStonePressed, "QUIT", skin.fontMedium, skin.text, out _);
        UIFactory.Place((RectTransform)quitButton.transform, UIFactory.Center, new Vector2(0f, -250f), new Vector2(376f, 76f));

        RectTransform selectRect = UIFactory.CreateRect("StageSelect", transform);
        stageSelect = selectRect.gameObject.AddComponent<StageSelectView>();
        stageSelect.BuildDefaultLayout(skin, stages, combatScene);

        RectTransform settingsRect = UIFactory.CreateRect("Settings", transform);
        UIFactory.Stretch(settingsRect);
        settingsPanel = settingsRect.gameObject.AddComponent<SettingsPanelView>();
        settingsPanel.BuildDefaultLayout(skin, clickClip);
    }
}
