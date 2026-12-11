using UnityEngine;
using UnityEngine.UI;

// "Hold to see the details": a light white layer with exactly the shape of a UI graphic (a card frame, the compile
// link icon) that fills it from the bottom up while it is held. The shape comes from the graphic's own sprite through
// a Mask (its transparent pixels stay clear). Made on first use, under the host; nothing in the scene.
public sealed class HoldFillOverlay
{
    public const float StartDelay = 0.1f;   // a quick tap never shows it
    private const float FullAt = 0.8f;      // full at this share of the hold time: the whole shape shows before it opens
    private static readonly Color FillColor = new Color(0.82f, 0.84f, 0.9f, 0.25f);   // soft light grey, see-through

    private readonly RectTransform host;
    private readonly Image shape;
    private readonly float pixelStep;
    private RectTransform root;
    private Image maskImage;
    private RectTransform fill;
    private readonly RectTransform[] solidAreas;   // see-through holes of the shape that must be covered too
    private RectTransform[] patches;
    private Color color = FillColor;
    private Image fillImage;
    private Image[] patchImages;

    // Another colour (CardView.SetFlash: a flat white / purple silhouette of the card).
    public void SetColor(Color newColor)
    {
        color = newColor;
        if (fillImage != null) fillImage.color = color;
        if (patchImages != null) foreach (Image patch in patchImages) if (patch != null) patch.color = color;
    }

    // host: the rect it covers (the overlay is stretched over it); shape: the Image whose sprite gives the outline;
    // solidAreas: rects (children of host) where the sprite is see-through but the layer must still cover (the card
    // frame's art window, drawn by the art image).
    public HoldFillOverlay(RectTransform host, Image shape, float pixelStep, params RectTransform[] solidAreas)
    {
        this.host = host;
        this.shape = shape;
        this.pixelStep = Mathf.Max(1f, pixelStep);
        this.solidAreas = solidAreas ?? new RectTransform[0];
    }

    // Progress of a hold that fires after holdTime (real seconds since the press).
    public void SetHeld(float heldSeconds, float holdTime) => Set(Progress(heldSeconds, holdTime));

    public static float Progress(float heldSeconds, float holdTime) =>
        (heldSeconds - StartDelay) / Mathf.Max(0.01f, holdTime * FullAt - StartDelay);

    // 0 (or less) hides it, 1 = full.
    public void Set(float progress)
    {
        if (progress <= 0f || host == null)
        {
            if (root != null) root.gameObject.SetActive(false);
            if (patches != null) foreach (RectTransform patch in patches) if (patch != null) patch.gameObject.SetActive(false);
            return;
        }
        if (root == null) Build();

        maskImage.sprite = shape != null ? shape.sprite : null;
        if (shape != null)
        {
            maskImage.type = shape.type;
            maskImage.preserveAspect = shape.preserveAspect;
        }
        if (!root.gameObject.activeSelf) root.gameObject.SetActive(true);
        root.SetAsLastSibling();

        float full = host.rect.height;
        float height = progress >= 1f ? full : Mathf.Min(full, Mathf.Ceil(progress * full / pixelStep) * pixelStep);   // whole art px
        fill.sizeDelta = new Vector2(0f, height);

        // The holes: plain rectangles over each area, filled up to the same line (from the host's bottom).
        Vector3[] corners = new Vector3[4];
        for (int i = 0; i < patches.Length; i++)
        {
            RectTransform area = solidAreas[i];
            if (area == null || !area.gameObject.activeInHierarchy)
            {
                patches[i].gameObject.SetActive(false);
                continue;
            }
            area.GetWorldCorners(corners);
            Vector2 min = (Vector2)host.InverseTransformPoint(corners[0]) - host.rect.min;   // from the host's bottom-left
            Vector2 max = (Vector2)host.InverseTransformPoint(corners[2]) - host.rect.min;
            float covered = Mathf.Clamp(height - min.y, 0f, max.y - min.y);
            patches[i].gameObject.SetActive(covered > 0f);
            patches[i].anchoredPosition = min;
            patches[i].sizeDelta = new Vector2(max.x - min.x, covered);
            patches[i].SetAsLastSibling();
        }
    }

    private void Build()
    {
        GameObject maskObject = new GameObject("HoldFill", typeof(RectTransform), typeof(Image), typeof(Mask));
        maskObject.layer = host.gameObject.layer;
        root = (RectTransform)maskObject.transform;
        root.SetParent(host, false);
        root.anchorMin = Vector2.zero;
        root.anchorMax = Vector2.one;
        root.offsetMin = Vector2.zero;
        root.offsetMax = Vector2.zero;
        maskImage = maskObject.GetComponent<Image>();
        maskImage.raycastTarget = false;
        maskObject.GetComponent<Mask>().showMaskGraphic = false;

        GameObject fillObject = new GameObject("Fill", typeof(RectTransform), typeof(Image));
        fillObject.layer = host.gameObject.layer;
        fill = (RectTransform)fillObject.transform;
        fill.SetParent(root, false);
        fill.anchorMin = new Vector2(0f, 0f);   // bottom edge, full width: its height grows upward
        fill.anchorMax = new Vector2(1f, 0f);
        fill.pivot = new Vector2(0.5f, 0f);
        fill.anchoredPosition = Vector2.zero;
        fillImage = fillObject.GetComponent<Image>();
        fillImage.color = color;
        fillImage.raycastTarget = false;
        root.gameObject.SetActive(false);

        patches = new RectTransform[solidAreas.Length];
        patchImages = new Image[solidAreas.Length];
        for (int i = 0; i < patches.Length; i++)
        {
            GameObject patchObject = new GameObject("HoldFillPatch", typeof(RectTransform), typeof(Image));
            patchObject.layer = host.gameObject.layer;
            RectTransform patch = (RectTransform)patchObject.transform;
            patch.SetParent(host, false);
            patch.anchorMin = patch.anchorMax = patch.pivot = Vector2.zero;   // placed from the host's bottom-left
            Image patchImage = patchObject.GetComponent<Image>();
            patchImage.color = color;
            patchImages[i] = patchImage;
            patchImage.raycastTarget = false;
            patchObject.SetActive(false);
            patches[i] = patch;
        }
    }
}
