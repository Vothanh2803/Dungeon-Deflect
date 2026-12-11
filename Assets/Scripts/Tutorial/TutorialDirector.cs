using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

public class TutorialDirector : MonoBehaviour
{
    private enum Lesson { None, Tap, Rhythm, Charge, Break }

    // "HOLD" stands out in the hints: yellow (TMP rich text).
    private const string Hold = "<color=#FFCC33>HOLD</color>";
    private const string TapHint = "TAP F as it strikes!";
    private const string RhythmHint = "Same beat. Again!";
    // HOLD and RELEASE share one box (the text does not swap when the charge is ready).
    private const string HoldHint = Hold + " F...\n...RELEASE on the strike!";
    private const string ReleaseHint = HoldHint;
    private const string HeavyTapHint = "A heavy blow breaks a tap - " + Hold + " F!";
    private const string QteHint = "TAP when the ring meets the circle!";
    private const string PostureFullHint = "POSTURE FULL!\nDeflect the HEAVY (" + Hold + " F) to BREAK him!";
    private const string PostureGainHint = "Deflects fill his POSTURE.\nFull POSTURE + charged deflect = COUNTER!";

    [Header("Training I: scripted draws (CardDataSO ids, drawn in this order; then the shuffled starter deck)")]
    [Tooltip("Training I: the whole deck (one of each). The scripted turns below take their cards from it (a used card "
             + "comes back from the discard pile).")]
    [SerializeField] private string[] tutorialDeck = { "BUF_SHARPEN", "ATK_1", "ATK_2", "ATK_3", "DEF_1", "DEF_2", "DEF_3" };
    [Tooltip("Turn 1: exactly these cards are dealt (Attack 1, 2, 3); the task adds all 3 to the chain.")]
    [SerializeField] private string[] turnOneCards = { "ATK_1", "ATK_2", "ATK_3" };
    [Tooltip("Turn 2: 2 DIFFERENT Defense cards (they compile: Thorn Shield).")]
    [SerializeField] private string[] turnTwoCards = { "DEF_1", "DEF_2" };
    [Tooltip("Turn 3: exactly these cards are dealt, left to right (the buff, then Attack 1, 2, 3 for a 3-card "
             + "compile); then the shuffled deck.")]
    [SerializeField] private string[] turnThreeCards = { "BUF_SHARPEN", "ATK_1", "ATK_2", "ATK_3" };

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
    // The tutorial enemy's max HP (full at the start), whatever its prefab / stage says. A constant, not an Inspector
    // field: a value saved in the scene can't hide a change made here.
    private const float TutorialEnemyMaxHP = 120f;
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
    private bool isPostureIntroShown;    // Training II, E1: the first charged Heavy deflect explains the Posture bar (once)
    private bool isIntentLessonDue;
    private bool isHeavyStep;        // the running step of the enemy combo is a Heavy
    private bool chargeReady;
    private float lastTapTime = -999f;
    private float chainChangedAt = -999f;
    private bool mustCompile;            // Training I, P2: EXECUTE waits for a compile
    private bool isFreePlay;
    private bool isFinished;
    private ComboDataSO[] freeCombos = new ComboDataSO[0];
    private Coroutine script;
    private MomentumOrbView orb;
    private int lastDeflectFrame = -1;
    private ComboDataSO upcomingCombo;   // the next Player turn's lesson combo, planned at its start (no wrong intent)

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
        MomentumGainFxView.HoldNextGain(null, null);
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
        orb = FindAnyObjectByType<MomentumOrbView>();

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
            // The deck is only the tutorial's cards; turns 1-3 draw exactly their cards (put on top of the draw pile
            // right before the draw), then the deck is drawn as usual.
            AddCards(order, tutorialDeck);
            deck.SetDeck(order);
            deck.IsReshuffleHidden = true;   // no riffle animation in Training I
            string[][] scripted = { turnOneCards, turnTwoCards, turnThreeCards };
            turn.DrawCountOverride = turnIndex =>
            {
                if (turnIndex >= scripted.Length) return -1;
                var next = new List<CardDataSO>();
                if (AddCards(next, scripted[turnIndex]) <= 0) return -1;
                deck.StackNext(next);
                return next.Count;
            };
            if (startingMomentum > 0) player.MomentumSystem.Add(startingMomentum);
            // The first Momentum won by a deflect stops on its "+1" (MomentumGainFxView holds it): ExplainMomentum.
            if (orb != null)
                MomentumGainFxView.HoldNextGain(frame => frame == lastDeflectFrame && !isFinished,
                                                held => StartCoroutine(ExplainMomentum(held)));
            if (hand.DrawButtonRect != null) hand.DrawButtonRect.gameObject.SetActive(false);
            if (hand.DiscardRect != null) hand.DiscardRect.gameObject.SetActive(false);
        }
        else   // Training II: no Loop card (a looped chain could kill him before the lessons are done)
            deck.RemoveAll(data => data != null && data.CardType == CardType.Buff && data.BuffKind == BuffKind.Loop);
        Transform layer = overlay.transform.parent != null ? overlay.transform.parent : hand.transform.parent;
        tasks = TutorialTaskView.Create(layer, hand.Skin);
        if (overlay.transform.parent == layer) tasks.transform.SetSiblingIndex(overlay.transform.GetSiblingIndex());

        enemy.EnemyHealth.ResetMaxHP(TutorialEnemyMaxHP);
        player.PlayerHealth.MinHP = 1f;   // the tutorial can't be lost
        enemy.EnemyHealth.MinHP = 1f;     // ... and he never dies: 1 HP in free play = the tutorial is won
        enemy.EnemyAttackController.NextComboInTurn = DecideRepeat;
        enemy.EnemyAttackController.RepeatRest = restBetweenAttempts;
        enemy.EnemyAttackController.PlanOverride = () => upcomingCombo;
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
        player.PlayerCounterSystem.CounterExecuted += HandleCounterHit;
        player.PlayerCounterSystem.CounterMissed += HandleCounterMiss;
        enemyTurns.EnemyAttackStarted += HandleEnemyAttackStarted;
        enemy.EnemyHealth.HealthChanged += HandleEnemyHealthChanged;
        if (enemy.EnemyPosture != null) enemy.EnemyPosture.PostureChanged += HandlePostureChanged;
        gameState.StateChanged += HandleStateChanged;
        if (executeButton != null) executeButton.onClick.AddListener(HandleExecutePressed);
        if (executor != null) executor.ChainFinished += HandleChainFinished;
        if (details != null) details.Opened += HandleDetailsOpened;
    }

    private void Unsubscribe()
    {
        if (expanded != null) expanded.AreLinksHidden = false;
        if (deck != null) deck.IsReshuffleHidden = false;
        if (turn != null)
        {
            turn.PlanningStarted -= HandlePlanningStarted;
            turn.ChainExecuted -= HandleChainExecuted;
        }
        if (chain != null) chain.ChainChanged -= HandleChainChanged;
        if (details != null) details.Opened -= HandleDetailsOpened;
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
            player.PlayerCounterSystem.CounterExecuted -= HandleCounterHit;
            player.PlayerCounterSystem.CounterMissed -= HandleCounterMiss;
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
            enemy.EnemyAttackController.PlanOverride = null;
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
        lastDeflectFrame = Time.frameCount;
        deflectsThisTurn++;
        deflectsThisCombo++;
        bool isHeavy = attack != null && attack.AttackType == AttackType.Heavy;
        if (isHeavy && player.PlayerDefense.LastDeflectWasCharged) heavyChargedThisTurn = true;
        if (part == 2 && lesson == Lesson.Charge && heavyChargedThisTurn && !isPostureIntroShown && !isFinished
            && postureRect != null)
        {
            isPostureIntroShown = true;
            StartCoroutine(ExplainPostureGain());
        }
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
            isHeavyStep = false;   // last turn's Heavy: E2's task would open on its Heavy step until the first attack
            lightDeflectsThisCombo = 0;
            if (lesson == Lesson.Charge || lesson == Lesson.Break) EmptyPosture();   // Break: the lesson fills it
            SetAssist(lesson);
            if (lesson == Lesson.Tap || lesson == Lesson.Rhythm) overlay.Show(TapHint, deflectButton);
            else if (lesson == Lesson.Charge) overlay.Show(HoldHint, deflectButton);
            counterHit = false;
            counterResolved = false;
            if (tasks != null)
            {
                if (lesson == Lesson.Tap || lesson == Lesson.Rhythm) StartCoroutine(EnemyTask(lesson == Lesson.Rhythm));
                else if (lesson == Lesson.Charge) StartCoroutine(EnemyTaskCharge());
                else if (lesson == Lesson.Break) StartCoroutine(EnemyTaskBreak());
            }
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
        // P1: the 3 Attacks -> EXECUTE (no compile buttons yet: compiling is turn 2).  E1: tap deflect.
        upcomingCombo = lightCombo;
        expanded.AreLinksHidden = true;
        yield return TaskTurn(lightCombo, Lesson.Tap, false, true,
            AddTask($"Drag 3 {Coloured("ATTACK", Skin.dangerLight)} cards into the CHAIN", 3, IsType(CardType.Attack)),
            ExecuteTask());
        expanded.AreLinksHidden = false;
        upcomingCombo = lightTwiceCombo;
        yield return WaitForEnemyTurnEnd();
        // P2: 2 different Defense cards -> COMPILE them (gold frame on the link) -> EXECUTE.  E2: both hits of one beat.
        yield return TaskTurn(lightTwiceCombo, Lesson.Rhythm, false, true,
            AddTask($"Drag 2 {Coloured("DEFENSE", Skin.defenseLight)} cards into the CHAIN", 2, IsType(CardType.Defense)),
            CompileTask($"Press {Coloured("COMPILE", Skin.momentumLight)} to link the 2 cards", IsType(CardType.Defense),
                        SameColourNote(Skin.defenseLight), 2),
            ExecuteTask());
        ComboDataSO[] free = { lightCombo, lightTwiceCombo, lightThriceCombo };
        ComboDataSO third = free[UnityEngine.Random.Range(0, free.Length)];
        upcomingCombo = third;
        yield return WaitForEnemyTurnEnd();
        // Turn 3: hold the buff for its details, the buff into the chain (the Attacks wait, dimmed), then the 3 Attacks,
        // COMPILE them into one card (2 links), EXECUTE; its chain ends on the intent lesson. Then free play.
        isIntentLessonDue = intent != null;
        string buffId = turnThreeCards != null && turnThreeCards.Length > 0 ? turnThreeCards[0] : "BUF_SHARPEN";
        yield return TaskTurn(third, Lesson.None, true, true,
            HoverTask($"{HoverWord} {CardName(buffId)} to see its details",
                      (card, data) => card != null && data != null && data.CardId == buffId && !chain.Contains(card),
                      () => new[] { hand.GetCardRect(FindHandCard(buffId)) }),
            AddTask($"Drag {CardName(buffId)} into the CHAIN", 1, IsCard(buffId)),
            AddTask($"Drag 3 {Coloured("ATTACK", Skin.dangerLight)} cards into the CHAIN", 3, IsType(CardType.Attack)),
            CompileTask($"{Coloured("COMPILE", Skin.momentumLight)} the 3 {Coloured("attack", Skin.dangerLight)} cards", IsType(CardType.Attack),
                        SameColourNote(Skin.dangerLight), 3),
            ExecuteTask());
        PrepareFree(free);
        yield return FreePlay();
    }

    private enum TaskKind { AddCards, Compile, Execute, Hover }

    private class TutorialTask
    {
        public string Text;
        public string Note;                                // small line under the task, in ( ) - may be null
        public int Total;
        public TaskKind Kind;
        public Func<CardDataSO, bool> Cards;               // AddCards / Compile: the cards it is about
        public Func<CardInstance, CardDataSO, bool> Viewed;   // Hover: whose details count (instance null = card data)
        public Func<RectTransform[]> Frames;               // Hover: what gets the gold frame
        public bool IsDone;                                // Hover: the details were opened
    }

    private TutorialTaskView tasks;
    private TutorialTask currentTask;   // null between two tasks: nothing can be added, EXECUTE stays dim

    private static TutorialTask AddTask(string text, int count, Func<CardDataSO, bool> cards) =>
        new TutorialTask { Text = text, Total = count, Kind = TaskKind.AddCards, Cards = cards };
    // count: how many cards go into the compile card ("0/3" -> "2/3" after the first link -> "3/3").
    private static TutorialTask CompileTask(string text, Func<CardDataSO, bool> cards, string note = null, int count = 2) =>
        new TutorialTask { Text = text, Note = note, Total = count, Kind = TaskKind.Compile, Cards = cards };
    private static TutorialTask HoverTask(string text, Func<CardInstance, CardDataSO, bool> viewed, Func<RectTransform[]> frames) =>
        new TutorialTask { Text = text, Total = 1, Kind = TaskKind.Hover, Viewed = viewed, Frames = frames };

    private string HoverWord => Coloured("HOLD", Skin.torchLight);   // hold a card = its details
    private static string SameColourNote(Color colour) => $"(2 cards of the {Coloured("SAME COLOR", colour)} can be compiled)";

    private CardInstance FindHandCard(string id)
    {
        foreach (CardInstance card in deck.Hand) if (card != null && card.Data != null && card.Data.CardId == id) return card;
        return null;
    }

    private void HandleDetailsOpened(CardInstance card, CardDataSO data)
    {
        TutorialTask task = currentTask;
        if (task != null && task.Kind == TaskKind.Hover && task.Viewed(card, data)) task.IsDone = true;
    }
    private TutorialTask ExecuteTask() =>
        new TutorialTask { Text = $"Press {Coloured("EXECUTE", Skin.torchLight)}", Total = 1, Kind = TaskKind.Execute };

    private CombatUISkinSO Skin => hand.Skin;
    private static string Coloured(string word, Color colour) => $"<color=#{ColorUtility.ToHtmlStringRGB(colour)}>{word}</color>";

    private static Func<CardDataSO, bool> IsCard(string id) => data => data != null && data.CardId == id;
    private static Func<CardDataSO, bool> IsType(CardType type) => data => data != null && data.CardType == type;

    private string CardName(string id)
    {
        CardDataSO card = FindCard(id);
        if (card == null || string.IsNullOrEmpty(card.DisplayName)) return id;
        string name = card.DisplayName.ToUpperInvariant();
        return Skin != null ? Coloured(name, Skin.GetTypeColor(card)) : name;
    }

    // One scripted Player turn: the next Enemy turn is planned, then the tasks one by one. Done = grey + tick, the next one
    // 0.5 s later. The turn's last task is EXECUTE. releaseFilter: nothing is blocked any more after it (free play next).
    // restrict = false (Training II): the tasks only guide - nothing is blocked or dimmed, the player builds the chain
    // freely; an early EXECUTE completes what is left.
    private IEnumerator TaskTurn(ComboDataSO nextCombo, Lesson nextLesson, bool releaseFilter, bool restrict,
                                 params TutorialTask[] list)
    {
        yield return WaitForPlanning();
        PlanLesson(nextCombo, nextLesson);
        tasks.SetLow(false);
        foreach (TutorialTask task in list)
        {
            currentTask = task;
            if (restrict) turn.SetActionFilter(TaskFilter);   // re-dims the hand and EXECUTE for this task
            tasks.Show(task.Text, TaskProgress(task), task.Total, task.Note);
            int framed = -1;
            bool isHighlighted = false;
            if (task.Kind == TaskKind.Compile) TopUpCompile(task);   // all the links' Momentum at once (3 cards: 8)
            while (!isFinished && TaskProgress(task) < task.Total && !(hasExecuted && !restrict))
            {
                tasks.SetProgress(TaskProgress(task));
                if (task.Kind == TaskKind.Compile) framed = FrameCompileLink(task, framed);
                if (task.Kind == TaskKind.AddCards) TopUpSlotCost();
                if (task.Kind == TaskKind.Hover && !isHighlighted) isHighlighted = HighlightAny(task.Frames());
                yield return null;
            }
            if (framed >= 0 || isHighlighted) overlay.Hide();
            currentTask = null;
            if (restrict) turn.SetActionFilter(TaskFilter);
            tasks.Complete();
            yield return new WaitForSecondsRealtime(hasExecuted && !restrict && task.Kind != TaskKind.Execute ? 0.15f : 0.5f);
        }
        tasks.Hide();
        if (releaseFilter && restrict) turn.SetActionFilter(null);
    }

    // Only what the current task asks for. Cards always go to the END of the chain (a dragged card dropped before the buff
    // would split the two Attacks and they could not be compiled). No taking back, no DISCARD, no DRAW 1.
    private bool TaskFilter(TurnAction action, CardInstance card, int slot)
    {
        TutorialTask task = currentTask;
        switch (action)
        {
            case TurnAction.AddCard:
                return task != null && task.Kind == TaskKind.AddCards && card != null && task.Cards(card.Data)
                       && (slot < 0 || slot == chain.FirstEmptySlot);   // no gaps: the cards stay side by side
            case TurnAction.ToggleLink:
                return task != null && task.Kind == TaskKind.Compile && slot == CompileLinkIndex(task);
            case TurnAction.Execute:
                return task != null && task.Kind == TaskKind.Execute;
            case TurnAction.ViewDetails:   // keeps the card to hold lit in the dimmed hand
                return task != null && task.Kind == TaskKind.Hover && card != null && task.Viewed(card, card.Data);
            case TurnAction.RemoveCard:
            case TurnAction.DiscardCard:
            case TurnAction.DrawOne:
                return false;
            default:
                return true;   // open / close the chain details
        }
    }

    private int TaskProgress(TutorialTask task)
    {
        switch (task.Kind)
        {
            case TaskKind.AddCards:
                int count = 0;
                foreach (CardInstance slotCard in chain.Cards) if (slotCard != null && task.Cards(slotCard.Data)) count++;
                return count;
            case TaskKind.Compile:
                return CompiledCardCount(task.Cards);
            case TaskKind.Hover:
                return task.IsDone ? 1 : 0;
            default:
                return hasExecuted ? 1 : 0;
        }
    }

    // Gold frame (no text) once the rects exist - a hand card's view can appear a frame after the task starts.
    private bool HighlightAny(RectTransform[] rects)
    {
        if (rects == null) return false;
        foreach (RectTransform rect in rects)
            if (rect != null) { overlay.Highlight(rects); return true; }
        return false;
    }

    // The first link between two neighbouring chain cards the task is about that is not compiled yet (-1 = none).
    private int CompileLinkIndex(TutorialTask task) => CompileLinkIndex(task.Cards);

    private int CompileLinkIndex(Func<CardDataSO, bool> cards)
    {
        for (int i = 0; i < chain.Cards.Count - 1; i++)
            if (IsTaskPair(cards, i) && !chain.IsLinked(i)) return i;
        return -1;
    }

    // Cards the task is about that are already compiled with a neighbour (2 after the first link, 3 after the second).
    private int CompiledCardCount(Func<CardDataSO, bool> cards)
    {
        int count = 0;
        for (int i = 0; i < chain.Cards.Count; i++)
        {
            bool linkedLeft = i > 0 && IsTaskPair(cards, i - 1) && chain.IsLinked(i - 1);
            bool linkedRight = i < chain.Cards.Count - 1 && IsTaskPair(cards, i) && chain.IsLinked(i);
            if (linkedLeft || linkedRight) count++;
        }
        return count;
    }

    private bool IsTaskPair(Func<CardDataSO, bool> cards, int i) =>
        chain.Cards[i] != null && chain.Cards[i + 1] != null && cards(chain.Cards[i].Data) && cards(chain.Cards[i + 1].Data);

    // A compile task starts with the Momentum for all its links (Total cards = Total - 1 links), given in one go.
    private void TopUpCompile(TutorialTask task)
    {
        int linked = 0;
        for (int i = 0; i < chain.Cards.Count - 1; i++) if (IsTaskPair(task.Cards, i) && chain.IsLinked(i)) linked++;
        int links = Mathf.Max(0, task.Total - 1 - linked);
        MomentumSystem momentum = player.MomentumSystem;
        int missing = links * chain.LinkCost - momentum.Current;
        if (missing > 0) momentum.Add(missing);
    }

    // Turn 3's third Attack goes into a slot that costs Momentum (slot 4): the tutorial gives what is missing.
    private void TopUpSlotCost()
    {
        if (chain.IsFull) return;
        MomentumSystem momentum = player.MomentumSystem;
        int missing = chain.NextSlotCost - momentum.Current;
        if (missing > 0) momentum.Add(missing);
    }

    // Gold frame on the link to compile (Momentum topped up when it is the only thing missing). Returns the framed link.
    private int FrameCompileLink(TutorialTask task, int framed)
    {
        int link = CompileLinkIndex(task);
        if (link < 0) return framed;
        if (chain.GetLinkState(link) == ChainSystem.LinkState.Unaffordable)
        {
            MomentumSystem momentum = player.MomentumSystem;
            momentum.Add(chain.LinkCost - momentum.Current);
        }
        if (link == framed || chain.GetLinkState(link) != ChainSystem.LinkState.Available) return framed;
        // Gold frames on the link (with its cost under it) and on the Momentum orb; the hint right under the orb.
        RectTransform orbRect = orb != null ? orb.HighlightRects[0] : null;
        string hint = $"{Coloured("COMPILE", Skin.momentumLight)} needs {chain.LinkCost} {Coloured("MOMENTUM", Skin.momentumLight)}";
        overlay.ShowFrames(hint, orbRect, new[] { expanded.GetLinkRect(link), expanded.GetLinkCostRect(link) },
                           orbRect != null ? new[] { orbRect } : null);
        return link;
    }

    // Enemy turn of a deflect lesson (Training I, E1 / E2): the same kind of task, lower on the screen.
    private IEnumerator EnemyTask(bool isRhythm)
    {
        tasks.SetLow(true);
        int total = isRhythm ? 2 : 1;
        string deflect = Coloured("DEFLECT", Skin.defenseLight);   // the deflect button's blue
        tasks.Show(isRhythm ? $"{deflect} BOTH hits of the combo" : $"{deflect} the enemy's attack", 0, total);
        bool isDone = false;
        while (!isFinished && gameState.CurrentState == GameState.Enemy)
        {
            int progress = isRhythm ? (hitsThisCombo == 0 ? deflectsThisCombo : 0) : deflectsThisTurn;
            if (progress >= total)
            {
                isDone = true;
                tasks.Complete();
                break;
            }
            tasks.SetProgress(progress);
            yield return null;
        }
        if (isDone) while (!isFinished && gameState.CurrentState == GameState.Enemy) yield return null;
        tasks.Hide();
    }

    private IEnumerator PartTwo()
    {
        isIntentLessonDue = intent != null;                                    // P1's chain ends on the HEAVY intent
        upcomingCombo = heavyCombo;
        yield return PlayerTurn(heavyCombo, Lesson.Charge, false, false);      // P1 -> E1: charged deflect
        upcomingCombo = breakCombo;
        yield return WaitForEnemyTurnEnd();
        yield return PlayerTurn(breakCombo, Lesson.Break, false, false);       // P2 -> E2: break + QTE
        PrepareFree(lightHeavyCombo, breakCombo, heavyCombo);
        yield return WaitForEnemyTurnEnd();
        yield return FreePlay();
    }

    private string Heavy => Coloured("HEAVY", Skin.dangerLight);
    private string Deflect => Coloured("DEFLECT", Skin.defenseLight);
    private static string Counter => "<color=#FFB31A>COUNTER</color>";   // the QTE ring's gold

    // Training II, E1: charge-deflect his Heavy (he tries again until it is done).
    private IEnumerator EnemyTaskCharge()
    {
        tasks.SetLow(true);
        tasks.Show($"{Hold} F, then {Deflect} the {Heavy} attack", 0, 1);
        while (!isFinished && gameState.CurrentState == GameState.Enemy && !heavyChargedThisTurn) yield return null;
        if (heavyChargedThisTurn) tasks.Complete();
        while (!isFinished && gameState.CurrentState == GameState.Enemy) yield return null;
        tasks.Hide();
    }

    private IEnumerator EnemyTaskBreak()
    {
        tasks.SetLow(true);
        while (IsEnemyTurnRunning && !counterHit)
        {
            tasks.Show($"{Deflect} the 2 LIGHT attacks", lightDeflectsThisCombo, 2);
            while (IsEnemyTurnRunning && !heavyChargedThisTurn && !isHeavyStep)
            {
                tasks.SetProgress(lightDeflectsThisCombo);
                if (lightDeflectsThisCombo >= 2) break;
                yield return null;
            }
            if (lightDeflectsThisCombo >= 2)
            {
                tasks.Complete();
                yield return new WaitForSecondsRealtime(0.5f);
            }
            while (IsEnemyTurnRunning && !heavyChargedThisTurn && !isHeavyStep) yield return null;   // the Heavy is next
            if (!IsEnemyTurnRunning) break;

            tasks.Show($"{Hold} F and {Deflect} the {Heavy} to BREAK him", 0, 1);
            while (IsEnemyTurnRunning && !heavyChargedThisTurn && isHeavyStep) yield return null;
            if (!heavyChargedThisTurn) continue;   // hit: his next try starts with a Light
            tasks.Complete();
            yield return new WaitForSecondsRealtime(0.5f);

            tasks.Show($"Land the {Counter}: TAP when the ring meets the circle", 0, 1);
            while (IsEnemyTurnRunning && !counterResolved && heavyChargedThisTurn) yield return null;
            if (counterHit)
            {
                tasks.Complete();
                break;
            }
            while (IsEnemyTurnRunning && heavyChargedThisTurn) yield return null;   // missed: wait for his next try
        }
        while (IsEnemyTurnRunning) yield return null;
        tasks.Hide();
    }

    private bool IsEnemyTurnRunning => !isFinished && gameState.CurrentState == GameState.Enemy;

    private bool counterHit;        // the COUNTER QTE was landed this Enemy turn
    private bool counterResolved;   // ... or missed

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
    private IEnumerator FreePlay()
    {
        lesson = Lesson.None;
        overlay.Hide();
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

    // Free play's combos, and the first one picked now: the Player turn that starts next shows it from its first frame.
    private void PrepareFree(params ComboDataSO[] combos)
    {
        List<ComboDataSO> list = new List<ComboDataSO>();
        foreach (ComboDataSO combo in combos) if (combo != null) list.Add(combo);
        freeCombos = list.ToArray();
        upcomingCombo = PickFree();
    }

    private ComboDataSO PickFree() => freeCombos.Length > 0 ? freeCombos[UnityEngine.Random.Range(0, freeCombos.Length)] : null;

    private void PlanFree()
    {
        if (freeCombos.Length == 0) return;
        PlanLesson(upcomingCombo != null ? upcomingCombo : PickFree(), Lesson.None);
        upcomingCombo = PickFree();   // already picked for the next Player turn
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
        for (int i = 0; i < chain.Cards.Count - 1; i++)
            if (chain.IsLinked(i)) return true;
        return false;
    }

    // The link button of the first pair that can be compiled right now (null = none). Tops the Momentum up when the
    // only thing missing is Momentum (DRAW 1 may have spent it).
    private RectTransform CompilableLink()
    {
        for (int i = 0; i < chain.Cards.Count - 1; i++)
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
        bool isShown = enemy.EnemyAttackController.PlannedCombo == combo;   // planned at the turn start (PlanOverride)
        enemy.EnemyAttackController.QueueCombo(combo);
        if (!isShown) enemyTurns.AnnouncePlan();   // the intent shows the planned combo, not the random one picked at the turn start
    }

    private void FillPosture()
    {
        if (enemy.EnemyPosture != null && !enemy.EnemyPosture.IsFull) enemy.EnemyPosture.SetValue(enemy.EnemyPosture.Max);
    }

    private void EmptyPosture()
    {
        if (enemy.EnemyPosture != null && enemy.EnemyPosture.Current > 0) enemy.EnemyPosture.SetValue(0);
    }

    // Lessons use the game's deflect windows (Adaptive Assist learns from the first lesson on); only the QTE gets a bonus.
    private void SetAssist(Lesson active)
    {
        if (player == null) return;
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
            case Lesson.Break when !counterHit:
                heavyChargedThisTurn = false;   // a new try: the hold hints and the tasks start over
                counterResolved = false;
                chargeReady = false;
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
        if (lesson != Lesson.Break) return;
        if (!isQteExplained) StartCoroutine(ExplainQte());   // the frozen explanation once; later tries just the hint
        else StartCoroutine(ShowQteHint());
    }

    private bool isQteExplained;

    private IEnumerator ShowQteHint()
    {
        yield return new WaitForSecondsRealtime(0.15f);   // the ring fades in
        if (player.PlayerCounterSystem.IsActive) overlay.Show(QteHint, qteRect);
    }

    // The QTE waits (game frozen, ring still) until its one-line hint is read; a tap starts it.
    private IEnumerator ExplainQte()
    {
        PlayerCounterSystem counter = player.PlayerCounterSystem;
        yield return new WaitForSecondsRealtime(0.15f);   // the ring fades in
        if (!counter.IsActive) yield break;
        isQteExplained = true;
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
    private void HandleCounterHit() => counterHit = counterResolved = true;
    private void HandleCounterMiss() => counterResolved = true;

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
        return $"Next enemy attack: LIGHT attack, {intent.Damage} damage.";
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

    // Training I, first deflect: game frozen, the "+1" and its star stopped above the player; gold frames on them and on
    // the Momentum orb, a short hint; a tap anywhere (or Enter / Space) goes on and the star flies into the orb.
    private IEnumerator ExplainMomentum(RectTransform gainRect)
    {
        SlowMotionController.SetGameFrozen(true);
        RectTransform orbRect = orb.HighlightRects[0];
        string momentum = Coloured("MOMENTUM", Skin.momentumLight);
        yield return overlay.TapEach($"Deflects earn {momentum}.\nIt fills the orb top-left: spend it to "
                                     + $"{Coloured("COMPILE", Skin.momentumLight)} cards.", gainRect, orbRect, gainRect);
        Pointer pointer = Pointer.current;
        while (pointer != null && pointer.press.isPressed) yield return null;   // the dismissing tap is not a deflect
        SlowMotionController.SetGameFrozen(false);
        MomentumGainFxView.ReleaseHeld();
    }

    private IEnumerator ExplainPostureGain()
    {
        yield return null;   // the deflect finishes first (Posture gain, deflect FX)
        if (isFinished) yield break;
        SlowMotionController.SetGameFrozen(true);
        yield return overlay.Tap(PostureGainHint, postureRect);
        Pointer pointer = Pointer.current;
        while (pointer != null && pointer.press.isPressed) yield return null;   // the dismissing tap is not a deflect
        SlowMotionController.SetGameFrozen(false);
        overlay.Hide();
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
        if (tasks != null) tasks.Hide();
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
