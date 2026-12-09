using UnityEngine;
using UnityEngine.EventSystems;

// Drop a hand card here to put it into the chain: at Slot Index (0-4), or after the last card (-1).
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

        bool isFilled = slotIndex >= 0 && slotIndex < turn.Chain.Count;
        if (isFilled && turn.TryReplaceInChain(view.Card, slotIndex)) return;
        int index = slotIndex < 0 ? turn.Chain.Count : slotIndex;
        if (turn.TryInsertToChain(view.Card, index)) return;

        view.Shake();
        string message = turn.GetAddFailMessage();
        if (message != null) FloatingTextSpawner.Toast(message);
    }
}
