using System;
using System.Collections.Generic;
using UnityEngine;

// The Chain built during the Player turn (rules: PROJECT_CONTEXT §2 + claude/CARD_DESIGN.md).
//  - Up to 5 slots, always filled from slot 1 (no gaps). A card can be dropped between others (TryInsert).
//    Slots 4 / 5 cost Momentum when they get filled;
//    taking any card out shifts the rest left and refunds the cost of the slot that became empty.
//    A card only goes back to the hand if the hand is not full (max hand size).
//    09/12 (developer): a hand card dropped on a FILLED slot replaces the card there (TryReplace, the old one goes back
//    to the hand); a chain card dragged onto another filled slot swaps with it (TrySwap) or onto DISCARD leaves the
//    chain without going back to the hand (TryTakeOut).
//  - Compile = a LINK between two adjacent cards of the same type (Attack-Attack / Defense-Defense /
//    Buff-Buff for the numbered Buffs: Second Wind 1 + Mending 2 = Renewal, Whetstone 3 + Focus 4 = Fury).
//    Each link costs CompileLinkCost (2 cards = 1 link = 4★, 3 cards = 2 links = 8★). Unlink = refund.
//    A linked group must be a known recipe: 2 or 3 different numbers (1+2, 1+3, 2+3, 1+2+3).
//  - BuildActions() turns the slots into the actions the ChainExecutor runs.
public class ChainSystem : MonoBehaviour
{
    public enum LinkState
    {
        None,          // not two compilable cards of the same type -> no link button
        Invalid,       // same type but the merged group is not a recipe (duplicate number / more than 3)
        Unaffordable,  // valid but not enough Momentum
        Available,     // can link now
        Linked
    }

    [SerializeField] private DeckSystem deck;
    [SerializeField] private MomentumSystem momentum;

    private readonly List<CardInstance> cards = new List<CardInstance>();
    private readonly List<bool> linkedToNext = new List<bool>();   // same length as cards; last entry always false
    private bool isLocked;

    public IReadOnlyList<CardInstance> Cards => cards;
    public int Count => cards.Count;
    public int SlotCount => Database != null ? Database.SlotCount : 5;
    public bool IsFull => cards.Count >= SlotCount;
    public bool IsLocked => isLocked;
    public int LinkCost => Database != null ? RunUpgrades.LinkCost(Database.CompileLinkCost) : 0;   // MOMENTUM II upgrade
    public int NextSlotCost => IsFull ? 0 : GetSlotCost(cards.Count);
    public MomentumSystem Momentum => momentum;

    private CardDatabaseSO Database => deck != null ? deck.Database : null;

    public event Action ChainChanged;

    private void Awake()
    {
        if (deck == null) Debug.LogError("ChainSystem has no DeckSystem", this);
        if (momentum == null) momentum = FindAnyObjectByType<MomentumSystem>();
        if (momentum == null) Debug.LogError("ChainSystem can't find MomentumSystem", this);
    }

    public int GetSlotCost(int slotIndex) => Database != null ? RunUpgrades.SlotCost(slotIndex, Database.GetSlotCost(slotIndex)) : 0;   // MOMENTUM III
    public bool Contains(CardInstance card) => cards.Contains(card);
    public int IndexOf(CardInstance card) => cards.IndexOf(card);

    // ---------- Add / remove ----------

    public bool CanAdd(CardInstance card)
    {
        return !isLocked && card != null && !IsFull && !cards.Contains(card)
               && deck.HandContains(card) && momentum.CanAfford(NextSlotCost);
    }

    public bool TryAdd(CardInstance card) => TryInsert(card, cards.Count);

    // Puts the card at slotIndex (cards after it move one slot right; past the last card = at the end).
    // The newly filled slot is paid like any new card (slots 4 / 5). Dropping a card between two linked
    // cards breaks that link and refunds it.
    public bool TryInsert(CardInstance card, int slotIndex)
    {
        if (!CanAdd(card)) return false;
        if (!momentum.TrySpend(NextSlotCost)) return false;

        int index = Mathf.Clamp(slotIndex, 0, cards.Count);
        int refund = 0;
        if (index > 0 && index < cards.Count && linkedToNext[index - 1])
        {
            linkedToNext[index - 1] = false;
            refund = LinkCost;
        }

        // Into the chain BEFORE leaving the hand: HandChanged listeners check Contains() to fly the card to the chain.
        cards.Insert(index, card);
        linkedToNext.Insert(index, false);
        deck.TakeFromHand(card);
        momentum.Add(refund);
        ChainChanged?.Invoke();
        return true;
    }

