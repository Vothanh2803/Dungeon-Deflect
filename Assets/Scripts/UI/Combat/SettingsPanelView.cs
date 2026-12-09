using DG.Tweening;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

// SETTINGS screen of the pause menu: MUSIC and SFX volume sliders (0-100%), MAX FPS (30 / 60 / 120) + SHOW FPS: ON/OFF
// + BACK. 27/10: made at runtime, so no scene has to be rebuilt: the FPS counter button is a copy of BACK (bottom-left,
// BACK bottom-right); the MAX FPS row is a copy of the SFX row with 3 stops, the numbers under the stops (the panel
// grows 80, MUSIC / SFX move up). MAX FPS applies at once (FrameRateSettings, saved).
// Dragging changes AudioManager's volume live (music: the playing track at once; SFX: a short preview click while
// dragging); PlayerPrefs are written once, when the panel closes. Real time (works while paused).
// 09/12 (developer): BOTH volume sliders click while they move (the card click, MenuClickSounds.Play), and the main
// menu's buttons use the same clip (ClickClip).
// Built by PauseMenuView.BuildDefaultLayout (tool 3) or Tools > Project D > 6. Add Settings Panel To Open Scene.
[RequireComponent(typeof(CanvasGroup))]
public class SettingsPanelView : MonoBehaviour
{
    [Header("Parts (Build Default Layout fills these)")]
    [SerializeField] private Slider musicSlider;
    [SerializeField] private Slider sfxSlider;
    [SerializeField] private TMP_Text musicValue;
    [SerializeField] private TMP_Text sfxValue;
    [SerializeField] private Button backButton;

    [Header("SFX preview")]
    [Tooltip("Played while the SFX slider moves, at the new volume.")]
    [SerializeField] private AudioClip previewClip;
    [SerializeField, Min(0.02f)] private float previewInterval = 0.12f;

    private const float FpsButtonOffset = 200f;   // BACK moves this far right, FPS sits as far left
    private const float MaxFpsRowExtra = 80f;     // the panel grows this much for the MAX FPS row
    private static readonly Color MaxFpsFill = new Color32(0x00, 0x98, 0xdc, 0xff);    // defense blue
    private static readonly Color MaxFpsLight = new Color32(0x5f, 0xd3, 0xff, 0xff);
    private static readonly Color MaxFpsDim = new Color32(0x65, 0x73, 0x92, 0xff);
    private Button fpsButton;
    private TMP_Text fpsLabel;
    private Slider maxFpsSlider;
    private TMP_Text[] maxFpsLabels;
    private CanvasGroup group;
    private bool isOpen;
    private bool isDirty;   // volume changed since the last save
    private float lastPreviewTime = -999f;

    public bool IsOpen => isOpen;
    public AudioClip ClickClip => previewClip;   // sfx_ui_click (MainMenuView -> MenuClickSounds)

    private void Awake()
    {
        group = GetComponent<CanvasGroup>();
        SetVisible(false, true);
    }

    private void Start()
    {
        if (musicSlider != null) musicSlider.onValueChanged.AddListener(HandleMusicChanged);
        if (sfxSlider != null) sfxSlider.onValueChanged.AddListener(HandleSfxChanged);
        CreateFpsButton();   // before BACK gets its listener (the copy must not close the panel)
        CreateMaxFpsRow();   // a copy of the SFX row (its copied listeners are replaced)
        if (backButton != null) backButton.onClick.AddListener(Close);
        if (fpsButton != null) fpsButton.onClick.AddListener(ToggleFps);
    }

    private void OnDisable() => SaveIfDirty();

    public void Open()
    {
        if (isOpen) return;
        isOpen = true;
        UnlockCheat.Feed(UnlockCheat.Step.SettingsOpened);
        ReadVolumes();
        ShowFpsState();
        ShowMaxFps();
        SetVisible(true, false);
    }

    public void Close()
    {
        if (!isOpen) return;
        isOpen = false;
        UnlockCheat.Feed(UnlockCheat.Step.SettingsClosed);
        SaveIfDirty();
        SetVisible(false, false);
    }

    // ---------- FPS counter ----------

    private void CreateFpsButton()
    {
        if (backButton == null || fpsButton != null) return;
        fpsButton = Instantiate(backButton, backButton.transform.parent);
        fpsButton.name = "Fps";
        fpsButton.onClick = new Button.ButtonClickedEvent();
        RectTransform back = (RectTransform)backButton.transform;
        RectTransform fps = (RectTransform)fpsButton.transform;
        fps.anchoredPosition = back.anchoredPosition + new Vector2(-FpsButtonOffset, 0f);
        back.anchoredPosition += new Vector2(FpsButtonOffset, 0f);
        fpsLabel = fpsButton.GetComponentInChildren<TMP_Text>(true);
        ShowFpsState();
    }

