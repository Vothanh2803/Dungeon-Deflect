using UnityEngine;
using UnityEngine.EventSystems;

// Drop a hand card here to put it into the chain: at Slot Index (0-4), or after the last card (-1).
public class ChainDropTarget : MonoBehaviour, IDropHandler
{
    [SerializeField] private PlayerTurnController turn;
    [Tooltip("0-4 = put the card in this slot. -1 = the lowest empty slot.")]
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

        // A chain card: onto another filled slot = the two swap, onto an empty slot = it moves there; anywhere else
        // it stays (ChainExpandedView puts it back).
        if (turn.Chain.Contains(view.Card))
        {
            if (slotIndex >= 0 && slotIndex < turn.Chain.SlotCount && turn.Chain.Cards[slotIndex] != view.Card
                && !turn.TrySwapInChain(view.Card, slotIndex) && turn.Chain.IsEmptySlot(slotIndex))
            {
                string moveMessage = turn.GetAddFailMessage(slotIndex);
                if (moveMessage != null) FloatingTextSpawner.Toast(moveMessage);
            }
            return;
        }

        // A hand card: onto a filled slot = it takes that slot (the card there goes back to the hand); onto an empty
        // slot = it goes into that very slot.
        bool isFilled = slotIndex >= 0 && slotIndex < turn.Chain.SlotCount && turn.Chain.Cards[slotIndex] != null;
        if (isFilled && turn.TryReplaceInChain(view.Card, slotIndex)) return;
        if (!isFilled && turn.TryInsertToChain(view.Card, slotIndex)) return;

        view.Shake();
        string message = turn.GetAddFailMessage(isFilled ? -1 : slotIndex);
        if (message != null) FloatingTextSpawner.Toast(message);
    }
}
