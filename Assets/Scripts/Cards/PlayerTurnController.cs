using System;
using System.Collections;
using UnityEngine;

// Player turn flow:
//   StateChanged(Player) -> clear last turn's card effects
//     -> first turn: starting hand (4) · later turns: draw 2, or 4 when the hand is empty (+ Plan Ahead)
//        · the hand holds max 8 -> planning
//        (numbers: CardDatabaseSO)
//   planning: tap or drag cards into the Chain, drag cards onto DISCARD (+2 Momentum), link compiles, DRAW 1 (Momentum), EXECUTE
//             09/12: drop a hand card on a filled slot = replace that card; drag a chain card onto another filled slot =
//             swap, onto DISCARD = thrown away (+2 Momentum, its slot / links refunded); tap a chain card = back to the hand
//   EXECUTE -> chain locked -> ChainExecutor runs it -> chain cards discarded (the hand is KEPT) -> EndPlayerTurn()
// UI calls the Try... methods; they do nothing outside the planning phase, or when the action filter (tutorial) says no.
public class PlayerTurnController : MonoBehaviour
{
    [SerializeField] private DeckSystem deck;
    [SerializeField] private ChainSystem chain;
    [SerializeField] private ChainExecutor executor;
    [SerializeField] private PlayerController player;

    [Header("Timing (scaled seconds)")]
    [Tooltip("Pause at the start of the Player turn before the cards are drawn (UI slides in).")]
    [SerializeField, Min(0f)] private float drawDelay = 0.35f;
    [SerializeField, Min(0f)] private float endTurnDelay = 0.2f;

    private GameStateManager gameStateManager;
    private MomentumSystem momentum;
    private bool isPlanning;
    private int drawUses;
    private int turnCount;   // Player turns started in this fight

    public DeckSystem Deck => deck;
    public ChainSystem Chain => chain;
    public ChainExecutor Executor => executor;
    public MomentumSystem Momentum => momentum;
    public bool IsPlanning => isPlanning;
    public int DrawOneCost => HasDatabase ? RunUpgrades.DrawCost(deck.Database.DrawCost) + drawUses * deck.Database.DrawCostStep : 0;   // MOMENTUM I
    public bool CanDrawOne => isPlanning && Allows(TurnAction.DrawOne) && HasDatabase && deck.CanDraw && !deck.IsHandFull
                              && momentum != null && momentum.CanAfford(DrawOneCost);
    private bool HasDatabase => deck != null && deck.Database != null;

    // Tutorial: which actions are allowed right now (null = all). Card / slot are given when the action has one.
    public Func<TurnAction, CardInstance, int, bool> ActionFilter { get; private set; }
    public bool Allows(TurnAction action, CardInstance card = null, int slot = -1) => ActionFilter == null || ActionFilter(action, card, slot);

    // Tutorial (05/11): cards drawn at the start of a Player turn (turn index from 0); -1 = the normal rule.
    public Func<int, int> DrawCountOverride { get; set; }

    public event Action ActionFilterChanged;   // the hand dims the cards it may not add
    public event Action PlanningStarted;   // cards drawn, the chain can be built
    public event Action PlanningEnded;     // EXECUTE pressed (or the turn ended)
    public event Action DrawOneChanged;    // price or availability of DRAW 1 changed
    public event Action<CardInstance> CardChained;   // a card went into the chain (tap, drag or the detail ADD)
    public event Action ChainExecuted;               // EXECUTE accepted: the chain starts
    public event Action<int> LinkToggled;            // COMPILE link at this slot turned on or off
    public event Action<CardInstance> CardUnchained; // a card was taken back out of the chain

    private void Start()
    {
        if (player == null) player = FindAnyObjectByType<PlayerController>();
        if (player == null || !HasDatabase || chain == null || executor == null)
        {
            Debug.LogError("PlayerTurnController needs PlayerController, DeckSystem (with a CardDatabaseSO), ChainSystem and ChainExecutor", this);
            return;
        }

        momentum = player.MomentumSystem;
        if (momentum != null) momentum.MomentumChanged += HandleMomentumChanged;
        deck.PilesChanged += HandleDeckChanged;
        deck.HandChanged += HandleDeckChanged;   // hand size limit: a card leaving the hand can enable DRAW 1

        gameStateManager = GameStateManager.Instance;
        if (gameStateManager != null) gameStateManager.StateChanged += HandleStateChanged;
        else Debug.LogError("PlayerTurnController can't find GameStateManager", this);
    }

    private void OnDestroy()
    {
        if (momentum != null) momentum.MomentumChanged -= HandleMomentumChanged;
        if (deck != null)
        {
            deck.PilesChanged -= HandleDeckChanged;
            deck.HandChanged -= HandleDeckChanged;
        }
        if (gameStateManager != null) gameStateManager.StateChanged -= HandleStateChanged;
    }

    // ---------- Turn flow ----------

    private void HandleStateChanged(GameState state)
    {
        if (state == GameState.Player)
        {
            StartCoroutine(BeginPlayerTurn());
            return;
        }

        if (isPlanning)
        {
            isPlanning = false;
            PlanningEnded?.Invoke();
        }
    }