    public bool TryRemove(CardInstance card)
    {
        if (isLocked) return false;
        int index = cards.IndexOf(card);
        if (index < 0 || deck.IsHandFull) return false;

        int refund = GetSlotCost(cards.Count - 1);   // the last slot becomes empty
        if (index > 0 && linkedToNext[index - 1])
        {
            linkedToNext[index - 1] = false;
            refund += LinkCost;
        }
        if (linkedToNext[index]) refund += LinkCost;

        cards.RemoveAt(index);
        linkedToNext.RemoveAt(index);
        if (linkedToNext.Count > 0) linkedToNext[linkedToNext.Count - 1] = false;

        momentum.Add(refund);
        deck.ReturnToHand(card);
        ChainChanged?.Invoke();
        return true;
    }

    // 09/12 (developer): the card takes the place of the one at slotIndex, which goes back to the hand. The slot stays
    // filled (nothing to pay or refund for it); the links on both sides of that slot are undone and refunded.
    // Works with a full chain and a full hand (the new card leaves the hand before the old one comes back).
    public bool TryReplace(CardInstance card, int slotIndex)
    {
        if (isLocked || card == null || slotIndex < 0 || slotIndex >= cards.Count || cards.Contains(card)
            || !deck.HandContains(card)) return false;

        CardInstance old = cards[slotIndex];
        int refund = UnlinkAround(slotIndex);
        // Into the chain BEFORE leaving the hand: HandChanged listeners check Contains() to fly the card to the chain.
        cards[slotIndex] = card;
        deck.TakeFromHand(card);
        deck.ReturnToHand(old);
        momentum.Add(refund);
        ChainChanged?.Invoke();
        return true;
    }

    // 09/12: two chain cards change places. The links touching either slot are undone and refunded.
    public bool TrySwap(int a, int b)
    {
        if (isLocked || a == b || a < 0 || b < 0 || a >= cards.Count || b >= cards.Count) return false;

        int refund = UnlinkAround(a) + UnlinkAround(b);
        (cards[a], cards[b]) = (cards[b], cards[a]);
        momentum.Add(refund);
        ChainChanged?.Invoke();
        return true;
    }

    // 09/12: the card leaves the chain WITHOUT going back to the hand (dragged onto DISCARD; the caller puts it on the
    // pile). Like TryRemove: the rest shifts left, the emptied slot and the card's links are refunded.
    public bool TryTakeOut(CardInstance card)
    {
        if (isLocked) return false;
        int index = cards.IndexOf(card);
        if (index < 0) return false;

        int refund = GetSlotCost(cards.Count - 1) + UnlinkAround(index);   // the last slot becomes empty
        cards.RemoveAt(index);
        linkedToNext.RemoveAt(index);
        if (linkedToNext.Count > 0) linkedToNext[linkedToNext.Count - 1] = false;
        momentum.Add(refund);
        ChainChanged?.Invoke();
        return true;
    }

    // Undoes the links on both sides of a slot; returns the Momentum to give back.
    private int UnlinkAround(int index)
    {
        int refund = 0;
        if (index > 0 && linkedToNext[index - 1])
        {
            linkedToNext[index - 1] = false;
            refund += LinkCost;
        }
        if (index < linkedToNext.Count && linkedToNext[index])
        {
            linkedToNext[index] = false;
            refund += LinkCost;
        }
        return refund;
    }

    // ---------- Compile links (between slot i and i+1) ----------

    public bool IsLinked(int index) => index >= 0 && index < linkedToNext.Count - 1 && linkedToNext[index];

    public LinkState GetLinkState(int index)
    {
        if (index < 0 || index >= cards.Count - 1) return LinkState.None;
        if (linkedToNext[index]) return LinkState.Linked;

        CardDataSO left = cards[index].Data;
        CardDataSO right = cards[index + 1].Data;
        if (!left.CanCompile || !right.CanCompile || left.CardType != right.CardType) return LinkState.None;

        if (FindMergedCompile(index) == null) return LinkState.Invalid;
        return momentum.CanAfford(LinkCost) ? LinkState.Available : LinkState.Unaffordable;
    }