    private void ToggleFps()
    {
        FpsCounter.SetOn(!FpsCounter.IsOn);
        UnlockCheat.Feed(FpsCounter.IsOn ? UnlockCheat.Step.FpsOn : UnlockCheat.Step.FpsOff);
        ShowFpsState();
    }

    private void ShowFpsState()
    {
        if (fpsLabel != null) fpsLabel.text = FpsCounter.IsOn ? "SHOW FPS: ON" : "SHOW FPS: OFF";
    }

    // ---------- MAX FPS ----------

    // Copy of the SFX row under it: label MAX FPS, a 3-stop slider (0 / 1 / 2 = 30 / 60 / 120) in defense blue, a notch
    // on the track at each stop, the stop numbers under the track; the % value is hidden.
    private void CreateMaxFpsRow()
    {
        if (sfxSlider == null || maxFpsSlider != null) return;
        RectTransform sfxRow = (RectTransform)sfxSlider.transform.parent;
        RectTransform panel = (RectTransform)sfxRow.parent;
        RectTransform musicRow = musicSlider != null ? (RectTransform)musicSlider.transform.parent : null;

        RectTransform row = Instantiate(sfxRow, panel);
        row.name = "MaxFps";
        row.SetSiblingIndex(sfxRow.GetSiblingIndex() + 1);

        // Room: the panel grows 80 (title / buttons follow its top / bottom), MUSIC and SFX move up.
        panel.sizeDelta += new Vector2(0f, MaxFpsRowExtra);
        float sfxY = sfxRow.anchoredPosition.y;
        if (musicRow != null) musicRow.anchoredPosition += new Vector2(0f, 70f);
        sfxRow.anchoredPosition += new Vector2(0f, 80f);
        row.anchoredPosition = new Vector2(sfxRow.anchoredPosition.x, sfxY - 15f);

        Transform label = row.Find("Label");
        if (label != null) label.GetComponent<TMP_Text>().text = "MAX FPS";
        Transform value = row.Find("Value");
        TMP_Text template = value != null ? value.GetComponent<TMP_Text>() : null;
        if (value != null) value.gameObject.SetActive(false);

        maxFpsSlider = row.GetComponentInChildren<Slider>(true);
        maxFpsSlider.onValueChanged = new Slider.SliderEvent();
        maxFpsSlider.minValue = 0f;
        maxFpsSlider.maxValue = FrameRateSettings.Stops.Length - 1;
        maxFpsSlider.wholeNumbers = true;
        maxFpsSlider.interactable = true;
        if (maxFpsSlider.fillRect != null) maxFpsSlider.fillRect.GetComponent<Image>().color = MaxFpsFill;
        if (maxFpsSlider.targetGraphic != null) maxFpsSlider.targetGraphic.color = MaxFpsLight;

        RectTransform area = (RectTransform)maxFpsSlider.transform;
        float width = area.rect.width > 0f ? area.rect.width : 460f;
        maxFpsLabels = new TMP_Text[FrameRateSettings.Stops.Length];
        for (int i = 0; i < FrameRateSettings.Stops.Length; i++)
        {
            float x = -width * 0.5f + 16f + i / (float)(FrameRateSettings.Stops.Length - 1) * (width - 32f);   // handle centres

            Image notch = UIFactory.CreateImage("Notch" + i, area, null, new Color32(0x13, 0x13, 0x13, 0xff));
            UIFactory.Place(notch.rectTransform, UIFactory.Center, new Vector2(x, 0f), new Vector2(4f, 36f));
            notch.rectTransform.pivot = new Vector2(0.5f, 0.5f);
            notch.rectTransform.anchoredPosition = new Vector2(x, 0f);
            Transform track = area.Find("Track");   // over the track, under the fill and the handle
            if (track != null) notch.transform.SetSiblingIndex(track.GetSiblingIndex() + 1);

            if (template == null) continue;
            TMP_Text number = Instantiate(template, area);
            number.name = "Stop" + i;
            number.gameObject.SetActive(true);
            number.text = FrameRateSettings.Stops[i].ToString();
            number.fontSize = 24f;
            number.alignment = TextAlignmentOptions.Center;
            number.textWrappingMode = TextWrappingModes.NoWrap;
            RectTransform rect = number.rectTransform;
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0.5f, 0.5f);
            rect.sizeDelta = new Vector2(120f, 40f);
            rect.anchoredPosition = new Vector2(x, -52f);
            maxFpsLabels[i] = number;
        }

