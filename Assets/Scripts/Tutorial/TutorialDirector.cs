using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

// Step-by-step tutorial (claude/TUTORIAL_SCRIPT.md, 7 beats). Runs only when the stage is a tutorial
// (StageDataSO.IsTutorial: Stage0, the forest gate with the tutorial Goblin), otherwise it switches itself off.
//   P1  add 2 cards to the CHAIN, open the chain details (order, damage preview, Momentum), take a card back, EXECUTE;
//   E1  tap-deflect a Light attack, Momentum + Posture explained;
//   P2  compile: hold the link (what it makes), link (4★), EXECUTE;
//   E2  charged deflect of a Heavy (red mark: hold F, release on the strike);
//   P3  free chain, the Posture bar is full and stays full;
//   E3  charged deflect of a Heavy on a full Posture bar -> BREAK -> Counter QTE -> the Counter finishes the Goblin;
//   end TUTORIAL COMPLETE -> The Castle unlocked -> CONTINUE = main menu on the stage select.
// Deflect lessons run at normal speed with the hint always on screen: the Goblin attacks once, rests, attacks again
// (same Enemy turn, NextComboInTurn) until the player gets it right; lesson hits deal no damage (PlayerDefense.IsDamageIgnored).
// Safety nets: the player can't drop below 1 HP, the Goblin can't die before the Counter, a missing Posture / Momentum
// is topped up.
// Only listens to existing events and uses PlayerTurnController.SetActionFilter to allow one action at a time.
public class TutorialDirector : MonoBehaviour
{
    private enum Lesson { None, Tap, Charge, Counter }

    // "HOLD" stands out in every hint: yellow, upper case (TMP rich text).
    private const string Hold = "<color=#FFCC33>HOLD</color>";

    [Header("Scripted hand (CardDataSO ids, drawn in this order; then the starter deck)")]
    [SerializeField] private string[] drawOrder = { "ATK_1", "ATK_2", "DEF_1", "DEF_3", "ATK_1", "ATK_2", "ATK_3", "DEF_2" };

    [Header("Goblin combos (Tools > Project D > Setup Everything makes them)")]
    [SerializeField] private ComboDataSO tapCombo;       // Tutorial_Light: L1
    [SerializeField] private ComboDataSO chargeCombo;    // Tutorial_Heavy: H1 (no counter)
    [SerializeField] private ComboDataSO counterCombo;   // Tutorial_Counter: H1 (can counter)

    [Header("Rules")]
    [SerializeField, Min(0)] private int startingMomentum = 1;
    [Tooltip("Extra rest (seconds, x Goblin speed) before the Goblin tries a lesson attack again.")]
    [SerializeField, Min(0f)] private float restBetweenAttempts = 1.2f;
    [Tooltip("Stage opened by CONTINUE on the stage select (the stage this tutorial unlocks).")]
    [SerializeField] private string unlockedStageId = "castle";

    [Header("Scene (found when empty)")]
    [SerializeField] private TutorialOverlayView overlay;

    // scene
    private StageManager stage;
    private GameStateManager gameState;
    private PlayerTurnController turn;
    private DeckSystem deck;
    private ChainSystem chain;
    private HandView hand;
    private ChainBarView chainBar;
    private ChainExpandedView expanded;
    private CardDetailView details;
    private PlayerController player;
    private EnemyTurnManager enemyTurns;
    private EnemyController enemy;
    private ResultView result;
    private RectTransform deflectButton, postureBar, enemyHpBar, momentumOrb, qteRect;

    // progress
    private Lesson lesson;
    private int planningCount;
    private int planningHandled;     // Player turns the script has already used
    private int enemyTurnCount;
    private bool hasExecuted;
    private int resolvedHits;        // deflects + hits taken
    private int deflectsThisTurn;
    private bool heavyChargedThisTurn;
    private bool chargeReady;
    private bool compileDetailsShown;
    private bool counterHit;         // the Counter connected
    private int attempts;
    private int attackInCombo;
    private bool isFinished;
    private Coroutine script;

