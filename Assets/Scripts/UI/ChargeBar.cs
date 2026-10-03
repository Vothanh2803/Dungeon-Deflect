using System.Reflection;
using UnityEngine;

// Charge bar shown above the player while holding Deflect.
// - Grey background + fill (no Canvas, no sprite asset needed: built from SpriteRenderers at runtime).
// - Fill grows from 0 to chargeTime (X) and stays full after that.
// - Blue while charging, red + shake once ChargeCompleted fires (charge is ready to release).
// - Hidden on release, on ChargeCanceled, and for quick taps (showDelay).
// Add this component to the Player object.
public class ChargeBar : MonoBehaviour
{
    [SerializeField] private PlayerDeflectInput deflectInput;

    [Header("Layout (world units)")]
    [SerializeField] private Vector3 offset = new Vector3(0f, 1.6f, 0f);
    [SerializeField] private Vector2 size = new Vector2(1.2f, 0.15f);
    [SerializeField] private float border = 0.03f;
    [SerializeField] private int sortingOrder = 100;

    [Header("Colors")]
    [SerializeField] private Color backgroundColor = new Color(0.25f, 0.25f, 0.25f, 0.9f);
    [SerializeField] private Color chargingColor = new Color(0.2f, 0.6f, 1f, 1f);
    [SerializeField] private Color readyColor = new Color(1f, 0.25f, 0.2f, 1f);

    [Header("Feel")]
    [Tooltip("Bar only appears after holding this long, so quick taps don't flash it.")]
    [SerializeField] private float showDelay = 0.08f;
    [SerializeField] private float shakeAmount = 0.04f;
    [SerializeField] private float shakeSpeed = 60f;

    private Transform root;
    private SpriteRenderer background;
    private SpriteRenderer fill;

    private bool isHolding;
    private bool isReady;
    private float pressTime;

    // TODO: replace reflection with public read-only properties on PlayerDeflectInput
    // (e.g. ChargeTime) once its API is settled.
    private FieldInfo chargeTimeField;

    private void Awake()
    {
        if (deflectInput == null) deflectInput = GetComponent<PlayerDeflectInput>();
        if (deflectInput == null) Debug.LogError("ChargeBar can't find PlayerDeflectInput", this);

        const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
        chargeTimeField = typeof(PlayerDeflectInput).GetField("chargeTime", flags);

        BuildBar();
        root.gameObject.SetActive(false);
    }

    private void OnEnable()
    {
        if (deflectInput == null) return;
        deflectInput.DeflectTapped += HandleTapped;
        deflectInput.ChargeCompleted += HandleChargeCompleted;
        deflectInput.ChargeCanceled += HandleStop;
        deflectInput.DeflectReleased += HandleReleased;
    }

    private void OnDisable()
    {
        if (deflectInput != null)
        {
            deflectInput.DeflectTapped -= HandleTapped;
            deflectInput.ChargeCompleted -= HandleChargeCompleted;
            deflectInput.ChargeCanceled -= HandleStop;
            deflectInput.DeflectReleased -= HandleReleased;
        }
        isHolding = false;
        if (root != null) root.gameObject.SetActive(false);
    }

    private void OnDestroy()
    {
        if (root != null) Destroy(root.gameObject);
    }

    private void HandleTapped(float pressTime, float window)
    {
        this.pressTime = pressTime;
        isHolding = true;
        isReady = false;
    }

    private void HandleChargeCompleted() => isReady = true;
    private void HandleReleased(float heldTime) => HandleStop();
    private void HandleStop() => isHolding = false;

    private void LateUpdate()
    {
        float heldTime = Time.time - pressTime;
        bool visible = isHolding && heldTime >= showDelay;
        if (root.gameObject.activeSelf != visible) root.gameObject.SetActive(visible);
        if (!visible) return;

        float chargeTime = ReadFloat(chargeTimeField, 0.4f);
        float progress = isReady || chargeTime <= 0f ? 1f : Mathf.Clamp01(heldTime / chargeTime);

        // Follow the player in world space (not parented, so player scale/flip doesn't distort the bar).
        Vector3 position = transform.position + offset;
        if (isReady) position.x += Mathf.Sin(Time.time * shakeSpeed) * shakeAmount;
        root.position = position;

        fill.color = isReady ? readyColor : chargingColor;
        fill.transform.localScale = new Vector3(size.x * progress, size.y, 1f);

    }

    private float ReadFloat(FieldInfo field, float fallback)
    {
        if (field == null || deflectInput == null || field.FieldType != typeof(float)) return fallback;
        return (float)field.GetValue(deflectInput);
    }

    private void BuildBar()
    {
        // 1x1 world-unit white square with pivot on the LEFT edge, so scaling X grows the bar to the right.
        Texture2D texture = Texture2D.whiteTexture;
        Sprite leftPivotSquare = Sprite.Create(texture, new Rect(0, 0, texture.width, texture.height), new Vector2(0f, 0.5f), texture.width);

        root = new GameObject($"{name}_ChargeBar").transform;

        background = CreatePart("Background", leftPivotSquare, backgroundColor, sortingOrder);
        background.transform.localPosition = new Vector3(-size.x / 2f - border, 0f, 0f);
        background.transform.localScale = new Vector3(size.x + border * 2f, size.y + border * 2f, 1f);

        fill = CreatePart("Fill", leftPivotSquare, chargingColor, sortingOrder + 1);
        fill.transform.localPosition = new Vector3(-size.x / 2f, 0f, 0f);
        fill.transform.localScale = new Vector3(0f, size.y, 1f);

    }

    private SpriteRenderer CreatePart(string partName, Sprite sprite, Color color, int order)
    {
        GameObject part = new GameObject(partName);
        part.transform.SetParent(root, false);
        SpriteRenderer spriteRenderer = part.AddComponent<SpriteRenderer>();
        spriteRenderer.sprite = sprite;
        spriteRenderer.color = color;
        spriteRenderer.sortingOrder = order;
        return spriteRenderer;
    }
}
