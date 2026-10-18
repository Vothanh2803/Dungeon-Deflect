using System.Collections.Generic;

// One step of the chain when it runs: a single card, or a compile group (2-3 linked cards -> 1 compile card).
public sealed class ChainAction
{
    public CardDataSO Data { get; }
    public IReadOnlyList<CardInstance> Cards { get; }
    public int SlotStart { get; }
    public int SlotCount => Cards.Count;
    public bool IsCompile => Cards.Count > 1;

    public ChainAction(CardDataSO data, List<CardInstance> cards, int slotStart)
    {
        Data = data;
        Cards = cards;
        SlotStart = slotStart;
    }
}
