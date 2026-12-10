using System;
using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

// Tutorial hints over the combat UI (TutorialDirector drives it; real time, works in slow motion):
//   - a hint box with one or two lines (+ "TAP TO CONTINUE" when the step waits for a tap);
//   - a pulsing gold frame around the thing to use (one or several rects of the same canvas) and a bouncing chevron
//     between the box and the frame;
//   - a tap catcher over the whole screen while a step waits for a tap (Enter / Space work too);
//   - the end panel (TUTORIAL COMPLETE + what was learned + CONTINUE).
// Nothing here blocks clicks except the tap catcher and the end panel.
[RequireComponent(typeof(CanvasGroup))]
public class TutorialOverlayView : MonoBehaviour
{
    private const float FramePadding = 14f;
    private const float PanelWidth = 860f;
    private const float TextPadding = 64f;      // text margins inside the box (32 + 32)
    private const float MinPanelWidth = 160f;
    private const float NoTargetBottom = 332f;

    [SerializeField] private CombatUISkinSO skin;

    [Header("Parts (Build Default Layout fills these)")]
    [SerializeField] private RectTransform frame;
    [SerializeField] private Image[] frameSides = new Image[4];
    [SerializeField] private Image arrow;
    [SerializeField] private RectTransform hintPanel;
    [SerializeField] private TMP_Text hintText;
    [SerializeField] private TMP_Text continueText;
    [SerializeField] private Button tapCatcher;
    [SerializeField] private CanvasGroup endPanel;
    [SerializeField] private TMP_Text endTitle;
    [SerializeField] private TMP_Text endLines;
    [SerializeField] private TMP_Text endFooter;
    [SerializeField] private Button endButton;

    private CanvasGroup group;
    private RectTransform root;
    private readonly List<RectTransform> targets = new List<RectTransform>();
    private bool isWaitingTap;
    private bool isFrameOnly;   // Highlight: only the blinking frame, no box, no arrow
    private bool isSeparate;    // TapEach: one frame per target, no arrow, the box in its no-target place
    private readonly List<RectTransform> extraFrames = new List<RectTransform>();
    private readonly List<Image[]> extraSides = new List<Image[]>();
    private readonly List<RectTransform> single = new List<RectTransform>(1);
    private RectTransform panelUnder;   // TapEach: the box sits right under this target
    private readonly List<RectTransform[]> frameGroups = new List<RectTransform[]>();   // ShowFrames: one frame each
    private bool wasTapped;
    private float hideAt = -1f;
    private Action endContinue;

    // Hides the hints while something covers the screen (card details).
    public Func<bool> HideWhen { get; set; }

    private void Awake()
    {
        group = GetComponent<CanvasGroup>();
        root = (RectTransform)transform;
        group.blocksRaycasts = true;   // children decide (only the catcher and the end panel are raycast targets)
        if (tapCatcher != null) tapCatcher.onClick.AddListener(() => wasTapped = true);
        if (endButton != null) endButton.onClick.AddListener(HandleEndClicked);
        Hide();
        SetEndVisible(false);
    }

    // ---------- Hints ----------

    public void Highlight(params RectTransform[] pointAt)
    {
        Hide();
        if (pointAt != null)
            foreach (RectTransform target in pointAt) if (target != null) targets.Add(target);
        isFrameOnly = targets.Count > 0;
        LateUpdate();
    }

    public void Show(string text, params RectTransform[] pointAt)
    {
        hideAt = -1f;
        SetHint(text, false, pointAt);
    }

    // Shown for a few real seconds (unless another hint replaces it).
    public void Flash(string text, float seconds, params RectTransform[] pointAt)
    {
        SetHint(text, false, pointAt);
        hideAt = Time.unscaledTime + seconds;
    }

    // Shows the hint and waits for a tap anywhere (or Enter / Space).
    public IEnumerator Tap(string text, params RectTransform[] pointAt) => TapRoutine(text, false, pointAt);

    // Like Tap, but every target gets its own gold frame (things far apart on the screen), no arrow; the box sits
    // right under the target 'under', on top of whatever is below it.
    public IEnumerator TapEach(string text, RectTransform under, params RectTransform[] pointAt)
    {
        panelUnder = under;
        return TapRoutine(text, true, pointAt);
    }

