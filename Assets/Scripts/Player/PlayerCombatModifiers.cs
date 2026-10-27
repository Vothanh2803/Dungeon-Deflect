using System;
using System.Collections.Generic;
using UnityEngine;

// Effects of Defense / Buff cards played in the chain. They help during the NEXT Enemy turn
// and are cleared when the following Player turn starts (PlayerTurnController.BeginPlayerTurn).
// Same effect from several cards: they stack, each one at half the strength of the one before (BuffStack, 10/10).
// Exception: Regen (Mending / Renewal) lasts several Player turns and every card adds its own heal-over-time;
// it is NOT cleared by ConsumeAndClear, TickRegen heals and counts it down at the start of each Player turn.
public class PlayerCombatModifiers : MonoBehaviour
{
    [Tooltip("Stacked damage reduction never goes over this.")]
    [SerializeField, Range(0f, 0.9f)] private float maxDamageReduction = 0.75f;

    private readonly BuffStack reductions = new BuffStack();
    private readonly BuffStack postureBonuses = new BuffStack();
    private readonly BuffStack windowBonuses = new BuffStack();
    private readonly BuffStack momentumBonuses = new BuffStack();
    private readonly BuffStack extraDraws = new BuffStack();

    public float DamageReduction => Mathf.Min(reductions.Total, maxDamageReduction);   // 0.2 = take 20% less damage
    public float PostureGainBonus => postureBonuses.Total;               // 0.25 = deflects build 25% more enemy Posture
    public float DeflectWindowBonus => windowBonuses.Total;              // seconds added to tap AND charged windows
    public bool TapDeflectsHeavy { get; private set; }                   // Immovable
    public int MomentumPerDeflectBonus => momentumBonuses.TotalRounded;  // Battle Rhythm
    public int ExtraDrawNextTurn => extraDraws.TotalRounded;             // Plan Ahead (used by the next Player turn)
    public float DamageTakenBonus { get; private set; }                  // Loop curse: 0.5 = take 50% more damage
    public bool IsMomentumBlocked { get; private set; }                  // Loop curse: no Momentum gained

    private struct RegenEffect
    {
        public int perTurn;
        public int turnsLeft;
    }
    private readonly List<RegenEffect> regens = new List<RegenEffect>();

    public int RegenPerTurn     // HP healed at the start of the next Player turn
    {
        get
        {
            int total = 0;
            foreach (RegenEffect regen in regens) total += regen.perTurn;
            return total;
        }
    }

    public int RegenTurnsLeft   // Player turns until the last Regen ends
    {
        get
        {
            int turns = 0;
            foreach (RegenEffect regen in regens) turns = Mathf.Max(turns, regen.turnsLeft);
            return turns;
        }
    }

    public bool HasDefenseEffect => DamageReduction > 0f || PostureGainBonus > 0f || DeflectWindowBonus > 0f || TapDeflectsHeavy;

    public event Action ModifiersChanged;

    public void ApplyCard(CardDataSO card)
    {
        if (card == null) return;

        if (card.CardType == CardType.Defense)
        {
            reductions.Add(card.DamageReduction);
            postureBonuses.Add(card.PostureGainBonus);
            windowBonuses.Add(card.DeflectWindowBonus);
            TapDeflectsHeavy |= card.TapDeflectsHeavy;
        }
        else if (card.CardType == CardType.Buff)
        {
            if (card.BuffKind == BuffKind.Momentum) momentumBonuses.Add(card.BuffValue);
            else if (card.BuffKind == BuffKind.Draw || card.BuffKind == BuffKind.Recycle) extraDraws.Add(card.BuffValue);
            else return;   // Heal / Sharpen are applied right away by the ChainExecutor
        }
        else return;

        ModifiersChanged?.Invoke();
    }

    // Loop curses (27/10): until the next Player turn starts.
    public void AddDamageTaken(float bonus)
    {
        if (bonus <= 0f) return;
        DamageTakenBonus += bonus;
        ModifiersChanged?.Invoke();
    }

    public void BlockMomentum()
    {
        IsMomentumBlocked = true;
        ModifiersChanged?.Invoke();
    }

    public void AddRegen(int perTurn, int turns)
    {
        if (perTurn <= 0 || turns <= 0) return;
        regens.Add(new RegenEffect { perTurn = perTurn, turnsLeft = turns });
        ModifiersChanged?.Invoke();
    }

    // Start of a Player turn: returns the HP to heal now and counts every Regen down (finished ones are removed).
    public int TickRegen()
    {
        if (regens.Count == 0) return 0;
        int heal = 0;
        for (int i = regens.Count - 1; i >= 0; i--)
        {
            RegenEffect regen = regens[i];
            heal += regen.perTurn;
            regen.turnsLeft--;
            if (regen.turnsLeft <= 0) regens.RemoveAt(i);
            else regens[i] = regen;
        }
        ModifiersChanged?.Invoke();
        return heal;
    }

    // Start of a Player turn: returns the extra cards to draw now, then clears every effect (not Regen).
    public int ConsumeAndClear()
    {
        int extraDraw = ExtraDrawNextTurn;

        reductions.Clear();
        postureBonuses.Clear();
        windowBonuses.Clear();
        TapDeflectsHeavy = false;
        momentumBonuses.Clear();
        DamageTakenBonus = 0f;
        IsMomentumBlocked = false;
        extraDraws.Clear();

        ModifiersChanged?.Invoke();
        return extraDraw;
    }
}
