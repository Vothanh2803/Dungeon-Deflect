using System;
using UnityEngine;
using UnityEngine.InputSystem;

// DEBUG ONLY (08/12) - Adaptive Assist on screen (IMGUI). Spawned by itself in the Editor / development builds.
//   F9  show / hide: recent rate, assist and window of Tap / Charge / Counter, the last sample
//   F10 turn Adaptive Assist on / off        Shift+F10 forget everything measured (PlayerPrefs) + the counts below
// 08/12 (playtest data for claude/ADAPTIVE_DEFLECT_0812.md, section "Đánh giá"): since the overlay was opened,
//   - how many Tap samples of each kind (Clean / Edge / Early / Late / Missed / Spam) and how many misses were LATE
//     (a wider window can't save a late press: only a late grace can);
//   - the press offset of the last Light hits: tap time - hit time (negative = before the hit), median and spread
//     (half the 16-84 % range). Deflected and early misses use the last tap before the hit (<= 0.8 s), late misses
//     the first tap <= 0.25 s after it. No press = not counted.
public class AdaptiveAssistDebugView : MonoBehaviour
{
    private const float EarlyLimit = 0.8f;   // same limits as AdaptiveAssist
    private const float LateLimit = 0.25f;
    private const int OffsetCount = 40;

    [SerializeField] private int fontSize = 18;
    [SerializeField] private bool isVisible = false;

    private AdaptiveAssist assist;
    private PlayerDeflectInput deflectInput;
    private PlayerDefense defense;
    private GUIStyle style;
    private string lastSample = "-";
    private float lastSampleTime = -999f;
    private float lastFindTime = -999f;   // the player is looked for twice a second at most (no Find every frame)

    private readonly int[] tapKinds = new int[Enum.GetValues(typeof(AdaptiveAssist.Sample)).Length];
    private readonly float[] offsets = new float[OffsetCount];   // ring buffer, seconds
    private readonly float[] sorted = new float[OffsetCount];
    private int offsetTotal;
    private float lastTapTime = -999f;
    private float missTime = -999f;       // a Light hit taken with no tap before it: waiting LateLimit for a late tap

#if UNITY_EDITOR || DEVELOPMENT_BUILD
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Spawn()
    {
        if (FindAnyObjectByType<AdaptiveAssistDebugView>() != null) return;
        GameObject view = new GameObject("AdaptiveAssistDebugView");
        DontDestroyOnLoad(view);
        view.AddComponent<AdaptiveAssistDebugView>();
    }
#endif

    private void Update()
    {
        Keyboard keyboard = Keyboard.current;
        if (keyboard != null)
        {
            if (keyboard.f9Key.wasPressedThisFrame) isVisible = !isVisible;
            if (keyboard.f10Key.wasPressedThisFrame && Find())
            {
                if (keyboard.shiftKey.isPressed)
                {
                    assist.ResetAll();
                    ClearCounts();
                }
                else assist.SetOn(!assist.IsOn);
            }
        }
        if (isVisible) Find();
    }

    // The player is rebuilt with every scene: look again when the old one is gone.
    private bool Find()
    {
        if (assist != null) return true;
        if (Time.unscaledTime - lastFindTime < 0.5f) return false;
        lastFindTime = Time.unscaledTime;
        PlayerController player = FindAnyObjectByType<PlayerController>();
        if (player == null) return false;
        AdaptiveAssist found = player.GetComponent<AdaptiveAssist>();
        if (found == null) return false;
        Unhook();
        assist = found;
        deflectInput = player.PlayerDeflectInput;
        defense = player.PlayerDefense;
        assist.SampleRecorded += HandleSampleRecorded;
        if (deflectInput != null) deflectInput.DeflectTapped += HandleDeflectTapped;
        if (defense != null)
        {
            defense.Deflected += HandleDeflected;
            defense.HitTaken += HandleHitTaken;
        }
        lastTapTime = missTime = -999f;
        return true;
    }

    private void Unhook()
    {
        if (assist != null) assist.SampleRecorded -= HandleSampleRecorded;
        if (deflectInput != null) deflectInput.DeflectTapped -= HandleDeflectTapped;
        if (defense != null)
        {
            defense.Deflected -= HandleDeflected;
            defense.HitTaken -= HandleHitTaken;
        }
    }

    private void OnDestroy() => Unhook();

    private void HandleSampleRecorded(AdaptiveAssist.Skill skill, AdaptiveAssist.Sample sample)
    {
        lastSample = $"{skill}: {sample}";
        lastSampleTime = Time.unscaledTime;
        if (skill == AdaptiveAssist.Skill.Tap) tapKinds[(int)sample]++;
    }

    // ---------- Press offsets (Light hits)