    private IEnumerator BeginPlayerTurn()
    {
        PlayerCombatModifiers modifiers = player.PlayerCombatModifiers;
        int extraDraw = modifiers != null ? modifiers.ConsumeAndClear() : 0;   // last turn's Defense / Buff effects end here
        int regenHeal = modifiers != null ? modifiers.TickRegen() : 0;         // Mending / Renewal: heal-over-time
        if (regenHeal > 0 && !player.PlayerHealth.IsDead) player.PlayerHealth.Heal(regenHeal);
        drawUses = 0;

        if (drawDelay > 0f) yield return new WaitForSeconds(drawDelay);
        if (gameStateManager.CurrentState != GameState.Player) yield break;

        int turnDraw = deck.Hand.Count == 0 ? deck.Database.EmptyHandDraw : deck.Database.DrawPerTurn;   // empty hand: draw more
        int drawCount = turnCount == 0 ? deck.Database.StartingHandSize : turnDraw + extraDraw;
        int scripted = DrawCountOverride != null ? DrawCountOverride(turnCount) : -1;
        if (scripted >= 0) drawCount = scripted;
        turnCount++;
        deck.Draw(drawCount);   // stops at the max hand size
        isPlanning = true;
        PlanningStarted?.Invoke();
        DrawOneChanged?.Invoke();
    }

    public void SetActionFilter(Func<TurnAction, CardInstance, int, bool> filter)
    {
        ActionFilter = filter;
        ActionFilterChanged?.Invoke();
        DrawOneChanged?.Invoke();
    }

    public void ExecuteChain()
    {
        if (!isPlanning || executor.IsRunning || !Allows(TurnAction.Execute)) return;

        isPlanning = false;
        chain.Lock();
        ChainExecuted?.Invoke();
        PlanningEnded?.Invoke();
        DrawOneChanged?.Invoke();
        executor.Run(chain.BuildActions(), HandleChainFinished);
    }

    private void HandleChainFinished() => StartCoroutine(EndTurnRoutine());

    private IEnumerator EndTurnRoutine()
    {
        chain.ClearAfterExecution();   // played cards -> discard pile; the hand is kept for the next turn
        if (endTurnDelay > 0f) yield return new WaitForSeconds(endTurnDelay);
        if (gameStateManager != null) gameStateManager.EndPlayerTurn();   // does nothing after Win / Lose
    }

    // ---------- Player actions (UI) ----------

    public bool TryAddToChain(CardInstance card) =>
        ReportChained(card, isPlanning && Allows(TurnAction.AddCard, card, chain.Count) && chain.TryAdd(card));
    public bool TryInsertToChain(CardInstance card, int slotIndex) =>
        ReportChained(card, isPlanning && Allows(TurnAction.AddCard, card, slotIndex) && chain.TryInsert(card, slotIndex));

    private bool ReportChained(CardInstance card, bool isAdded)
    {
        if (isAdded) CardChained?.Invoke(card);
        return isAdded;
    }

    // Throw a hand card away: +DiscardMomentum ★ (CardDatabaseSO).
    public bool TryDiscardFromHand(CardInstance card)
    {
        if (!isPlanning || !Allows(TurnAction.DiscardCard, card) || !deck.DiscardFromHand(card)) return false;
        if (momentum != null) momentum.Add(deck.Database.DiscardMomentum);
        return true;
    }

    // 09/12 (developer): a hand card dropped on a filled slot takes its place; the old card goes back to the hand.
    public bool TryReplaceInChain(CardInstance card, int slotIndex)
    {
        if (!isPlanning || slotIndex < 0 || slotIndex >= chain.Count) return false;
        CardInstance old = chain.Cards[slotIndex];
        if (!Allows(TurnAction.AddCard, card, slotIndex) || !Allows(TurnAction.RemoveCard, old, slotIndex)
            || !chain.TryReplace(card, slotIndex)) return false;
        CardUnchained?.Invoke(old);
        CardChained?.Invoke(card);
        return true;
    }

    // 09/12: a chain card dragged onto another filled slot: the two change places.
    public bool TrySwapInChain(CardInstance card, int slotIndex)
    {
        int from = chain.IndexOf(card);
        return isPlanning && from >= 0 && Allows(TurnAction.RemoveCard, card, from) && chain.TrySwap(from, slotIndex);
    }

    // 09/12 (developer): a chain card dragged onto DISCARD: out of the chain (its slot / links refunded), onto the
    // discard pile, + DiscardMomentum ★ like a hand card.
    public bool TryDiscardFromChain(CardInstance card)
    {
        int index = chain.IndexOf(card);
        if (!isPlanning || index < 0 || !Allows(TurnAction.RemoveCard, card, index) || !Allows(TurnAction.DiscardCard, card)
            || !chain.TryTakeOut(card)) return false;
        deck.Discard(card);
        if (momentum != null) momentum.Add(deck.Database.DiscardMomentum);
        CardUnchained?.Invoke(card);
        return true;
    }

    public bool TryRemoveFromChain(CardInstance card)
    {
        if (!isPlanning || !Allows(TurnAction.RemoveCard, card, chain.IndexOf(card)) || !chain.TryRemove(card)) return false;
        CardUnchained?.Invoke(card);
        return true;
    }
    public bool TryToggleLink(int slotIndex)
    {
        if (!isPlanning || !Allows(TurnAction.ToggleLink, null, slotIndex) || !chain.TryToggleLink(slotIndex)) return false;
        LinkToggled?.Invoke(slotIndex);
        return true;
    }

    // Why a card can't go into the chain right now (null = it can, or it is not the planning phase).
    public string GetAddFailMessage()
    {
        if (!isPlanning) return null;
        if (chain.IsFull) return "The chain is full";
        if (momentum != null && !momentum.CanAfford(chain.NextSlotCost)) return $"Slot {chain.Count + 1} needs {chain.NextSlotCost} Momentum";
        return null;
    }

    public bool TryDrawOne()
    {
        if (!CanDrawOne || !momentum.TrySpend(DrawOneCost)) return false;

        drawUses++;
        deck.Draw(1);
        DrawOneChanged?.Invoke();
        return true;
    }

    private void HandleMomentumChanged(int value, int delta) => DrawOneChanged?.Invoke();
    private void HandleDeckChanged() => DrawOneChanged?.Invoke();
}
