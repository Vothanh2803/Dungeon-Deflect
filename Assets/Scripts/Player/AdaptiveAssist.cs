using System;
using UnityEngine;

public class AdaptiveAssist : MonoBehaviour
{
    public enum Skill { Tap, Charge, Counter }
    public enum Sample { Clean, Edge, Assisted, Early, Late, Missed, Spam, ChargeHit, ChargeMiss, CounterHit, CounterMiss }

    private class Track
    {
        public float rate;      // recent success rate (exponential moving average of the sample scores)
        public float assist;    // 0 = Inspector windows, + = easier, - = harder
        public int samples;     // all time
        public int pending;     // since the last adjustment
    }

    [SerializeField] private bool isOn = true;
    [SerializeField, Range(0.5f, 0.95f)] private float targetRate = 0.75f;
    [Tooltip("No change while the recent rate is between these.")]
    [SerializeField] private Vector2 deadZone = new Vector2(0.68f, 0.85f);
    [Tooltip("Weight of one new sample (0.05 = remembers about the last 20 hits).")]
    [SerializeField, Range(0.01f, 0.5f)] private float smoothing = 0.05f;
    [SerializeField, Min(0f)] private float gain = 0.15f;
    [Tooltip("Largest change per Enemy turn (0.02 = 2% of the base window: about 5 ms on the 0.24 tap window).")]
    [SerializeField, Min(0f)] private float maxStepPerTurn = 0.02f;
    [Tooltip("New samples needed before a skill is adjusted (fewer wait for the next Enemy turns).")]
    [SerializeField, Min(1)] private int minSamplesPerStep = 4;

    [Header("Tap")]
    [SerializeField, Min(0.01f)] private float hardestTapWindow = 0.20f;
    [SerializeField, Min(0.01f)] private float easiestTapWindow = 0.45f;

    [Header("Charge")]
    [Tooltip("Charged window limits (seconds), in the game and in the tutorial lessons.")]
    [SerializeField, Min(0.01f)] private float hardestChargedWindow = 0.20f;
    [SerializeField, Min(0.01f)] private float easiestChargedWindow = 0.40f;

    [Header("Counter")]
    [SerializeField, Min(0f)] private float maxCounterBonus = 0.06f;
    [SerializeField, Min(0.01f)] private float counterBonusPerAssist = 0.15f;

    [Header("Classify a miss")]
    [Tooltip("A tap this long or less before a hit that was taken = Early (else Missed).")]
    [SerializeField, Min(0f)] private float earlyLimit = 0.8f;
    [Tooltip("A tap this long or less after a hit that was taken = Late.")]
    [SerializeField, Min(0f)] private float lateLimit = 0.25f;
    [Tooltip("More days than this without playing: the assist goes half way back to 0.")]
    [SerializeField, Min(0f)] private float decayAfterDays = 3f;

    private const string Key = "ProjectD.Adaptive.";

    private readonly Track[] tracks = { new Track(), new Track(), new Track() };

    private PlayerDeflectInput deflectInput;
    private PlayerDefense defense;
    private PlayerCounterSystem counter;
    private EnemyTurnManager enemyTurns;

    private float lastTapTime = -999f;
    private float previousTapTime = -999f;
    private float missTime = -999f;           // a Light hit taken, waiting lateLimit for a late tap
    private Sample missKind;

    public bool IsOn => isOn;
    public Sample LastSample { get; private set; }
    public Skill LastSkill { get; private set; }

    public event Action<Skill, Sample> SampleRecorded;
    public event Action AssistChanged;

    public float GetRate(Skill skill) => tracks[(int)skill].rate;
    public float GetAssist(Skill skill) => tracks[(int)skill].assist;
    public int GetSamples(Skill skill) => tracks[(int)skill].samples;

    // The tap window the adaptive setting gives right now (no spam penalty, no lesson / card bonus).
    public float ReferenceTapWindow => deflectInput != null ? deflectInput.AdaptiveTapWindow : 0.35f;

    private void Awake()
    {
        deflectInput = GetComponent<PlayerDeflectInput>();
        defense = GetComponent<PlayerDefense>();
        counter = GetComponent<PlayerCounterSystem>();
        enemyTurns = FindAnyObjectByType<EnemyTurnManager>();
        Load();
        Push();
    }

    private void OnEnable()
    {
        if (deflectInput != null) deflectInput.DeflectTapped += HandleDeflectTapped;
        if (defense != null)
        {
            defense.Deflected += HandleDeflected;
            defense.HitTaken += HandleHitTaken;
        }
        if (counter != null)
        {
            counter.CounterExecuted += HandleCounterExecuted;
            counter.CounterMissed += HandleCounterMissed;
        }
        if (enemyTurns != null) enemyTurns.EnemyTurnFinished += HandleEnemyTurnFinished;
    }

