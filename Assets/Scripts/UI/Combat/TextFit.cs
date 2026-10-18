using TMPro;
using UnityEngine;

// Keeps a one-line label inside its box with the pixel font (Galmuri7, font asset sampled at 8 px):
//   1. the given size if the text fits;
//   2. else the biggest smaller size that is a whole multiple of PixelStep (stays crisp: 1 font px = n screen px);
//   3. at minSize, squeeze the letter spacing (at most maxSqueeze) - the last resort before overflowing.
// Width is measured with TMP's preferred width, so it works for any text set at runtime ("+30%+5", names...).
public static class TextFit
{
    public const float PixelStep = 8f;

    public static void FitOneLine(TMP_Text label, float startSize, float maxWidth, float minSize = 16f, float maxSqueeze = 30f)
    {
        if (label == null) return;
        label.characterSpacing = 0f;
        label.fontSize = startSize;
        if (maxWidth <= 0f || Width(label) <= maxWidth) return;

        float size = Mathf.Floor(startSize / PixelStep) * PixelStep;
        if (size >= startSize) size -= PixelStep;
        for (; size >= minSize; size -= PixelStep)
        {
            label.fontSize = size;
            if (Width(label) <= maxWidth) return;
        }

        label.fontSize = Mathf.Max(minSize, PixelStep);
        int gaps = Mathf.Max(1, label.text.Length - 1);
        float spacing = (Width(label) - maxWidth) / gaps / label.fontSize * 100f;   // characterSpacing is in em / 100
        label.characterSpacing = -Mathf.Min(spacing, maxSqueeze);
    }

    private static float Width(TMP_Text label) => label.GetPreferredValues(label.text, 9999f, 9999f).x;
}
