using System;
using UnityEngine;

public class PlayerCounterSystem : MonoBehaviour
{
    [SerializeField] private PlayerController playerController;
    // 18/10: the Counter only opens on a full Posture bar, so the QTE is easier than before (0.6 / 0.3 / 0.05).
    [SerializeField, Min(0.01f)] private float approachDuration = 0.8f;
    [SerializeField, Min(0.01f)] private float successWindow = 0.45f;
    [SerializeField, Min(0f)] private float earlyTolerance = 0.08f;
    [Tooltip("Base damage dealt to the enemy on the CounterAttack hit frame.")]
    [SerializeField, Min(0f)] private float counterDamage = 25f;
    [Tooltip("Plus this part of the enemy's MAX HP (0.2 = 20%), rounded (claude/POSTURE_DESIGN.md).")]
    [SerializeField, Range(0f, 1f)] private float enemyMaxHPPercent = 0.2f;

    // 25 + 20% of the enemy's max HP: Bone Knight 90 -> 43, Dark Knight 300 -> 85.
    // x (1 + COUNTER upgrade), rounded.
    public float GetCounterDamage(float enemyMaxHP)
        => Mathf.Round((counterDamage + Mathf.Round(enemyMaxHP * enemyMaxHPPercent)) * (1f + RunUpgrades.Percent(UpgradeKind.Counter)));

    // Tutorial lesson (05/11): extra seconds on both sides of the ring's touch (0 = normal).
    public float AssistWindow { get; set; }
    // Adaptive Assist (08/12): extra seconds on both sides too, never below 0 (the Counter is never made harder).
    public float AdaptiveWindow { get; set; }
    private float SuccessWindow => successWindow + AssistWindow + AdaptiveWindow;
    private float EarlyTolerance => earlyTolerance + AssistWindow + AdaptiveWindow;

    private float startTime;
    private float TouchTime => startTime + approachDuration;
    private float VanishTime => TouchTime + SuccessWindow;
    
    private bool isActive;
    public bool IsActive => isActive;

    // Tutorial (25/10): the QTE can be held still while a hint is read. Its clock does not run and presses are ignored.
    private bool isPaused;
    public bool IsPaused => isPaused;
    public event Action<bool> PausedChanged;

    public event Action<float, float> CounterStarted;
    public event Action CounterExecuted;
    public event Action CounterMissed;

    void Awake()
    {
        if (playerController == null) playerController = GetComponent<PlayerController>();
    }

    void OnEnable()
    {
        playerController.PlayerDefense.CounterTriggered += HandleCounterTriggered;
    }

    void OnDisable()
    {
        playerController.PlayerDefense.CounterTriggered -= HandleCounterTriggered;
        if (isActive) isActive = false;
    }

    void Update()
    {
        if (isActive && isPaused)
        {
            startTime += Time.unscaledDeltaTime;   // the clock stands still
            return;
        }
        if (isActive && Time.unscaledTime >= VanishTime)
        {
            Resolve(false);
        }
    }

    private void HandleCounterTriggered(AttackDataSO attackData)
    {
        if (isActive) return;

        startTime = Time.unscaledTime;
        isActive = true;
        isPaused = false;
        CounterStarted?.Invoke(approachDuration, SuccessWindow);
    }

    public void Pause() => SetPaused(true);
    public void Resume() => SetPaused(false);

    private void SetPaused(bool paused)
    {
        if (!isActive || isPaused == paused) return;
        isPaused = paused;
        PausedChanged?.Invoke(paused);
    }

    public void TryPress()
    {
        if (!isActive || isPaused) return;

        float pressTime = Time.unscaledTime;
        Resolve(pressTime >= TouchTime - EarlyTolerance && pressTime < VanishTime);
    }

    private void Resolve(bool isSuccess)
    {
        if (!isActive) return;

        isActive = false;
        isPaused = false;

        if (isSuccess) CounterExecuted?.Invoke();
        else CounterMissed?.Invoke();
    }

}
