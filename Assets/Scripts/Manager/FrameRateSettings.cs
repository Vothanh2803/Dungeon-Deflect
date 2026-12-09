using UnityEngine;

public static class FrameRateSettings
{
    public const string PrefKey = "MaxFps";
    public static readonly int[] Stops = { 30, 60, 120 };

    public static int MaxFps => PlayerPrefs.GetInt(PrefKey, DefaultForScreen());

    public static int StopIndex
    {
        get
        {
            int fps = MaxFps;
            for (int i = Stops.Length - 1; i >= 0; i--)
                if (fps >= Stops[i]) return i;
            return 0;
        }
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void Apply()
    {
#if !UNITY_EDITOR
        // Every build: the frame rate comes from targetFrameRate (MAX FPS), not from vSync. On PC the Very High quality
        // level has vSync on, which would ignore MAX FPS. (Not in the Editor: changing QualitySettings in Play mode
        // would change the project settings.)
        QualitySettings.vSyncCount = 0;
#endif
        if (!PlayerPrefs.HasKey(PrefKey))
        {
            PlayerPrefs.SetInt(PrefKey, DefaultForScreen());   // first launch: follow the screen
            PlayerPrefs.Save();
        }
        Application.targetFrameRate = ForPlatform(MaxFps);
#if !UNITY_EDITOR
        Debug.unityLogger.logEnabled = Debug.isDebugBuild;
#endif
    }

    // SETTINGS slider: one of Stops (saved, applied at once).
    public static void SetMaxFps(int fps)
    {
        PlayerPrefs.SetInt(PrefKey, fps);
        PlayerPrefs.Save();
        Application.targetFrameRate = ForPlatform(fps);
    }

    // Web: 60 or more = -1, the browser's own frame pacing (requestAnimationFrame, smooth at the screen's rate);
    // a fixed number there runs on timers and stutters. 30 stays 30 (battery saver).
    private static int ForPlatform(int fps) => Application.platform == RuntimePlatform.WebGLPlayer && fps >= 60 ? -1 : fps;

    // Highest stop not above the screen's refresh rate (59.94 Hz counts as 60).
    private static int DefaultForScreen()
    {
        int hz = Mathf.RoundToInt((float)Screen.currentResolution.refreshRateRatio.value);
        if (hz <= 0) return 60;
        int best = Stops[0];
        foreach (int stop in Stops)
            if (stop <= hz) best = stop;
        return best;
    }
}
