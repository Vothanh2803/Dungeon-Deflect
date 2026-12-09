using DG.Tweening;
using UnityEngine;
using UnityEngine.EventSystems;

// Drop a hand card on the discard pile to throw it away (planning only; gives CardDatabaseSO.DiscardMomentum ★).
// 09/12 (developer): a chain card dragged out of its slot can be thrown away here too (its slot / links are refunded).
// The pile grows a little while a card is dragged over it. Needs a raycast target on this object.
// 09/12 (developer): while the hand is FULL in the planning phase (and DISCARD is allowed), the pile shakes a little,
// swells and settles every couple of real seconds - throw a card away for room. 09/12 (developer): the shake TILTS left /
// right around the pile's pivot (rotation), it doesn't slide sideways any more. It stops the moment the hand is no
// longer full (a card went into the chain or was thrown away), when the planning ends, or while a card hovers it.
// 09/12 (developer): a card actually thrown away plays CombatUISkinSO.discardSound (skin read from HandView, tool 2).
public class DiscardDropTarget : MonoBehaviour, IDropHandler, IPointerEnterHandler, IPointerExitHandler
{
    [SerializeField] private PlayerTurnController turn;
    [SerializeField, Min(1f)] private float hoverScale = 1.12f;

    [Header("Hand full: nudge")]
    [Tooltip("Real seconds between two nudges (the first one comes this long after the hand got full).")]
    [SerializeField, Min(0.5f)] private float fullNudgeInterval = 2f;
    [SerializeField, Min(1f)] private float fullNudgeScale = 1.08f;
    [Tooltip("Degrees of the left / right tilt of the shake.")]
    [SerializeField, Min(0f)] private float fullNudgeTilt = 8f;

    private bool isHovered;
    private bool wasFull;
    private float nextNudgeAt;
    private Sequence nudge;
    private CombatUISkinSO soundSkin;

    public void Setup(PlayerTurnController turnController) => turn = turnController;

    private void Start()
    {
        if (turn == null) turn = FindAnyObjectByType<PlayerTurnController>();
    }

    private void OnDisable()
    {
        StopNudge();
        transform.DOKill();
        transform.localScale = Vector3.one;
        transform.localRotation = Quaternion.identity;
    }

    private void Update()
    {
        bool isFull = turn != null && turn.IsPlanning && turn.Deck != null && turn.Deck.IsHandFull
                      && turn.Allows(TurnAction.DiscardCard) && !isHovered;
        if (!isFull)
        {
            if (wasFull) StopNudge();
            wasFull = false;
            return;
        }
        if (!wasFull)
        {
            wasFull = true;
            nextNudgeAt = Time.unscaledTime + fullNudgeInterval;
            return;
        }
        if (Time.unscaledTime < nextNudgeAt) return;
        nextNudgeAt = Time.unscaledTime + fullNudgeInterval;
        PlayNudge();
    }

    // Swell + a short left / right tilt, back to the exact size and upright. The position is never touched.
    private void PlayNudge()
    {
        StopNudge();
        Transform pile = transform;
        pile.localRotation = Quaternion.identity;
        nudge = DOTween.Sequence().SetUpdate(true).SetLink(gameObject);
        nudge.Append(pile.DOScale(fullNudgeScale, 0.12f).SetEase(Ease.OutQuad));
        nudge.Join(pile.DOPunchRotation(new Vector3(0f, 0f, fullNudgeTilt), 0.4f, 8, 0.5f));
        nudge.Insert(0.28f, pile.DOScale(1f, 0.22f).SetEase(Ease.InOutQuad));
        nudge.OnKill(() =>
        {
            if (pile == null) return;
            pile.localRotation = Quaternion.identity;
            if (!isHovered) pile.localScale = Vector3.one;
        });
    }

    private void StopNudge()
    {
        if (nudge != null && nudge.IsActive()) nudge.Kill();
        nudge = null;
    }

    public void OnPointerEnter(PointerEventData eventData)
    {
        if (eventData.dragging && GetDraggedCard(eventData) != null) SetHovered(true);
    }

    public void OnPointerExit(PointerEventData eventData) => SetHovered(false);

    public void OnDrop(PointerEventData eventData)
    {
        SetHovered(false);
        CardView view = GetDraggedCard(eventData);
        if (turn == null || view == null) return;
        MomentumGainFxView.SetNextSource((RectTransform)transform);   // the "+1 ★" rises from the pile
        bool isDiscarded = turn.Chain.Contains(view.Card) ? turn.TryDiscardFromChain(view.Card) : turn.TryDiscardFromHand(view.Card);
        if (!isDiscarded) view.Shake();
        else PlayDiscardSound();
    }

    private void PlayDiscardSound()
    {
        if (soundSkin == null)
        {
            HandView hand = FindAnyObjectByType<HandView>();
            soundSkin = hand != null ? hand.Skin : null;
        }
        if (soundSkin == null || soundSkin.discardSound == null || AudioManager.Instance == null) return;
        AudioManager.Instance.PlaySFX(soundSkin.discardSound, soundSkin.discardVolume, 1f);
    }

    // Hand cards and (09/12) chain cards are draggable (CardView.IsDraggable).
    private static CardView GetDraggedCard(PointerEventData eventData)
    {
        CardView view = eventData.pointerDrag != null ? eventData.pointerDrag.GetComponent<CardView>() : null;
        return view != null && view.IsDraggable && view.Card != null ? view : null;
    }

    private void SetHovered(bool hovered)
    {
        isHovered = hovered;
        StopNudge();   // the hover owns the size now
        transform.DOKill();
        transform.DOScale(hovered ? hoverScale : 1f, 0.1f).SetUpdate(true).SetLink(gameObject);
    }
}
