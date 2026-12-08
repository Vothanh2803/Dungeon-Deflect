using System;
using System.Collections.Generic;
using UnityEngine;

// Draw pile / hand / discard pile.
//  - Built from CardDatabaseSO.StarterDeck at the start of the fight, then shuffled.
//  - Draw: when the draw pile is empty the discard pile is shuffled into a new draw pile (HandView: the cards fly back).
//  - Regroup (27/10, RecycleDiscard): the discard pile goes back into the draw pile at once, shuffled with what is left.
//  - The hand holds at most CardDatabaseSO.MaxHandSize cards (8): draws stop there, the rest stays in the draw pile.
//  - Cards placed in the Chain leave the hand (TakeFromHand) and come back if taken out (ReturnToHand).
//  - After the chain runs, its cards go to the discard pile (Discard). Cards still in the hand stay for the next turn.
//  - The player can also throw a hand card away (DiscardFromHand: dragged onto the discard pile).
//  - Light-only stages (TRAINING I, THE VILLAGE, developer 08/12): the cards that build enemy Posture (Riposte, Focus) stay
//    out of the deck - there is no Posture there. Their compiles (Thorn Shield, Ready Stance, Immovable, Fury) need them,
//    so those never form either.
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
        DeckReshuffled?.Invoke(count);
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