    private void Start()
    {
        stage = FindAnyObjectByType<StageManager>();
        if (overlay == null) overlay = FindAnyObjectByType<TutorialOverlayView>(FindObjectsInactive.Include);
        if (stage == null || stage.StageData == null || !stage.StageData.IsTutorial)
        {
            if (overlay != null) overlay.gameObject.SetActive(false);
            enabled = false;
            return;
        }
        if (!FindScene())
        {
            Debug.LogError("TutorialDirector: the combat scene is missing a part (turn, deck, chain, hand, player, enemy, overlay)", this);
            enabled = false;
            return;
        }

        Subscribe();
        PrepareFight();
        script = StartCoroutine(Script());
    }

    private void OnDestroy()
    {
        if (isFinished) Time.timeScale = 1f;   // left the frozen result screen
        Unsubscribe();
        if (turn != null) turn.SetActionFilter(null);
    }

    private bool FindScene()
    {
        gameState = GameStateManager.Instance;
        turn = FindAnyObjectByType<PlayerTurnController>();
        deck = turn != null ? turn.Deck : null;
        chain = turn != null ? turn.Chain : null;
        hand = FindAnyObjectByType<HandView>();
        chainBar = FindAnyObjectByType<ChainBarView>();
        expanded = FindAnyObjectByType<ChainExpandedView>();
        details = FindAnyObjectByType<CardDetailView>();
        player = FindAnyObjectByType<PlayerController>();
        enemyTurns = FindAnyObjectByType<EnemyTurnManager>();
        enemy = enemyTurns != null ? enemyTurns.CurrentEnemy : null;
        result = FindAnyObjectByType<ResultView>();

        DeflectButtonFeedback deflect = FindAnyObjectByType<DeflectButtonFeedback>();
        deflectButton = deflect != null ? (RectTransform)deflect.transform : null;
        PostureBarView posture = FindAnyObjectByType<PostureBarView>();
        postureBar = posture != null ? (RectTransform)posture.transform : null;
        MomentumOrbView orb = FindAnyObjectByType<MomentumOrbView>();
        momentumOrb = orb != null ? (RectTransform)orb.transform : null;
        CounterQTEView qte = FindAnyObjectByType<CounterQTEView>();
        qteRect = qte != null ? (RectTransform)qte.transform : null;
        foreach (PixelHealthBarView bar in FindObjectsByType<PixelHealthBarView>(FindObjectsSortMode.None))
            if (enemy != null && bar.Target == enemy.EnemyHealth) enemyHpBar = (RectTransform)bar.transform;

        return gameState != null && turn != null && deck != null && chain != null && hand != null && expanded != null
               && player != null && enemy != null && overlay != null;
    }

    private void PrepareFight()
    {
        List<CardDataSO> order = new List<CardDataSO>();
        foreach (string id in drawOrder)
        {
            CardDataSO card = FindCard(id);
            if (card != null) order.Add(card);
            else Debug.LogWarning($"TutorialDirector: no card '{id}' in the Card Database", this);
        }
        deck.SetDrawOrder(order, true);
        if (startingMomentum > 0) player.MomentumSystem.Add(startingMomentum);

        player.PlayerHealth.MinHP = 1f;   // the tutorial can't be lost
        enemy.EnemyHealth.MinHP = 1f;     // ... and the Goblin only falls to the Counter
        enemy.EnemyAttackController.NextComboInTurn = DecideRepeat;
        enemy.EnemyAttackController.RepeatRest = restBetweenAttempts;
        if (result != null) result.IsSuppressed = true;
        overlay.HideWhen = () => details != null && details.IsOpen;
    }

    private CardDataSO FindCard(string id)
    {
        if (deck.Database == null) return null;
        foreach (CardDataSO card in deck.Database.Cards)
            if (card != null && card.CardId == id) return card;
        return null;
    }

    // ---------- Events ----------

    private void Subscribe()
    {
        turn.PlanningStarted += HandlePlanningStarted;
        turn.ChainExecuted += HandleChainExecuted;
        expanded.CompileDetailsShown += HandleCompileDetailsShown;
        player.PlayerDefense.Deflected += HandleDeflected;
        player.PlayerDefense.HitTaken += HandleHitTaken;
        player.PlayerDeflectInput.ChargeCompleted += HandleChargeCompleted;
        player.PlayerDeflectInput.ChargeCanceled += HandleChargeEnded;
        player.PlayerDeflectInput.ChargeReleased += HandleChargeReleased;
        player.PlayerCounterSystem.CounterStarted += HandleCounterStarted;
        player.PlayerCounterSystem.CounterExecuted += HandleCounterExecuted;
        player.PlayerCounterSystem.CounterMissed += HandleCounterMissed;
        enemyTurns.EnemyAttackStarted += HandleEnemyAttackStarted;
        gameState.StateChanged += HandleStateChanged;
    }

