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
    private const float NoteHeight = 34f;   // the small "(...)" line under the task (the box grows by this)
    private const float PadY = 8f;          // with a note: space above the task and under the note
    private const float NoteRow = 30f;

    private static readonly Color TextColor = Color.white;
    private static readonly Color DoneColor = new Color(0.62f, 0.65f, 0.71f, 0.75f);   // grey, a little faded

    private CombatUISkinSO skin;
    private RectTransform root;
    private CanvasGroup group;
    private Image back;
    private TMP_Text label;
    private TMP_Text noteLabel;
    private Image check;
    private string text = "";
    private string note = "";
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
        noteLabel = UIFactory.CreateText("Note", root, skin, "", skin != null ? skin.fontSmall : 24f, TextColor, TextAlignmentOptions.Center);
        noteLabel.textWrappingMode = TextWrappingModes.NoWrap;
        check = UIFactory.CreateImage("Check", root, skin != null ? skin.iconCheck : null, skin != null ? skin.heal : Color.green);
        check.preserveAspect = true;
        SetVisible(false, true);
    }

    // A new task: white, "0/N", no tick. taskNote: a smaller "(...)" line under it (null / empty = none).
    public void Show(string taskText, int doneCount, int totalCount, string taskNote = null)
    {
        text = taskText;
        note = string.IsNullOrEmpty(taskNote) ? "" : taskNote;
        total = Mathf.Max(1, totalCount);
        done = Mathf.Clamp(doneCount, 0, total);
        isComplete = false;
        label.color = TextColor;
        noteLabel.color = TextColor;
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
        noteLabel.color = DoneColor;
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
        bool hasNote = note.Length > 0;
        noteLabel.gameObject.SetActive(hasNote);
        noteLabel.text = isComplete ? Regex.Replace(note, "</?color[^>]*>", "") : note;
        float textWidth = label.GetPreferredValues(label.text).x;
        float noteWidth = hasNote ? noteLabel.GetPreferredValues(noteLabel.text).x : 0f;
        float checkSize = skin != null ? UIFactory.ArtSize(skin, skin.iconCheck, new Vector2(9, 9)).y : 36f;
        // The box keeps one width (room for the tick); every line is centred in it, the task line with its tick once done.
        float width = PadX + Mathf.Max(textWidth + CheckGap + checkSize, noteWidth) + PadX;
        float height = Height + (hasNote ? NoteHeight : 0f);   // the box grows upward (bottom pivot)
        root.sizeDelta = new Vector2(width, height);
        float taskRow = hasNote ? height - PadY * 2f - NoteRow : Height;
        float taskY = -(hasNote ? PadY : 0f) - taskRow * 0.5f;
        float lineWidth = textWidth + (isComplete ? CheckGap + checkSize : 0f);
        float lineLeft = -lineWidth * 0.5f;
        UIFactory.Place(label.rectTransform, UIFactory.Top, UIFactory.Left, new Vector2(lineLeft, taskY), new Vector2(textWidth + 4f, taskRow));
        UIFactory.Place(check.rectTransform, UIFactory.Top, UIFactory.Left, new Vector2(lineLeft + textWidth + CheckGap, taskY),
                        new Vector2(checkSize, checkSize));
        if (hasNote)
            UIFactory.Place(noteLabel.rectTransform, UIFactory.Top, UIFactory.Center,
                            new Vector2(0f, -height + PadY + NoteRow * 0.5f), new Vector2(noteWidth + 4f, NoteRow));
    }

    private void SetVisible(bool visible, bool instant)
    {
        group.DOKill();
        if (instant) group.alpha = visible ? 1f : 0f;
        else group.DOFade(visible ? 1f : 0f, 0.15f).SetUpdate(true).SetLink(gameObject);
    }
}
