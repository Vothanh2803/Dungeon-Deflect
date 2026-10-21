using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

// Runs the chain built during the Player turn, one action after another:
//   Attack : dash in front of the enemy, play the card animation; each AnimEvent_Hit lands the next hit.
//            Hits without an event land when the clip ends (a missing event never loses damage).
//   Defense: back home, play the animation; the effect is applied on AnimEvent_Effect (or at the end)
//            -> PlayerCombatModifiers (lasts the next Enemy turn).
//   Buff   : same timing. Heal = now, Whetstone = +damage per hit for the next Attacks of THIS chain,
//            Focus = +% on the next hit, Fury = +damage on the next 3 hits of THIS chain (HitBoostQueue; unused boosts
//            are lost at the end),
//            Mending / Renewal = heal now + Regen for the next Player turns, Battle Rhythm / Plan Ahead -> PlayerCombatModifiers.
// Enemy shield up (EnemyShield, Gate Warden): the next Attack action is blocked whole (every hit: 0 damage, no Momentum
// per hit, Block instead of Hurt, boosts still used up), the shield breaks on its last hit. Guard Break cards pierce it.
// Stops early when the enemy or the player dies, walks home and calls onFinished.
public class ChainExecutor : MonoBehaviour
{
    [SerializeField] private PlayerController player;
    [SerializeField] private EnemyTurnManager enemyTurnManager;
    [Tooltip("Optional: dashes to the enemy for attacks.")]
    [SerializeField] private CombatStage stage;
    [Tooltip("Optional: hitstop + shake on every hit.")]
    [SerializeField] private SlowMotionController slowMotion;

    [Header("Timing (scaled seconds)")]
    [SerializeField, Min(0f)] private float delayBeforeChain = 0.25f;
    [SerializeField, Min(0f)] private float delayBetweenActions = 0.15f;
    [SerializeField, Min(0f)] private float delayAfterChain = 0.3f;
    [Tooltip("Hits / effects with no animation (missing state or event) are spaced by this.")]
    [SerializeField, Min(0.05f)] private float fallbackInterval = 0.2f;
    [Tooltip("Safety: an action never waits longer than this for its animation.")]
    [SerializeField, Min(0.5f)] private float actionTimeout = 6f;

    private PlayerAnimationController playerAnimation;
    private MomentumSystem momentum;
    private PlayerCombatModifiers modifiers;

    private ChainAction currentAction;
    private int hitsLanded;
    private bool effectApplied;
    private bool isActionBlocked;   // the current Attack action hits the enemy's shield
    private readonly BuffStack sharpens = new BuffStack();   // Whetstones played so far (stacking at half strength)
    private readonly HitBoostQueue hitBoosts = new HitBoostQueue();   // Focus / Fury
    private bool isRunning;

    public bool IsRunning => isRunning;
    public int CurrentActionIndex { get; private set; } = -1;
    public int SharpenBonus => sharpens.TotalRounded;

    public event Action<IReadOnlyList<ChainAction>> ChainStarted;
    public event Action<int, ChainAction> ActionStarted;
    public event Action<int, ChainAction> ActionFinished;
    public event Action<ChainAction, int> HitLanded;     // damage of one hit
    public event Action<ChainAction> HitBlocked;         // one hit stopped by the enemy's shield (no damage)
    public event Action<ChainAction> EffectApplied;      // Defense / Buff effect applied
    public event Action GuardBroken;
    public event Action ChainFinished;

    private EnemyController CurrentEnemy => enemyTurnManager != null ? enemyTurnManager.CurrentEnemy : null;
    private bool IsEnemyDead => CurrentEnemy == null || CurrentEnemy.EnemyHealth.IsDead;
    private bool IsPlayerDead => player == null || player.PlayerHealth.IsDead;

