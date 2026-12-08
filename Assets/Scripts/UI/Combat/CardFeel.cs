using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

// "Living" hand cards (developer 22/10, claude/GAME_FEEL.md). Added by HandView to every hand card at runtime.
//   - the card's look moves on an inner "Visual" child (HandView keeps moving the card itself: layout, fly in / out);
//     a transparent hit area stays on the card, so a lifted card never flickers in and out of the pointer;
//   - pointed at (mouse) or pressed (touch): lifts, grows a little, tilts toward the pointer, drawn above its neighbours;
//   - idle in the hand: bobs 1 art px, each card on its own beat (breathing);
//   - dragged: follows the finger a little late (smoothed) and leans with the drag speed, like a sheet of paper.
// Everything runs on unscaled time.
public class CardFeel : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, IPointerDownHandler, IPointerUpHandler
{
    [Header("Hover / press")]
    [SerializeField] private float hoverLift = 20f;
    [SerializeField] private float hoverScale = 1.06f;
    [Tooltip("Degrees of tilt toward the pointer at the card's edge.")]
    [SerializeField] private float hoverTilt = 4f;

    [Header("Idle")]
    [Tooltip("Bob height (canvas units; 4 = 1 art px).")]
    [SerializeField] private float idleBob = 4f;
    [SerializeField, Min(0.1f)] private float idlePeriod = 2.6f;

    [Header("Drag")]
    [Tooltip("How fast the card catches up with the finger (higher = tighter).")]
    [SerializeField, Min(1f)] private float dragFollow = 22f;
    [Tooltip("Degrees of lean per 1000 canvas units / second of drag speed.")]
    [SerializeField] private float dragLean = 9f;
    [SerializeField] private float dragMaxLean = 14f;

    [Header("Smoothing")]
    [SerializeField, Min(1f)] private float smoothing = 16f;

    private RectTransform root;
    private RectTransform visual;
    private float phase;
    private bool isHovered, isPressed, isDragging;
    private Vector2 dragTarget;
    private Vector2 lastRootPosition;
    private float lift, scale = 1f, tilt;
    private int savedSibling = -1;
    private int artStep = 4;
    private Canvas canvas;   // cached (was looked up every hovered frame)

    public bool IsDragging => isDragging;

    public void Setup(int artScale)
    {
        root = (RectTransform)transform;
        artStep = Mathf.Max(1, artScale);
        phase = Random.value * idlePeriod;

        visual = UIFactory.CreateRect("Visual", root);
        UIFactory.Stretch(visual);
        // keep the drawing order (highlight, frame, art, name, value): the frame must stay UNDER the texts
        System.Collections.Generic.List<Transform> parts = new System.Collections.Generic.List<Transform>();
        foreach (Transform child in root)
            if (child != visual) parts.Add(child);
        foreach (Transform part in parts) part.SetParent(visual, true);
        visual.SetSiblingIndex(0);
        foreach (Graphic graphic in visual.GetComponentsInChildren<Graphic>(true)) graphic.raycastTarget = false;

        Image hitArea = gameObject.GetComponent<Image>();
        if (hitArea == null) hitArea = gameObject.AddComponent<Image>();
        hitArea.color = new Color(0f, 0f, 0f, 0f);
        hitArea.raycastTarget = true;
    }

    // ---------- Pointer ----------

    public void OnPointerEnter(PointerEventData eventData)
    {
        if (eventData.pointerId >= 0) return;   // touch: no hover, the press does it
        isHovered = true;
        BringToFront();
    }

    public void OnPointerExit(PointerEventData eventData)
    {
        isHovered = false;
        isPressed = false;
        RestoreOrder();
    }

    public void OnPointerDown(PointerEventData eventData)
    {
        isPressed = true;
        BringToFront();
    }

    public void OnPointerUp(PointerEventData eventData)
    {
        isPressed = false;
        if (!isHovered) RestoreOrder();
    }

    private void BringToFront()
    {
        if (isDragging || savedSibling >= 0) return;
        savedSibling = root.GetSiblingIndex();
        root.SetAsLastSibling();
    }

    private void RestoreOrder()
    {
        if (isDragging || savedSibling < 0) return;
        if (savedSibling < root.parent.childCount) root.SetSiblingIndex(savedSibling);
        savedSibling = -1;
    }

