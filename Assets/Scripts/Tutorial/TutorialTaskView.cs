using System.Text.RegularExpressions;
using DG.Tweening;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class TutorialTaskView : MonoBehaviour
{
    private const float PlanningY = 384f;   // canvas units from the bottom: above the chain's action bar (274 - 366)
    private const float EnemyTurnY = 150f;  // the hand panel is down: where the cards were
    private const float PadX = 28f;
    private const float Height = 56f;
    private const float CheckGap = 16f;

    private static readonly Color TextColor = Color.white;
    private static readonly Color DoneColor = new Color(0.62f, 0.65f, 0.71f, 0.75f);   // grey, a little faded

    private CombatUISkinSO skin;
    private RectTransform root;
    private CanvasGroup group;
    private Image back;
    private TMP_Text label;
    private Image check;
    private string text = "";
    private int total = 1;
    private int done;
    private bool isComplete;

    public static TutorialTaskView Create(Transform canvasRoot, CombatUISkinSO uiSkin)
    {
        RectTransform rect = UIFactory.CreateRect("TutorialTask", canvasRoot);
        TutorialTaskView view = rect.gameObject.AddComponent<TutorialTaskView>();
        view.Build(uiSkin);
        return view;
    }

    private void Build(CombatUISkinSO uiSkin)
    {
        skin = uiSkin;
        root = (RectTransform)transform;
        UIFactory.Place(root, UIFactory.Bottom, UIFactory.Bottom, new Vector2(0f, PlanningY), new Vector2(400f, Height));
        group = gameObject.AddComponent<CanvasGroup>();
        group.blocksRaycasts = false;
        group.interactable = false;
        back = UIFactory.CreateImage("Back", root, null, new Color(0.04f, 0.04f, 0.06f, 0.6f));
        UIFactory.Stretch(back.rectTransform);
        label = UIFactory.CreateText("Text", root, skin, "", skin != null ? skin.fontMedium : 32f, TextColor, TextAlignmentOptions.Left);
        label.textWrappingMode = TextWrappingModes.NoWrap;
        check = UIFactory.CreateImage("Check", root, skin != null ? skin.iconCheck : null, skin != null ? skin.heal : Color.green);
        check.preserveAspect = true;
        SetVisible(false, true);
    }

    // A new task: white, "0/N", no tick.
    public void Show(string taskText, int doneCount, int totalCount)
    {
        text = taskText;
        total = Mathf.Max(1, totalCount);
        done = Mathf.Clamp(doneCount, 0, total);
        isComplete = false;
        label.color = TextColor;
        check.gameObject.SetActive(false);
        Layout();
        SetVisible(true, false);
        root.DOKill(true);
        root.localScale = Vector3.one;
        root.DOPunchScale(Vector3.one * 0.06f, 0.25f, 6, 0.5f).SetUpdate(true).SetLink(gameObject);
    }

    // The count went up (or back down): "1/2" ...
    public void SetProgress(int doneCount)
    {
        int clamped = Mathf.Clamp(doneCount, 0, total);
        if (clamped == done) return;
        bool isUp = clamped > done;
        done = clamped;
        Layout();
        if (!isUp) return;
        label.rectTransform.DOKill(true);
        label.rectTransform.localScale = Vector3.one;
        label.rectTransform.DOPunchScale(Vector3.one * 0.12f, 0.22f, 6, 0.5f).SetUpdate(true).SetLink(label.gameObject);
    }

    // Done: "N/N", grey and a little faded, green tick on the right.
    public void Complete()
    {
        done = total;
        isComplete = true;   // the coloured words go grey too
        Layout();
        label.color = DoneColor;
        check.gameObject.SetActive(true);
        RectTransform tick = check.rectTransform;
        tick.DOKill(true);
        tick.localScale = Vector3.zero;
        tick.DOScale(1f, 0.2f).SetEase(Ease.OutBack).SetUpdate(true).SetLink(check.gameObject);
    }

    public void Hide() => SetVisible(false, false);

    // Planning: above the chain's action bar; Enemy turn: lower, where the hand was.
    public void SetLow(bool low)
    {
        root.DOKill(false);
        root.DOAnchorPosY(low ? EnemyTurnY : PlanningY, 0.25f).SetEase(Ease.OutQuad).SetUpdate(true).SetLink(gameObject);
    }

    private void Layout()
    {
        string shown = isComplete ? Regex.Replace(text, "</?color[^>]*>", "") : text;
        label.text = $"{shown}  {done}/{total}";
        float textWidth = label.GetPreferredValues(label.text).x;
        float checkSize = skin != null ? UIFactory.ArtSize(skin, skin.iconCheck, new Vector2(9, 9)).y : 36f;
        float width = PadX + textWidth + CheckGap + checkSize + PadX;
        root.sizeDelta = new Vector2(width, Height);
        UIFactory.Place(label.rectTransform, UIFactory.Left, UIFactory.Left, new Vector2(PadX, 0f), new Vector2(textWidth + 4f, Height));
        UIFactory.Place(check.rectTransform, UIFactory.Left, UIFactory.Left, new Vector2(PadX + textWidth + CheckGap, 0f),
                        new Vector2(checkSize, checkSize));
    }

    private void SetVisible(bool visible, bool instant)
    {
        group.DOKill();
        if (instant) group.alpha = visible ? 1f : 0f;
        else group.DOFade(visible ? 1f : 0f, 0.15f).SetUpdate(true).SetLink(gameObject);
    }
}
