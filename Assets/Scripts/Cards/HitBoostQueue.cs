using System.Collections.Generic;
using UnityEngine;

// Focus / Fury: extra damage waiting for the next hits of the chain, one entry per hit, in order.
// A card adds its boost to each of its next BoostedHits hits (several cards add up hit by hit):
//   boosted hit = damage + damage x BoostPercent % + BuffValue   (damage = card hit + Whetstone)
//   Focus: +60% on 1 hit · Fury: +30% and +5 on 3 hits -> a bigger hit gets a bigger boost.
// Used by ChainExecutor (real hits) and ChainSystem.PreviewDamage (same rule, so the preview matches).
public sealed class HitBoostQueue
{
    private struct Boost
    {
        public int flat;
        public int percent;
    }

    private readonly List<Boost> boosts = new List<Boost>();

    public void Clear() => boosts.Clear();

    public void Add(CardDataSO card)
    {
        if (card == null || card.BuffKind != BuffKind.Empower) return;
        for (int i = 0; i < card.BoostedHits; i++)
        {
            if (i >= boosts.Count) boosts.Add(new Boost());
            Boost boost = boosts[i];
            boost.percent += card.BoostPercent;
            boost.flat += card.BuffValue;
            boosts[i] = boost;
        }
    }

    // Damage of the next hit with its boost; the boost is used up.
    public int Apply(int damage)
    {
        if (boosts.Count == 0) return damage;
        Boost boost = boosts[0];
        boosts.RemoveAt(0);
        return damage + Mathf.RoundToInt(damage * boost.percent / 100f) + boost.flat;
    }
}
