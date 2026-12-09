using System;
using UnityEngine;

public class MomentumSystem : MonoBehaviour
{
    [SerializeField] private PlayerController playerController;

    [Header("Gains")]
    [SerializeField, Min(0)] private int tapDeflectGain = 1;
    [SerializeField, Min(0)] private int chargedLightGain = 2;
    [SerializeField, Min(0)] private int chargedHeavyGain = 3;
    [SerializeField, Min(0)] private int counterGain = 5;
    [Tooltip("Hit by an enemy attack (Light or Heavy, every hit of a multi-hit attack).")]
    [SerializeField, Min(0)] private int hitTakenGain = 1;
    [Tooltip("Every hit of an enemy combo deflected (none taken).")]
    [SerializeField, Min(0)] private int perfectComboGain = 3;
    [Tooltip("A combo needs at least this many hits to give PERFECT (a lone Heavy does not).")]
    [SerializeField, Min(1)] private int perfectMinHits = 2;

    [Header("Limits")]
    [SerializeField, Min(0)] private int startingMomentum = 0;
    [Tooltip("Most Momentum the player can store = the most expensive chain: slot 4 (10) + slot 5 (15) " +
             "+ 3 compile links x 4 (a 3-card compile + a 2-card compile) = 37.")]
    [SerializeField, Min(1)] private int maxMomentum = 37;

    private int current;
    private PlayerDefense defense;
    private PlayerCounterSystem counterSystem;
    private PlayerCombatModifiers modifiers;
    private EnemyTurnManager enemyTurns;
    private int comboHitsLeft;    // hits of the running enemy combo not deflected yet
    private bool isComboClean;    // no hit taken in the running combo

    public int Current => current;
    public int MaxMomentum => maxMomentum;
    public bool IsFull => current >= maxMomentum;

    // (newValue, delta). delta > 0 = gained, < 0 = spent.
    public event Action<int, int> MomentumChanged;
    // A gain hit the cap: (amount lost).
    public event Action<int> MomentumCapped;
    public event Action<int> MomentumBlocked;   // a gain lost to the Loop curse "no Momentum" (amount)
    // A whole enemy combo deflected: (Momentum given).
    public event Action<int> PerfectCombo;

    private void Awake()
    {
        if (playerController == null) playerController = GetComponent<PlayerController>();
        current = Mathf.Min(startingMomentum, maxMomentum);
    }

    private void OnEnable()
    {
        if (playerController == null)
        {
            Debug.LogError("MomentumSystem can't find PlayerController", this);
            return;
        }

        defense = playerController.PlayerDefense;
        counterSystem = playerController.PlayerCounterSystem;
        modifiers = playerController.PlayerCombatModifiers;

        if (defense != null)
        {
            defense.Deflected += HandleDeflected;
            defense.HitTaken += HandleHitTaken;
        }
        if (counterSystem != null) counterSystem.CounterExecuted += HandleCounterExecuted;
    }

    private void OnDisable()
    {
        if (defense != null)
        {
            defense.Deflected -= HandleDeflected;
            defense.HitTaken -= HandleHitTaken;
        }
        if (counterSystem != null) counterSystem.CounterExecuted -= HandleCounterExecuted;
    }

    private void Start()
    {
        enemyTurns = FindAnyObjectByType<EnemyTurnManager>();
        if (enemyTurns != null) enemyTurns.EnemyComboStarted += HandleComboStarted;
    }

    private void OnDestroy()
    {
        if (enemyTurns != null) enemyTurns.EnemyComboStarted -= HandleComboStarted;
    }

    public bool CanAfford(int cost) => cost <= current;

    public bool TrySpend(int cost)
    {
        if (cost < 0 || cost > current) return false;
        if (cost == 0) return true;

        current -= cost;
        MomentumChanged?.Invoke(current, -cost);
        return true;
    }

    // Refunds and rewards (never above maxMomentum).
    public void Add(int amount)
    {
        if (amount <= 0) return;
        if (modifiers != null && modifiers.IsMomentumBlocked)
        {
            MomentumBlocked?.Invoke(amount);
            return;
        }

        int gained = Mathf.Clamp(maxMomentum - current, 0, amount);
        if (gained > 0)
        {
            current += gained;
            MomentumChanged?.Invoke(current, gained);
        }
        if (gained < amount) MomentumCapped?.Invoke(amount - gained);
    }

    // ---------- Event handlers ----------

    private void HandleDeflected(AttackDataSO attack)
    {
        int gain;
        if (!defense.LastDeflectWasCharged) gain = tapDeflectGain;
        else gain = attack.AttackType == AttackType.Heavy ? chargedHeavyGain : chargedLightGain;

        if (modifiers != null) gain += modifiers.MomentumPerDeflectBonus;

        bool isPerfect = false;
        if (isComboClean && comboHitsLeft > 0)
        {
            comboHitsLeft--;
            if (comboHitsLeft == 0)
            {
                isComboClean = false;         // once per combo
                isPerfect = true;
                PerfectCombo?.Invoke(perfectComboGain);
            }
        }
        Add(isPerfect ? gain + perfectComboGain : gain);
    }

    private void HandleComboStarted(int hits)
    {
        comboHitsLeft = hits;
        isComboClean = hits >= perfectMinHits;
    }

    private void HandleCounterExecuted() => Add(counterGain);

    private void HandleHitTaken(AttackDataSO attack)
    {
        isComboClean = false;
        Add(hitTakenGain);
    }
}
