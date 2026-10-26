using UnityEngine;

// 60 FPS everywhere. Android / iOS builds run at 30 FPS unless the game asks for more (Unity's mobile default),
// which is why the APK felt locked to 30 while Play mode was smooth. Runs before the first scene loads, every scene.
public static class FrameRateSettings
{
    public const int TargetFrameRate = 60;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void Apply()
    {
#if !UNITY_EDITOR && (UNITY_ANDROID || UNITY_IOS)
        // Mobile: the frame rate comes from targetFrameRate, not from vSync.
        // (Not in the Editor: changing QualitySettings in Play mode would change the project settings.)
        QualitySettings.vSyncCount = 0;
#endif
        Application.targetFrameRate = TargetFrameRate;
#if !UNITY_EDITOR
        // 27/10: release builds write no log. Every Debug.Log also builds a stack trace (Player Settings: Script Only),
        // and some run on every enemy hit / turn change (EnemyTurnManager, GameStateManager) = a small hitch right on
        // the hit. Development builds keep their logs.
        Debug.unityLogger.logEnabled = Debug.isDebugBuild;
#endif
    }
}
