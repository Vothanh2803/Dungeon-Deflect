using System.Text;
using DG.Tweening;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

// Compile attack callout (developer 27/10). A compile attack plays (ChainExecutor):
//   1. the player dashes in while the camera zooms toward the enemy (CombatCameraFx),
//   2. there: a small iron tab slides out of the LEFT screen edge, under the player's HP bar - the card's name (40 pt)
//      and its recipe (gold sword + "1+3") - and the attack waits ChainExecutor's Compile Name Time,
//   3. the attack plays with the tab out,
//   4. the tab slides back into the edge while the camera zooms out and the player runs home.
// 2-card compile: tab_compile (orange inner line, grey name). 3-card compile (Heavenfall): tab_compile_gold (gold line
// and rivets, gold name). The frame is 9-slice (left side open: border l0 b8 r10 t8), sized to the name.
// Built under the HUD canvas by Tools > Project D > Advanced > 19 (or Setup Everything). Sketch: claude/compile_tab_medieval.py.
public class CompileCalloutView : MonoBehaviour
{
    private const float HiddenLeft = 24f;   // canvas units of the tab kept past the left edge (the slide's overshoot never shows a gap)
    private const string NumberColor = "#92A1B9";
    private const string PlusColor = "#FFA214";

    [Header("Parts (Build Default Layout fills these)")]
    [SerializeField] private CombatUISkinSO skin;
    [SerializeField] private RectTransform tab;
    [SerializeField] private Image frame;
    [SerializeField] private TMP_Text nameShadow;
    [SerializeField] private TMP_Text nameText;
    [SerializeField] private Image recipeIcon;
    [SerializeField] private TMP_Text recipeText;

    [Header("Place (canvas units)")]
    [Tooltip("From the top of the screen to the top of the tab (under the player's HP bar).")]
    [SerializeField] private float top = 176f;

    [Header("Text (Galmuri7: multiples of 8)")]
    [SerializeField] private float nameSize = 40f;
    [SerializeField] private float recipeSize = 32f;

    [Header("Timing (scaled seconds)")]
    [SerializeField, Min(0.01f)] private float slideIn = 0.16f;
    [SerializeField, Min(0.01f)] private float slideOut = 0.12f;

    private ChainExecutor executor;
    private Sequence sequence;
    private ChainAction shown;
    private float hiddenX;

    private int Art => skin != null ? skin.artScale : 4;

    private void Start()
    {
        executor = FindAnyObjectByType<ChainExecutor>();
        if (executor != null)
        {
            executor.CompileAttackArrived += HandleCompileArrived;
            executor.CompileAttackEnded += HandleCompileEnded;
            executor.ChainFinished += Hide;
        }
        Hide();
    }

    private void OnDestroy()
    {
        if (executor != null)
        {
            executor.CompileAttackArrived -= HandleCompileArrived;
            executor.CompileAttackEnded -= HandleCompileEnded;
            executor.ChainFinished -= Hide;
        }
        sequence?.Kill();
    }

    // The player is in place: out of the left edge, and it stays until the attack is over.
    private void HandleCompileArrived(ChainAction action)
    {
        if (tab == null || action == null || action.Data == null) return;
        bool isGold = action.Cards.Count >= 3;

        UIFactory.SetSprite(frame, isGold && skin.tabCompileGold != null ? skin.tabCompileGold : skin.tabCompile);
        string name = action.Data.DisplayName.ToUpperInvariant();
        nameText.text = name;
        nameShadow.text = name;
        nameText.fontSize = nameSize;
        nameShadow.fontSize = nameSize;
        nameText.color = isGold ? skin.torchLight : skin.text;
        recipeText.fontSize = recipeSize;
        recipeText.text = Recipe(action.Data.Components);
        float width = LayOut();

        sequence?.Kill();
        shown = action;
        tab.gameObject.SetActive(true);
        hiddenX = -width - 8f;
        tab.anchoredPosition = new Vector2(hiddenX, -top);
        sequence = DOTween.Sequence().SetLink(tab.gameObject);
        sequence.Append(tab.DOAnchorPosX(-HiddenLeft, slideIn).SetEase(Ease.OutBack));
    }

    // The attack is over: back into the edge (while the camera zooms out and the player runs home).
    private void HandleCompileEnded(ChainAction action, float backTime)
    {
        if (action != shown || tab == null || !tab.gameObject.activeSelf) return;
        shown = null;
        sequence?.Kill();
        sequence = DOTween.Sequence().SetLink(tab.gameObject);
        sequence.Append(tab.DOAnchorPosX(hiddenX, slideOut).SetEase(Ease.InQuad));
        sequence.OnComplete(Hide);
    }

