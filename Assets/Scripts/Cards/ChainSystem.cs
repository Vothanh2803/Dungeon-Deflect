using System;
using System.Collections.Generic;
using UnityEngine;

// The Chain built during the Player turn (rules: PROJECT_CONTEXT §2 + claude/CARD_DESIGN.md).
//  - Up to 5 slots. A card stays in the slot it was put in: a tap puts it in the lowest empty slot, a drag in the
//    slot it is dropped on (empty slots may stay between cards; the chain runs left to right and skips them).
//  - Slots 4 / 5 cost Momentum while a card sits in them; moving a card to a cheaper / dearer slot refunds / costs
//    the difference, taking it out refunds its slot.
//  - Compile links join two cards in neighbouring slots only.
//  - A card only goes back to the hand if the hand is not full (max hand size).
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

    private readonly List<CardInstance> slots = new List<CardInstance>();   // SlotCount entries, null = empty slot
    private readonly List<bool> linkedToNext = new List<bool>();           // slot i linked to slot i + 1
    private bool isLocked;

    // One entry per slot (null = empty), index = slot.
    public IReadOnlyList<CardInstance> Cards { get { EnsureSlots(); return slots; } }
    // Cards in the chain (filled slots).
    public int Count
    {
        get
        {
            int count = 0;
            foreach (CardInstance card in slots) if (card != null) count++;
            return count;
        }
    }
    public int SlotCount => Database != null ? Database.SlotCount : 5;
    public int FirstEmptySlot
    {
        get
        {
            EnsureSlots();
            for (int i = 0; i < slots.Count; i++) if (slots[i] == null) return i;
            return -1;
        }
    }
    public int LastFilledSlot
    {
        get
        {
            EnsureSlots();
            for (int i = slots.Count - 1; i >= 0; i--) if (slots[i] != null) return i;
            return -1;
        }
    }
    public int LastVacatedSlot { get; private set; } = -1;   // the slot the last card taken back to the hand left
    public bool IsFull => FirstEmptySlot < 0;
    public bool IsLocked => isLocked;
    public int LinkCost => Database != null ? RunUpgrades.LinkCost(Database.CompileLinkCost) : 0;   // MOMENTUM II upgrade
    public int NextSlotCost => IsFull ? 0 : GetSlotCost(FirstEmptySlot);
    public MomentumSystem Momentum => momentum;

    private CardDatabaseSO Database => deck != null ? deck.Database : null;

    public event Action ChainChanged;

    private void Awake()
    {
        if (deck == null) Debug.LogError("ChainSystem has no DeckSystem", this);
        if (momentum == null) momentum = FindAnyObjectByType<MomentumSystem>();
        if (momentum == null) Debug.LogError("ChainSystem can't find MomentumSystem", this);
    }

    private void EnsureSlots()
    {
        int size = SlotCount;
        while (slots.Count < size) slots.Add(null);
        while (linkedToNext.Count < size) linkedToNext.Add(false);
    }

    public int GetSlotCost(int slotIndex) => Database != null ? RunUpgrades.SlotCost(slotIndex, Database.GetSlotCost(slotIndex)) : 0;   // MOMENTUM III
    public bool Contains(CardInstance card) => card != null && slots.Contains(card);
    public int IndexOf(CardInstance card) => card != null ? slots.IndexOf(card) : -1;
    public bool IsEmptySlot(int slotIndex)
    {
        EnsureSlots();
        return slotIndex >= 0 && slotIndex < slots.Count && slots[slotIndex] == null;
    }

    // ---------- Add / remove ----------

    public bool CanAdd(CardInstance card) => CanPlace(card, FirstEmptySlot);

    public bool CanPlace(CardInstance card, int slotIndex)
    {
        return !isLocked && card != null && IsEmptySlot(slotIndex) && !Contains(card)
               && deck.HandContains(card) && momentum.CanAfford(GetSlotCost(slotIndex));
    }

    // Tap: the lowest empty slot.
    public bool TryAdd(CardInstance card) => TryInsert(card, FirstEmptySlot);

    // Puts the card in this empty slot (-1 = the lowest empty one), paying the slot (4 / 5).
    public bool TryInsert(CardInstance card, int slotIndex)
    {
        if (slotIndex < 0) slotIndex = FirstEmptySlot;
        if (!CanPlace(card, slotIndex)) return false;
        if (!momentum.TrySpend(GetSlotCost(slotIndex))) return false;

        // Into the chain BEFORE leaving the hand: HandChanged listeners check Contains() to fly the card to the chain.
        slots[slotIndex] = card;
        linkedToNext[slotIndex] = false;
        deck.TakeFromHand(card);
        ChainChanged?.Invoke();
        return true;
    }

    public bool TryRemove(CardInstance card)
    {
        if (isLocked) return false;
        int index = IndexOf(card);
        if (index < 0 || deck.IsHandFull) return false;

        int refund = GetSlotCost(index) + UnlinkAround(index);
        slots[index] = null;
        LastVacatedSlot = index;
        momentum.Add(refund);
        deck.ReturnToHand(card);
        ChainChanged?.Invoke();
        return true;
    }

    public bool TryReplace(CardInstance card, int slotIndex)
    {
        EnsureSlots();
        if (isLocked || card == null || slotIndex < 0 || slotIndex >= slots.Count || slots[slotIndex] == null || Contains(card)
            || !deck.HandContains(card)) return false;

        CardInstance old = slots[slotIndex];
        int refund = UnlinkAround(slotIndex);
        // Into the chain BEFORE leaving the hand: HandChanged listeners check Contains() to fly the card to the chain.
        slots[slotIndex] = card;
        LastVacatedSlot = slotIndex;
        deck.TakeFromHand(card);
        deck.ReturnToHand(old);
        momentum.Add(refund);
        ChainChanged?.Invoke();
        return true;
    }

    // Chain card from slot a onto slot b: a filled b = the two swap; an empty b = the card moves there (paying /
    // getting back the difference of the two slots' costs).
    public bool TrySwap(int a, int b)
    {
        EnsureSlots();
        if (isLocked || a == b || a < 0 || b < 0 || a >= slots.Count || b >= slots.Count || slots[a] == null) return false;

        if (slots[b] == null)
        {
            int extra = GetSlotCost(b) - GetSlotCost(a);
            if (extra > 0 && !momentum.TrySpend(extra)) return false;
            int moveRefund = UnlinkAround(a) + (extra < 0 ? -extra : 0);
            slots[b] = slots[a];
            slots[a] = null;
            linkedToNext[b] = false;
            momentum.Add(moveRefund);
            ChainChanged?.Invoke();
            return true;
        }

        int refund = UnlinkAround(a) + UnlinkAround(b);
        (slots[a], slots[b]) = (slots[b], slots[a]);
        momentum.Add(refund);
        ChainChanged?.Invoke();
        return true;
    }

    // Out of the chain without going back to the hand (thrown on DISCARD by the caller).
    public bool TryTakeOut(CardInstance card)
    {
        if (isLocked) return false;
        int index = IndexOf(card);
        if (index < 0) return false;

        int refund = GetSlotCost(index) + UnlinkAround(index);
        slots[index] = null;
        momentum.Add(refund);
        ChainChanged?.Invoke();
        return true;
    }

    // Undoes the links on both sides of a slot; returns the Momentum to give back.
    private int UnlinkAround(int index)
    {
        EnsureSlots();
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

    public bool IsLinked(int index)
    {
        EnsureSlots();
        return index >= 0 && index < slots.Count - 1 && linkedToNext[index];
    }

    public LinkState GetLinkState(int index)
    {
        EnsureSlots();
        if (index < 0 || index >= slots.Count - 1 || slots[index] == null || slots[index + 1] == null) return LinkState.None;
        if (linkedToNext[index]) return LinkState.Linked;

        CardDataSO left = slots[index].Data;
        CardDataSO right = slots[index + 1].Data;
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
        EnsureSlots();
        if (index < 0 || index >= slots.Count - 1 || slots[index] == null || slots[index + 1] == null) return null;
        GetGroup(index, out int leftStart, out int leftLength);
        GetGroup(index + 1, out int rightStart, out int rightLength);
        return FindCompile(leftStart, leftLength + rightLength);
    }

    // Compile card of the linked group that contains slot index (null = the card is not linked).
    public CardDataSO GetGroupCompile(int index)
    {
        EnsureSlots();
        if (index < 0 || index >= slots.Count || slots[index] == null) return null;
        GetGroup(index, out int start, out int length);
        return FindCompile(start, length);
    }

    // Group = run of linked cards that contains slot index (links only join two filled neighbouring slots).
    public void GetGroup(int index, out int start, out int length)
    {
        EnsureSlots();
        start = index;
        while (start > 0 && linkedToNext[start - 1]) start--;

        int end = index;
        while (end < slots.Count - 1 && linkedToNext[end]) end++;
        length = end - start + 1;
    }

    // The compile card of these slots as one group (null = not a recipe): the chain view shows a group before all of
    // its links have landed.
    public CardDataSO FindCompileFor(int start, int length) => FindCompile(start, length);

    private CardDataSO FindCompile(int start, int length)
    {
        if (length < 2 || length > 3 || Database == null || start < 0 || start + length > slots.Count) return null;

        CardInstance first = slots[start];
        if (first == null) return null;
        CardType type = first.Data.CardType;
        List<int> numbers = new List<int>(length);
        for (int i = start; i < start + length; i++)
        {
            if (slots[i] == null) return null;
            CardDataSO data = slots[i].Data;
            if (!data.CanCompile || data.CardType != type || numbers.Contains(data.BaseNumber)) return null;
            numbers.Add(data.BaseNumber);
        }
        return Database.FindCompile(type, numbers);
    }

    // ---------- Running ----------

    // Left to right, empty slots skipped; a linked group = one action (its compile card).
    public List<ChainAction> BuildActions()
    {
        EnsureSlots();
        List<ChainAction> actions = new List<ChainAction>();
        int index = 0;
        while (index < slots.Count)
        {
            if (slots[index] == null)
            {
                index++;
                continue;
            }
            GetGroup(index, out int start, out int length);
            CardDataSO data = length == 1 ? slots[start].Data : FindCompile(start, length);
            if (data == null)   // should not happen (links are validated); fall back to single cards
            {
                for (int i = start; i < start + length; i++)
                    if (slots[i] != null) actions.Add(new ChainAction(slots[i].Data, slots.GetRange(i, 1), i));
            }
            else actions.Add(new ChainAction(data, slots.GetRange(start, length), start));

            index = start + length;
        }
        return actions;
    }

    // Momentum already paid for this chain (filled slots 4/5 + links). Shown as "★ before -> after".
    public int GetSpentMomentum()
    {
        EnsureSlots();
        int spent = 0;
        for (int i = 0; i < slots.Count; i++)
        {
            if (slots[i] != null) spent += GetSlotCost(i);
            if (linkedToNext[i]) spent += LinkCost;
        }
        return spent;
    }

    public int PreviewDamage(out int hitCount, bool isEnemyShielded = false)
    {
        int total = 0;
        List<ChainAction> actions = BuildActions();
        hitCount = 0;
        foreach (int index in ChainExecutor.BuildOrder(actions))   // Loop: the attacks before it count twice
        {
            ChainAction action = actions[index];
            CardDataSO data = action.Data;
            if (data.CardType != CardType.Attack) continue;
            ChainExecutor.ReadBuffsBefore(actions, index, out float damagePercent, out int _);   // same rule as ChainExecutor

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
        EnsureSlots();
        for (int i = 0; i < slots.Count; i++)
        {
            if (slots[i] != null) deck.Discard(slots[i]);
            slots[i] = null;
            linkedToNext[i] = false;
        }
        isLocked = false;
        ChainChanged?.Invoke();
    }
}
