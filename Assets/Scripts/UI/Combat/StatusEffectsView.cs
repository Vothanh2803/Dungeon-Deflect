using TMPro;
using UnityEngine;
using UnityEngine.UI;

// Small chips under the player HP bar: the Defense / Buff effects active for the next Enemy turn.
// shield -20% · posture +25% (chip "CounterBonus", 18/10) · eye +0.04s · star +1 per deflect · card +1 next turn · heart +5 x2 (Regen: HP per turn x turns left)
// Scenes built before the Regen chip existed: Tools > Project D > 8 adds it (AddMissingChips) without rebuilding the scene.
// 08/12 (developer): icon + value centred in the chip, and the chip as wide as its value needs (FitChip, at run time:
// the chips in the scene keep their place in the row, only their width and the icon / value positions change).
public class StatusEffectsView : MonoBehaviour
{
    [SerializeField] private GameObject[] chips = new GameObject[6];
    [SerializeField] private TMP_Text[] values = new TMP_Text[6];

    private PlayerCombatModifiers modifiers;

    // panel_dark: 1 art px outline + 2 art px light ring = 12 canvas units. Content starts 1 art px inside that, on both sides.
    private const float ChipPadding = 16f;
    private const float IconGap = 6f;              // icon -> first glyph of the value
    private const float ChipWidthStep = 4f;        // chip widths stay on the 4-unit art grid (1 art px)

    private void Start()
    {
        PlayerController player = FindAnyObjectByType<PlayerController>();
        modifiers = player != null ? player.PlayerCombatModifiers : null;
        if (modifiers == null)
        {
            gameObject.SetActive(false);
            return;
        }

        modifiers.ModifiersChanged += Refresh;
        Refresh();
    }

    private void OnDestroy()
    {
        if (modifiers != null) modifiers.ModifiersChanged -= Refresh;
    }

    // Chip by index (0 shield, 1 posture, 2 deflect time, 3 momentum, 4 draw, 5 regen): ChainPlaybackView flies the
    // effect icon of a Defense / Buff card here. Null when the chip doesn't exist.
    public RectTransform GetChip(int index) =>
        chips != null && index >= 0 && index < chips.Length && chips[index] != null ? (RectTransform)chips[index].transform : null;

    private void Refresh()
    {
        Set(0, modifiers.DamageReduction > 0f, $"-{Mathf.RoundToInt(modifiers.DamageReduction * 100f)}%");
        Set(1, modifiers.PostureGainBonus > 0f, $"+{Mathf.RoundToInt(modifiers.PostureGainBonus * 100f)}%");
        // Same text as the card's value ("+0.06s"); Immovable's "tap blocks Heavy" is on the card, not on the chip.
        Set(2, modifiers.DeflectWindowBonus > 0f || modifiers.TapDeflectsHeavy, $"+{CardDataSO.FormatSeconds(modifiers.DeflectWindowBonus)}");
        Set(3, modifiers.MomentumPerDeflectBonus > 0, $"+{modifiers.MomentumPerDeflectBonus}");
        Set(4, modifiers.ExtraDrawNextTurn > 0, $"+{modifiers.ExtraDrawNextTurn}");
        Set(5, modifiers.RegenPerTurn > 0, $"+{modifiers.RegenPerTurn} x{modifiers.RegenTurnsLeft}");
    }

    private void Set(int index, bool isActive, string text)
    {
        if (chips == null || index >= chips.Length || chips[index] == null) return;
        chips[index].SetActive(isActive);
        if (!isActive || values[index] == null) return;
        values[index].text = text;
        FitChip(index);
    }

