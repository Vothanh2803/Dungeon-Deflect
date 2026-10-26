using System;
using System.Collections.Generic;
using UnityEngine;

// Every card + compile recipe + deck rules + Momentum prices, in one place to tune.
[CreateAssetMenu(fileName = "CardDatabaseSO", menuName = "Cards/Card Database", order = 1)]
public class CardDatabaseSO : ScriptableObject
{
    [Serializable]
    public class DeckEntry
    {
        public CardDataSO card;
        [Min(0)] public int count = 1;
    }

    [Tooltip("All cards, base cards AND compile results. Compile results are found by type + components.")]
    [SerializeField] private CardDataSO[] cards = new CardDataSO[0];
    [SerializeField] private DeckEntry[] starterDeck = new DeckEntry[0];

    [Header("Hand")]
    [Tooltip("Cards in the hand on the first Player turn of the fight.")]
    [SerializeField, Min(0)] private int startingHandSize = 4;
    [Tooltip("Cards drawn at the start of every following Player turn. Cards not played stay in the hand.")]
    [SerializeField, Min(0)] private int drawPerTurn = 2;
    [Tooltip("Drawn instead of Draw Per Turn when a Player turn starts with an EMPTY hand (every card was played or thrown away).")]
    [SerializeField, Min(0)] private int emptyHandDraw = 4;
    [Tooltip("The hand never holds more than this: extra draws stay in the draw pile, DRAW 1 is off, " +
             "and a card can't go back from the chain to a full hand.")]
    [SerializeField, Min(1)] private int maxHandSize = 8;

    [Header("Momentum prices")]
    [Tooltip("Cost of placing a card into slot 1..5 (refunded when the card is taken out).")]
    [SerializeField] private int[] slotCosts = { 0, 0, 0, 10, 15 };
    [Tooltip("Each compile link costs this (2 cards = 1 link, 3 cards = 2 links). Refunded on unlink.")]
    [SerializeField, Min(0)] private int compileLinkCost = 4;
    [Tooltip("'DRAW 1' button: first use this turn.")]
    [SerializeField, Min(0)] private int drawCost = 3;
    [Tooltip("'DRAW 1' button: added for every extra use in the same turn.")]
    [SerializeField, Min(0)] private int drawCostStep = 1;
    [Tooltip("Momentum gained for every hand card dropped on DISCARD.")]
    [SerializeField, Min(0)] private int discardGain = 1;   // developer 25/10: 2 -> 1 (renamed: the new default applies)

    public IReadOnlyList<CardDataSO> Cards => cards;
    public IReadOnlyList<DeckEntry> StarterDeck => starterDeck;
    public int StartingHandSize => startingHandSize;
    public int DrawPerTurn => drawPerTurn;
    public int EmptyHandDraw => emptyHandDraw;
    public int MaxHandSize => maxHandSize;
    public int CompileLinkCost => compileLinkCost;
    public int DrawCost => drawCost;
    public int DrawCostStep => drawCostStep;
    public int DiscardMomentum => discardGain;
    public int SlotCount => slotCosts.Length;

    public int GetSlotCost(int slotIndex) => slotIndex >= 0 && slotIndex < slotCosts.Length ? slotCosts[slotIndex] : 0;

    // Compile result for these base numbers (order doesn't matter), or null when there is no recipe.
    public CardDataSO FindCompile(CardType type, IList<int> numbers)
    {
        if (numbers == null || numbers.Count < 2) return null;

        foreach (CardDataSO card in cards)
        {
            if (card == null || card.CardType != type || !card.IsCompile) continue;
            if (HasSameNumbers(card.Components, numbers)) return card;
        }
        return null;
    }

    private static bool HasSameNumbers(int[] a, IList<int> b)
    {
        if (a.Length != b.Count) return false;
        foreach (int number in b)
        {
            if (Array.IndexOf(a, number) < 0) return false;
        }
        return true;
    }

#if UNITY_EDITOR
    public void EditorSetup(CardDataSO[] allCards, DeckEntry[] deck)
    {
        cards = allCards;
        starterDeck = deck;
    }
#endif
}