    // "1+3": grey numbers, orange plus.
    private static string Recipe(int[] components)
    {
        if (components == null || components.Length == 0) return "";
        StringBuilder text = new StringBuilder();
        for (int i = 0; i < components.Length; i++)
        {
            if (i > 0) text.Append($"<color={PlusColor}>+</color>");
            text.Append($"<color={NumberColor}>{components[i]}</color>");
        }
        return text.ToString();
    }

    // Art px (x Art): left pad 4 | name / recipe | 13 (rivets + iron end). Top pad 6, name, gap 2, recipe 12, bottom pad 6.
    private float LayOut()
    {
        float art = Art;
        float left = HiddenLeft + 4f * art;
        float nameTop = 6f * art;
        float nameHeight = nameSize + nameSize / 8f;                     // glyphs + the shadow 1 font px down
        Vector2 iconSize = recipeIcon.sprite != null ? recipeIcon.sprite.rect.size * art : new Vector2(12f, 12f) * art;
        float recipeTop = nameTop + nameHeight + 2f * art;
        float height = recipeTop + iconSize.y + 6f * art;

        float nameWidth = nameText.GetPreferredValues(nameText.text).x;
        float recipeWidth = iconSize.x + 2f * art + recipeText.GetPreferredValues(recipeText.text).x;
        float width = left + Mathf.Max(nameWidth, recipeWidth) + 13f * art;

        tab.sizeDelta = new Vector2(width, height);
        PlaceText(nameText, left, nameTop + nameSize * 0.5f, nameWidth);
        PlaceText(nameShadow, left, nameTop + nameSize * 0.5f + nameSize / 8f, nameWidth);
        recipeIcon.rectTransform.anchoredPosition = new Vector2(left, -recipeTop);
        recipeIcon.rectTransform.sizeDelta = iconSize;
        PlaceText(recipeText, left + iconSize.x + 2f * art, recipeTop + iconSize.y * 0.5f, recipeWidth);
        return width;
    }

    // Text rects: midline at y (down from the tab's top).
    private static void PlaceText(TMP_Text text, float x, float y, float width)
    {
        RectTransform rect = text.rectTransform;
        rect.anchoredPosition = new Vector2(x, -y);
        rect.sizeDelta = new Vector2(width + 8f, rect.sizeDelta.y);
    }

    private void Hide()
    {
        sequence?.Kill();
        sequence = null;
        shown = null;
        if (tab != null) tab.gameObject.SetActive(false);
    }

    // ---------- Default layout ----------

    // This object: full screen, no raycasts. The tab: anchored to the top-left corner, hidden.
    public void BuildDefaultLayout(CombatUISkinSO uiSkin)
    {
        skin = uiSkin;
        UIFactory.DestroyChildren(transform);
        UIFactory.Stretch((RectTransform)transform);

        tab = UIFactory.CreateRect("Tab", transform);
        tab.anchorMin = tab.anchorMax = UIFactory.TopLeft;
        tab.pivot = UIFactory.TopLeft;
        tab.anchoredPosition = new Vector2(-HiddenLeft, -top);
        tab.sizeDelta = new Vector2(400f, 144f);

        frame = UIFactory.CreateImage("Frame", tab, skin.tabCompile);
        UIFactory.Stretch(frame.rectTransform);

        nameShadow = CreateText("NameShadow", nameSize, skin.shadow);
        nameText = CreateText("Name", nameSize, skin.text);
        nameText.text = nameShadow.text = "CROSS SLASH";

        recipeIcon = UIFactory.CreateImage("RecipeIcon", tab, skin.iconSwordGold);
        RectTransform iconRect = recipeIcon.rectTransform;
        iconRect.anchorMin = iconRect.anchorMax = UIFactory.TopLeft;
        iconRect.pivot = UIFactory.TopLeft;

        recipeText = CreateText("Recipe", recipeSize, skin.text);
        recipeText.richText = true;
        recipeText.text = Recipe(new[] { 1, 3 });
        LayOut();
        tab.anchoredPosition = new Vector2(-HiddenLeft, -top);
        tab.gameObject.SetActive(false);
    }

    private TMP_Text CreateText(string name, float size, Color color)
    {
        TextMeshProUGUI text = UIFactory.CreateText(name, tab, skin, "", size, color, TextAlignmentOptions.MidlineLeft);
        RectTransform rect = text.rectTransform;
        rect.anchorMin = rect.anchorMax = UIFactory.TopLeft;
        rect.pivot = new Vector2(0f, 0.5f);
        rect.sizeDelta = new Vector2(400f, size + 16f);
        text.textWrappingMode = TextWrappingModes.NoWrap;
        text.raycastTarget = false;
        return text;
    }
}