    // A hint box that waits for nothing and blocks nothing, with one gold frame around each group of rects (a group's
    // rects share one frame); the box sits right under 'under'.
    public void ShowFrames(string text, RectTransform under, params RectTransform[][] groups)
    {
        hideAt = -1f;
        SetHint(text, false, null, true);
        panelUnder = under;
        if (groups != null)
            foreach (RectTransform[] group in groups) if (group != null && group.Length > 0) frameGroups.Add(group);
        LateUpdate();
    }

    private IEnumerator TapRoutine(string text, bool separate, RectTransform[] pointAt)
    {
        hideAt = -1f;
        SetHint(text, true, pointAt, separate);
        wasTapped = false;
        yield return null;   // the click that opened this step must not count
        while (!wasTapped)
        {
            Keyboard keyboard = Keyboard.current;
            if (keyboard != null && (keyboard.enterKey.wasPressedThisFrame || keyboard.spaceKey.wasPressedThisFrame)) break;
            yield return null;
        }
        Hide();
    }

    public void Hide()
    {
        isWaitingTap = false;
        isFrameOnly = false;
        isSeparate = false;
        panelUnder = null;
        targets.Clear();
        frameGroups.Clear();
        hideAt = -1f;
        if (hintPanel != null) hintPanel.gameObject.SetActive(false);
        if (frame != null) frame.gameObject.SetActive(false);
        foreach (RectTransform extra in extraFrames) if (extra != null) extra.gameObject.SetActive(false);
        if (arrow != null) arrow.gameObject.SetActive(false);
        if (tapCatcher != null) tapCatcher.gameObject.SetActive(false);
    }

    private void SetHint(string text, bool waitTap, RectTransform[] pointAt, bool separate = false)
    {
        isWaitingTap = waitTap;
        isFrameOnly = false;
        isSeparate = separate;
        targets.Clear();
        frameGroups.Clear();
        if (pointAt != null)
            foreach (RectTransform target in pointAt) if (target != null) targets.Add(target);

        hintText.text = text;
        continueText.gameObject.SetActive(waitTap);
        hintPanel.gameObject.SetActive(true);
        tapCatcher.gameObject.SetActive(waitTap);
        float step = skin.artScale;
        float width = Mathf.Ceil(hintText.GetPreferredValues(text, PanelWidth - TextPadding, 0f).x) + TextPadding + step;
        if (waitTap) width = Mathf.Max(width, Mathf.Ceil(continueText.GetPreferredValues(continueText.text).x) + TextPadding);
        width = Mathf.Ceil(Mathf.Clamp(width, MinPanelWidth, PanelWidth) / step) * step;
        Vector2 textSize = hintText.GetPreferredValues(text, width - TextPadding, 0f);
        float height = Mathf.Ceil(textSize.y) + (waitTap ? 92f : 52f);
        hintPanel.sizeDelta = new Vector2(width, Mathf.Ceil(height / step) * step);
        RectTransform continueRect = continueText.rectTransform;
        continueRect.sizeDelta = new Vector2(width - TextPadding, continueRect.sizeDelta.y);
        LateUpdate();
    }