    private void Start()
    {
        if (player == null) player = FindAnyObjectByType<PlayerController>();
        if (enemyTurnManager == null) enemyTurnManager = FindAnyObjectByType<EnemyTurnManager>();
        if (player == null)
        {
            Debug.LogError("ChainExecutor can't find PlayerController", this);
            return;
        }

        playerAnimation = player.PlayerAnimationController;
        momentum = player.MomentumSystem;
        modifiers = player.PlayerCombatModifiers;

        playerAnimation.ActionHitFrame += HandleActionHitFrame;
        playerAnimation.ActionEffectFrame += HandleActionEffectFrame;
    }

    private void OnDestroy()
    {
        if (playerAnimation != null)
        {
            playerAnimation.ActionHitFrame -= HandleActionHitFrame;
            playerAnimation.ActionEffectFrame -= HandleActionEffectFrame;
        }
    }

    private void OnDisable()
    {
        isRunning = false;   // coroutines stop with the object
        currentAction = null;
        isActionBlocked = false;
    }

    public void Run(List<ChainAction> actions, Action onFinished)
    {
        if (isRunning || playerAnimation == null) return;
        StartCoroutine(RunRoutine(actions, onFinished));
    }

    private IEnumerator RunRoutine(List<ChainAction> actions, Action onFinished)
    {
        isRunning = true;
        sharpens.Clear();
        hitBoosts.Clear();
        ChainStarted?.Invoke(actions);
        if (delayBeforeChain > 0f) yield return new WaitForSeconds(delayBeforeChain);

        for (int i = 0; i < actions.Count; i++)
        {
            if (IsEnemyDead || IsPlayerDead) break;

            currentAction = actions[i];
            CurrentActionIndex = i;
            hitsLanded = 0;
            effectApplied = false;
            ActionStarted?.Invoke(i, currentAction);

            if (currentAction.Data.CardType == CardType.Attack) yield return AttackRoutine(currentAction);
            else yield return EffectRoutine(currentAction);

            ActionFinished?.Invoke(i, currentAction);
            if (delayBetweenActions > 0f) yield return new WaitForSeconds(delayBetweenActions);
        }

        currentAction = null;
        CurrentActionIndex = -1;
        hitBoosts.Clear();   // boosts with no hit left after them are lost

        // Always back home, also after a kill: in a stage the next enemy walks in at its home spot (StageManager waits
        // for the chain to end).
        if (!IsPlayerDead && stage != null) yield return stage.MovePlayerHome();
        if (delayAfterChain > 0f) yield return new WaitForSeconds(delayAfterChain);

        isRunning = false;
        ChainFinished?.Invoke();
        onFinished?.Invoke();
    }

    // ---------- Attack ----------

    private IEnumerator AttackRoutine(ChainAction action)
    {
        if (stage != null) yield return stage.MovePlayerForward();

        // Decided once for the whole action: a compile group is blocked whole, like a single card.
        EnemyShield shield = CurrentEnemy != null ? CurrentEnemy.EnemyShield : null;
        isActionBlocked = shield != null && shield.IsUp && !action.Data.BreaksGuard;

        int[] hits = action.Data.HitDamages;
        if (playerAnimation.PlayAction(action.Data.AnimationState)) yield return WaitForAction();

        // Fallback: hits that had no AnimEvent_Hit.
        while (hitsLanded < hits.Length && !IsEnemyDead)
        {
            LandHit(RunUpgrades.ApplyAttack(hits[hitsLanded] + SharpenBonus));
            if (hitsLanded < hits.Length) yield return new WaitForSeconds(fallbackInterval);
        }
        isActionBlocked = false;
    }

    private void HandleActionHitFrame()
    {
        if (currentAction == null || currentAction.Data.CardType != CardType.Attack) return;

        int[] hits = currentAction.Data.HitDamages;
        if (hitsLanded < hits.Length) LandHit(RunUpgrades.ApplyAttack(hits[hitsLanded] + SharpenBonus));   // + ATTACK upgrade
    }

