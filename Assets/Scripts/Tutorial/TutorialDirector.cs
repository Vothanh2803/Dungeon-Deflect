using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

// Two tutorials with THE MASTER-AT-ARMS (08/12, claude/TUTORIAL_2STAGES_0812.md; replaces the Goblin tutorial of 05/11).
// Runs only when the stage is a tutorial (StageDataSO.IsTutorial), otherwise it switches itself off.
// StageDataSO.TutorialPart picks the script:
//   PART 1 - TRAINING I: THE BASICS (Stage0, forest gate, before The Village)
//     P1  one Attack card in hand. No text: the player taps it, then EXECUTE (a gold frame blinks when idle too long).
//     E1  his LIGHT until one is tap-deflected ("TAP F as it strikes!").
//     P2  two Attack cards that compile (enough Momentum given). EXECUTE is blocked until they are compiled (08/12):
//         once both sit side by side in the chain, a gold frame shows on their compile link and stars fly from the
//         Momentum flask into it (again every few seconds, and at once when EXECUTE is pressed too early). DISCARD is
//         blocked in that turn (a discarded card could never be compiled). Same nudges for the cards and EXECUTE.
//     E2  LIGHT x2 (one beat) until BOTH are deflected in the same try ("Same beat. Again!").
//     then free play: LIGHT / LIGHT x2 / LIGHT x3. Its first turn (turn 3, 09/12) deals Whetstone, Twin Slash, Heavy
//         Cleave (left to right); after its chain, before he steps in, the game stops on the intent: gold frame + "Next
//         enemy attack: LIGHT, 12 damage." until a tap.
//   PART 2 - TRAINING II: THE HEAVY BLOW (StageTraining2, outer gate, after The Village)
//     P1  normal hand; after its chain the game stops on the intent (09/12): "This icon means a HEAVY attack is coming:
//         40 damage." until a tap.
//         E1  his HEAVY until one is charge-deflected (HOLD F... RELEASE on the strike!). His Posture is
//         kept empty, so no Counter yet. Tapping a Heavy -> "A heavy blow breaks a tap - HOLD F!".
//     P2  the Posture bar blinks (gold frame).  E2  LIGHT, LIGHT, HEAVY: deflecting both Lights FILLS his Posture
//         (08/12, developer); the moment it is full the game freezes once: gold frame on the Posture bar + "POSTURE FULL!
//         Deflect the HEAVY (HOLD F) to BREAK him!", a tap anywhere goes on. The charged deflect of the Heavy then opens
//         the Counter; the game freezes on a one-line QTE hint. Until done.
//     then free play: LIGHT-HEAVY / LIGHT-LIGHT-HEAVY / HEAVY.
// He never dies (developer 08/12): his HP can't drop below 1. In free play, reaching 1 HP = the tutorial is won (Win:
// the stage is saved as cleared), and he simply stays in IDLE.
// 09/12 (developer): won only when he is at 1 HP AND no lesson step is left to show (the intent lesson of Training I
// turn 3 - a Whetstone + compile chain can take him to 1 HP before it). Down to 1 HP with a step left: he stays at 1 HP,
// the step shows at the end of that chain, the attack it announced plays once, then the tutorial is won.
// Lessons are easier: wider tap / charged windows, a wider QTE, no damage from lesson hits. The player can't drop below
// 1 HP. Adaptive Assist (AdaptiveAssist) keeps measuring through all of it; the lesson windows win while a lesson runs.
public class TutorialDirector : MonoBehaviour
{
    private enum Lesson { None, Tap, Rhythm, Charge, Break }

    // "HOLD" stands out in the hints: yellow (TMP rich text).
    private const string Hold = "<color=#FFCC33>HOLD</color>";
    private const string TapHint = "TAP F as it strikes!";
    private const string RhythmHint = "Same beat. Again!";
    private const string HoldHint = Hold + " F...";
    private const string ReleaseHint = "...RELEASE on the strike!";
    private const string HeavyTapHint = "A heavy blow breaks a tap - " + Hold + " F!";
    private const string QteHint = "TAP when the ring meets the circle!";
    private const string PostureFullHint = "POSTURE FULL!\nDeflect the HEAVY (" + Hold + " F) to BREAK him!";

    [Header("Training I: scripted draws (CardDataSO ids, drawn in this order; then the shuffled starter deck)")]
    [Tooltip("P1 draws 1 card, P2 draws 2 (Quick Slash + Twin Slash: they compile).")]
    [SerializeField] private string[] scriptedDraws = { "ATK_1", "ATK_1", "ATK_2" };
    [SerializeField] private int[] scriptedHandSizes = { 1, 2 };
    [Tooltip("Turn 3 (free play starts, 09/12): exactly these cards are dealt, left to right; then the shuffled deck.")]
    [SerializeField] private string[] turnThreeHand = { "BUF_SHARPEN", "ATK_2", "ATK_3" };