    private void HandleDeflectTapped(float tapTime, float window)
    {
        if (missTime > -999f && tapTime - missTime <= LateLimit)
        {
            AddOffset(tapTime - missTime);   // late: after the hit
            missTime = -999f;
            return;                          // this tap was for the hit that just landed, not the next one
        }
        lastTapTime = tapTime;
    }

    private void HandleDeflected(AttackDataSO attack)
    {
        missTime = -999f;
        if (attack == null || attack.AttackType != AttackType.Light || defense.LastDeflectWasCharged) return;
        if (Time.time - lastTapTime <= EarlyLimit) AddOffset(lastTapTime - Time.time);
        lastTapTime = -999f;
    }

    private void HandleHitTaken(AttackDataSO attack)
    {
        missTime = -999f;
        if (attack == null || attack.AttackType != AttackType.Light) return;
        if (Time.time - lastTapTime <= EarlyLimit) AddOffset(lastTapTime - Time.time);   // pressed too early
        else missTime = Time.time;                                                        // maybe a late tap comes
        lastTapTime = -999f;
    }

    private void AddOffset(float seconds)
    {
        offsets[offsetTotal % OffsetCount] = seconds;
        offsetTotal++;
    }

    private void ClearCounts()
    {
        Array.Clear(tapKinds, 0, tapKinds.Length);
        offsetTotal = 0;
        lastTapTime = missTime = -999f;
    }

    // ---------- Draw

    private void OnGUI()
    {
        if (!isVisible || assist == null) return;
        if (style == null) style = new GUIStyle(GUI.skin.box) { fontSize = fontSize, alignment = TextAnchor.UpperLeft, richText = true };

        string text = $"<b>ADAPTIVE ASSIST</b> {(assist.IsOn ? "<color=lime>ON</color>" : "<color=red>OFF</color>")}  (F10 on/off, Shift+F10 reset)\n";
        text += Line(AdaptiveAssist.Skill.Tap, $"tap window {Ms(assist.ReferenceTapWindow)} ms");
        text += Line(AdaptiveAssist.Skill.Charge, deflectInput != null ? $"charged window {Ms(deflectInput.ChargedWindow)} ms, tolerance {Ms(deflectInput.ChargeTolerance)} ms" : "");
        text += Line(AdaptiveAssist.Skill.Counter, $"QTE +{Ms(Mathf.Max(0f, assist.GetAssist(AdaptiveAssist.Skill.Counter)) * 0.15f)} ms");
        text += KindsLine() + OffsetLine();
        bool isFresh = Time.unscaledTime - lastSampleTime < 1.5f;
        text += $"last: {(isFresh ? "<color=yellow>" + lastSample + "</color>" : lastSample)}";
        GUI.Box(new Rect(Screen.width - 700f, Screen.height - 230f, 690f, 220f), text, style);
    }

    private string Line(AdaptiveAssist.Skill skill, string window)
    {
        float rate = assist.GetRate(skill);
        float value = assist.GetAssist(skill);
        string color = value > 0.001f ? "cyan" : value < -0.001f ? "orange" : "white";
        return $"{skill,-8} rate {rate * 100f:0}%  assist <color={color}>{value:+0.00;-0.00;0.00}</color>  {window}  ({assist.GetSamples(skill)} hits)\n";
    }

    private string KindsLine()
    {
        int early = Kind(AdaptiveAssist.Sample.Early), late = Kind(AdaptiveAssist.Sample.Late);
        string lateShare = early + late > 0 ? $"  <color=yellow>late {100 * late / (early + late)}% of misses</color>" : "";
        return $"tap kinds: clean {Kind(AdaptiveAssist.Sample.Clean)} edge {Kind(AdaptiveAssist.Sample.Edge)} " +
               $"early {early} late {late} missed {Kind(AdaptiveAssist.Sample.Missed)} spam {Kind(AdaptiveAssist.Sample.Spam)}{lateShare}\n";
    }

    private int Kind(AdaptiveAssist.Sample sample) => tapKinds[(int)sample];

    private string OffsetLine()
    {
        int n = Mathf.Min(offsetTotal, OffsetCount);
        if (n < 3) return "press offset: - (needs 3 Light hits)\n";
        Array.Copy(offsets, sorted, n);
        Array.Sort(sorted, 0, n);
        float median = sorted[n / 2];
        float spread = (sorted[Mathf.Min(n - 1, Mathf.RoundToInt(n * 0.84f))] - sorted[Mathf.RoundToInt(n * 0.16f)]) * 0.5f;
        int lateCount = 0;
        for (int i = 0; i < n; i++) if (sorted[i] > 0f) lateCount++;
        return $"press offset (last {n} Light hits): median {Ms(median)} ms, spread ±{Ms(spread)} ms, after the hit {100 * lateCount / n}%\n";
    }

    private static string Ms(float seconds) => Mathf.RoundToInt(seconds * 1000f).ToString();
}