    private void Unsubscribe()
    {
        if (turn != null)
        {
            turn.PlanningStarted -= HandlePlanningStarted;
            turn.ChainExecuted -= HandleChainExecuted;
        }
        if (expanded != null) expanded.CompileDetailsShown -= HandleCompileDetailsShown;
        if (player != null)
        {
            player.PlayerDefense.Deflected -= HandleDeflected;
            player.PlayerDefense.HitTaken -= HandleHitTaken;
            player.PlayerDeflectInput.ChargeCompleted -= HandleChargeCompleted;
            player.PlayerDeflectInput.ChargeCanceled -= HandleChargeEnded;
            player.PlayerDeflectInput.ChargeReleased -= HandleChargeReleased;
            player.PlayerDefense.IsDamageIgnored = false;
            player.PlayerCounterSystem.CounterStarted -= HandleCounterStarted;
            player.PlayerCounterSystem.CounterExecuted -= HandleCounterExecuted;
            player.PlayerCounterSystem.CounterMissed -= HandleCounterMissed;
        }
        if (enemyTurns != null) enemyTurns.EnemyAttackStarted -= HandleEnemyAttackStarted;
        if (gameState != null) gameState.StateChanged -= HandleStateChanged;
        if (enemy != null)
        {
            enemy.EnemyAttackController.NextComboInTurn = null;
            enemy.EnemyAttackController.RepeatRest = 0f;
        }
    }

    private void HandlePlanningStarted() => planningCount++;
    private void HandleChainExecuted() => hasExecuted = true;
    private void HandleCompileDetailsShown(int index) => compileDetailsShown = true;
    private void HandleChargeCompleted() => chargeReady = true;
    private void HandleChargeEnded() => chargeReady = false;
    private void HandleChargeReleased(float held, float window) => chargeReady = false;

    private void HandleDeflected(AttackDataSO attack)
    {
        resolvedHits++;
        deflectsThisTurn++;
        if (attack != null && attack.AttackType == AttackType.Heavy && player.PlayerDefense.LastDeflectWasCharged) heavyChargedThisTurn = true;
    }

    private void HandleHitTaken(AttackDataSO attack) => resolvedHits++;

    private void HandleStateChanged(GameState state)
    {
        if (state == GameState.Enemy)
        {
            enemyTurnCount++;
            deflectsThisTurn = 0;
            heavyChargedThisTurn = false;
            attempts = 0;
            attackInCombo = 0;
            if (lesson != Lesson.None) overlay.Show(LessonHint(), deflectButton);
        }
        else if (state == GameState.Win && !isFinished)
        {
            isFinished = true;
            if (script != null) StopCoroutine(script);
            StartCoroutine(FinishRoutine());
        }
    }

    // ---------- Script ----------

    private IEnumerator Script()
    {
        yield return PlayerTurnChain();
        Queue(tapCombo, Lesson.Tap);
        yield return WaitForEnemyTurnEnd();

        yield return PlayerTurnCompile();
        Queue(chargeCombo, Lesson.Charge);
        yield return WaitForEnemyTurnEnd();

        yield return PlayerTurnFree();
        Queue(counterCombo, Lesson.Counter);
        FillPosture();
        yield return WaitForEnemyTurnEnd();

        // The Counter did not finish it: free turns until it falls.
        enemy.EnemyHealth.MinHP = 0f;
        while (true)
        {
            yield return WaitForPlanning();
            Allow(null);
            overlay.Flash("Finish it! Build any chain and EXECUTE.", 4f);
            yield return Until(() => hasExecuted);
            yield return WaitForEnemyTurnEnd();
        }
    }