    // ---------- Drag (HandView) ----------

    public void BeginDrag()
    {
        isDragging = true;
        isHovered = isPressed = false;
        savedSibling = -1;
        dragTarget = root.anchoredPosition;
        lastRootPosition = root.anchoredPosition;
    }

    public void SetDragTarget(Vector2 anchoredPosition) => dragTarget = anchoredPosition;

    public void EndDrag() => isDragging = false;

    // HandView pool (08/12): a card taken from the pool starts like a new one (no hover / press / drag, resting).
    public void ResetFeel()
    {
        isHovered = isPressed = isDragging = false;
        savedSibling = -1;
        lift = 0f;
        scale = 1f;
        tilt = 0f;
        phase = Random.value * idlePeriod;
        if (visual == null) return;
        visual.anchoredPosition = Vector2.zero;
        visual.localScale = Vector3.one;
        visual.localRotation = Quaternion.identity;
    }

    // ---------- Update ----------

    private void Update()
    {
        if (visual == null) return;
        float dt = Time.unscaledDeltaTime;
        float k = 1f - Mathf.Exp(-smoothing * dt);

        bool isUp = (isHovered || isPressed) && !isDragging;
        float targetLift = isUp ? hoverLift : 0f;
        float targetScale = isUp ? hoverScale : 1f;
        float targetTilt = 0f;

        if (isDragging)
        {
            root.anchoredPosition = Vector2.Lerp(root.anchoredPosition, dragTarget, 1f - Mathf.Exp(-dragFollow * dt));
            float speedX = dt > 0f ? (root.anchoredPosition.x - lastRootPosition.x) / dt : 0f;
            targetTilt = Mathf.Clamp(-speedX / 1000f * dragLean, -dragMaxLean, dragMaxLean);
        }
        else if (isHovered && PointerLocalX(out float x))
        {
            float half = Mathf.Max(1f, root.rect.width * 0.5f);
            targetTilt = -Mathf.Clamp(x / half, -1f, 1f) * hoverTilt;
        }
        lastRootPosition = root.anchoredPosition;

        lift = Settle(Mathf.Lerp(lift, targetLift, k), targetLift, 0.05f);
        scale = Settle(Mathf.Lerp(scale, targetScale, k), targetScale, 0.0005f);
        tilt = Settle(Mathf.Lerp(tilt, targetTilt, isDragging ? 1f - Mathf.Exp(-10f * dt) : k), targetTilt, 0.02f);

        // breathing: 0 or 1 art px, each card on its own beat (only while resting in the hand)
        float bob = 0f;
        if (!isUp && !isDragging && idleBob > 0f)
        {
            float wave = Mathf.Sin((Time.unscaledTime + phase) / idlePeriod * Mathf.PI * 2f);
            bob = wave > 0.2f ? Mathf.Round(idleBob / artStep) * artStep : 0f;
        }

        // 08/12 perf: write only what changed. A resting card used to dirty its canvas every frame (the Lerps never
        // land exactly, and a RectTransform write re-batches the canvas even with the same value).
        Vector2 position = new Vector2(0f, lift + bob);
        if (visual.anchoredPosition != position) visual.anchoredPosition = position;
        Vector3 size = Vector3.one * scale;
        if (visual.localScale != size) visual.localScale = size;
        Quaternion rotation = Quaternion.Euler(0f, 0f, tilt);
        if (visual.localRotation != rotation) visual.localRotation = rotation;
    }

    // Snap a smoothed value onto its target once it is close enough (it then stops changing).
    private static float Settle(float value, float target, float epsilon) => Mathf.Abs(value - target) < epsilon ? target : value;

    private bool PointerLocalX(out float x)
    {
        x = 0f;
        UnityEngine.InputSystem.Pointer pointer = UnityEngine.InputSystem.Pointer.current;
        if (pointer == null) return false;
        if (canvas == null) canvas = root.GetComponentInParent<Canvas>();
        Camera camera = canvas != null && canvas.renderMode != RenderMode.ScreenSpaceOverlay ? canvas.worldCamera : null;
        if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(root, pointer.position.ReadValue(), camera, out Vector2 local)) return false;
        x = local.x;
        return true;
    }
}
