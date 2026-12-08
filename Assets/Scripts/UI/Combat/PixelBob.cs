using UnityEngine;
using UnityEngine.UI;

// Gentle stepped bob (selected items, the next empty chain slot).
public class PixelBob : MonoBehaviour
{
    [SerializeField] private float amplitude = 4f;
    [SerializeField, Min(0.05f)] private float period = 0.8f;

    private RectTransform rect;
    private Vector2 basePosition;

    private void OnEnable()
    {
        rect = transform as RectTransform;
        if (rect != null) basePosition = rect.anchoredPosition;
    }

    private void OnDisable()
    {
        if (rect != null) rect.anchoredPosition = basePosition;
    }

    private void Update()
    {
        if (rect == null) return;
        float step = Mathf.Repeat(Time.unscaledTime, period) < period * 0.5f ? amplitude : 0f;
        Vector2 position = basePosition + new Vector2(0f, step);
        // 08/12 perf: only on a step (a RectTransform write re-batches the whole canvas, even with the same value)
        if (rect.anchoredPosition != position) rect.anchoredPosition = position;
    }
}