    // P1: chain + chain details.
    private IEnumerator PlayerTurnChain()
    {
        yield return WaitForPlanning();
        CardInstance first = FindInHand("ATK_1");
        CardInstance second = FindInHand("ATK_2");

        Allow((a, c, s) => a == TurnAction.AddCard && c == first);
        overlay.Show("Tap a card to add it to your CHAIN.", hand.GetCardRect(first));
        yield return Until(() => chain.Contains(first), () => overlay.Show("Tap a card to add it to your CHAIN.", hand.GetCardRect(first)));

        Allow((a, c, s) => a == TurnAction.AddCard && c == second);
        yield return Until(() => chain.Contains(second), () => overlay.Show("Now add Twin Slash.", hand.GetCardRect(second)));

        Allow((a, c, s) => a == TurnAction.OpenChain);
        overlay.Show("Tap the CHAIN to see the details.", chainBar != null ? (RectTransform)chainBar.transform : null);
        yield return Until(() => expanded.IsOpen);

        Allow((a, c, s) => false);
        yield return overlay.Tap("Your cards run in order, from your sword to the enemy.", expanded.GetSlotRect(0), expanded.GetSlotRect(1));
        yield return overlay.Tap("This is the damage your chain will deal.\nThe striped part of the enemy HP bar is what it takes.",
                                 expanded.SummaryDamageRect, enemyHpBar);
        yield return overlay.Tap("Momentum before > after this chain.\nMore cards and compiles cost Momentum.", expanded.SummaryMomentumRect);

        Allow((a, c, s) => a == TurnAction.RemoveCard && c == second);
        overlay.Show("Tap a card on the path to take it back.", expanded.GetSlotRect(1));
        yield return Until(() => !chain.Contains(second));

        Allow((a, c, s) => a == TurnAction.AddCard && c == second);
        yield return Until(() => chain.Contains(second), () => overlay.Show("Add it again: tap it in your hand.", hand.GetCardRect(second)));

        Allow((a, c, s) => a == TurnAction.Execute);
        overlay.Show("Tap EXECUTE.", expanded.ExecuteButtonRect);
        yield return Until(() => hasExecuted);
        overlay.Hide();
        Allow(null);
    }

    // P2: compile.
    private IEnumerator PlayerTurnCompile()
    {
        yield return WaitForPlanning();
        CardInstance first = FindInHand("ATK_1");
        CardInstance second = FindInHand("ATK_2");

        int linkCost = chain.LinkCost;
        MomentumSystem momentum = player.MomentumSystem;
        if (momentum.Current < linkCost)
        {
            Allow((a, c, s) => false);
            momentum.Add(linkCost - momentum.Current);
            yield return overlay.Tap($"Deflects pay for compiles. Here are {linkCost} Momentum.", momentumOrb);
        }

        Allow((a, c, s) => a == TurnAction.AddCard && (c == first || c == second));
        yield return Until(() => chain.Contains(first) && chain.Contains(second),
                           () => overlay.Show("Add Quick Slash and Twin Slash to the chain.", hand.GetCardRect(first), hand.GetCardRect(second)));

        Allow((a, c, s) => a == TurnAction.OpenChain);
        overlay.Show("Open the CHAIN.", chainBar != null ? (RectTransform)chainBar.transform : null);
        yield return Until(() => expanded.IsOpen);

        int separate = SumHits(first) + SumHits(second);
        Allow((a, c, s) => false);
        compileDetailsShown = false;
        RectTransform link = expanded.GetLinkRect(0);
        overlay.Show("Two Attack cards side by side can be COMPILED.\n" + Hold + " the link to see what they make.\n" +
                     "<size=75%>(tap anywhere else to go on)</size>", link);
        // developer 22/10: a tap away from the link moves on (holding it is not forced)
        yield return null;                                       // the tap that opened the chain doesn't count
        while (!compileDetailsShown && !PressedOutside(link)) yield return null;
        if (compileDetailsShown) yield return Until(() => details == null || !details.IsOpen);

        Allow((a, c, s) => a == TurnAction.ToggleLink && s == 0);
        overlay.Show($"Tap the link to COMPILE ({linkCost}★).", expanded.GetLinkRect(0));
        yield return Until(() => chain.IsLinked(0));

        Allow((a, c, s) => false);
        int compiled = chain.PreviewDamage(out _);
        yield return overlay.Tap($"Compiled cards hit harder: {separate} > {compiled} damage.", expanded.SummaryDamageRect);

        Allow((a, c, s) => a == TurnAction.Execute);
        overlay.Show("EXECUTE.", expanded.ExecuteButtonRect);
        yield return Until(() => hasExecuted);
        overlay.Hide();
        Allow(null);
    }

