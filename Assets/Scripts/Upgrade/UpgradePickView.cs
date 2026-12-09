using System;
using System.Collections.Generic;
using DG.Tweening;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

// CHOOSE AN UPGRADE (claude/UPGRADE_DESIGN.md §5): after a fight that is not the last one, 3 upgrade cards; tap one to
// pick it (it rises, gold ring), TAKE keeps it. Keyboard: Left / Right (or A / D) and Enter / Space.
// Built at runtime by UpgradeDirector (Build) on the combat canvas, under the card details / pause / result.
// Card = 72 x 108 art px x4: illustration under the frame (art window at 5,5), value line (48, level colour) and
// description (24) in the text window (rows 73-102).
public class UpgradePickView : MonoBehaviour
{
    private const float CardW = 288f, CardH = 432f, Gap = 72f, CardTop = -284f, Lift = 24f;

    private class CardSlot
    {
        public RectTransform root;      // moves (lift)
        public Image ring, art, frame;
        public TextMeshProUGUI value, description;
    }

    private static readonly Color[] LevelColors =
    {
        CombatUISkinSO.Hex(0xe69c69),   // bronze
        CombatUISkinSO.Hex(0xc7cfdd),   // silver
        CombatUISkinSO.Hex(0xffc825),   // gold
    };

    private CombatUISkinSO skin;
    private UpgradeCatalogSO catalog;
    private RectTransform root;
    private TextMeshProUGUI subtitle;
    private Button takeButton;
    private Image takeImage;
    private TextMeshProUGUI takeLabel;
    private readonly List<CardSlot> slots = new List<CardSlot>();
    private readonly List<UpgradeKind> choices = new List<UpgradeKind>();
    private int selected = -1;
    private Action<UpgradeKind> onPicked;

    public bool IsOpen => root != null && root.gameObject.activeSelf;

    public static Color GetLevelColor(int level) => LevelColors[Mathf.Clamp(level, 1, 3) - 1];

    private bool HasBlue => skin != null && skin.btnBlue != null;
    private Sprite TakeSprite => HasBlue ? skin.btnBlue : skin.btnTorch;
    private Sprite TakePressedSprite => HasBlue ? skin.btnBluePressed : skin.btnTorchPressed;
    private Color TakeTextColor => HasBlue ? skin.buttonTextBlue : skin.buttonTextTorch;

    // ---------- Show ----------

    public void Show(IList<UpgradeKind> kinds, string subtitleText, Action<UpgradeKind> picked)
    {
        choices.Clear();
        choices.AddRange(kinds);
        onPicked = picked;
        subtitle.text = string.IsNullOrEmpty(subtitleText) ? "" : subtitleText;   // "<ENEMY> DEFEATED" / before the first fight
        selected = -1;

        for (int i = 0; i < slots.Count; i++)
        {
            CardSlot slot = slots[i];
            bool used = i < choices.Count;
            slot.root.gameObject.SetActive(used);
            if (!used) continue;
            UpgradeKind kind = choices[i];
            int level = Mathf.Min(RunUpgrades.GetLevel(kind) + 1, UpgradeCatalogSO.MaxLevel);
            UpgradeCatalogSO.Entry entry = catalog.Get(kind);
            UIFactory.SetSprite(slot.frame, catalog.GetFrame(level));
            UIFactory.SetSprite(slot.art, entry != null ? entry.Art : null);
            slot.value.text = entry != null ? entry.GetValueText(level) : kind.ToString();
            slot.value.color = GetLevelColor(level);
            slot.description.text = entry != null ? entry.GetDescription(level) : "";
            slot.root.anchoredPosition = new Vector2(SlotX(i, choices.Count), CardTop);
        }
        Refresh();

        root.gameObject.SetActive(true);
        root.SetAsLastSibling();
        PlayIntro();
    }

    public void Hide()
    {
        if (root != null) root.gameObject.SetActive(false);
    }