    private void OnDisable()
    {
        if (deflectInput != null) deflectInput.DeflectTapped -= HandleDeflectTapped;
        if (defense != null)
        {
            defense.Deflected -= HandleDeflected;
            defense.HitTaken -= HandleHitTaken;
        }
        if (counter != null)
        {
            counter.CounterExecuted -= HandleCounterExecuted;
            counter.CounterMissed -= HandleCounterMissed;
        }
        if (enemyTurns != null) enemyTurns.EnemyTurnFinished -= HandleEnemyTurnFinished;
        FlushMiss();
        Save();
    }

    private void Update()
    {
        if (missTime > -999f && Time.time - missTime > lateLimit) FlushMiss();
    }

    // ---------- Samples

    private void HandleDeflectTapped(float tapTime, float window)
    {
        if (missTime > -999f && tapTime - missTime <= lateLimit)
        {
            missTime = -999f;
            Record(Skill.Tap, Sample.Late);
        }
        previousTapTime = lastTapTime;
        lastTapTime = tapTime;
    }

    private void HandleDeflected(AttackDataSO attack)
    {
        FlushMiss();
        if (defense.LastDeflectWasCharged)
        {
            Record(Skill.Charge, Sample.ChargeHit);
            return;
        }
        if (attack == null || attack.AttackType != AttackType.Light) return;   // a Heavy tapped away by a card: no sample

        float lead = Time.time - lastTapTime;   // how long before the hit the tap was
        float reference = ReferenceTapWindow;
        Sample kind = lead <= reference * 0.75f ? Sample.Clean : lead <= reference ? Sample.Edge : Sample.Assisted;
        Record(Skill.Tap, kind);
    }

    private void HandleHitTaken(AttackDataSO attack)
    {
        FlushMiss();
        if (attack == null) return;
        if (attack.AttackType == AttackType.Heavy)
        {
            Record(Skill.Charge, Sample.ChargeMiss);
            return;
        }

        float lead = Time.time - lastTapTime;
        bool spammed = lead <= earlyLimit && lastTapTime - previousTapTime < deflectInput.SpamResetTime;
        if (spammed)
        {
            Record(Skill.Tap, Sample.Spam);
            return;
        }
        missKind = lead <= earlyLimit ? Sample.Early : Sample.Missed;
        missTime = Time.time;                    // becomes Late if a tap comes within lateLimit
    }

    private void HandleCounterExecuted() => Record(Skill.Counter, Sample.CounterHit);
    private void HandleCounterMissed() => Record(Skill.Counter, Sample.CounterMiss);

    private void FlushMiss()
    {
        if (missTime <= -999f) return;
        missTime = -999f;
        Record(Skill.Tap, missKind);
    }

    private void Record(Skill skill, Sample sample)
    {
        LastSkill = skill;
        LastSample = sample;
        float score = Score(sample);
        if (score >= 0f)
        {
            Track track = tracks[(int)skill];
            track.rate += smoothing * (score - track.rate);
            track.samples++;
            track.pending++;
        }
        SampleRecorded?.Invoke(skill, sample);
    }

    private static float Score(Sample sample)
    {
        switch (sample)
        {
            case Sample.Clean: case Sample.ChargeHit: case Sample.CounterHit: return 1f;
            case Sample.Edge: return 0.7f;
            case Sample.Assisted: return 0.4f;
            case Sample.Spam: return -1f;   // not counted
            default: return 0f;
        }
    }

    // ---------- Adjust (between Enemy turns)

    private void HandleEnemyTurnFinished()
    {
        FlushMiss();
        bool changed = false;
        for (int i = 0; i < tracks.Length; i++)
        {
            Track track = tracks[i];
            if (track.pending < minSamplesPerStep) continue;   // kept: they add up over the next turns
            track.pending = 0;
            if (track.rate >= deadZone.x && track.rate <= deadZone.y) continue;
            float step = Mathf.Clamp(gain * (targetRate - track.rate), -maxStepPerTurn, maxStepPerTurn);
            GetRange((Skill)i, out float min, out float max);
            float next = Mathf.Clamp(track.assist + step, min, max);
            if (Mathf.Approximately(next, track.assist)) continue;
            track.assist = next;
            changed = true;
        }
        if (!changed) return;
        Push();
        Save();
        AssistChanged?.Invoke();
    }

