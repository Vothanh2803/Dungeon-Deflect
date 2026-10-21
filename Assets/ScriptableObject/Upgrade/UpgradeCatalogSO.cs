using System;
using UnityEngine;

public enum UpgradeKind { MaxHP, Attack, Posture, Counter, Momentum }

// The upgrades offered after every fight but the last (claude/UPGRADE_DESIGN.md). Made by Tools > Project D >
// Setup Everything (UpgradeSetupTool): Assets/ScriptableObject/Upgrade/UpgradeCatalog.asset, art in
// Assets/GameAssets/UI/Upgrade/. Tune the numbers here.
//   MaxHP / Attack / Posture / Counter: each level is the TOTAL bonus (level II replaces level I, it does not add to it).
//   Momentum: the levels ADD UP (I = cheaper DRAW 1, II = + cheaper compile link, III = + cheaper slots 4 / 5).
[CreateAssetMenu(fileName = "UpgradeCatalog", menuName = "Upgrade/Upgrade Catalog", order = 0)]
public class UpgradeCatalogSO : ScriptableObject
{
    public const int MaxLevel = 3;

    [Serializable]
    public class Entry
    {
        [SerializeField] private UpgradeKind kind;
        [Tooltip("Tooltip title on the HUD chip (\"COUNTER\" -> \"COUNTER II\").")]
        [SerializeField] private string title = "UPGRADE";
        [Tooltip("Illustration in the card's art window (62 x 64 art px).")]
        [SerializeField] private Sprite art;
        [Tooltip("HUD chip per level (I, II, III).")]
        [SerializeField] private Sprite[] chips = new Sprite[MaxLevel];
        [Tooltip("Total bonus per level (0.1 = +10%). Not used by Momentum.")]
        [SerializeField] private float[] percents = { 0.1f, 0.2f, 0.3f };
        [Tooltip("Big line of the card per level. Empty = \"+10%\" from Percents.")]
        [SerializeField] private string[] values = new string[MaxLevel];
        [Tooltip("Small line of the card per level (TMP rich text, ★ works).")]
        [SerializeField] private string[] descriptions = new string[MaxLevel];

        public UpgradeKind Kind => kind;
        public string Title => title;
        public Sprite Art => art;
        public Sprite GetChip(int level) => Pick(chips, level);
        public float GetPercent(int level) => level >= 1 && percents != null && percents.Length > 0
            ? percents[Mathf.Min(level, percents.Length) - 1] : 0f;

        public string GetValueText(int level)
        {
            string text = Pick(values, level);
            return string.IsNullOrEmpty(text) ? $"+{Mathf.RoundToInt(GetPercent(level) * 100f)}%" : text;
        }

        public string GetDescription(int level) => Pick(descriptions, level) ?? "";

        private static T Pick<T>(T[] list, int level) where T : class
            => list != null && list.Length > 0 && level >= 1 ? list[Mathf.Min(level, list.Length) - 1] : null;

        public Entry() { }

#if UNITY_EDITOR
        public Entry(UpgradeKind upgradeKind) { kind = upgradeKind; }

        public void EditorSetup(string newTitle, Sprite picture, Sprite[] levelChips, float[] levelPercents, string[] levelValues,
                                string[] levelDescriptions)
        {
            title = newTitle;
            art = picture;
            chips = levelChips;
            percents = levelPercents;
            values = levelValues;
            descriptions = levelDescriptions;
        }

        public void EditorSetArt(Sprite picture, Sprite[] levelChips)
        {
            art = picture;
            chips = levelChips;
        }
#endif
    }

    [Header("Card frame per level (I bronze, II silver, III gold; the numeral is in the frame)")]
    [SerializeField] private Sprite[] frames = new Sprite[MaxLevel];
    [Tooltip("Ring behind the selected card.")]
    [SerializeField] private Sprite selectRing;
    [SerializeField] private Entry[] entries = new Entry[0];

    [Header("Momentum upgrade (the levels add up)")]
    [Tooltip("Level I: base cost of DRAW 1 (each extra press in a turn still adds the database's step).")]
    [SerializeField, Min(0)] private int drawCost = 2;
    [Tooltip("Level II: cost of one compile link.")]
    [SerializeField, Min(0)] private int linkCost = 3;
    [Tooltip("Level III: costs of chain slots 4 and 5.")]
    [SerializeField, Min(0)] private int slot4Cost = 8;
    [SerializeField, Min(0)] private int slot5Cost = 12;

    public Sprite SelectRing => selectRing;
    public int DrawCost => drawCost;
    public int LinkCost => linkCost;
    public int Slot4Cost => slot4Cost;
    public int Slot5Cost => slot5Cost;

    public Sprite GetFrame(int level) => frames != null && frames.Length > 0 && level >= 1 ? frames[Mathf.Min(level, frames.Length) - 1] : null;

    public Entry Get(UpgradeKind kind)
    {
        if (entries == null) return null;
        foreach (Entry entry in entries)
            if (entry != null && entry.Kind == kind) return entry;
        return null;
    }

#if UNITY_EDITOR
    public Entry[] EditorEntries { get => entries; set => entries = value; }

    public void EditorSetArt(Sprite[] levelFrames, Sprite ring)
    {
        frames = levelFrames;
        selectRing = ring;
    }
#endif
}