    private static float SlotX(int index, int count) => (index - (count - 1) * 0.5f) * (CardW + Gap);

    private void PlayIntro()
    {
        for (int i = 0; i < slots.Count; i++)
        {
            RectTransform card = slots[i].root;
            card.DOKill();
            card.localScale = Vector3.one * 0.85f;
            card.DOScale(1f, 0.25f).SetDelay(0.06f * i).SetEase(Ease.OutBack).SetUpdate(true).SetLink(card.gameObject);   // timeScale is 0
        }
    }

    // ---------- Input ----------

    private void Update()
    {
        if (!IsOpen) return;
        Keyboard keyboard = Keyboard.current;
        if (keyboard == null || choices.Count == 0) return;
        if (keyboard.leftArrowKey.wasPressedThisFrame || keyboard.aKey.wasPressedThisFrame)
            Select(selected <= 0 ? choices.Count - 1 : selected - 1);
        else if (keyboard.rightArrowKey.wasPressedThisFrame || keyboard.dKey.wasPressedThisFrame)
            Select(selected < 0 || selected >= choices.Count - 1 ? 0 : selected + 1);
        else if ((keyboard.enterKey.wasPressedThisFrame || keyboard.spaceKey.wasPressedThisFrame || keyboard.numpadEnterKey.wasPressedThisFrame)
                 && selected >= 0)
            Take();
    }

    private void Select(int index)
    {
        if (index < 0 || index >= choices.Count) return;
        selected = index;
        Refresh();
    }

    private void Take()
    {
        if (selected < 0 || selected >= choices.Count) return;
        UpgradeKind kind = choices[selected];
        Action<UpgradeKind> callback = onPicked;
        onPicked = null;
        Hide();
        if (skin != null && skin.upgradeTakeSound != null && AudioManager.Instance != null)
            AudioManager.Instance.PlaySFX(skin.upgradeTakeSound, skin.upgradeTakeVolume, 1f);
        callback?.Invoke(kind);
    }

    private void Refresh()
    {
        for (int i = 0; i < slots.Count; i++)
        {
            CardSlot slot = slots[i];
            bool isSelected = i == selected;
            slot.ring.enabled = isSelected && slot.ring.sprite != null;
            Vector2 at = new Vector2(SlotX(i, Mathf.Max(1, choices.Count)), CardTop + (isSelected ? Lift : 0f));
            slot.root.DOKill(false);
            slot.root.DOAnchorPos(at, 0.12f).SetEase(Ease.OutQuad).SetUpdate(true).SetLink(slot.root.gameObject);
        }
        bool canTake = selected >= 0;
        takeButton.interactable = canTake;
        if (canTake) UIFactory.SetButtonSprites(takeButton, TakeSprite, TakePressedSprite);
        else UIFactory.SetSprite(takeImage, skin.btnDisabled);
        takeLabel.color = canTake ? TakeTextColor : skin.textDim;
    }

    // ---------- Layout ----------

