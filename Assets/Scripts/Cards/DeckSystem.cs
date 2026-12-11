using System;
using System.Collections.Generic;
using UnityEngine;

public class DeckSystem : MonoBehaviour
{
    [SerializeField] private CardDatabaseSO database;

    private readonly List<CardInstance> drawPile = new List<CardInstance>();
    private readonly List<CardInstance> hand = new List<CardInstance>();
    private readonly List<CardInstance> discardPile = new List<CardInstance>();
    private bool isLightOnly;

    public CardDatabaseSO Database => database;
    public IReadOnlyList<CardInstance> Hand => hand;
    public int DrawPileCount => drawPile.Count;
    public int DiscardPileCount => discardPile.Count;
    public bool CanDraw => drawPile.Count + discardPile.Count > 0;
    public int MaxHandSize => database != null ? database.MaxHandSize : int.MaxValue;
    public bool IsHandFull => hand.Count >= MaxHandSize;
    public bool HandContains(CardInstance card) => hand.Contains(card);

    public event Action HandChanged;
    public event Action PilesChanged;
    public event Action<int> DeckReshuffled;   // cards moved from the discard pile into the draw pile
    public bool IsReshuffleHidden { get; set; }   // Training I: the discard goes back without the riffle animation
    public event Action<int> DrawBlocked;   // a draw stopped because the hand is full: how many cards were not drawn

    private void Awake()
    {
        if (database == null)
        {
            Debug.LogError("DeckSystem has no CardDatabaseSO", this);
            return;
        }
        isLightOnly = StageProgress.IsLightOnly(StageSession.Played);
        BuildStarterDeck();
    }

    private bool IsInDeck(CardDatabaseSO.DeckEntry entry) =>
        entry != null && entry.card != null && !(isLightOnly && (entry.card.PostureGainBonus > 0f || entry.card.PosturePerHit > 0));

    private void BuildStarterDeck()
    {
        drawPile.Clear();
        hand.Clear();
        discardPile.Clear();

        foreach (CardDatabaseSO.DeckEntry entry in database.StarterDeck)
        {
            if (!IsInDeck(entry)) continue;
            for (int i = 0; i < entry.count; i++) drawPile.Add(new CardInstance(entry.card));
        }
        Shuffle(drawPile);
    }

    // Tutorial: piles emptied, then these cards are drawn first, in this order; after them the starter deck (shuffled)
    // when appendStarterDeck.
    public void SetDrawOrder(IList<CardDataSO> order, bool appendStarterDeck)
    {
        drawPile.Clear();
        hand.Clear();
        discardPile.Clear();
        if (appendStarterDeck && database != null)
        {
            foreach (CardDatabaseSO.DeckEntry entry in database.StarterDeck)
            {
                if (!IsInDeck(entry)) continue;
                for (int i = 0; i < entry.count; i++) drawPile.Add(new CardInstance(entry.card));
            }
            Shuffle(drawPile);
        }
        // Draw() takes the LAST card of the pile: the first card of the order goes last.
        for (int i = order.Count - 1; i >= 0; i--)
            if (order[i] != null) drawPile.Add(new CardInstance(order[i]));
        HandChanged?.Invoke();
        PilesChanged?.Invoke();
    }

    // Tutorial: the whole deck is exactly these cards (one each, shuffled); hand and piles emptied.
    public void SetDeck(IList<CardDataSO> cards)
    {
        drawPile.Clear();
        hand.Clear();
        discardPile.Clear();
        foreach (CardDataSO card in cards) if (card != null) drawPile.Add(new CardInstance(card));
        Shuffle(drawPile);
        HandChanged?.Invoke();
        PilesChanged?.Invoke();
    }