    // P3: free chain; the Posture bar is explained.
    private IEnumerator PlayerTurnFree()
    {
        yield return WaitForPlanning();
        Allow((a, c, s) => false);
        FillPosture();   // the lessons give 10 + 20 of 60: the tutorial fills the rest
        yield return overlay.Tap("Deflects fill the Goblin's POSTURE. Now it is full,\nand it stays full between turns.\n" +
                                 "Charge-deflect its next Heavy attack to BREAK it.", postureBar);
        Allow(null);
        overlay.Show("Build your own chain, then EXECUTE.");
        yield return Until(() => hasExecuted);
        overlay.Hide();
    }

    // ---------- Enemy turns ----------

    private void Queue(ComboDataSO combo, Lesson nextLesson)
    {
        lesson = nextLesson;
        player.PlayerDefense.IsDamageIgnored = true;   // lesson hits never cost HP
        if (combo != null) enemy.EnemyAttackController.QueueCombo(combo);
    }

    private void FillPosture()
    {
        if (enemy.EnemyPosture != null && !enemy.EnemyPosture.IsFull) enemy.EnemyPosture.SetValue(enemy.EnemyPosture.Max);
    }

    private string LessonHint()
    {
        switch (lesson)
        {
            case Lesson.Tap: return "Tap F the moment the blow lands!";
            case Lesson.Charge: return "RED MARK = HEAVY. A tap can't stop it.\n" + Hold + " F, and RELEASE on the strike!";
            case Lesson.Counter: return "POSTURE FULL! " + Hold + " F, RELEASE on the strike to BREAK it!";
        }
        return "";
    }

    // Called when a combo ends in the Enemy turn: until the lesson is done, the Goblin rests and attacks again (same turn).
    private ComboDataSO DecideRepeat()
    {
        attackInCombo = 0;
        if (isFinished) return null;
        switch (lesson)
        {
            case Lesson.Tap when deflectsThisTurn == 0:
                attempts++;
                return tapCombo;
            case Lesson.Charge when !heavyChargedThisTurn:
                attempts++;
                return chargeCombo;
            case Lesson.Counter when !counterHit:
                attempts++;
                FillPosture();
                return counterCombo;
        }
        return null;
    }

    private void HandleEnemyAttackStarted(ComboStep step)
    {
        if (step == null || step.AttackData == null || isFinished || lesson == Lesson.None) return;
        attackInCombo++;
        if (step.AttackData.AttackType == AttackType.Heavy) StartCoroutine(TeachHeavy());
        else StartCoroutine(TeachTap());
    }

    // Normal speed; the hint stays up until the blow is resolved.
    private IEnumerator TeachTap()
    {
        const string hint = "Tap F the moment the blow lands!";
        int before = resolvedHits;
        int deflectsBefore = deflectsThisTurn;
        overlay.Show(hint, deflectButton);
        yield return UntilReal(() => resolvedHits != before || isFinished, 10f);
        if (isFinished) yield break;
        if (deflectsThisTurn > deflectsBefore)
            overlay.Flash("Deflected! You got Momentum ★, and the Goblin's Posture rises.", 3f, momentumOrb, postureBar);
        else
            overlay.Show("Too early or too late. Get ready, it attacks again!\n" + hint, deflectButton);
    }

    // Heavy: the red mark shows from the start; HOLD during it, RELEASE on the strike.
    private IEnumerator TeachHeavy()
    {
        bool isCounterLesson = lesson == Lesson.Counter;
        string hold = isCounterLesson ? "POSTURE FULL! " + Hold + " F..." : "RED MARK = HEAVY. A tap can't stop it.\n" + Hold + " F...";
        const string release = "...and RELEASE F on the strike!";
        int before = resolvedHits;
        bool shownCharged = chargeReady;
        overlay.Show(shownCharged ? release : hold, deflectButton);

        while (resolvedHits == before && !isFinished)
        {
            if (player.PlayerCounterSystem.IsActive) yield break;
            if (chargeReady != shownCharged)   // follows the hold: charged -> release text, let go -> hold text
            {
                shownCharged = chargeReady;
                overlay.Show(shownCharged ? release : hold, deflectButton);
            }
            yield return null;
        }
        if (isFinished || player.PlayerCounterSystem.IsActive) yield break;   // BREAK: HandleCounterStarted shows the QTE hint

        if (!isCounterLesson && heavyChargedThisTurn)
            overlay.Flash("Charged deflect! More Momentum ★ and a big Posture hit.", 3f, postureBar);
        else
            overlay.Show(Hold + " F during the red mark and RELEASE right on the strike.\nGet ready, it attacks again!", deflectButton);
    }

