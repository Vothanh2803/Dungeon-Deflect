using DG.Tweening;
using UnityEngine;
using UnityEngine.EventSystems;

// Drop a hand card on the discard pile to throw it away (planning only; gives CardDatabaseSO.DiscardMomentum ★).
// The pile grows a little while a card is dragged over it. Needs a raycast target on this object.
public class DiscardDropTarget : MonoBehaviour, IDropHandler, IPointerEnterHandler, IPointerExitHandler
{
    [SerializeField] private PlayerTurnController turn;
    [SerializeField, Min(1f)] private float hoverScale = 1.12f;

    public void Setup(PlayerTurnController turnController) => turn = turnController;

    private void Start()
    {
        if (turn == null) turn = FindAnyObjectByType<PlayerTurnController>();
    }

    private void OnDisable()
    {
        transform.DOKill();
        transform.localScale = Vector3.one;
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
        MomentumGainFxView.SetNextSource((RectTransform)transform);   // the "+2 ★" rises from the pile
        if (!turn.TryDiscardFromHand(view.Card)) view.Shake();
    }

    // Only hand cards are draggable (CardView.IsDraggable).
    private static CardView GetDraggedCard(PointerEventData eventData)
    {
        CardView view = eventData.pointerDrag != null ? eventData.pointerDrag.GetComponent<CardView>() : null;
        return view != null && view.IsDraggable && view.Card != null ? view : null;
    }

    private void SetHovered(bool isHovered)
    {
        transform.DOKill();
        transform.DOScale(isHovered ? hoverScale : 1f, 0.1f).SetUpdate(true).SetLink(gameObject);
    }
}
