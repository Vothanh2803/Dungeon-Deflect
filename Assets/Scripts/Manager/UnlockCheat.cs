using UnityEngine;

public static class UnlockCheat
{
    public enum Step { SettingsOpened, SettingsClosed, FpsOn, FpsOff }

    private static readonly Step[] Code =
    {
        Step.SettingsOpened, Step.SettingsClosed, Step.SettingsOpened, Step.SettingsClosed,
        Step.SettingsOpened, Step.FpsOn, Step.FpsOff, Step.SettingsClosed,
    };

    private static readonly Step[] recent = new Step[Code.Length];   // ring buffer: the last Code.Length steps
    private static int count;                                       // steps fed since the last match / Play

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetOnPlay() => count = 0;                 // Domain Reload is off

    public static void Feed(Step step)
    {
        recent[count % Code.Length] = step;
        count++;
        if (count < Code.Length || !EndsWithCode()) return;
        count = 0;
        StageProgress.UnlockAll();
        Debug.Log("[Cheat] All stages unlocked");
    }

    private static bool EndsWithCode()
    {
        for (int i = 0; i < Code.Length; i++)
            if (recent[(count - Code.Length + i) % Code.Length] != Code[i]) return false;
        return true;
    }
}
