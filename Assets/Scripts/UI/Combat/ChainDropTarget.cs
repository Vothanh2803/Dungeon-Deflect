using UnityEngine;
using UnityEngine.EventSystems;

// Drop a hand card here to put it into the chain: at Slot Index (0-4), or after the last card (-1).
// Needs a raycast target on this object or a child: OnDrop goes up from the graphic under the pointer.
public class ChainDropTarget : MonoBehaviour, IDropHandler
{
    [SerializeField] private PlayerTurnController turn;
    [Tooltip("0-4 = put the card at this slot (the cards after it move right). -1 = after the last card.")]
    [SerializeField] private int slotIndex = -1;

    public void Setup(PlayerTurnController turnController, int index)
    {
        turn = turnController;
        slotIndex = index;
    }

    private void Start()
    {
        if (turn == null) turn = FindAnyObjectByType<PlayerTurnController>();
    }

    public void OnDrop(PointerEventData eventData)
    {
        CardView view = eventData.pointerDrag != null ? eventData.pointerDrag.GetComponent<CardView>() : null;
        if (turn == null || view == null || !view.IsDraggable || view.Card == null) return;

        int index = slotIndex < 0 ? turn.Chain.Count : slotIndex;
        if (turn.TryInsertToChain(view.Card, index)) return;

        view.Shake();
        string message = turn.GetAddFailMessage();
        if (message != null) FloatingTextSpawner.Toast(message);
    }
}