    private void GetRange(Skill skill, out float min, out float max)
    {
        switch (skill)
        {
            case Skill.Tap:
                float baseWindow = deflectInput != null ? deflectInput.BaseTapWindow : 0.35f;
                min = hardestTapWindow / baseWindow - 1f;
                max = easiestTapWindow / baseWindow - 1f;
                break;
            case Skill.Charge:
                // The charged base starts at the hardest limit (0.18 in the Inspector -> 0.20): range 0 ... easiest / hardest - 1.
                float baseCharged = Mathf.Max(deflectInput != null ? deflectInput.BaseChargedWindow : 0f, hardestChargedWindow);
                min = hardestChargedWindow / baseCharged - 1f;
                max = easiestChargedWindow / baseCharged - 1f;
                break;
            default:
                min = 0f;
                max = maxCounterBonus / counterBonusPerAssist;
                break;
        }
    }

    // Writes the windows into the player's components.
    private void Push()
    {
        float tap = isOn ? tracks[(int)Skill.Tap].assist : 0f;
        float charge = isOn ? tracks[(int)Skill.Charge].assist : 0f;
        float qte = isOn ? Mathf.Max(0f, tracks[(int)Skill.Counter].assist) : 0f;
        if (deflectInput != null)
        {
            deflectInput.TapWindowScale = 1f + tap;
            deflectInput.ChargedWindowScale = 1f + charge;
            deflectInput.ChargeToleranceScale = 1f + charge * 0.5f;
            // Absolute limits: the lessons' wider bases are scaled too, but never leave these.
            deflectInput.TapWindowLimits = isOn ? new Vector2(hardestTapWindow, easiestTapWindow) : new Vector2(0f, float.MaxValue);
            deflectInput.ChargedWindowLimits = isOn ? new Vector2(hardestChargedWindow, easiestChargedWindow) : new Vector2(0f, float.MaxValue);
        }
        if (counter != null) counter.AdaptiveWindow = qte * counterBonusPerAssist;
    }

    public void SetOn(bool on)
    {
        isOn = on;
        PlayerPrefs.SetInt(Key + "On", on ? 1 : 0);
        Push();
        AssistChanged?.Invoke();
    }

    // Debug / settings: forget everything measured (windows back to the Inspector values).
    public void ResetAll()
    {
        foreach (Track track in tracks)
        {
            track.rate = targetRate;
            track.assist = 0f;
            track.samples = 0;
            track.pending = 0;
        }
        ClearSaved();
        Push();
        AssistChanged?.Invoke();
    }

    public static void ClearSaved()
    {
        foreach (Skill skill in Enum.GetValues(typeof(Skill)))
        {
            PlayerPrefs.DeleteKey(Key + skill + ".Rate");
            PlayerPrefs.DeleteKey(Key + skill + ".Assist");
            PlayerPrefs.DeleteKey(Key + skill + ".Samples");
        }
        PlayerPrefs.DeleteKey(Key + "LastPlayed");
        PlayerPrefs.Save();
    }

    // ---------- Save

    private void Load()
    {
        isOn = PlayerPrefs.GetInt(Key + "On", isOn ? 1 : 0) == 1;
        bool isStale = false;
        string last = PlayerPrefs.GetString(Key + "LastPlayed", "");
        if (long.TryParse(last, out long ticks))
            isStale = (DateTime.UtcNow - new DateTime(ticks, DateTimeKind.Utc)).TotalDays > decayAfterDays;

        for (int i = 0; i < tracks.Length; i++)
        {
            Skill skill = (Skill)i;
            Track track = tracks[i];
            track.rate = PlayerPrefs.GetFloat(Key + skill + ".Rate", targetRate);
            track.assist = PlayerPrefs.GetFloat(Key + skill + ".Assist", 0f);
            track.samples = PlayerPrefs.GetInt(Key + skill + ".Samples", 0);
            track.pending = 0;
            if (isStale) track.assist *= 0.5f;   // a long break: the hands may have forgotten, half way back
            GetRange(skill, out float min, out float max);
            track.assist = Mathf.Clamp(track.assist, min, max);
        }
    }

    private void Save()
    {
        for (int i = 0; i < tracks.Length; i++)
        {
            Skill skill = (Skill)i;
            PlayerPrefs.SetFloat(Key + skill + ".Rate", tracks[i].rate);
            PlayerPrefs.SetFloat(Key + skill + ".Assist", tracks[i].assist);
            PlayerPrefs.SetInt(Key + skill + ".Samples", tracks[i].samples);
        }
        PlayerPrefs.SetString(Key + "LastPlayed", DateTime.UtcNow.Ticks.ToString());
        PlayerPrefs.Save();
    }
}
