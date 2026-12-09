using UnityEngine;
using UnityEngine.EventSystems;

// Drop a hand card here to put it into the chain: at Slot Index (0-4), or after the last card (-1).
// 09/12 (developer): on a FILLED slot the hand card replaces the card there (it goes back to the hand); a chain card
// dragged out of its slot (ChainExpandedView) and dropped on another filled slot swaps with it.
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

        // A chain card: onto another filled slot = the two swap; anywhere else it stays (ChainExpandedView puts it back).
        if (turn.Chain.Contains(view.Card))
        {
            if (slotIndex >= 0 && slotIndex < turn.Chain.Count && turn.Chain.Cards[slotIndex] != view.Card)
                turn.TrySwapInChain(view.Card, slotIndex);
            return;
        }

        // A hand card on a filled slot = replace. The tutorial may forbid taking the old card out: then it is inserted
        // there, like before 09/12. Empty slot / arena = after the last card.
        bool isFilled = slotIndex >= 0 && slotIndex < turn.Chain.Count;
        if (isFilled && turn.TryReplaceInChain(view.Card, slotIndex)) return;
        int index = slotIndex < 0 ? turn.Chain.Count : slotIndex;
        if (turn.TryInsertToChain(view.Card, index)) return;

        view.Shake();
        string message = turn.GetAddFailMessage();
        if (message != null) FloatingTextSpawner.Toast(message);
    }
}
