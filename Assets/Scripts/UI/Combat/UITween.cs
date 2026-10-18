using DG.Tweening;
using UnityEngine;

// Small DOTween helpers shared by the combat UI. Real time (SetUpdate(true)): they keep moving in slow motion / hitstop.
public static class UITween
{
    // "Bounce": grows to peakScale fast, then snaps back to 1 with a small overshoot below 1 (OutBack).
    // Scales around the target's pivot. Kill the previous bounce of the same target before starting a new one:
    //   bounceTween?.Kill(); bounceTween = UITween.Bounce(rect, 1.4f);
    public static Sequence Bounce(Transform target, float peakScale, float growTime = 0.07f, float settleTime = 0.28f)
    {
        target.localScale = Vector3.one;
        return DOTween.Sequence().SetUpdate(true).SetLink(target.gameObject)
            .Append(target.DOScale(peakScale, growTime).SetEase(Ease.OutQuad))
            .Append(target.DOScale(1f, settleTime).SetEase(Ease.OutBack));
    }

    // Same bounce, but around the centre of the rect whatever its pivot (a bar anchored by its corner).
    // The rect is moved while it scales; killing it half-way and starting again puts it back in place.
    public static Sequence BounceAroundCenter(RectTransform target, float peakScale, float growTime = 0.07f, float settleTime = 0.28f)
    {
        Vector2 size = target.rect.size;
        Vector2 pivotToCenter = new Vector2((0.5f - target.pivot.x) * size.x, (0.5f - target.pivot.y) * size.y);
        Vector2 basePosition = target.anchoredPosition - pivotToCenter * (1f - target.localScale.x);   // undo a cut bounce

        float scale = 1f;
        void Apply(float value)
        {
            scale = value;
            target.localScale = new Vector3(value, value, 1f);
            target.anchoredPosition = basePosition + pivotToCenter * (1f - value);
        }

        Apply(1f);
        return DOTween.Sequence().SetUpdate(true).SetLink(target.gameObject)
            .Append(DOTween.To(() => scale, Apply, peakScale, growTime).SetEase(Ease.OutQuad))
            .Append(DOTween.To(() => scale, Apply, 1f, settleTime).SetEase(Ease.OutBack));
    }
}