        maxFpsSlider.onValueChanged.AddListener(HandleMaxFpsChanged);
        ShowMaxFps();
    }

    private void ShowMaxFps()
    {
        if (maxFpsSlider == null) return;
        int index = FrameRateSettings.StopIndex;
        maxFpsSlider.SetValueWithoutNotify(index);
        ColorStops(index);
    }

    private void HandleMaxFpsChanged(float value)
    {
        int index = Mathf.Clamp(Mathf.RoundToInt(value), 0, FrameRateSettings.Stops.Length - 1);
        FrameRateSettings.SetMaxFps(FrameRateSettings.Stops[index]);
        ColorStops(index);
    }

    private void ColorStops(int selected)
    {
        if (maxFpsLabels == null) return;
        for (int i = 0; i < maxFpsLabels.Length; i++)
            if (maxFpsLabels[i] != null) maxFpsLabels[i].color = i == selected ? MaxFpsLight : MaxFpsDim;
    }

    // ---------- Volumes ----------

    private void ReadVolumes()
    {
        AudioManager audio = AudioManager.Instance;
        float music = audio != null ? audio.MusicVolume : AudioManager.DefaultMusicVolume;
        float sfx = audio != null ? audio.SfxVolume : AudioManager.DefaultSfxVolume;
        if (musicSlider != null) musicSlider.SetValueWithoutNotify(music);
        if (sfxSlider != null) sfxSlider.SetValueWithoutNotify(sfx);
        ShowValue(musicValue, music);
        ShowValue(sfxValue, sfx);
        bool hasAudio = audio != null;
        if (musicSlider != null) musicSlider.interactable = hasAudio;
        if (sfxSlider != null) sfxSlider.interactable = hasAudio;
        if (maxFpsSlider != null) maxFpsSlider.interactable = true;   // not an audio setting
    }

    private void HandleMusicChanged(float value)
    {
        ShowValue(musicValue, value);
        if (AudioManager.Instance == null) return;
        AudioManager.Instance.ApplyMusicVolume(value);
        isDirty = true;
        PlayPreview();
    }

    private void HandleSfxChanged(float value)
    {
        ShowValue(sfxValue, value);
        if (AudioManager.Instance == null) return;
        AudioManager.Instance.ApplySfxVolume(value);   // the click below already plays at the new volume
        isDirty = true;
        PlayPreview();
    }

    // At most one click per Preview Interval while a slider is dragged.
    private void PlayPreview()
    {
        if (previewClip == null || Time.unscaledTime - lastPreviewTime < previewInterval) return;
        lastPreviewTime = Time.unscaledTime;
        MenuClickSounds.Play(previewClip);
    }

    private void SaveIfDirty()
    {
        if (!isDirty || AudioManager.Instance == null) return;
        isDirty = false;
        AudioManager.Instance.SaveVolumes();
    }

    private static void ShowValue(TMP_Text label, float value)
    {
        if (label != null) label.text = $"{Mathf.RoundToInt(value * 100f)}%";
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

    public void BuildDefaultLayout(CombatUISkinSO skin, AudioClip clickClip)
    {
        previewClip = clickClip;
        UIFactory.DestroyChildren(transform);
        UIFactory.Stretch((RectTransform)transform);

        // Covers the pause buttons (the pause menu's own background stays behind it).
        Image blocker = UIFactory.CreateImage("Blocker", transform, null, new Color(0f, 0f, 0f, 0.6f), true);
        UIFactory.Stretch(blocker.rectTransform);

        Image panel = UIFactory.CreateImage("Panel", transform, skin.panelStone,
                                            skin.panelStone != null ? Color.white : new Color(0.1f, 0.1f, 0.15f, 0.95f), true);
        UIFactory.Place(panel.rectTransform, UIFactory.Center, new Vector2(0f, -10f), new Vector2(900f, 560f));

        TextMeshProUGUI title = UIFactory.CreateText("Title", panel.transform, skin, "SETTINGS", skin.fontLarge, skin.text);
        UIFactory.Place(title.rectTransform, UIFactory.Top, new Vector2(0f, -40f), new Vector2(800f, 70f));

        musicSlider = CreateVolumeRow(skin, panel.transform, "Music", "MUSIC", 60f, skin.torch, skin.torchLight, out musicValue);
        sfxSlider = CreateVolumeRow(skin, panel.transform, "Sfx", "SFX", -60f, skin.momentum, skin.momentumLight, out sfxValue);

        backButton = UIFactory.CreateButton("Back", panel.transform, skin, skin.btnStone, skin.btnStonePressed, "BACK",
                                            skin.fontMedium, skin.text, out _);
        UIFactory.Place((RectTransform)backButton.transform, UIFactory.Bottom, new Vector2(0f, 40f), new Vector2(360f, 88f));

        group = GetComponent<CanvasGroup>();
        if (group == null) group = gameObject.AddComponent<CanvasGroup>();
        SetVisible(false, true);
    }

    // "MUSIC  [=====o-----]  80%" - a flat pixel slider (no extra art): dark track, coloured fill, light square handle.
    private static Slider CreateVolumeRow(CombatUISkinSO skin, Transform parent, string name, string text, float y,
                                          Color fillColor, Color handleColor, out TMP_Text value)
    {
        RectTransform row = UIFactory.CreateRect(name, parent);
        UIFactory.Place(row, UIFactory.Center, new Vector2(0f, y), new Vector2(800f, 80f));

        TextMeshProUGUI label = UIFactory.CreateText("Label", row, skin, text, skin.fontMedium, skin.text, TextAlignmentOptions.Left);
        UIFactory.Place(label.rectTransform, UIFactory.Left, new Vector2(0f, 0f), new Vector2(170f, 60f));

        TextMeshProUGUI valueLabel = UIFactory.CreateText("Value", row, skin, "100%", skin.fontMedium, handleColor, TextAlignmentOptions.Right);
        UIFactory.Place(valueLabel.rectTransform, UIFactory.Right, new Vector2(0f, 0f), new Vector2(130f, 60f));
        value = valueLabel;

        // Slider area between the label and the value; the whole area takes clicks (Background raycast).
        RectTransform area = UIFactory.CreateRect("Slider", row);
        UIFactory.Place(area, UIFactory.Left, new Vector2(190f, 0f), new Vector2(460f, 60f));

        Image background = UIFactory.CreateImage("Background", area, null, new Color(0f, 0f, 0f, 0f), true);
        UIFactory.Stretch(background.rectTransform);

        Image track = UIFactory.CreateImage("Track", area, null, skin.shadow);
        Place(track.rectTransform, 0f, 1f, 0.5f, 24f);
        Image trackInner = UIFactory.CreateImage("Inner", track.transform, null, skin.stoneDark);
        UIFactory.Stretch(trackInner.rectTransform, 4f);

        RectTransform fillArea = UIFactory.CreateRect("FillArea", area);
        Place(fillArea, 0f, 1f, 0.5f, 16f);
        fillArea.offsetMin = new Vector2(4f, fillArea.offsetMin.y);
        fillArea.offsetMax = new Vector2(-4f, fillArea.offsetMax.y);
        Image fill = UIFactory.CreateImage("Fill", fillArea, null, fillColor);
        UIFactory.Stretch(fill.rectTransform);

        RectTransform handleArea = UIFactory.CreateRect("HandleArea", area);
        UIFactory.Stretch(handleArea);
        handleArea.offsetMin = new Vector2(16f, 0f);
        handleArea.offsetMax = new Vector2(-16f, 0f);
        Image handleOutline = UIFactory.CreateImage("Handle", handleArea, null, skin.shadow, true);
        handleOutline.rectTransform.sizeDelta = new Vector2(32f, -12f);   // the Slider stretches it to the area height: 60 - 12 = 48
        Image handleFace = UIFactory.CreateImage("Face", handleOutline.transform, null, handleColor);
        UIFactory.Stretch(handleFace.rectTransform, 4f);

        Slider slider = area.gameObject.AddComponent<Slider>();
        slider.direction = Slider.Direction.LeftToRight;
        slider.minValue = 0f;
        slider.maxValue = 1f;
        slider.wholeNumbers = false;
        slider.fillRect = fill.rectTransform;
        slider.handleRect = handleOutline.rectTransform;
        slider.targetGraphic = handleFace;
        slider.transition = Selectable.Transition.ColorTint;
        Navigation navigation = slider.navigation;
        navigation.mode = Navigation.Mode.None;   // no keyboard focus (F must stay the deflect key)
        slider.navigation = navigation;
        slider.SetValueWithoutNotify(1f);
        return slider;
    }

    // Stretch horizontally between xMin..xMax (0-1), centred vertically at yAnchor with a fixed height.
    private static void Place(RectTransform rect, float xMin, float xMax, float yAnchor, float height)
    {
        rect.anchorMin = new Vector2(xMin, yAnchor);
        rect.anchorMax = new Vector2(xMax, yAnchor);
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.anchoredPosition = Vector2.zero;
        rect.sizeDelta = new Vector2(0f, height);
    }
}