    public void Build(CombatUISkinSO uiSkin, UpgradeCatalogSO upgradeCatalog)
    {
        skin = uiSkin;
        catalog = upgradeCatalog;
        root = (RectTransform)transform;
        UIFactory.Stretch(root);

        Image dim = UIFactory.CreateImage("Dim", root, null, new Color(0.075f, 0.075f, 0.075f, 0.72f), true);
        UIFactory.Stretch(dim.rectTransform);

        Sprite bannerSprite = skin.panelBannerBlue != null ? skin.panelBannerBlue : skin.panelBanner;
        Image banner = UIFactory.CreateImage("Banner", root, bannerSprite, bannerSprite != null ? Color.white : skin.stoneDark);
        UIFactory.Place(banner.rectTransform, UIFactory.Top, new Vector2(0f, -60f), new Vector2(880f, 160f));
        TextMeshProUGUI title = UIFactory.CreateText("Title", banner.transform, skin, "CHOOSE AN UPGRADE", skin.fontLarge,
                                                     skin.panelBannerBlue != null ? skin.buttonTextBlue : skin.buttonTextTorch);
        UIFactory.Place(title.rectTransform, UIFactory.Top, new Vector2(0f, -36f), new Vector2(840f, 60f));
        subtitle = UIFactory.CreateText("Subtitle", banner.transform, skin, "", skin.fontSmall, skin.textDim);
        UIFactory.Place(subtitle.rectTransform, UIFactory.Top, new Vector2(0f, -96f), new Vector2(840f, 32f));

        for (int i = 0; i < 3; i++) slots.Add(BuildSlot(i));

        takeButton = UIFactory.CreateButton("Take", root, skin, TakeSprite, TakePressedSprite, "TAKE", skin.fontLarge,
                                            HasBlue ? skin.buttonTextBlue : skin.torchLight, out takeLabel);
        takeImage = (Image)takeButton.targetGraphic;
        UIFactory.Place((RectTransform)takeButton.transform, UIFactory.Top, new Vector2(0f, CardTop - CardH - 52f), new Vector2(360f, 96f));
        takeButton.onClick.AddListener(Take);
        TextMeshProUGUI hint = UIFactory.CreateText("Hint", root, skin, "Pick a card, then TAKE.", skin.fontSmall, skin.textDim);
        UIFactory.Place(hint.rectTransform, UIFactory.Top, new Vector2(0f, CardTop - CardH - 52f - 96f - 18f), new Vector2(900f, 32f));

        if (skin.uiButtonSound != null)
            gameObject.AddComponent<MenuClickSounds>().Setup(skin.uiButtonSound, new Transform[] { root }, new Transform[] { takeButton.transform });
        Hide();
    }

    private CardSlot BuildSlot(int index)
    {
        CardSlot slot = new CardSlot();
        slot.root = UIFactory.CreateRect($"Card{index}", root);
        UIFactory.Place(slot.root, UIFactory.Top, new Vector2(0.5f, 1f), new Vector2(SlotX(index, 3), CardTop), new Vector2(CardW, CardH));

        float s = skin.artScale;
        slot.ring = UIFactory.CreateImage("Ring", slot.root, catalog.SelectRing);
        UIFactory.Place(slot.ring.rectTransform, UIFactory.Center, Vector2.zero, new Vector2(CardW + 8f * s, CardH + 8f * s));
        slot.ring.enabled = false;

        slot.art = UIFactory.CreateImage("Art", slot.root, null);
        UIFactory.Place(slot.art.rectTransform, UIFactory.TopLeft, new Vector2(5f * s, -5f * s), new Vector2(62f * s, 64f * s));

        slot.frame = UIFactory.CreateImage("Frame", slot.root, catalog.GetFrame(1), Color.white, true);
        UIFactory.Stretch(slot.frame.rectTransform);
        Button button = slot.frame.gameObject.AddComponent<Button>();
        button.transition = Selectable.Transition.None;
        Navigation navigation = button.navigation;
        navigation.mode = Navigation.Mode.None;
        button.navigation = navigation;
        int captured = index;
        button.onClick.AddListener(() => Select(captured));

        // text window: art rows 73-102 -> 120 canvas units from y -292
        slot.value = UIFactory.CreateText("Value", slot.root, skin, "", skin.fontLarge, Color.white);
        UIFactory.Place(slot.value.rectTransform, UIFactory.TopLeft, new Vector2(5f * s, -73f * s - 12f), new Vector2(62f * s, 56f));
        slot.description = UIFactory.CreateText("Description", slot.root, skin, "", skin.fontSmall, skin.text);
        UIFactory.Place(slot.description.rectTransform, UIFactory.TopLeft, new Vector2(5f * s, -73f * s - 70f), new Vector2(62f * s, 36f));
        slot.description.textWrappingMode = TextWrappingModes.NoWrap;
        return slot;
    }
}