    private void LandHit(int damage)
    {
        EnemyController enemy = CurrentEnemy;
        if (enemy == null || enemy.EnemyHealth.IsDead) return;

        CardDataSO data = currentAction.Data;
        damage = hitBoosts.Apply(damage);   // a blocked hit uses its boost up too (ChainSystem.PreviewDamage: same rule)
        if (isActionBlocked)
        {
            BlockHit(enemy);
            return;
        }

        EnemyShield shield = enemy.EnemyShield;
        if (data.BreaksGuard && hitsLanded == 0 && shield != null) shield.Break();   // Guard Break pierces the shield
        enemy.EnemyHealth.TakeDamage(damage);
        hitsLanded++;
        HitLanded?.Invoke(currentAction, damage);

        bool isDead = enemy.EnemyHealth.IsDead;
        if (data.MomentumPerHit > 0 && momentum != null) momentum.Add(data.MomentumPerHit);
        if (data.BreaksGuard && hitsLanded == 1 && !isDead)
        {
            enemy.EnemyAttackController.BreakGuard();
            GuardBroken?.Invoke();
        }

        enemy.EnemyAttackController.PlayHitReaction(isDead);

        if (slowMotion != null)
        {
            bool isFinisher = isDead || (currentAction.IsCompile && hitsLanded >= data.HitDamages.Length);
            slowMotion.PlayImpact(isFinisher ? SlowMotionController.ImpactType.CounterHit : SlowMotionController.ImpactType.ChargedDeflectLight, true);
        }
    }

    // Shield: no damage, no Momentum per hit, no Guard Break. The shield breaks on the action's last hit.
    private void BlockHit(EnemyController enemy)
    {
        hitsLanded++;
        EnemyShield shield = enemy.EnemyShield;
        if (shield != null) shield.Block();
        HitBlocked?.Invoke(currentAction);
        enemy.EnemyAttackController.PlayBlock(false);

        if (hitsLanded >= currentAction.Data.HitDamages.Length && shield != null) shield.Break();
        if (slowMotion != null) slowMotion.PlayImpact(SlowMotionController.ImpactType.ChargedDeflectLight, true);
    }

    // ---------- Defense / Buff ----------

    private IEnumerator EffectRoutine(ChainAction action)
    {
        if (stage != null) yield return stage.MovePlayerHome();

        if (playerAnimation.PlayAction(action.Data.AnimationState)) yield return WaitForAction();
        else yield return new WaitForSeconds(fallbackInterval);

        if (!effectApplied) ApplyEffect(action);
    }

    private void HandleActionEffectFrame()
    {
        if (currentAction == null || currentAction.Data.CardType == CardType.Attack || effectApplied) return;
        ApplyEffect(currentAction);
    }

    private void ApplyEffect(ChainAction action)
    {
        effectApplied = true;
        CardDataSO data = action.Data;

        bool isBuff = data.CardType == CardType.Buff;
        if (isBuff && data.BuffKind == BuffKind.Heal) player.PlayerHealth.Heal(data.BuffValue);
        else if (isBuff && data.BuffKind == BuffKind.Sharpen) sharpens.Add(data.BuffValue);
        else if (isBuff && data.BuffKind == BuffKind.Regen)
        {
            if (data.BuffValue > 0) player.PlayerHealth.Heal(data.BuffValue);
            if (modifiers != null) modifiers.AddRegen(data.RegenPerTurn, data.RegenTurns);
        }
        else if (isBuff && data.BuffKind == BuffKind.Empower) hitBoosts.Add(data);
        else if (modifiers != null) modifiers.ApplyCard(data);

        EffectApplied?.Invoke(action);
    }

    // ---------- Helpers ----------

    private IEnumerator WaitForAction()
    {
        float giveUpTime = Time.time + actionTimeout;
        yield return null;   // the Animator enters the state on its next update
        while (playerAnimation.IsPlayingAction && Time.time < giveUpTime) yield return null;
    }
}
