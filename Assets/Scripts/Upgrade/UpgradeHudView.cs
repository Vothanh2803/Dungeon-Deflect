using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

// The upgrades the player has, as chips in a row just above the DISCARD box (claude/UPGRADE_DESIGN.md §5, developer
// 21/10). One chip per kind in the order taken (14 x 21 art px x4: the level's metal + its numeral); a new level swaps
// the chip in place. Tap a chip (or point at it) -> tooltip above the row: "COUNTER II" + what it does.
// Built at runtime by UpgradeDirector as a child of the hand panel (HandView), so it follows that panel.
public class UpgradeHudView : MonoBehaviour
{
    private const float ChipW = 56f, ChipH = 84f, ChipGap = 16f;
    private const float TipW = 440f, TipH = 100f;

    private static readonly string[] Roman = { "", "I", "II", "III" };

    private CombatUISkinSO skin;
    private UpgradeCatalogSO catalog;
    private RectTransform row;
    private RectTransform tooltip;
    private TextMeshProUGUI tipTitle, tipText;
    private readonly System.Collections.Generic.List<Image> chips = new System.Collections.Generic.List<Image>();
    private int shownTip = -1;

    private void OnEnable()
    {
        RunUpgrades.UpgradeApplied += HandleUpgradeApplied;
        RunUpgrades.Cleared += Refresh;
    }

    private void OnDisable()
    {
        RunUpgrades.UpgradeApplied -= HandleUpgradeApplied;
        RunUpgrades.Cleared -= Refresh;
    }

    private void HandleUpgradeApplied(UpgradeKind kind, int level) => Refresh();

    private void Refresh()
    {
        if (row == null) return;
        var taken = RunUpgrades.Taken;
        while (chips.Count < taken.Count) chips.Add(CreateChip(chips.Count));
        for (int i = 0; i < chips.Count; i++)
        {
            bool used = i < taken.Count;
            chips[i].gameObject.SetActive(used);
            if (!used) continue;
            UpgradeCatalogSO.Entry entry = catalog.Get(taken[i]);
            UIFactory.SetSprite(chips[i], entry != null ? entry.GetChip(RunUpgrades.GetLevel(taken[i])) : null);
        }
        if (shownTip >= taken.Count) HideTip();
        else if (shownTip >= 0) ShowTip(shownTip);
    }

    // ---------- Tooltip ----------

    private void ShowTip(int index)
    {
        var taken = RunUpgrades.Taken;
        if (index < 0 || index >= taken.Count) return;
        UpgradeKind kind = taken[index];
        int level = RunUpgrades.GetLevel(kind);
        UpgradeCatalogSO.Entry entry = catalog.Get(kind);
        shownTip = index;
        tipTitle.text = $"{(entry != null ? entry.Title : kind.ToString())} {Roman[Mathf.Clamp(level, 0, 3)]}";
        tipTitle.color = UpgradePickView.GetLevelColor(level);
        int lines = 1;
        if (entry == null) tipText.text = "";
        else if (kind == UpgradeKind.Momentum)      // the Momentum levels add up: one line per level owned
        {
            System.Text.StringBuilder text = new System.Text.StringBuilder();
            for (int l = 1; l <= level; l++) text.Append(l > 1 ? "\n" : "").Append(entry.GetDescription(l));
            tipText.text = text.ToString();
            lines = Mathf.Max(1, level);
        }
        else tipText.text = $"{entry.GetValueText(level)} {entry.GetDescription(level)}";
        tooltip.sizeDelta = new Vector2(TipW, TipH + (lines - 1) * 32f);
        tipText.rectTransform.sizeDelta = new Vector2(TipW - 40f, 32f * lines);
        tooltip.gameObject.SetActive(true);
        tooltip.SetAsLastSibling();
    }

    private void HideTip()
    {
        shownTip = -1;
        if (tooltip != null) tooltip.gameObject.SetActive(false);
    }

    private class ChipInput : MonoBehaviour, IPointerClickHandler, IPointerEnterHandler, IPointerExitHandler
    {
        public UpgradeHudView view;
        public int index;

        public void OnPointerClick(PointerEventData eventData)
        {
            if (view.shownTip == index) view.HideTip();
            else view.ShowTip(index);
        }

        public void OnPointerEnter(PointerEventData eventData)
        {
            if (eventData.pointerId < 0) view.ShowTip(index);   // mouse only: a touch gets the click
        }

        public void OnPointerExit(PointerEventData eventData)
        {
            if (eventData.pointerId < 0 && view.shownTip == index) view.HideTip();
        }
    }

    // ---------- Layout ----------

    // parent = the hand panel (its top edge); x = left of the DISCARD box.
    public void Build(CombatUISkinSO uiSkin, UpgradeCatalogSO upgradeCatalog, RectTransform parent, float x)
    {
        skin = uiSkin;
        catalog = upgradeCatalog;
        row = (RectTransform)transform;
        row.SetParent(parent, false);
        UIFactory.Place(row, UIFactory.TopLeft, UIFactory.BottomLeft, new Vector2(x, 0f), new Vector2(3 * ChipW + 2 * ChipGap, ChipH));

        tooltip = UIFactory.CreateRect("Tooltip", row);
        UIFactory.Place(tooltip, UIFactory.TopLeft, UIFactory.BottomLeft, new Vector2(-32f, 16f), new Vector2(TipW, TipH));
        Image panel = UIFactory.CreateImage("Panel", tooltip, skin.panelDark, skin.panelDark != null ? Color.white : skin.stoneDark);
        UIFactory.Stretch(panel.rectTransform);
        tipTitle = UIFactory.CreateText("Title", tooltip, skin, "", skin.fontMedium, skin.text, TextAlignmentOptions.TopLeft);
        UIFactory.Place(tipTitle.rectTransform, UIFactory.TopLeft, new Vector2(20f, -12f), new Vector2(TipW - 40f, 40f));
        tipText = UIFactory.CreateText("Text", tooltip, skin, "", skin.fontSmall, skin.text, TextAlignmentOptions.TopLeft);
        UIFactory.Place(tipText.rectTransform, UIFactory.TopLeft, new Vector2(20f, -58f), new Vector2(TipW - 40f, 32f));
        tipText.textWrappingMode = TextWrappingModes.NoWrap;
        HideTip();
        Refresh();
    }

    private Image CreateChip(int index)
    {
        Image chip = UIFactory.CreateImage($"Chip{index}", row, null, Color.white, true);
        UIFactory.Place(chip.rectTransform, UIFactory.BottomLeft, new Vector2(index * (ChipW + ChipGap), 0f), new Vector2(ChipW, ChipH));
        ChipInput input = chip.gameObject.AddComponent<ChipInput>();
        input.view = this;
        input.index = index;
        return chip;
    }
}
