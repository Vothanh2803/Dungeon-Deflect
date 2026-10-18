using UnityEngine;
using UnityEngine.UI;

// Cycles sprites on a SpriteRenderer or an Image (torch flames, glowing icons).
public class SpriteFlipbook : MonoBehaviour
{
    [SerializeField] private Sprite[] frames = new Sprite[0];
    [SerializeField, Min(1f)] private float fps = 8f;
    [Tooltip("Start on a random frame so several torches don't flicker in sync.")]
    [SerializeField] private bool randomStart = true;

    private SpriteRenderer spriteRenderer;
    private Image image;
    private float offset;

    public void SetFrames(Sprite[] newFrames, float framesPerSecond)
    {
        frames = newFrames;
        fps = framesPerSecond;
    }

    private void Awake()
    {
        spriteRenderer = GetComponent<SpriteRenderer>();
        image = GetComponent<Image>();
        offset = randomStart ? Random.value * 10f : 0f;
    }

    private void Update()
    {
        if (frames == null || frames.Length == 0) return;

        int index = (int)((Time.unscaledTime + offset) * fps) % frames.Length;
        Sprite sprite = frames[index];
        if (spriteRenderer != null) spriteRenderer.sprite = sprite;
        else if (image != null) image.sprite = sprite;
    }
}
