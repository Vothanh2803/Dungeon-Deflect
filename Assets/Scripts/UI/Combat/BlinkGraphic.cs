using UnityEngine;
using UnityEngine.UI;

// Blinks a Graphic between two alphas in steps (pixel style: no smooth fade).
[RequireComponent(typeof(Graphic))]
public class BlinkGraphic : MonoBehaviour
{
    [SerializeField, Min(0.05f)] private float period = 0.5f;
    [SerializeField, Range(0f, 1f)] private float lowAlpha = 0.35f;

    private Graphic graphic;
    private float highAlpha = 1f;

    private void Awake()
    {
        graphic = GetComponent<Graphic>();
        highAlpha = graphic.color.a;
    }

    private void OnDisable()
    {
        if (graphic != null) SetAlpha(highAlpha);
    }

    private void Update()
    {
        bool isHigh = Mathf.Repeat(Time.unscaledTime, period) < period * 0.5f;
        SetAlpha(isHigh ? highAlpha : lowAlpha * highAlpha);
    }

    private void SetAlpha(float alpha)
    {
        Color color = graphic.color;
        if (Mathf.Approximately(color.a, alpha)) return;   // 08/12 perf: a colour write dirties the canvas
        color.a = alpha;
        graphic.color = color;
    }
}