    private void HandleCounterStarted(float approach, float window)
    {
        enemy.EnemyHealth.MinHP = 0f;   // the Counter may finish it
        overlay.Show("BREAK! Click when the ring meets the circle!", qteRect);
    }

    private void HandleCounterExecuted()
    {
        counterHit = true;
        overlay.Hide();
    }

    private void HandleCounterMissed()
    {
        overlay.Flash("Missed the Counter. Click right when the ring touches the circle.", 3f, qteRect);
    }

    // ---------- End ----------

    private IEnumerator FinishRoutine()
    {
        Allow(null);
        overlay.Hide();
        yield return new WaitForSecondsRealtime(1.8f);
        SlowMotionController.SetGameFrozen(true);   // developer 22/10: freeze the scene (the Goblin's death clip loops)
        overlay.ShowCompletion("TUTORIAL COMPLETE",
            "- Tap cards to build your CHAIN\n- Open the CHAIN to read and change it\n- Link cards to COMPILE stronger attacks\n" +
            "- Tap F to DEFLECT, " + Hold + " F to charge\n- Charge-deflect Heavy attacks\n- BREAK the Posture and COUNTER",
            "THE CASTLE IS NOW OPEN",
            () =>
            {
                StageSession.OpenStageSelectOn = unlockedStageId;
                SlowMotionController.SetGameFrozen(false);
                CombatSceneUtility.BackToMenu();
            });
    }

    // ---------- Helpers ----------

    private void Allow(Func<TurnAction, CardInstance, int, bool> rule) => turn.SetActionFilter(rule);

    // A press (mouse / touch) this frame that is not on `target`.
    private static bool PressedOutside(RectTransform target)
    {
        Pointer pointer = Pointer.current;
        if (pointer == null || !pointer.press.wasPressedThisFrame) return false;
        if (target == null) return true;
        Canvas canvas = target.GetComponentInParent<Canvas>();
        Camera camera = canvas != null && canvas.renderMode != RenderMode.ScreenSpaceOverlay ? canvas.worldCamera : null;
        return !RectTransformUtility.RectangleContainsScreenPoint(target, pointer.position.ReadValue(), camera);
    }

    private CardInstance FindInHand(string id)
    {
        foreach (CardInstance card in deck.Hand)
            if (card.Data != null && card.Data.CardId == id && !chain.Contains(card)) return card;
        return null;
    }

    private static int SumHits(CardInstance card)
    {
        int total = 0;
        if (card != null) foreach (int damage in card.Data.HitDamages) total += damage;
        return total;
    }

    // The next Player turn the script has not used yet (PlanningStarted may already have been raised).
    private IEnumerator WaitForPlanning()
    {
        while (planningCount <= planningHandled) yield return null;
        planningHandled = planningCount;
        hasExecuted = false;
    }

    private IEnumerator WaitForEnemyTurnEnd()
    {
        int seen = enemyTurnCount;
        while (enemyTurnCount == seen) yield return null;                       // the Enemy turn starts
        while (gameState.CurrentState == GameState.Enemy) yield return null;    // ... and ends
        lesson = Lesson.None;
        player.PlayerDefense.IsDamageIgnored = false;
    }

    // Waits for the condition; onRepeat (re)shows the hint every frame the target may have moved into place.
    private static IEnumerator Until(Func<bool> condition, Action onShow = null)
    {
        onShow?.Invoke();
        while (!condition()) yield return null;
    }

    private static IEnumerator UntilReal(Func<bool> condition, float timeout)
    {
        float end = Time.unscaledTime + timeout;
        while (!condition() && Time.unscaledTime < end) yield return null;
    }

#if UNITY_EDITOR
    public void EditorSetup(TutorialOverlayView view, ComboDataSO tap, ComboDataSO charge, ComboDataSO counter)
    {
        overlay = view;
        tapCombo = tap;
        chargeCombo = charge;
        counterCombo = counter;
    }
#endif
}
