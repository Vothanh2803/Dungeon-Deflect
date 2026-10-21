using UnityEngine;

// Carries the stage chosen in the main menu into the combat scene (StageManager reads it in Awake).
// Null = the combat scene was played directly: StageManager uses its own Stage Data (Stage1).
// Domain Reload is off: everything is cleared when Play starts.
public static class StageSession
{
    public static StageDataSO Selected { get; set; }

    // Set by the tutorial's CONTINUE: the main menu opens straight on the stage select, on this stage.
    public static string OpenStageSelectOn { get; set; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetOnPlay()
    {
        Selected = null;
        OpenStageSelectOn = null;
    }
}

// Cleared stages, saved in PlayerPrefs ("ProjectD.Cleared.<stageId>" = 1). Locks: StageDataSO.LockedUntilCleared.
public static class StageProgress
{
    private const string KeyPrefix = "ProjectD.Cleared.";

    public static bool IsCleared(string stageId) => !string.IsNullOrEmpty(stageId) && PlayerPrefs.GetInt(KeyPrefix + stageId, 0) == 1;

    public static bool IsUnlocked(StageDataSO stage) =>
        stage != null && (string.IsNullOrEmpty(stage.LockedUntilCleared) || IsCleared(stage.LockedUntilCleared));

    public static void MarkCleared(string stageId)
    {
        if (string.IsNullOrEmpty(stageId) || IsCleared(stageId)) return;
        PlayerPrefs.SetInt(KeyPrefix + stageId, 1);
        PlayerPrefs.Save();
    }

    // Testing (Tools > Project D > Advanced > Reset Stage Progress).
    public static void Clear(string stageId)
    {
        PlayerPrefs.DeleteKey(KeyPrefix + stageId);
        PlayerPrefs.Save();
    }
}