    // Measures the value's glyphs (not its advance, so a trailing letter spacing doesn't count), then: chip width =
    // padding + icon + gap + glyphs + padding (rounded up to the art grid, the extra split on both sides), icon and
    // glyphs vertically centred on the chip.
    private void FitChip(int index)
    {
        RectTransform chip = (RectTransform)chips[index].transform;
        TMP_Text value = values[index];
        RectTransform valueRect = value.rectTransform;
        RectTransform icon = chip.Find("Icon") as RectTransform;
        float iconWidth = icon != null ? icon.sizeDelta.x : 0f;

        value.textWrappingMode = TextWrappingModes.NoWrap;
        value.horizontalAlignment = HorizontalAlignmentOptions.Left;
        valueRect.sizeDelta = new Vector2(400f, valueRect.sizeDelta.y);   // room enough: nothing truncated while measuring
        value.ForceMeshUpdate(true);
        Bounds glyphs = value.textBounds;
        if (glyphs.size.x <= 0f) return;

        float content = iconWidth + IconGap + glyphs.size.x;
        float width = Mathf.Ceil((content + 2f * ChipPadding) / ChipWidthStep) * ChipWidthStep;
        float left = Mathf.Round((width - content) * 0.5f);
        chip.sizeDelta = new Vector2(width, chip.sizeDelta.y);

        if (icon != null)
        {
            icon.anchorMin = icon.anchorMax = new Vector2(0f, 0.5f);
            icon.pivot = new Vector2(0f, 0.5f);
            icon.anchoredPosition = new Vector2(left, 0f);
        }

        // valueRect: anchored left / middle with pivot (0, 0.5), so glyph x in the chip = position.x + glyphs.min.x.
        valueRect.anchorMin = valueRect.anchorMax = new Vector2(0f, 0.5f);
        valueRect.pivot = new Vector2(0f, 0.5f);
        valueRect.anchoredPosition = new Vector2(Mathf.Round(left + iconWidth + IconGap - glyphs.min.x), Mathf.Round(-glyphs.center.y));
        valueRect.sizeDelta = new Vector2(Mathf.Ceil(glyphs.max.x) + 2f, valueRect.sizeDelta.y);

        LayoutRebuilder.MarkLayoutForRebuild((RectTransform)transform);
    }

    public void BuildDefaultLayout(CombatUISkinSO skin)
    {
        UIFactory.DestroyChildren(transform);
        RectTransform root = (RectTransform)transform;
        root.sizeDelta = new Vector2(760f, 44f);

        HorizontalLayoutGroup layout = GetComponent<HorizontalLayoutGroup>();
        if (layout == null) layout = gameObject.AddComponent<HorizontalLayoutGroup>();
        layout.spacing = 12f;
        layout.childAlignment = TextAnchor.MiddleLeft;
        layout.childControlWidth = false;
        layout.childControlHeight = false;
        layout.childForceExpandWidth = false;
        layout.childForceExpandHeight = false;

        chips = new GameObject[0];
        values = new TMP_Text[0];
        AddMissingChips(skin);
    }

    // Creates the chips this view doesn't have yet (all of them on a fresh layout). Existing chips are kept as they are.
    public void AddMissingChips(CombatUISkinSO skin)
    {
        Sprite[] icons = { skin.iconShield, skin.iconCounter, skin.iconEye, skin.iconStar, skin.iconCard, skin.iconHeart };
        Color[] colors = { skin.defenseLight, skin.defenseLight, skin.defenseLight, skin.momentumLight, skin.text, skin.heal };
        string[] names = { "DamageReduction", "CounterBonus", "DeflectWindow", "MomentumPerDeflect", "ExtraDraw", "Regen" };
        float[] widths = { 110f, 110f, 170f, 110f, 110f, 130f };

        GameObject[] oldChips = chips ?? new GameObject[0];
        TMP_Text[] oldValues = values ?? new TMP_Text[0];
        chips = new GameObject[icons.Length];
        values = new TMP_Text[icons.Length];

        for (int i = 0; i < icons.Length; i++)
        {
            if (i < oldChips.Length && oldChips[i] != null)
            {
                chips[i] = oldChips[i];
                values[i] = i < oldValues.Length ? oldValues[i] : null;
                continue;
            }

            Image chip = UIFactory.CreateImage(names[i], transform, skin.panelDark, skin.panelDark != null ? Color.white : new Color(0f, 0f, 0f, 0.6f));
            chip.rectTransform.sizeDelta = new Vector2(widths[i], 44f);
            UIFactory.RegisterUndo(chip.gameObject);

            Image icon = UIFactory.CreateImage("Icon", chip.transform, icons[i]);
            UIFactory.Place(icon.rectTransform, UIFactory.Left, new Vector2(6f, 0f), UIFactory.ArtSize(skin, icons[i], new Vector2(12, 12) * 0.75f) * 0.75f);

            values[i] = UIFactory.CreateText("Value", chip.transform, skin, "+0", skin.fontSmall, colors[i], TextAlignmentOptions.Left);
            UIFactory.Place(values[i].rectTransform, UIFactory.Left, new Vector2(48f, 0f), new Vector2(widths[i] - 52f, 40f));
            values[i].textWrappingMode = TextWrappingModes.NoWrap;

            chips[i] = chip.gameObject;
            chip.gameObject.SetActive(false);
        }
    }
}
