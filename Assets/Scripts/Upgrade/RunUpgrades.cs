using System;
using System.Collections.Generic;
using UnityEngine;

// The upgrades the player has taken in THIS run of a stage (claude/UPGRADE_DESIGN.md). Plain static state: it starts
// empty when a stage starts (UpgradeDirector.Awake -> Begin) and is never saved (back to the menu = gone).
// Every system that an upgrade changes asks here, so nothing is copied into the card buffs (those are cleared every turn):
//   Attack -> ChainExecutor / ChainSystem.PreviewDamage, Posture -> EnemyPosture, Counter -> PlayerCounterSystem,
//   Momentum -> PlayerTurnController.DrawOneCost / ChainSystem.LinkCost / GetSlotCost, MaxHP -> UpgradeDirector.
public static class RunUpgrades
{
    private static readonly int[] levels = new int[Enum.GetValues(typeof(UpgradeKind)).Length];
    private static readonly List<UpgradeKind> taken = new List<UpgradeKind>();   // order of first pick (HUD chips)
    private static UpgradeCatalogSO catalog;

    public static event Action<UpgradeKind, int> UpgradeApplied;   // (kind, new level)
    public static event Action Cleared;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        Array.Clear(levels, 0, levels.Length);
        taken.Clear();
        catalog = null;
        UpgradeApplied = null;
        Cleared = null;
    }

    public static UpgradeCatalogSO Catalog => catalog;
    public static IReadOnlyList<UpgradeKind> Taken => taken;
    public static int GetLevel(UpgradeKind kind) => levels[(int)kind];

    // A new run of a stage: no upgrades.
    public static void Begin(UpgradeCatalogSO upgradeCatalog)
    {
        catalog = upgradeCatalog;
        Array.Clear(levels, 0, levels.Length);
        taken.Clear();
        Cleared?.Invoke();
    }

    public static void Apply(UpgradeKind kind)
    {
        int index = (int)kind;
        if (levels[index] >= UpgradeCatalogSO.MaxLevel) return;
        levels[index]++;
        if (!taken.Contains(kind)) taken.Add(kind);
        UpgradeApplied?.Invoke(kind, levels[index]);
    }

    // Up to `count` different kinds still below level III (in a random order), each offered at its next level.
    // excluded: kinds never offered in this stage (light-only stages: POSTURE / COUNTER, developer 08/12).
    public static List<UpgradeKind> Roll(int count, ICollection<UpgradeKind> excluded = null)
    {
        List<UpgradeKind> open = new List<UpgradeKind>();
        foreach (UpgradeKind kind in Enum.GetValues(typeof(UpgradeKind)))
            if (GetLevel(kind) < UpgradeCatalogSO.MaxLevel && (catalog == null || catalog.Get(kind) != null)
                && (excluded == null || !excluded.Contains(kind))) open.Add(kind);
        for (int i = open.Count - 1; i > 0; i--)
        {
            int j = UnityEngine.Random.Range(0, i + 1);
            (open[i], open[j]) = (open[j], open[i]);
        }
        if (open.Count > count) open.RemoveRange(count, open.Count - count);
        return open;
    }

    // ---------- Effects ----------

    // Total bonus of a % upgrade at its current level (0.2 = +20%). 0 without the upgrade.
    public static float Percent(UpgradeKind kind)
    {
        int level = GetLevel(kind);
        if (level == 0 || catalog == null) return 0f;
        UpgradeCatalogSO.Entry entry = catalog.Get(kind);
        return entry != null ? entry.GetPercent(level) : 0f;
    }

    // One hit of an Attack card: damage x (1 + ATTACK upgrade % + chain buff %). 27/10: the % add up, never multiply.
    public static int ApplyAttack(int damage, float extraPercent = 0f)
    {
        float bonus = Percent(UpgradeKind.Attack) + Mathf.Max(0f, extraPercent);
        return bonus > 0f ? Mathf.RoundToInt(damage * (1f + bonus)) : damage;
    }

    public static int DrawCost(int baseCost)
        => GetLevel(UpgradeKind.Momentum) >= 1 && catalog != null ? Mathf.Min(baseCost, catalog.DrawCost) : baseCost;

    public static int LinkCost(int baseCost)
        => GetLevel(UpgradeKind.Momentum) >= 2 && catalog != null ? Mathf.Min(baseCost, catalog.LinkCost) : baseCost;

    // Chain slot 4 / 5 (index 3 / 4).
    public static int SlotCost(int slotIndex, int baseCost)
    {
        if (baseCost <= 0 || GetLevel(UpgradeKind.Momentum) < 3 || catalog == null) return baseCost;
        if (slotIndex == 3) return Mathf.Min(baseCost, catalog.Slot4Cost);
        if (slotIndex == 4) return Mathf.Min(baseCost, catalog.Slot5Cost);
        return baseCost;
    }
}
