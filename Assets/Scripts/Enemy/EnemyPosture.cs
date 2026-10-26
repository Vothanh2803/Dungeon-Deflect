using System;
using UnityEngine;

// Enemy Posture (claude/POSTURE_DESIGN.md, developer 18/10).
//   Deflect Light (tap or charged) +lightDeflectGain · charged deflect Heavy +heavyChargedGain
//   (x (1 + Defense card Posture bonus), rounded up) · player hit -hitTakenLoss.
//   Attack card hits (developer 25/10): + damage x attackHitRatio, at most attackHitCap per hit (below a Light deflect).
//   No loss at turn changes (developer 18/10): the bar keeps its value between turns.
//   Full = locked: deflects add nothing (a hit still takes some).
// The Counter only opens when the bar is full (PlayerDefense asks IsFull AFTER raising Deflected, so the deflect that
// fills the bar counts). When it opens, the bar breaks (PostureBroken) and goes back to 0, whatever the QTE result.
[DisallowMultipleComponent]
public class EnemyPosture : MonoBehaviour
{
    [SerializeField, Min(1)] private int maxPosture = 80;
    [SerializeField, Min(0)] private int lightDeflectGain = 10;
    [Tooltip("Charged deflect of a Heavy attack. A tap on a Heavy (Immovable) gives the Light amount.")]
    [SerializeField, Min(0)] private int heavyChargedGain = 20;
    [SerializeField, Min(0)] private int hitTakenLoss = 10;
    [Tooltip("Posture per point of damage of an Attack card hit (rounded). Quick Slash 6 -> 2, Heavy Cleave 12 -> 5.")]
    [SerializeField, Min(0f)] private float attackHitRatio = 0.4f;
    [Tooltip("Most Posture one Attack hit can give: keep it below the Light deflect gain.")]
    [SerializeField, Min(0)] private int attackHitCap = 8;

    private int current;
    private PlayerController player;
    private PlayerDefense defense;

    public int Current => current;
    public int Max => maxPosture;
    public float Ratio => maxPosture > 0 ? (float)current / maxPosture : 0f;
    public bool IsFull => current >= maxPosture;

    public event Action<int, int> PostureChanged;   // old, new
    public event Action<int> PostureBroken;         // value before the break (the bar is 0 afterwards)

    private void Start()
    {
        player = FindAnyObjectByType<PlayerController>();
        defense = player != null ? player.PlayerDefense : null;
        if (defense != null)
        {
            defense.Deflected += HandleDeflected;
            defense.HitTaken += HandleHitTaken;
            defense.CounterTriggered += HandleCounterTriggered;
        }
        else Debug.LogError("EnemyPosture can't find PlayerDefense", this);
    }

    private void OnDestroy()
    {
        if (defense != null)
        {
            defense.Deflected -= HandleDeflected;
            defense.HitTaken -= HandleHitTaken;
            defense.CounterTriggered -= HandleCounterTriggered;
        }
    }

    private void HandleDeflected(AttackDataSO attack)
    {
        if (IsFull || attack == null) return;

        bool isChargedHeavy = attack.AttackType == AttackType.Heavy && defense.LastDeflectWasCharged;
        int gain = isChargedHeavy ? heavyChargedGain : lightDeflectGain;
        PlayerCombatModifiers modifiers = player.PlayerCombatModifiers;
        float bonus = (modifiers != null ? modifiers.PostureGainBonus : 0f) + RunUpgrades.Percent(UpgradeKind.Posture);   // + POSTURE upgrade
        // Round up (Riposte: 10 x 1.25 = 12.5 -> 13); the small margin keeps 20 x 1.35 = 27.000001 at 27.
        SetCurrent(current + Mathf.CeilToInt(gain * (1f + bonus) - 0.001f));
    }

    private void HandleHitTaken(AttackDataSO attack) => SetCurrent(current - hitTakenLoss);

    // The Counter QTE opens (bar full + charged deflect of a Heavy ticked "Can Counter"): BREAK, back to 0.
    private void HandleCounterTriggered(AttackDataSO attack)
    {
        int before = current;
        current = 0;
        PostureBroken?.Invoke(before);
    }

    // ChainExecutor, on every Attack hit that dealt damage (a blocked hit gives nothing). Full = locked, as for deflects.
    // bonus: Focus / Fury Posture per hit (27/10), added after the per-hit cap.
    public void AddFromAttack(int damage, int bonus = 0)
    {
        if (IsFull || damage <= 0) return;
        SetCurrent(current + Mathf.Min(attackHitCap, Mathf.RoundToInt(damage * attackHitRatio)) + Mathf.Max(0, bonus));
    }

    // Tutorial: set the bar directly (clamped 0..max), with the usual PostureChanged animation.
    public void SetValue(int value) => SetCurrent(value);

    private void SetCurrent(int value)
    {
        value = Mathf.Clamp(value, 0, maxPosture);
        if (value == current) return;
        int before = current;
        current = value;
        PostureChanged?.Invoke(before, current);
    }

#if UNITY_EDITOR
    public void EditorSetMax(int value) => maxPosture = Mathf.Max(1, value);
#endif
}
