using UnityEngine;

// Carries the stage chosen in the main menu into the combat scene (StageManager reads it in Awake).
// Null = the combat scene was played directly: StageManager uses its own Stage Data (Stage1).
// Domain Reload is off: everything is cleared when Play starts.
public static class StageSession
{
    public static StageDataSO Selected { get; set; }

    // The stage of this fight, safe to ask from any Awake: the menu's pick, else the combat scene's own Stage Data
    // (StageManager copies Selected over that field in its Awake, so both give the same stage).
    public static StageDataSO Played
    {
        get
        {
            if (Selected != null) return Selected;
            StageManager manager = Object.FindAnyObjectByType<StageManager>();
            return manager != null ? manager.StageData : null;
        }
    }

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
    private const string UnlockAllKey = "ProjectD.UnlockAll";   // cheat code (UnlockCheat, developer 08/12)

    public static bool AllUnlocked => PlayerPrefs.GetInt(UnlockAllKey, 0) == 1;

    public static bool IsCleared(string stageId) => !string.IsNullOrEmpty(stageId) && PlayerPrefs.GetInt(KeyPrefix + stageId, 0) == 1;

    public static bool IsUnlocked(StageDataSO stage) =>
        stage != null && (AllUnlocked || string.IsNullOrEmpty(stage.LockedUntilCleared) || IsCleared(stage.LockedUntilCleared));

    // Every stage playable without marking any as cleared (NEW / CLEARED labels and the Charge Deflect unlock stay honest).
    public static void UnlockAll()
    {
        PlayerPrefs.SetInt(UnlockAllKey, 1);
        PlayerPrefs.Save();
    }

    public static void MarkCleared(string stageId)
    {
        if (string.IsNullOrEmpty(stageId) || IsCleared(stageId)) return;
        PlayerPrefs.SetInt(KeyPrefix + stageId, 1);
        PlayerPrefs.Save();
    }

    // Light-only stages (developer 08/12): TRAINING I and THE VILLAGE. Every enemy hit there is Light, so for good -
    // cleared or not, before or after TRAINING II - they have no Charge Deflect (PlayerDeflectInput), no enemy Posture bar
    // (PostureBarView), no Posture cards in the deck (DeckSystem) and no POSTURE / COUNTER upgrade (UpgradeDirector).
    // TRAINING II teaches the Heavy blow; every other stage, and a fight without stage data, has all of it.
    public const string LightOnlyStageId = "village";

    public static bool IsLightOnly(StageDataSO stage) =>
        stage != null && (stage.StageId == LightOnlyStageId || (stage.IsTutorial && stage.TutorialPart == 1));

    public static bool IsChargeDeflectUnlocked(StageDataSO stage) => !IsLightOnly(stage);

    // Testing (Tools > Project D > Advanced > Reset Stage Progress).
    public static void Clear(string stageId)
    {
        PlayerPrefs.DeleteKey(KeyPrefix + stageId);
        PlayerPrefs.Save();
    }

    public static void ClearUnlockAll()
    {
        PlayerPrefs.DeleteKey(UnlockAllKey);
        PlayerPrefs.Save();
    }
}
