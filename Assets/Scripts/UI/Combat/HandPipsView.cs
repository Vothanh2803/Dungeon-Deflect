using DG.Tweening;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

// Hand size as a row of pips + "4/8" on a small tab centred on the top edge of the hand panel (developer 10/10).
//   lit pip = a card in the hand, hollow pip = a free place (max = CardDatabaseSO.MaxHandSize);
//   colours: normal (bone) -> one place left (orange) -> full (red);
//   a pip that just got lit flashes white and bounces; when a draw is stopped by the full hand, the tab shakes.
// Pips are built at runtime from the max hand size, so changing the max needs no rebuild.
// Built by HandView.BuildDefaultLayout (tool 3) or Tools > Project D > 9. Add Hand Pips To Open Scene.
public class HandPipsView : MonoBehaviour
{
    [SerializeField] private PlayerTurnController turn;
    [SerializeField] private RectTransform pipRow;
    [SerializeField] private TMP_Text countText;
    [SerializeField] private int artScale = 4;

    [Header("Colours")]
    [SerializeField] private Color normalColor = new Color(0.78f, 0.81f, 0.87f);
    [SerializeField] private Color warnColor = new Color(1f, 0.64f, 0.08f);
    [SerializeField] private Color fullColor = new Color(1f, 0.48f, 0.32f);
    [SerializeField] private Color emptyColor = new Color(0.26f, 0.3f, 0.43f);
    [SerializeField] private Color plateColor = new Color(0.12f, 0.13f, 0.21f);
    [SerializeField] private Color flashColor = Color.white;

    private DeckSystem deck;
    private Image[] pips = new Image[0];
    private Image[] pipHoles = new Image[0];
    private int shownCount = -1;
    private Tween shakeTween;

    private void Start()
    {
        if (turn == null) turn = FindAnyObjectByType<PlayerTurnController>();
        deck = turn != null ? turn.Deck : null;
        if (deck == null)
        {
            gameObject.SetActive(false);
            return;
        }

        deck.HandChanged += Refresh;
        deck.DrawBlocked += HandleDrawBlocked;
        Refresh();
    }

    private void OnDestroy()
    {
        if (deck == null) return;
        deck.HandChanged -= Refresh;
        deck.DrawBlocked -= HandleDrawBlocked;
    }

    private void Refresh()
    {
        int max = Mathf.Clamp(deck.MaxHandSize, 1, 20);
        if (pips.Length != max) BuildPips(max);

        int count = Mathf.Min(deck.Hand.Count, max);
        Color litColor = count >= max ? fullColor : (count == max - 1 ? warnColor : normalColor);
        for (int i = 0; i < pips.Length; i++)
        {
            bool isLit = i < count;
            pips[i].color = isLit ? litColor : emptyColor;
            pipHoles[i].enabled = !isLit;
            if (isLit && shownCount >= 0 && i >= shownCount) Flash(pips[i], litColor);   // newly drawn
        }
        countText.text = $"{count}/{max}";
        countText.color = litColor;
        shownCount = count;
        FitPlate();
    }

    private void Flash(Image pip, Color litColor)
    {
        pip.DOKill();
        pip.transform.DOKill();
        pip.color = flashColor;
        pip.DOColor(litColor, 0.18f).SetDelay(0.08f).SetUpdate(true).SetLink(pip.gameObject);
        UITween.Bounce(pip.transform, 1.6f);
    }

    private void HandleDrawBlocked(int blocked)
    {
        shakeTween?.Kill(true);
        shakeTween = ((RectTransform)transform).DOShakeAnchorPos(0.3f, new Vector2(8f, 0f), 18, 0f, true, true)
                                                .SetUpdate(true).SetLink(gameObject);
    }

    // ---------- Layout (art px x artScale) ----------

    private void BuildPips(int max)
    {
        for (int i = pipRow.childCount - 1; i >= 0; i--) Destroy(pipRow.GetChild(i).gameObject);
        pips = new Image[max];
        pipHoles = new Image[max];
        float size = 3f * artScale, step = 5f * artScale;
        for (int i = 0; i < max; i++)
        {
            Image pip = UIFactory.CreateImage($"Pip{i + 1}", pipRow, null, emptyColor);
            UIFactory.Place(pip.rectTransform, UIFactory.Left, new Vector2(0f, 0.5f), new Vector2(i * step, 0f), new Vector2(size, size));
            pip.rectTransform.pivot = new Vector2(0.5f, 0.5f);
            pip.rectTransform.anchoredPosition = new Vector2(i * step + size * 0.5f, 0f);
            Image hole = UIFactory.CreateImage("Hole", pip.transform, null, plateColor);   // hollow centre of a free place
            UIFactory.Place(hole.rectTransform, UIFactory.Center, Vector2.zero, new Vector2(artScale, artScale));
            pips[i] = pip;
            pipHoles[i] = hole;
        }
        pipRow.sizeDelta = new Vector2(max * step - 2f * artScale, size);
        shownCount = -1;
    }

    // Plate width = pips + gap + text, rounded to whole art px so the border stays on the pixel grid.
    private void FitPlate()
    {
        float pad = 3f * artScale, gap = 2f * artScale;
        float textWidth = Mathf.Ceil(countText.GetPreferredValues(countText.text).x / artScale) * artScale;
        countText.rectTransform.sizeDelta = new Vector2(textWidth + artScale, countText.rectTransform.sizeDelta.y);
        countText.rectTransform.anchoredPosition = new Vector2(pad + pipRow.sizeDelta.x + gap, countText.rectTransform.anchoredPosition.y);
        RectTransform plate = (RectTransform)transform;
        plate.sizeDelta = new Vector2(pad + pipRow.sizeDelta.x + gap + textWidth + pad, plate.sizeDelta.y);
    }

    // ---------- Default layout ----------

    // The tab: a 9 art px high plate (border = skin.stone, fill = plateColor) centred on the hand panel's top edge.
    public void BuildDefaultLayout(CombatUISkinSO skin, PlayerTurnController turnController)
    {
        turn = turnController;
        artScale = skin.artScale;
        normalColor = skin.text;
        warnColor = skin.torch;
        fullColor = skin.dangerLight;
        emptyColor = skin.stone;
        plateColor = CombatUISkinSO.Hex(0x1f2136);
        UIFactory.DestroyChildren(transform);

        RectTransform plate = (RectTransform)transform;
        plate.sizeDelta = new Vector2(60f * artScale, 9f * artScale);

        Image border = gameObject.GetComponent<Image>();
        if (border == null) border = gameObject.AddComponent<Image>();
        border.sprite = null;
        border.color = skin.stone;
        border.raycastTarget = false;
        Image fill = UIFactory.CreateImage("Fill", transform, null, plateColor);
        UIFactory.Stretch(fill.rectTransform, artScale);

        pipRow = UIFactory.CreateRect("Pips", transform);
        UIFactory.Place(pipRow, UIFactory.Left, new Vector2(0f, 0.5f), new Vector2(3f * artScale, 0f), new Vector2(10f, 3f * artScale));

        TextMeshProUGUI text = UIFactory.CreateText("Count", transform, skin, "0/8", skin.fontMedium, normalColor, TextAlignmentOptions.Left);
        UIFactory.Place(text.rectTransform, UIFactory.Left, new Vector2(0f, 0.5f), new Vector2(40f * artScale, 0f), new Vector2(16f * artScale, 9f * artScale));
        text.textWrappingMode = TextWrappingModes.NoWrap;
        countText = text;
    }
}