    public bool TryToggleLink(int index)
    {
        if (isLocked) return false;

        LinkState state = GetLinkState(index);
        if (state == LinkState.Linked)
        {
            linkedToNext[index] = false;
            momentum.Add(LinkCost);
            ChainChanged?.Invoke();
            return true;
        }

        if (state != LinkState.Available || !momentum.TrySpend(LinkCost)) return false;
        linkedToNext[index] = true;
        ChainChanged?.Invoke();
        return true;
    }

    // The compile card the group would become if slot index and index+1 were linked (null = not a recipe).
    public CardDataSO FindMergedCompile(int index)
    {
        GetGroup(index, out int leftStart, out int leftLength);
        GetGroup(index + 1, out int rightStart, out int rightLength);
        return FindCompile(leftStart, leftLength + rightLength);
    }

    // Compile card of the linked group that contains slot index (null = the card is not linked).
    public CardDataSO GetGroupCompile(int index)
    {
        if (index < 0 || index >= cards.Count) return null;
        GetGroup(index, out int start, out int length);
        return FindCompile(start, length);
    }

    // Group = run of linked cards that contains slot index.
    public void GetGroup(int index, out int start, out int length)
    {
        start = index;
        while (start > 0 && linkedToNext[start - 1]) start--;

        int end = index;
        while (end < cards.Count - 1 && linkedToNext[end]) end++;
        length = end - start + 1;
    }

    private CardDataSO FindCompile(int start, int length)
    {
        if (length < 2 || length > 3 || Database == null) return null;

        CardType type = cards[start].Data.CardType;
        List<int> numbers = new List<int>(length);
        for (int i = start; i < start + length; i++)
        {
            CardDataSO data = cards[i].Data;
            if (!data.CanCompile || data.CardType != type || numbers.Contains(data.BaseNumber)) return null;
            numbers.Add(data.BaseNumber);
        }
        return Database.FindCompile(type, numbers);
    }

    // ---------- Running ----------

    public List<ChainAction> BuildActions()
    {
        List<ChainAction> actions = new List<ChainAction>();
        int index = 0;
        while (index < cards.Count)
        {
            GetGroup(index, out int start, out int length);
            CardDataSO data = length == 1 ? cards[start].Data : FindCompile(start, length);
            if (data == null)   // should not happen (links are validated); fall back to single cards
            {
                for (int i = start; i < start + length; i++)
                    actions.Add(new ChainAction(cards[i].Data, cards.GetRange(i, 1), i));
            }
            else actions.Add(new ChainAction(data, cards.GetRange(start, length), start));

            index = start + length;
        }
        return actions;
    }

    // Momentum already paid for this chain (slots 4/5 + links). Shown as "★ before -> after".
    public int GetSpentMomentum()
    {
        int spent = 0;
        for (int i = 0; i < cards.Count; i++)
        {
            spent += GetSlotCost(i);
            if (linkedToNext[i]) spent += LinkCost;
        }
        return spent;
    }

    // Damage the chain would deal (27/10: Whetstone / Fury % counted for every Attack of the chain).
    // isEnemyShielded: the first HIT of the first Attack action is blocked (0 damage, its boost used up) unless the card
    // breaks guard (EnemyShield, 25/10).
    public int PreviewDamage(out int hitCount, bool isEnemyShielded = false)
    {
        int total = 0;
        List<ChainAction> actions = BuildActions();
        ChainExecutor.ReadChainBuffs(actions, out float damagePercent, out int _);   // same rule as ChainExecutor
        hitCount = 0;
        foreach (int index in ChainExecutor.BuildOrder(actions))   // Loop: the attacks before it count twice
        {
            ChainAction action = actions[index];
            CardDataSO data = action.Data;
            if (data.CardType != CardType.Attack) continue;

            bool isBlocked = isEnemyShielded && !data.BreaksGuard;   // only its first hit
            isEnemyShielded = false;   // the first Attack action breaks the shield either way
            foreach (int damage in data.HitDamages)
            {
                int dealt = RunUpgrades.ApplyAttack(damage, damagePercent);
                if (isBlocked) isBlocked = false;
                else total += dealt;
            }
            hitCount += data.HitDamages.Length;
        }
        return total;
    }

    public void Lock()
    {
        isLocked = true;
        ChainChanged?.Invoke();
    }

    // After the chain ran: every card goes to the discard pile. Momentum is NOT refunded.
    public void ClearAfterExecution()
    {
        foreach (CardInstance card in cards) deck.Discard(card);
        cards.Clear();
        linkedToNext.Clear();
        isLocked = false;
        ChainChanged?.Invoke();
    }
}
