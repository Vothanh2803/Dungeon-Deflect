using System.Collections.Generic;
using UnityEngine;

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
