using UnityEngine;

// MAX FPS (developer 27/10): 30 / 60 / 120, chosen in SETTINGS (SettingsPanelView), saved in PlayerPrefs.
// First launch: the highest stop that is not above the screen's refresh rate (45-59 Hz -> 30, 60-119 Hz -> 60,
// 120 Hz and more -> 120). After that only the player changes it.
// Android / iOS builds run at 30 FPS unless the game asks for more (Unity's mobile default), so this is set before the
// first scene loads, in every scene.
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
        Application.targetFrameRate = MaxFps;
#if !UNITY_EDITOR
        // 27/10: release builds write no log. Every Debug.Log also builds a stack trace (Player Settings: Script Only),
        // and some run on every enemy hit / turn change (EnemyTurnManager, GameStateManager) = a small hitch right on
        // the hit. Development builds keep their logs.
        Debug.unityLogger.logEnabled = Debug.isDebugBuild;
#endif
    }

    // SETTINGS slider: one of Stops (saved, applied at once).
    public static void SetMaxFps(int fps)
    {
        PlayerPrefs.SetInt(PrefKey, fps);
        PlayerPrefs.Save();
        Application.targetFrameRate = fps;
    }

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
