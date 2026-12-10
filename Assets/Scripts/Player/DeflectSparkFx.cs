using UnityEngine;

// Pixel sparks off the shield on a tap deflect (the DeflectSuccess animation). 5 frames from the UI skin
// (fx_deflect_spark0..4, 64 x 64, PPU 100), played on a child SpriteRenderer at the shield, scaled time (follows slow motion).
// Charged deflects (shield push) don't show it. Added by PlayerController.
public class DeflectSparkFx : MonoBehaviour
{
    private const float FrameRate = 12f;
    // Shield contact in the knight's 96 x 84 cell (pixel 58, 40 from the top left), from the cell's centre pivot, in units.
    private static readonly Vector2 ShieldOffset = new Vector2(10.5f / 100f, 1.5f / 100f);

    private PlayerDefense defense;
    private SpriteRenderer body;
    private SpriteRenderer sparkRenderer;
    private Sprite[] frames;
    private CombatUISkinSO skin;
    private float time = -1f;   // < 0 = not playing

    private void Awake()
    {
        defense = GetComponent<PlayerDefense>();
        body = GetComponent<SpriteRenderer>();
    }

    private void OnEnable()
    {
        if (defense != null) defense.Deflected += HandleDeflected;
    }

    private void OnDisable()
    {
        if (defense != null) defense.Deflected -= HandleDeflected;
        Stop();
    }

    private void HandleDeflected(AttackDataSO attack)
    {
        if (defense.LastDeflectWasCharged || !EnsureFrames()) return;
        if (sparkRenderer == null)
        {
            var go = new GameObject("DeflectSpark");
            go.transform.SetParent(transform, false);
            sparkRenderer = go.AddComponent<SpriteRenderer>();
        }
        bool isFlipped = body != null && body.flipX;
        sparkRenderer.transform.localPosition = new Vector3(isFlipped ? -ShieldOffset.x : ShieldOffset.x, ShieldOffset.y, 0f);
        sparkRenderer.flipX = isFlipped;
        if (body != null)
        {
            sparkRenderer.sortingLayerID = body.sortingLayerID;
            sparkRenderer.sortingOrder = body.sortingOrder + 1;   // in front of the knight
        }
        time = 0f;
        sparkRenderer.sprite = frames[0];
        sparkRenderer.enabled = true;
    }

    private void Update()
    {
        if (time < 0f || sparkRenderer == null) return;
        time += Time.deltaTime;
        int frame = Mathf.FloorToInt(time * FrameRate);
        if (frame >= frames.Length)
        {
            Stop();
            return;
        }
        sparkRenderer.sprite = frames[frame];
    }

    private void Stop()
    {
        time = -1f;
        if (sparkRenderer != null) sparkRenderer.enabled = false;
    }

    // The skin may be ready only after Awake (HandView): looked up at the first deflect.
    private bool EnsureFrames()
    {
        if (frames != null) return true;
        if (skin == null)
        {
            HandView hand = FindAnyObjectByType<HandView>();
            if (hand != null) skin = hand.Skin;
        }
        if (skin == null) return false;
        Sprite[] list = { skin.fxDeflectSpark0, skin.fxDeflectSpark1, skin.fxDeflectSpark2, skin.fxDeflectSpark3, skin.fxDeflectSpark4 };
        foreach (Sprite sprite in list) if (sprite == null) return false;   // Setup Everything not run yet
        frames = list;
        return true;
    }
}