    [Header("Master-at-Arms combos (Tools > Project D > Setup Everything makes them)")]
    [SerializeField] private ComboDataSO lightCombo;         // LIGHT
    [SerializeField] private ComboDataSO lightTwiceCombo;    // LIGHT x2 (one beat)
    [SerializeField] private ComboDataSO lightThriceCombo;   // LIGHT x3
    [SerializeField] private ComboDataSO heavyCombo;         // HEAVY
    [SerializeField] private ComboDataSO breakCombo;         // LIGHT, LIGHT, HEAVY
    [SerializeField] private ComboDataSO lightHeavyCombo;    // LIGHT, HEAVY

    [Header("Nudges (real seconds of no change in the chain)")]
    [SerializeField, Min(0.5f)] private float cardNudgeDelay = 6f;
    [SerializeField, Min(0.5f)] private float executeNudgeDelay = 4f;
    [Tooltip("Training II, P2: the enemy Posture bar blinks this long.")]
    [SerializeField, Min(0.2f)] private float postureHighlightTime = 2.5f;

    [Header("Lessons")]
    [SerializeField, Min(0)] private int startingMomentum = 1;
    [Tooltip("Tap window in the tap lessons (seconds before the hit; the game uses 0.35, Adaptive Assist 0.20 - 0.49).")]
    [SerializeField, Min(0.05f)] private float lessonTapWindow = 0.4f;
    [Tooltip("Charged window in the charge lessons (seconds after the release; the game uses 0.18).")]
    [SerializeField, Min(0.05f)] private float lessonChargedWindow = 0.35f;
    [Tooltip("Extra seconds on both sides of the QTE's touch.")]
    [SerializeField, Min(0f)] private float lessonQteBonus = 0.25f;
    [Tooltip("Extra rest (seconds, x enemy speed) before he tries a lesson attack again.")]
    [SerializeField, Min(0f)] private float restBetweenAttempts = 1.2f;
    [SerializeField, Min(0f)] private float tapRestBetweenAttempts = 0.4f;
    [Tooltip("Stage opened by CONTINUE on the stage select after each part.")]
    [SerializeField] private string partOneUnlocks = "village";
    [SerializeField] private string partTwoUnlocks = "castle";

    [Header("Scene (found when empty)")]
    [SerializeField] private TutorialOverlayView overlay;

    // scene
    private StageManager stage;
    private GameStateManager gameState;
    private PlayerTurnController turn;
    private DeckSystem deck;
    private ChainSystem chain;
    private HandView hand;
    private ChainExpandedView expanded;
    private CardDetailView details;
    private PlayerController player;
    private EnemyTurnManager enemyTurns;
    private EnemyController enemy;
    private ResultView result;
    private EnemyIntentView intent;      // optional: the intent lesson is skipped without it
    private ChainExecutor executor;
    private RectTransform deflectButton, qteRect, postureRect;
    private Button executeButton;

    // progress
    private int part = 1;
    private Lesson lesson;
    private int planningCount;
    private int planningHandled;     // Player turns the script has already used
    private int enemyTurnCount;
    private bool hasExecuted;
    private int deflectsThisTurn;
    private int deflectsThisCombo;
    private int hitsThisCombo;

    private bool heavyChargedThisTurn;
    private int lightDeflectsThisCombo;  // Training II, Break lesson: the 2nd deflected Light fills the Posture
    private bool isPostureExplained;     // the "POSTURE FULL" pause is shown once
    private bool isIntentLessonDue;      // 09/12: the next chain's end stops on the intent (Training I turn 3, II P1)
    private bool isHeavyStep;        // the running step of the enemy combo is a Heavy
    private bool chargeReady;
    private float lastTapTime = -999f;
    private float chainChangedAt = -999f;
    private bool mustCompile;            // Training I, P2: EXECUTE waits for a compile
    private bool isFreePlay;
    private bool isFinished;
    private ComboDataSO[] freeCombos = new ComboDataSO[0];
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

