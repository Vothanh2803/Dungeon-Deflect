using System.Collections;
using UnityEngine;
using UnityEngine.UI;

// Player Shield (PlayerShield, developer 27/10) as a 2nd bar ON the player HP bar: a hollow 1 art px outline over the
// inner bar (top row white, bottom row and ends bone) from the left, Shield / max HP in whole art px. The HP shows
// inside it and past it. The number sits after the HP number ("86/100 +8", PixelHealthBarView).
// Shield lost: the lost part is outlined stone grey for 2 frames (12 fps, unscaled), like the Posture bar.
// The ring + tower shield icon + count stay for one-hit shields (Gate Warden, EnemyShieldView).
// Built on the player PixelHealthBarView by Tools > Project D > Advanced > 12 (or Setup Everything).
public class PlayerShieldView : MonoBehaviour
{
    private const float FrameTime = 1f / 12f;

    [Header("Parts (Build Default Layout fills these)")]
    [SerializeField] private RectTransform bar;    // outline: white top, bone bottom + ends
    [SerializeField] private RectTransform lost;   // stone grey outline, the part just lost
    [SerializeField, Min(1)] private int barPixels = 86;
    [SerializeField, Min(1)] private int artScale = 4;

    private PlayerShield shield;
    private Coroutine playing;

    private void Start()
    {
        PlayerController player = FindAnyObjectByType<PlayerController>();
        shield = player != null ? player.PlayerShield : null;
        if (shield != null) shield.AmountChanged += HandleAmountChanged;
        SetRatio(bar, 0f, Ratio(shield != null ? shield.Amount : 0));
        if (lost != null) lost.gameObject.SetActive(false);
    }

    private void OnDestroy()
    {
        if (shield != null) shield.AmountChanged -= HandleAmountChanged;
    }

    private void HandleAmountChanged(int oldAmount, int newAmount)
    {
        float from = Ratio(oldAmount), to = Ratio(newAmount);
        SetRatio(bar, 0f, to);
        if (to >= from || lost == null) return;
        if (playing != null) StopCoroutine(playing);
        playing = isActiveAndEnabled ? StartCoroutine(LostRoutine(to, from)) : null;
    }

    private IEnumerator LostRoutine(float from, float to)
    {
        SetRatio(lost, from, to);
        lost.gameObject.SetActive(true);
        yield return new WaitForSecondsRealtime(2f * FrameTime);
        lost.gameObject.SetActive(false);
        playing = null;
    }

    // Whole art pixels; never an empty bar while there is Shield.
    private float Ratio(int amount)
    {
        int max = shield != null ? shield.Max : 0;
        if (amount <= 0 || max <= 0) return 0f;
        float pixels = Mathf.Max(1f, Mathf.Round(Mathf.Clamp01((float)amount / max) * barPixels));
        return pixels / barPixels;
    }

    private static void SetRatio(RectTransform rect, float from, float to)
    {
        if (rect == null) return;
        rect.gameObject.SetActive(to > from);
        rect.anchorMin = new Vector2(from, 0f);
        rect.anchorMax = new Vector2(Mathf.Max(from, to), 1f);
        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;
    }

    // ---------- Default layout ----------

    // Adds the Shield rows inside the HP bar's inner "Bar" (86 x 5 art px, built by PixelHealthBarView), above the HP
    // fill and under the iron frame. Parts of an earlier run (also the 27/10 ring / icon version) are replaced.
    public void BuildDefaultLayout(CombatUISkinSO skin)
    {
        Transform inner = transform.Find("Bar");
        foreach (Transform parent in new[] { transform, inner })
        {
            if (parent == null) continue;
            foreach (string part in new[] { "ShieldRing", "ShieldIcon", "ShieldBreakFx", "ShieldValue", "ShieldBar", "ShieldLost" })
            {
                Transform old = parent.Find(part);
                if (old == null) continue;
                if (Application.isPlaying) Destroy(old.gameObject);
                else DestroyImmediate(old.gameObject);
            }
        }

        Transform frameObject = transform.Find("Frame");
        Image frame = frameObject != null ? frameObject.GetComponent<Image>() : null;
        if (frame != null && skin.hpbarFrame != null) frame.sprite = skin.hpbarFrame;   // the ring version swapped it
        if (inner == null) return;

        barPixels = Mathf.Max(1, Mathf.RoundToInt(((RectTransform)inner).rect.width / skin.artScale));
        if (barPixels <= 1) barPixels = 86;

        artScale = skin.artScale;
        Color bone = CombatUISkinSO.Hex(0xc7cfdd), stone = CombatUISkinSO.Hex(0x657392);
        bar = CreateOutline("ShieldBar", inner, Color.white, bone);
        lost = CreateOutline("ShieldLost", inner, stone, stone);

        SetRatio(bar, 0f, 0f);
        SetRatio(lost, 0f, 0f);
    }

    // Empty rect with 1 art px edges: left / right / bottom in sideColor, the top row (drawn last, over the corners) in topColor.
    private RectTransform CreateOutline(string name, Transform parent, Color topColor, Color sideColor)
    {
        RectTransform root = UIFactory.CreateRect(name, parent);
        Edge(root, "Left", new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(0f, 0.5f), new Vector2(artScale, 0f), sideColor);
        Edge(root, "Right", new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(1f, 0.5f), new Vector2(artScale, 0f), sideColor);
        Edge(root, "Bottom", new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, artScale), sideColor);
        Edge(root, "Top", new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, artScale), topColor);
        return root;
    }

    private static void Edge(RectTransform parent, string name, Vector2 anchorMin, Vector2 anchorMax, Vector2 pivot, Vector2 size, Color color)
    {
        RectTransform rect = UIFactory.CreateImage(name, parent, null, color).rectTransform;
        rect.anchorMin = anchorMin;
        rect.anchorMax = anchorMax;
        rect.pivot = pivot;
        rect.anchoredPosition = Vector2.zero;
        rect.sizeDelta = size;
    }
}
