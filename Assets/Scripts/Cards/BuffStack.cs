using System.Collections.Generic;
using UnityEngine;

// Same effect from several cards (developer 10/10): they stack, each one at HALF the strength of the one before.
// Sorted strongest first, so the order in the chain doesn't matter:
//   total = v1 + v2 x 0.5 + v3 x 0.25 + ...     e.g. Guard Stance x2: 20% + 10% = 30%; Immovable + Thorn Shield: 40% + 15%.
// Used for every Defense value, Whetstone, Battle Rhythm and Plan Ahead. (Regen, Focus and Fury are not capped this
// way: each card is its own heal-over-time / its own boosted hits.)
public sealed class BuffStack
{
    public const float Falloff = 0.5f;

    private readonly List<float> values = new List<float>();

    public int Count => values.Count;

    public void Add(float value)
    {
        if (value > 0f) values.Add(value);
    }

    public void Clear() => values.Clear();

    public float Total
    {
        get
        {
            if (values.Count == 0) return 0f;
            List<float> sorted = new List<float>(values);
            sorted.Sort((a, b) => b.CompareTo(a));
            float total = 0f, weight = 1f;
            foreach (float value in sorted)
            {
                total += value * weight;
                weight *= Falloff;
            }
            return total;
        }
    }

    // Whole-number values (counter damage, Whetstone, Momentum, cards): halves round up (3 + 1.5 -> 5).
    public int TotalRounded => Mathf.FloorToInt(Total + 0.5f);
}