        part = stage.StageData.TutorialPart;
        Subscribe();
        PrepareFight();
        script = StartCoroutine(part == 2 ? PartTwo() : PartOne());
    }

    private void OnDestroy()
    {
        if (isFinished) Time.timeScale = 1f;   // left the result screen
        Unsubscribe();
        if (turn != null)
        {
            turn.SetActionFilter(null);
            turn.DrawCountOverride = null;
        }
        SetAssist(Lesson.None);
    }

    private bool FindScene()
    {
        gameState = GameStateManager.Instance;
        turn = FindAnyObjectByType<PlayerTurnController>();
        deck = turn != null ? turn.Deck : null;
        chain = turn != null ? turn.Chain : null;
        hand = FindAnyObjectByType<HandView>();
        expanded = FindAnyObjectByType<ChainExpandedView>();
        details = FindAnyObjectByType<CardDetailView>();
        player = FindAnyObjectByType<PlayerController>();
        enemyTurns = FindAnyObjectByType<EnemyTurnManager>();
        enemy = enemyTurns != null ? enemyTurns.CurrentEnemy : null;
        result = FindAnyObjectByType<ResultView>();
        intent = FindAnyObjectByType<EnemyIntentView>();
        executor = FindAnyObjectByType<ChainExecutor>();

        DeflectButtonFeedback deflect = FindAnyObjectByType<DeflectButtonFeedback>();
        deflectButton = deflect != null ? (RectTransform)deflect.transform : null;
        CounterQTEView qte = FindAnyObjectByType<CounterQTEView>();
        qteRect = qte != null ? (RectTransform)qte.transform : null;
        PostureBarView posture = FindAnyObjectByType<PostureBarView>();
        postureRect = posture != null ? (RectTransform)posture.transform : null;
        executeButton = expanded != null && expanded.ExecuteButtonRect != null ? expanded.ExecuteButtonRect.GetComponent<Button>() : null;

        return gameState != null && turn != null && deck != null && chain != null && hand != null && expanded != null
               && player != null && enemy != null && overlay != null;
    }

    private void PrepareFight()
    {
        if (part == 1)
        {
            List<CardDataSO> order = new List<CardDataSO>();
            AddCards(order, scriptedDraws);
            int scriptedTurns = scriptedHandSizes.Length;
            int thirdHand = AddCards(order, turnThreeHand);   // drawn right after the P1 / P2 cards
            deck.SetDrawOrder(order, true);
            turn.DrawCountOverride = turnIndex => turnIndex < scriptedTurns ? scriptedHandSizes[turnIndex]
                                                : turnIndex == scriptedTurns && thirdHand > 0 ? thirdHand : -1;
            if (startingMomentum > 0) player.MomentumSystem.Add(startingMomentum);
        }

        player.PlayerHealth.MinHP = 1f;   // the tutorial can't be lost
        enemy.EnemyHealth.MinHP = 1f;     // ... and he never dies: 1 HP in free play = the tutorial is won
        enemy.EnemyAttackController.NextComboInTurn = DecideRepeat;
        enemy.EnemyAttackController.RepeatRest = restBetweenAttempts;
        if (result != null) result.IsSuppressed = true;
        overlay.HideWhen = () => details != null && details.IsOpen;
    }

    // Adds the cards with these ids to the draw order; returns how many were found.
    private int AddCards(List<CardDataSO> order, string[] ids)
    {
        int added = 0;
        if (ids == null) return 0;
        foreach (string id in ids)
        {
            CardDataSO card = FindCard(id);
            if (card != null)
            {
                order.Add(card);
                added++;
            }
            else Debug.LogWarning($"TutorialDirector: no card '{id}' in the Card Database", this);
        }
        return added;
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
        chain.ChainChanged += HandleChainChanged;
        player.PlayerDefense.Deflected += HandleDeflected;
        player.PlayerDefense.HitTaken += HandleHitTaken;
        player.PlayerDeflectInput.DeflectTapped += HandleDeflectTapped;
        player.PlayerDeflectInput.ChargeCompleted += HandleChargeCompleted;
        player.PlayerDeflectInput.ChargeCanceled += HandleChargeEnded;
        player.PlayerDeflectInput.ChargeReleased += HandleChargeReleased;
        player.PlayerCounterSystem.CounterStarted += HandleCounterStarted;
        player.PlayerCounterSystem.CounterExecuted += HandleCounterResolved;
        player.PlayerCounterSystem.CounterMissed += HandleCounterResolved;
        enemyTurns.EnemyAttackStarted += HandleEnemyAttackStarted;
        enemy.EnemyHealth.HealthChanged += HandleEnemyHealthChanged;
        if (enemy.EnemyPosture != null) enemy.EnemyPosture.PostureChanged += HandlePostureChanged;
        gameState.StateChanged += HandleStateChanged;
        if (executeButton != null) executeButton.onClick.AddListener(HandleExecutePressed);
        if (executor != null) executor.ChainFinished += HandleChainFinished;
    }

    private void Unsubscribe()
    {
        if (turn != null)
        {
            turn.PlanningStarted -= HandlePlanningStarted;
            turn.ChainExecuted -= HandleChainExecuted;
        }
        if (chain != null) chain.ChainChanged -= HandleChainChanged;
        if (player != null)
        {
            player.PlayerDefense.Deflected -= HandleDeflected;
            player.PlayerDefense.HitTaken -= HandleHitTaken;
            player.PlayerDeflectInput.DeflectTapped -= HandleDeflectTapped;
            player.PlayerDeflectInput.ChargeCompleted -= HandleChargeCompleted;
            player.PlayerDeflectInput.ChargeCanceled -= HandleChargeEnded;
            player.PlayerDeflectInput.ChargeReleased -= HandleChargeReleased;
            player.PlayerDefense.IsDamageIgnored = false;
            player.PlayerCounterSystem.CounterStarted -= HandleCounterStarted;
            player.PlayerCounterSystem.CounterExecuted -= HandleCounterResolved;
            player.PlayerCounterSystem.CounterMissed -= HandleCounterResolved;
        }
        if (enemyTurns != null) enemyTurns.EnemyAttackStarted -= HandleEnemyAttackStarted;
        if (gameState != null) gameState.StateChanged -= HandleStateChanged;
        if (executeButton != null) executeButton.onClick.RemoveListener(HandleExecutePressed);
        if (executor != null) executor.ChainFinished -= HandleChainFinished;
        if (enemy != null)
        {
            enemy.EnemyHealth.HealthChanged -= HandleEnemyHealthChanged;
            if (enemy.EnemyPosture != null) enemy.EnemyPosture.PostureChanged -= HandlePostureChanged;
            enemy.EnemyAttackController.NextComboInTurn = null;
            enemy.EnemyAttackController.RepeatRest = 0f;
        }
    }

    private void HandlePlanningStarted() => planningCount++;
    private void HandleChainExecuted() => hasExecuted = true;
    private void HandleChainChanged() => chainChangedAt = Time.unscaledTime;
    private void HandleDeflectTapped(float tapTime, float window) => lastTapTime = tapTime;
    private void HandleChargeReleased(float held, float window) => chargeReady = false;   // the hint stays until the strike

    private void HandleChargeCompleted()
    {
        chargeReady = true;
        if (IsChargeLessonOn) overlay.Show(ReleaseHint, deflectButton);
    }

    private void HandleChargeEnded()
    {
        chargeReady = false;
        if (IsChargeLessonOn) overlay.Show(HoldHint, deflectButton);
    }

    // The charge hint follows the hold while a Heavy of a charge lesson is coming (then the QTE takes over).
    private bool IsChargeLessonOn => (lesson == Lesson.Charge || (lesson == Lesson.Break && isHeavyStep))
                                     && gameState.CurrentState == GameState.Enemy && !heavyChargedThisTurn
                                     && !player.PlayerCounterSystem.IsActive && !isFinished;

    private void HandleDeflected(AttackDataSO attack)
    {
        deflectsThisTurn++;
        deflectsThisCombo++;
        bool isHeavy = attack != null && attack.AttackType == AttackType.Heavy;
        if (isHeavy && player.PlayerDefense.LastDeflectWasCharged) heavyChargedThisTurn = true;
        if (lesson == Lesson.Tap) overlay.Hide();   // done: the hint goes
        if (lesson == Lesson.Break && !isHeavy && ++lightDeflectsThisCombo >= 2) FillPosture();   // full before the Heavy
    }

    private void HandleHitTaken(AttackDataSO attack)
    {
        hitsThisCombo++;
        bool isHeavy = attack != null && attack.AttackType == AttackType.Heavy;
        bool tapped = Time.time - lastTapTime < 0.8f;
        if (isHeavy && tapped && (lesson == Lesson.Charge || lesson == Lesson.Break) && !isFinished)
            overlay.Show(HeavyTapHint, deflectButton);
    }

    // Free play: the tutorial is won the moment he is down to his last HP (he never dies).
    private void HandleEnemyHealthChanged()
    {
        if (isFreePlay && !isFinished && IsEnemyBeaten() && !HasStepsLeft) gameState.SetWin();
    }

    // Lesson steps that must still be shown before the tutorial can be won.
    private bool HasStepsLeft => isIntentLessonDue;

    private bool IsEnemyBeaten() => enemy.EnemyHealth.CurrentHP <= enemy.EnemyHealth.MinHP + 0.001f;

    private void HandleStateChanged(GameState state)
    {
        if (state == GameState.Enemy)
        {
            enemyTurnCount++;
            deflectsThisTurn = 0;
            deflectsThisCombo = 0;
            hitsThisCombo = 0;
            heavyChargedThisTurn = false;
            chargeReady = false;
            lightDeflectsThisCombo = 0;
            if (lesson == Lesson.Charge || lesson == Lesson.Break) EmptyPosture();   // Break: the lesson fills it
            SetAssist(lesson);
            if (lesson == Lesson.Tap || lesson == Lesson.Rhythm) overlay.Show(TapHint, deflectButton);
            else if (lesson == Lesson.Charge) overlay.Show(HoldHint, deflectButton);
        }
        else if (state == GameState.Win && !isFinished)
        {
            isFinished = true;
            if (script != null) StopCoroutine(script);
            SetAssist(Lesson.None);
            StartCoroutine(FinishRoutine());
        }
    }

    // ---------- Scripts ----------

    private IEnumerator PartOne()
    {
        yield return PlayerTurn(lightCombo, Lesson.Tap, true, false);          // P1: 1 card -> EXECUTE
        yield return WaitForEnemyTurnEnd();                                    // E1: tap deflect
        yield return PlayerTurn(lightTwiceCombo, Lesson.Rhythm, true, false, true);   // P2: 2 cards, compile them
        yield return WaitForEnemyTurnEnd();                                    // E2: both hits of one beat
        isIntentLessonDue = intent != null;                                    // turn 3: Whetstone, Twin Slash, Heavy Cleave
        yield return FreePlay(lightCombo, lightTwiceCombo, lightThriceCombo);
    }

    private IEnumerator PartTwo()
    {
        isIntentLessonDue = intent != null;                                    // P1's chain ends on the HEAVY intent
        yield return PlayerTurn(heavyCombo, Lesson.Charge, false, false);      // P1 -> E1: charged deflect
        yield return WaitForEnemyTurnEnd();
        yield return PlayerTurn(breakCombo, Lesson.Break, false, true);        // P2 (Posture bar blinks) -> E2: break + QTE
        yield return WaitForEnemyTurnEnd();
        yield return FreePlay(lightHeavyCombo, breakCombo, heavyCombo);
    }

    // A scripted Player turn: the next Enemy turn's lesson is planned (the intent shows it), then the nudges run.
    private IEnumerator PlayerTurn(ComboDataSO nextCombo, Lesson nextLesson, bool nudge, bool showPosture, bool compileFirst = false)
    {
        yield return WaitForPlanning();
        if (part == 1 && nextLesson == Lesson.Rhythm)   // P2: enough Momentum to compile the two cards
        {
            MomentumSystem momentum = player.MomentumSystem;
            if (momentum.Current < chain.LinkCost) momentum.Add(chain.LinkCost - momentum.Current);
        }
        PlanLesson(nextCombo, nextLesson);
        if (showPosture && postureRect != null)
        {
            overlay.Highlight(postureRect);
            yield return new WaitForSecondsRealtime(postureHighlightTime);
            overlay.Hide();
        }
        if (compileFirst)
        {
            mustCompile = true;
            turn.SetActionFilter(AllowsBeforeCompile);
        }
        if (nudge) yield return Nudges();
        else while (compileFirst && !hasExecuted) yield return null;
        if (compileFirst)
        {
            mustCompile = false;
            turn.SetActionFilter(null);
        }
    }

    // After the lessons: every Player turn he plans one of these (the prefab's own list has his Heavy too).
    private IEnumerator FreePlay(params ComboDataSO[] combos)
    {
        lesson = Lesson.None;
        overlay.Hide();
        List<ComboDataSO> list = new List<ComboDataSO>();
        foreach (ComboDataSO combo in combos) if (combo != null) list.Add(combo);
        freeCombos = list.ToArray();
        isFreePlay = true;
        if (IsEnemyBeaten() && !HasStepsLeft)   // already down to 1 HP during the lessons
        {
            gameState.SetWin();
            yield break;
        }
        // The Player turn that is already running (the lessons' last Enemy turn just ended).
        if (gameState.CurrentState == GameState.Player && planningCount > planningHandled)
        {
            planningHandled = planningCount;
            PlanFree();
        }
        while (!isFinished)
        {
            yield return WaitForPlanning();
            PlanFree();
        }
    }

    private void PlanFree()
    {
        if (freeCombos.Length == 0) return;
        PlanLesson(freeCombos[UnityEngine.Random.Range(0, freeCombos.Length)], Lesson.None);
    }

    // No text and nothing blocked: after a while without a change in the chain, a gold frame blinks on what to do next -
    // an Attack card still in the hand, else EXECUTE.
    private IEnumerator Nudges()
    {
        chainChangedAt = Time.unscaledTime;
        bool isShown = false;
        float shownFor = -1f;
        RectTransform shownLink = null;
        while (!hasExecuted)
        {
            // Training I, P2: a link that can be compiled now -> gold frame on it at once. No hint stars (developer 08/12):
            // the stars only fly when the compile is pressed (ChainExpandedView, like in every fight).
            RectTransform link = mustCompile ? CompilableLink() : null;
            if (link != null)
            {
                if (shownLink != link)
                {
                    overlay.Highlight(link);
                    shownLink = link;
                    isShown = false;
                }
                yield return null;
                continue;
            }
            if (shownLink != null)   // compiled (or a card went back to the hand): back to the normal nudges
            {
                overlay.Hide();
                shownLink = null;
                chainChangedAt = HasCompile() ? Time.unscaledTime - executeNudgeDelay + 1f : Time.unscaledTime;   // EXECUTE soon
            }
            if (isShown && shownFor != chainChangedAt)   // the player did something: the frame goes, the clock restarts
            {
                overlay.Hide();
                isShown = false;
            }
            List<RectTransform> cards = AttackCardsInHand();
            float delay = cards.Count > 0 ? cardNudgeDelay : executeNudgeDelay;
            if (!isShown && Time.unscaledTime - chainChangedAt >= delay && !IsDetailsOpen)
            {
                if (cards.Count > 0) overlay.Highlight(cards.ToArray());
                else overlay.Highlight(expanded.ExecuteButtonRect);
                isShown = true;
                shownFor = chainChangedAt;
            }
            yield return null;
        }
        overlay.Hide();
    }

    private bool IsDetailsOpen => details != null && details.IsOpen;

    // ---------- Compile first (Training I, P2) ----------

    // While a compile is required: no EXECUTE until a link is on, no DISCARD (the pair could not be compiled any more).
    private bool AllowsBeforeCompile(TurnAction action, CardInstance card, int slot)
    {
        if (action == TurnAction.DiscardCard) return false;
        return action != TurnAction.Execute || HasCompile();
    }

    private bool HasCompile()
    {
        for (int i = 0; i < chain.Count - 1; i++)
            if (chain.IsLinked(i)) return true;
        return false;
    }

    // The link button of the first pair that can be compiled right now (null = none). Tops the Momentum up when the
    // only thing missing is Momentum (DRAW 1 may have spent it).
    private RectTransform CompilableLink()
    {
        for (int i = 0; i < chain.Count - 1; i++)
        {
            ChainSystem.LinkState state = chain.GetLinkState(i);
            if (state == ChainSystem.LinkState.Unaffordable)
            {
                MomentumSystem momentum = player.MomentumSystem;
                momentum.Add(chain.LinkCost - momentum.Current);
                state = chain.GetLinkState(i);
            }
            if (state == ChainSystem.LinkState.Available) return expanded.GetLinkRect(i);
        }
        return null;
    }

    // EXECUTE pressed before the compile: the gold frame is already on the compile link (or the cards are pointed at
    // right away).
    private void HandleExecutePressed()
    {
        if (!mustCompile || hasExecuted || HasCompile()) return;
        chainChangedAt = -999f;
    }

    // Nudges asks every frame: one list, refilled (no garbage per frame). Valid until the next call.
    private readonly List<RectTransform> attackCards = new List<RectTransform>();

    private List<RectTransform> AttackCardsInHand()
    {
        attackCards.Clear();
        IReadOnlyList<CardInstance> cardsInHand = deck.Hand;
        for (int i = 0; i < cardsInHand.Count; i++)   // index loop: foreach on the interface would box its enumerator
        {
            CardInstance card = cardsInHand[i];
            if (card.Data == null || card.Data.CardType != CardType.Attack || chain.Contains(card)) continue;
            RectTransform rect = hand.GetCardRect(card);
            if (rect != null) attackCards.Add(rect);
        }
        return attackCards;
    }

    // ---------- Enemy turns ----------

    private void PlanLesson(ComboDataSO combo, Lesson nextLesson)
    {
        lesson = nextLesson;
        enemy.EnemyAttackController.RepeatRest = nextLesson == Lesson.Tap || nextLesson == Lesson.Rhythm
            ? tapRestBetweenAttempts : restBetweenAttempts;
        if (combo == null) return;
        enemy.EnemyAttackController.QueueCombo(combo);
        enemyTurns.AnnouncePlan();   // the intent shows the planned combo, not the random one picked at the turn start
    }

    private void FillPosture()
    {
        if (enemy.EnemyPosture != null && !enemy.EnemyPosture.IsFull) enemy.EnemyPosture.SetValue(enemy.EnemyPosture.Max);
    }

    private void EmptyPosture()
    {
        if (enemy.EnemyPosture != null && enemy.EnemyPosture.Current > 0) enemy.EnemyPosture.SetValue(0);
    }

    // Lesson windows: wider while a lesson runs, back to normal after.
    private void SetAssist(Lesson active)
    {
        if (player == null) return;
        bool isTap = active == Lesson.Tap || active == Lesson.Rhythm;
        bool isCharge = active == Lesson.Charge || active == Lesson.Break;
        player.PlayerDeflectInput.AssistTapWindow = isTap ? lessonTapWindow : 0f;
        player.PlayerDeflectInput.AssistChargedWindow = isCharge ? lessonChargedWindow : 0f;
        player.PlayerCounterSystem.AssistWindow = active == Lesson.Break ? lessonQteBonus : 0f;
        player.PlayerDefense.IsDamageIgnored = active != Lesson.None;   // lesson hits never cost HP
    }

    // Called when a combo ends in the Enemy turn: until the lesson is done, he rests and attacks again (same turn).
    private ComboDataSO DecideRepeat()
    {
        if (isFinished) return null;
        bool isCleanCombo = hitsThisCombo == 0 && deflectsThisCombo >= 2;
        deflectsThisCombo = 0;
        hitsThisCombo = 0;
        lightDeflectsThisCombo = 0;
        switch (lesson)
        {
            case Lesson.Tap when deflectsThisTurn == 0:
                return lightCombo;
            case Lesson.Rhythm when !isCleanCombo:
                overlay.Show(RhythmHint, deflectButton);
                return lightTwiceCombo;
            case Lesson.Charge when !heavyChargedThisTurn:
                EmptyPosture();
                return heavyCombo;
            case Lesson.Break when !heavyChargedThisTurn:
                EmptyPosture();
                return breakCombo;
        }
        if (lesson == Lesson.Rhythm) overlay.Hide();
        return null;
    }

    private void HandleEnemyAttackStarted(ComboStep step)
    {
        isHeavyStep = step != null && step.AttackData != null && step.AttackData.AttackType == AttackType.Heavy;
        if (step == null || isFinished || lesson == Lesson.None) return;
        if (lesson == Lesson.Tap && deflectsThisTurn == 0) overlay.Show(TapHint, deflectButton);
        else if (lesson == Lesson.Break)
        {
            if (isHeavyStep)
            {
                FillPosture();   // safety net: a missed Light still leaves the Posture full for the Counter
                overlay.Show(chargeReady ? ReleaseHint : HoldHint, deflectButton);
            }
            else overlay.Show(TapHint, deflectButton);
        }
        else if (IsChargeLessonOn) overlay.Show(chargeReady ? ReleaseHint : HoldHint, deflectButton);
    }

    private void HandleCounterStarted(float approach, float window)
    {
        if (lesson == Lesson.Break) StartCoroutine(ExplainQte());
    }

    // The QTE waits (game frozen, ring still) until its one-line hint is read; a tap starts it.
    private IEnumerator ExplainQte()
    {
        PlayerCounterSystem counter = player.PlayerCounterSystem;
        yield return new WaitForSecondsRealtime(0.15f);   // the ring fades in
        if (!counter.IsActive) yield break;
        counter.Pause();
        SlowMotionController.SetGameFrozen(true);
        yield return overlay.Tap(QteHint, qteRect);
        Pointer pointer = Pointer.current;
        while (pointer != null && pointer.press.isPressed) yield return null;   // the dismissing tap is not the QTE press
        SlowMotionController.SetGameFrozen(false);
        counter.Resume();
        if (counter.IsActive) overlay.Show(QteHint, qteRect);
    }

    private void HandleCounterResolved() => overlay.Hide();   // hit or miss: the game goes on

    // ---------- Intent (09/12) ----------

    // The chain is over and the player is home; PlayerTurnController ends the turn 0.2 (game) s later - frozen first.
    private void HandleChainFinished()
    {
        if (!isIntentLessonDue || isFinished || gameState.CurrentState != GameState.Player) return;
        if (intent == null || !intent.IsShown)   // nothing to point at (should not happen): never block the win on it
        {
            Debug.LogWarning("TutorialDirector: the enemy intent is not shown at the chain's end - intent lesson skipped", this);
            CompleteStep();
            return;
        }
        StartCoroutine(ExplainIntent());
    }

    // Game frozen (he has not stepped in yet), gold frame on the intent, one line on what it says; a tap goes on.
    private IEnumerator ExplainIntent()
    {
        SlowMotionController.SetGameFrozen(true);
        yield return overlay.Tap(IntentHint(), intent.ContentRect);
        Pointer pointer = Pointer.current;
        while (pointer != null && pointer.press.isPressed) yield return null;   // the dismissing tap is not a deflect
        SlowMotionController.SetGameFrozen(false);
        CompleteStep();
    }

    // A required step was shown. Already down to 1 HP: the attack the intent announced plays once, then he is beaten.
    private void CompleteStep()
    {
        isIntentLessonDue = false;
        if (isFreePlay && !isFinished && IsEnemyBeaten() && !HasStepsLeft) StartCoroutine(WinAfterEnemyTurn());
    }

    private IEnumerator WinAfterEnemyTurn()
    {
        int seen = enemyTurnCount;
        while (!isFinished && enemyTurnCount == seen) yield return null;                      // his turn starts...
        while (!isFinished && gameState.CurrentState == GameState.Enemy) yield return null;   // ...and ends
        if (!isFinished && gameState.CurrentState == GameState.Player) gameState.SetWin();
    }

    private string IntentHint()
    {
        if (intent.IsHeavy) return $"This icon means a <color=#FF7A52>HEAVY</color> attack is coming: {intent.Damage} damage.";
        int hits = CountHits(enemy.EnemyAttackController.PlannedCombo);
        return hits > 1 ? $"Next enemy attack: {hits} LIGHT hits, {intent.Damage} damage."
                        : $"Next enemy attack: LIGHT, {intent.Damage} damage.";
    }

    // Hits of a combo (as the intent counts them: Raise Shield steps don't hit).
    private static int CountHits(ComboDataSO combo)
    {
        int hits = 0;
        if (combo == null || combo.ComboSteps == null) return 0;
        foreach (ComboStep step in combo.ComboSteps)
        {
            AttackDataSO attack = step != null ? step.AttackData : null;
            if (attack == null || attack.RaisesShield) continue;
            hits += attack.IsComboClip ? attack.ComboHitCount : attack.HitCount;
        }
        return hits;
    }

    // Training II, Break lesson: the first time his Posture is full, the game stops and says what it is for.
    private void HandlePostureChanged(int oldValue, int newValue)
    {
        if (part != 2 || lesson != Lesson.Break || isPostureExplained || isFinished) return;
        if (gameState.CurrentState != GameState.Enemy || enemy.EnemyPosture == null || !enemy.EnemyPosture.IsFull) return;
        isPostureExplained = true;
        StartCoroutine(ExplainPostureFull());
    }

    // Game frozen, gold frame on the Posture bar, a short hint; a tap anywhere (or Enter / Space) goes on.
    private IEnumerator ExplainPostureFull()
    {
        yield return null;   // the deflect that filled it finishes first
        if (player.PlayerCounterSystem.IsActive || isFinished)   // filled by the Heavy itself: the QTE hint explains it
        {
            isPostureExplained = false;
            yield break;
        }
        SlowMotionController.SetGameFrozen(true);
        yield return overlay.Tap(PostureFullHint, postureRect);
        Pointer pointer = Pointer.current;
        while (pointer != null && pointer.press.isPressed) yield return null;   // the dismissing tap is not a deflect
        SlowMotionController.SetGameFrozen(false);
        if (isHeavyStep && IsChargeLessonOn) overlay.Show(chargeReady ? ReleaseHint : HoldHint, deflectButton);
    }

    // ---------- End ----------

    // He stays in IDLE (the scene is not frozen: the idle keeps breathing behind the panel).
    private IEnumerator FinishRoutine()
    {
        turn.SetActionFilter(null);
        overlay.Hide();
        yield return new WaitForSecondsRealtime(1.8f);
        string unlocks = part == 2 ? partTwoUnlocks : partOneUnlocks;
        if (part == 2)
            overlay.ShowCompletion("TRAINING II COMPLETE",
                "- A heavy blow breaks a tap: " + Hold + " F, release on the strike\n" +
                "- Every deflect fills the enemy's POSTURE\n- Full Posture + a charged deflect = COUNTER",
                "THE CASTLE IS NOW OPEN", () => Continue(unlocks));
        else
            overlay.ShowCompletion("TRAINING I COMPLETE",
                "- Tap cards to build your CHAIN, then EXECUTE\n- Link Attack cards to COMPILE them\n" +
                "- Tap F as the blow lands to DEFLECT\n- Deflect every hit of a combo: PERFECT!",
                "THE VILLAGE IS NOW OPEN", () => Continue(unlocks));
    }

    private static void Continue(string unlocks)
    {
        StageSession.OpenStageSelectOn = unlocks;
        SlowMotionController.SetGameFrozen(false);
        CombatSceneUtility.BackToMenu();
    }

    // ---------- Helpers ----------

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
        SetAssist(Lesson.None);
        if (!player.PlayerCounterSystem.IsActive) overlay.Hide();
    }

#if UNITY_EDITOR
    public void EditorSetup(TutorialOverlayView view, ComboDataSO light, ComboDataSO lightTwice, ComboDataSO lightThrice,
                            ComboDataSO heavy, ComboDataSO lightLightHeavy, ComboDataSO lightHeavy)
    {
        overlay = view;
        lightCombo = light;
        lightTwiceCombo = lightTwice;
        lightThriceCombo = lightThrice;
        heavyCombo = heavy;
        breakCombo = lightLightHeavy;
        lightHeavyCombo = lightHeavy;
    }
#endif
}
