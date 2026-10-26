using TMPro;
using UnityEngine;
using UnityEngine.UI;

// FPS counter (developer 27/10): Settings > FPS: ON shows the frame rate, small, in the bottom-right corner, in every
// scene (it lives across scene loads). Saved in PlayerPrefs. Counted in real time (also while paused / in slow motion),
// refreshed twice a second: "60 FPS 120Hz" = frames drawn per second, then the display's refresh rate (a 60 FPS game
// on a 90 Hz screen can't show every frame for the same time, which reads as judder even at a steady 60).
// Green >= 55 FPS, yellow >= 40, red below.
public class FpsCounter : MonoBehaviour
{
    public const string PrefKey = "ShowFps";
    private const float Interval = 0.5f;

    private static FpsCounter instance;

    private TextMeshProUGUI label;
    private int frames;
    private float elapsed;

    public static bool IsOn => PlayerPrefs.GetInt(PrefKey, 0) == 1;

    // Domain reload is off: the static is cleared before every Play.
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics() => instance = null;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Boot()
    {
        if (IsOn) Show(true);
    }

    // SettingsPanelView: the FPS button.
    public static void SetOn(bool on)
    {
        PlayerPrefs.SetInt(PrefKey, on ? 1 : 0);
        PlayerPrefs.Save();
        Show(on);
    }

    private static void Show(bool on)
    {
        if (on && instance == null) Create();
        if (instance != null) instance.gameObject.SetActive(on);
    }

    private static void Create()
    {
        GameObject root = new GameObject("FpsCounter");
        DontDestroyOnLoad(root);
        Canvas canvas = root.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 32000;   // above every other canvas
        CanvasScaler scaler = root.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;

        GameObject text = new GameObject("Label", typeof(RectTransform));
        text.transform.SetParent(root.transform, false);
        TextMeshProUGUI tmp = text.AddComponent<TextMeshProUGUI>();   // TMP's default font
        tmp.fontSize = 26f;
        tmp.alignment = TextAlignmentOptions.BottomRight;
        tmp.textWrappingMode = TextWrappingModes.NoWrap;
        tmp.raycastTarget = false;
        tmp.text = "-- FPS";
        RectTransform rect = tmp.rectTransform;
        rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(1f, 0f);
        rect.anchoredPosition = new Vector2(-12f, 6f);
        rect.sizeDelta = new Vector2(320f, 36f);

        instance = root.AddComponent<FpsCounter>();
        instance.label = tmp;
    }

    private void OnDestroy()
    {
        if (instance == this) instance = null;
    }

    private void Update()
    {
        frames++;
        elapsed += Time.unscaledDeltaTime;
        if (elapsed < Interval || label == null) return;

        int fps = Mathf.RoundToInt(frames / elapsed);
        int hz = Mathf.RoundToInt((float)Screen.currentResolution.refreshRateRatio.value);
        label.color = fps >= 55 ? new Color(0.56f, 0.88f, 0.37f) : fps >= 40 ? new Color(1f, 0.78f, 0.15f) : new Color(1f, 0.48f, 0.32f);
        label.SetText("{0:0} FPS  {1:0}Hz", (float)fps, (float)hz);   // no string garbage
        frames = 0;
        elapsed = 0f;
    }
}