    private void LateUpdate()
    {
        if (hideAt > 0f && Time.unscaledTime >= hideAt) Hide();
        group.alpha = HideWhen != null && HideWhen() ? 0f : 1f;
        float pulse = 0.55f + 0.45f * Mathf.Sin(Time.unscaledTime * 6f);
        if (isFrameOnly)
        {
            bool hasFrame = TryGetTargetBounds(out Rect area);
            frame.gameObject.SetActive(hasFrame);
            arrow.gameObject.SetActive(false);
            if (!hasFrame) return;
            area.xMin -= FramePadding; area.xMax += FramePadding;
            area.yMin -= FramePadding; area.yMax += FramePadding;
            frame.anchoredPosition = Snap(area.center);
            frame.sizeDelta = Snap(area.size);
            foreach (Image side in frameSides) side.color = new Color(skin.torchLight.r, skin.torchLight.g, skin.torchLight.b, pulse);
            return;
        }
        if (hintPanel == null || !hintPanel.gameObject.activeSelf) return;

        Vector2 half = root.rect.size * 0.5f;
        Vector2 panelSize = hintPanel.sizeDelta;
        Vector2 panelPos = new Vector2(0f, NoTargetBottom + panelSize.y * 0.5f);
        bool hasTarget = false;
        Rect bounds = default;
        if (isSeparate)
        {
            PlaceSeparateFrames(pulse);
            single.Clear();
            single.Add(panelUnder);
            if (panelUnder != null && TryGetBounds(single, out Rect under))
                panelPos = new Vector2(under.center.x, under.yMin - FramePadding - 24f - panelSize.y * 0.5f);
        }
        else
        {
            hasTarget = TryGetTargetBounds(out bounds);
            frame.gameObject.SetActive(hasTarget);
            arrow.gameObject.SetActive(hasTarget);
        }
        if (hasTarget)
        {
            bounds.xMin -= FramePadding; bounds.xMax += FramePadding;
            bounds.yMin -= FramePadding; bounds.yMax += FramePadding;
            frame.anchoredPosition = Snap(bounds.center);
            frame.sizeDelta = Snap(bounds.size);
            foreach (Image side in frameSides) side.color = new Color(skin.torchLight.r, skin.torchLight.g, skin.torchLight.b, pulse);

            bool panelAbove = bounds.center.y < 60f;   // targets low on the screen: the box goes above them
            float bob = Mathf.Round(Mathf.Abs(Mathf.Sin(Time.unscaledTime * 5f)) * 2f) * skin.artScale;
            float arrowY = panelAbove ? bounds.yMax + 30f + bob : bounds.yMin - 30f - bob;
            arrow.rectTransform.anchoredPosition = Snap(new Vector2(bounds.center.x, arrowY));
            arrow.sprite = panelAbove ? skin.iconChevronDown : skin.iconChevronUp;
            float panelY = panelAbove ? bounds.yMax + 64f + panelSize.y * 0.5f : bounds.yMin - 64f - panelSize.y * 0.5f;
            panelPos = new Vector2(bounds.center.x, panelY);
        }
        panelPos.x = Mathf.Clamp(panelPos.x, -half.x + panelSize.x * 0.5f + 24f, half.x - panelSize.x * 0.5f - 24f);
        panelPos.y = Mathf.Clamp(panelPos.y, -half.y + panelSize.y * 0.5f + 24f, half.y - panelSize.y * 0.5f - 24f);
        hintPanel.anchoredPosition = Snap(panelPos);
        if (continueText.gameObject.activeSelf) continueText.alpha = 0.5f + 0.5f * pulse;
    }

    // TapEach: the main frame on the first visible target, copies of it on the others.
    private void PlaceSeparateFrames(float pulse)
    {
        arrow.gameObject.SetActive(false);
        int shown = 0;
        int count = frameGroups.Count > 0 ? frameGroups.Count : targets.Count;
        for (int g = 0; g < count; g++)
        {
            single.Clear();
            if (frameGroups.Count > 0) { foreach (RectTransform part in frameGroups[g]) if (part != null) single.Add(part); }
            else single.Add(targets[g]);
            if (!TryGetBounds(single, out Rect area)) continue;
            area.xMin -= FramePadding; area.xMax += FramePadding;
            area.yMin -= FramePadding; area.yMax += FramePadding;
            Vector2 edge = root.rect.size * 0.5f - Vector2.one * 4f;   // a target in a corner: the frame stays on screen
            area.xMin = Mathf.Max(area.xMin, -edge.x); area.xMax = Mathf.Min(area.xMax, edge.x);
            area.yMin = Mathf.Max(area.yMin, -edge.y); area.yMax = Mathf.Min(area.yMax, edge.y);
            RectTransform box = frame;
            Image[] sides = frameSides;
            if (shown > 0)
            {
                while (extraFrames.Count < shown)
                {
                    RectTransform copy = Instantiate(frame, frame.parent);
                    copy.name = "Frame" + (extraFrames.Count + 2);
                    copy.SetSiblingIndex(frame.GetSiblingIndex() + 1);
                    extraFrames.Add(copy);
                    extraSides.Add(copy.GetComponentsInChildren<Image>(true));
                }
                box = extraFrames[shown - 1];
                sides = extraSides[shown - 1];
            }
            box.gameObject.SetActive(true);
            box.anchoredPosition = Snap(area.center);
            box.sizeDelta = Snap(area.size);
            foreach (Image side in sides) side.color = new Color(skin.torchLight.r, skin.torchLight.g, skin.torchLight.b, pulse);
            shown++;
        }
        if (shown == 0) frame.gameObject.SetActive(false);
        for (int i = Mathf.Max(0, shown - 1); i < extraFrames.Count; i++) extraFrames[i].gameObject.SetActive(false);
    }