    // Tutorial: takes every card like this out of the deck (draw pile, discard pile and hand). Returns how many.
    public int RemoveAll(Predicate<CardDataSO> match)
    {
        int removed = drawPile.RemoveAll(card => match(card.Data)) + discardPile.RemoveAll(card => match(card.Data))
                      + hand.RemoveAll(card => match(card.Data));
        if (removed == 0) return 0;
        HandChanged?.Invoke();
        PilesChanged?.Invoke();
        return removed;
    }

    // Tutorial: the next draws are these cards, in this order. Each is taken from the draw pile or the discard pile
    // (a card of the deck already used comes back); a card the deck does not have is made.
    public void StackNext(IList<CardDataSO> cards)
    {
        var picked = new List<CardInstance>();
        foreach (CardDataSO data in cards)
        {
            if (data == null) continue;
            CardInstance found = TakeFirst(drawPile, data) ?? TakeFirst(discardPile, data);
            picked.Add(found ?? new CardInstance(data));
        }
        // Draw() takes the LAST card of the pile: the first card of the order goes last.
        for (int i = picked.Count - 1; i >= 0; i--) drawPile.Add(picked[i]);
        PilesChanged?.Invoke();
    }

    private static CardInstance TakeFirst(List<CardInstance> pile, CardDataSO data)
    {
        for (int i = 0; i < pile.Count; i++)
        {
            if (pile[i].Data != data) continue;
            CardInstance card = pile[i];
            pile.RemoveAt(i);
            return card;
        }
        return null;
    }

    // Returns how many cards were actually drawn (less than asked when the hand is full or both piles run out).
    public int Draw(int count)
    {
        int drawn = 0;
        for (int i = 0; i < count; i++)
        {
            if (IsHandFull) break;
            if (drawPile.Count == 0 && !ReshuffleDiscardIntoDrawPile()) break;

            CardInstance card = drawPile[drawPile.Count - 1];
            drawPile.RemoveAt(drawPile.Count - 1);
            card.RollCurse();   // Loop: a new curse every draw
            hand.Add(card);
            drawn++;
        }

        if (drawn > 0)
        {
            HandChanged?.Invoke();
            PilesChanged?.Invoke();
        }
        if (drawn < count && IsHandFull) DrawBlocked?.Invoke(count - drawn);
        return drawn;
    }

    public bool TakeFromHand(CardInstance card)
    {
        if (!hand.Remove(card)) return false;
        HandChanged?.Invoke();
        return true;
    }

    public void ReturnToHand(CardInstance card)
    {
        if (card == null || hand.Contains(card)) return;
        hand.Add(card);
        HandChanged?.Invoke();
    }

    // A hand card thrown away by the player.
    public bool DiscardFromHand(CardInstance card)
    {
        if (card == null || !hand.Remove(card)) return false;
        discardPile.Add(card);
        HandChanged?.Invoke();
        PilesChanged?.Invoke();
        return true;
    }

    // A card that left the hand (played from the Chain) goes to the discard pile.
    public void Discard(CardInstance card)
    {
        if (card == null) return;
        hand.Remove(card);
        discardPile.Add(card);
        PilesChanged?.Invoke();
    }

    // Regroup: returns how many cards went back (0 = the discard pile was empty).
    public int RecycleDiscard()
    {
        int count = discardPile.Count;
        if (!ReshuffleDiscardIntoDrawPile()) return 0;
        PilesChanged?.Invoke();
        return count;
    }

    private bool ReshuffleDiscardIntoDrawPile()
    {
        if (discardPile.Count == 0) return false;

        int count = discardPile.Count;
        drawPile.AddRange(discardPile);
        discardPile.Clear();
        Shuffle(drawPile);
        if (!IsReshuffleHidden) DeckReshuffled?.Invoke(count);   // the hand's riffle animation + sound
        return true;
    }

    private static void Shuffle(List<CardInstance> cards)
    {
        for (int i = cards.Count - 1; i > 0; i--)
        {
            int j = UnityEngine.Random.Range(0, i + 1);
            (cards[i], cards[j]) = (cards[j], cards[i]);
        }
    }
}
