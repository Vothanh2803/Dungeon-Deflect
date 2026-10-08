using UnityEngine;
using UnityEngine.UI;

// A UI circle drawn as a mesh, no sprite needed.
//   thickness <= 0  -> filled disc
//   thickness  > 0  -> ring whose stroke stays the same thickness at ANY size
//                      (a scaled ring sprite would get a thicker / thinner stroke).
// The diameter is the smaller side of the RectTransform, so animate sizeDelta to grow / shrink it.
[RequireComponent(typeof(CanvasRenderer))]
public class UICircle : MaskableGraphic
{
    [Tooltip("Stroke thickness in canvas units. 0 = filled disc.")]
    [SerializeField, Min(0f)] private float thickness = 0f;
    [SerializeField, Range(12, 128)] private int segments = 64;

    public float Thickness
    {
        get => thickness;
        set { thickness = Mathf.Max(0f, value); SetVerticesDirty(); }
    }

    protected override void OnPopulateMesh(VertexHelper vh)
    {
        vh.Clear();

        Rect rect = GetPixelAdjustedRect();
        float outerRadius = Mathf.Min(rect.width, rect.height) * 0.5f;
        if (outerRadius <= 0f) return;

        float innerRadius = thickness <= 0f ? 0f : Mathf.Max(0f, outerRadius - thickness);
        Vector2 center = rect.center;
        float step = 2f * Mathf.PI / segments;

        UIVertex vertex = UIVertex.simpleVert;
        vertex.color = color;

        // One outer + one inner vertex per angle, then two triangles between neighbours.
        for (int i = 0; i <= segments; i++)
        {
            Vector2 dir = new Vector2(Mathf.Cos(i * step), Mathf.Sin(i * step));

            vertex.position = center + dir * outerRadius;
            vh.AddVert(vertex);
            vertex.position = center + dir * innerRadius;
            vh.AddVert(vertex);
        }

        for (int i = 0; i < segments; i++)
        {
            int outer0 = i * 2, inner0 = outer0 + 1, outer1 = outer0 + 2, inner1 = outer0 + 3;
            vh.AddTriangle(outer0, outer1, inner0);
            vh.AddTriangle(inner0, outer1, inner1);
        }
    }

#if UNITY_EDITOR
    protected override void OnValidate()
    {
        base.OnValidate();
        SetVerticesDirty();
    }
#endif
}