    private readonly Vector3[] corners = new Vector3[4];   // reused by TryGetBounds (runs every LateUpdate)

    // Union of the targets' rectangles, in this view's local space (same canvas).
    private bool TryGetTargetBounds(out Rect bounds) => TryGetBounds(targets, out bounds);

    private bool TryGetBounds(List<RectTransform> list, out Rect bounds)
    {
        bounds = default;
        bool any = false;
        foreach (RectTransform target in list)
        {
            if (target == null || !target.gameObject.activeInHierarchy) continue;
            target.GetWorldCorners(corners);
            for (int i = 0; i < 4; i++)
            {
                Vector2 local = root.InverseTransformPoint(corners[i]);
                if (!any)
                {
                    bounds = new Rect(local, Vector2.zero);
                    any = true;
                }
                else
                {
                    bounds.xMin = Mathf.Min(bounds.xMin, local.x); bounds.xMax = Mathf.Max(bounds.xMax, local.x);
                    bounds.yMin = Mathf.Min(bounds.yMin, local.y); bounds.yMax = Mathf.Max(bounds.yMax, local.y);
                }
            }
        }
        return any;
    }

    private Vector2 Snap(Vector2 value)
    {
        float step = skin != null ? skin.artScale : 4f;
        return new Vector2(Mathf.Round(value.x / step) * step, Mathf.Round(value.y / step) * step);
    }

    // ---------- End panel ----------

    public void ShowCompletion(string title, string lines, string footer, Action onContinue)
    {
        Hide();
        endTitle.text = title;
        endLines.text = lines;
        endFooter.text = footer;
        endContinue = onContinue;
        SetEndVisible(true);
    }

    private void HandleEndClicked()
    {
        SetEndVisible(false);
        endContinue?.Invoke();
    }

    private void SetEndVisible(bool visible)
    {
        if (endPanel == null) return;
        endPanel.alpha = visible ? 1f : 0f;
        endPanel.blocksRaycasts = visible;
        endPanel.interactable = visible;
    }

    // ---------- Default layout (editor) ----------

    // Root: full-screen rect of the combat canvas, drawn above the hand / chain, under the card details and pause menu.
    public void BuildDefaultLayout(CombatUISkinSO uiSkin)
    {
        skin = uiSkin;
        UIFactory.DestroyChildren(transform);
        UIFactory.Stretch((RectTransform)transform);
        int scale = skin.artScale;

        Image catcher = UIFactory.CreateImage("TapCatcher", transform, null, new Color(0f, 0f, 0f, 0.25f), true);
        UIFactory.Stretch(catcher.rectTransform);
        tapCatcher = catcher.gameObject.AddComponent<Button>();
        tapCatcher.transition = Selectable.Transition.None;
        Navigation navigation = tapCatcher.navigation;
        navigation.mode = Navigation.Mode.None;
        tapCatcher.navigation = navigation;

        frame = UIFactory.CreateRect("Frame", transform);
        UIFactory.Place(frame, UIFactory.Center, Vector2.zero, new Vector2(200f, 200f));
        float t = 2 * scale;
        Vector2[,] sides =
        {
            { new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, -t), Vector2.zero },
            { new Vector2(0f, 0f), new Vector2(1f, 0f), Vector2.zero, new Vector2(0f, t) },
            { new Vector2(0f, 0f), new Vector2(0f, 1f), Vector2.zero, new Vector2(t, 0f) },
            { new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(-t, 0f), Vector2.zero },
        };
        frameSides = new Image[4];
        for (int i = 0; i < 4; i++)
        {
            Image side = UIFactory.CreateImage("Side", frame, null, skin.torchLight);
            side.rectTransform.anchorMin = sides[i, 0];
            side.rectTransform.anchorMax = sides[i, 1];
            side.rectTransform.offsetMin = sides[i, 2];
            side.rectTransform.offsetMax = sides[i, 3];
            frameSides[i] = side;
        }

        arrow = UIFactory.CreateImage("Arrow", transform, skin.iconChevronDown, skin.torchLight);
        UIFactory.Place(arrow.rectTransform, UIFactory.Center, Vector2.zero, UIFactory.ArtSize(skin, skin.iconChevronDown, new Vector2(12, 12)) * 1.5f);

        Image panel = UIFactory.CreateImage("Hint", transform, skin.panelDark, skin.panelDark != null ? Color.white : new Color(0f, 0f, 0f, 0.85f));
        hintPanel = panel.rectTransform;
        UIFactory.Place(hintPanel, UIFactory.Center, new Vector2(0f, 250f), new Vector2(PanelWidth, 120f));
        hintText = UIFactory.CreateText("Text", hintPanel, skin, "", skin.fontMedium, skin.text, TextAlignmentOptions.Top);
        hintText.rectTransform.anchorMin = Vector2.zero;
        hintText.rectTransform.anchorMax = Vector2.one;
        hintText.rectTransform.offsetMin = new Vector2(32f, 20f);
        hintText.rectTransform.offsetMax = new Vector2(-32f, -24f);
        continueText = UIFactory.CreateText("Continue", hintPanel, skin, "TAP TO CONTINUE", skin.fontSmall, skin.torchLight);
        UIFactory.Place(continueText.rectTransform, UIFactory.Bottom, new Vector2(0f, 14f), new Vector2(PanelWidth - 64f, 32f));

        // End panel: dim + stone panel.
        RectTransform end = UIFactory.CreateRect("End", transform);
        UIFactory.Stretch(end);
        endPanel = end.gameObject.AddComponent<CanvasGroup>();
        Image endDim = UIFactory.CreateImage("Dim", end, null, new Color(0.07f, 0.07f, 0.07f, 0.85f), true);
        UIFactory.Stretch(endDim.rectTransform);
        Image endBox = UIFactory.CreateImage("Panel", end, skin.panelStone, true);
        UIFactory.Place(endBox.rectTransform, UIFactory.Center, new Vector2(0f, 10f), new Vector2(980f, 700f));
        endTitle = UIFactory.CreateText("Title", endBox.transform, skin, "TUTORIAL COMPLETE", skin.fontLarge, skin.torchLight);
        UIFactory.Place(endTitle.rectTransform, UIFactory.Top, new Vector2(0f, -44f), new Vector2(900f, 70f));
        endLines = UIFactory.CreateText("Lines", endBox.transform, skin, "", skin.fontMedium, skin.text, TextAlignmentOptions.TopLeft);
        UIFactory.Place(endLines.rectTransform, UIFactory.Top, new Vector2(0f, -140f), new Vector2(760f, 360f));
        endLines.lineSpacing = 18f;
        endFooter = UIFactory.CreateText("Footer", endBox.transform, skin, "", skin.fontMedium, skin.momentumLight);
        UIFactory.Place(endFooter.rectTransform, UIFactory.Bottom, new Vector2(0f, 150f), new Vector2(900f, 50f));
        endButton = UIFactory.CreateButton("ContinueButton", endBox.transform, skin, skin.btnTorch, skin.btnTorchPressed, "CONTINUE", skin.fontMedium, skin.torchLight, out _);
        UIFactory.Place((RectTransform)endButton.transform, UIFactory.Bottom, new Vector2(0f, 40f), new Vector2(360f, 88f));
    }
}
