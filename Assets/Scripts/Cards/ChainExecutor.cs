using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class ChainExecutor : MonoBehaviour
{
    [SerializeField] private PlayerController player;
    [Tooltip("Optional. Found in the scene when empty (Regroup sends the discard pile back into it).")]
    [SerializeField] private DeckSystem deck;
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
    [Header("Compile attacks")]
    [Tooltip("The camera zooms in during the dash; once there, the card's name slides out of the left edge (CombatCameraFx, "
             + "CompileCalloutView) and the attack waits this long (scaled seconds). The name goes back after the attack.")]
    [SerializeField, Min(0f)] private float compileNameTime = 0.35f;
    [Tooltip("After a compile attack the player runs back home while the camera zooms out (the next attack dashes again).")]
    [SerializeField] private bool compileReturnHome = true;
    [Tooltip("Off = no camera / name for compile attacks.")]
    [SerializeField] private bool compileIntro = true;

    private PlayerAnimationController playerAnimation;
    private MomentumSystem momentum;
    private PlayerCombatModifiers modifiers;

    private ChainAction currentAction;
    private int hitsLanded;
    private bool effectApplied;
    private float chainDamagePercent;   // Whetstone / Fury in this chain (0.2 = +20%)
    private int chainPosturePerHit;     // Focus / Fury in this chain
    private bool isRunning;

    public bool IsRunning => isRunning;
    public int CurrentActionIndex { get; private set; } = -1;
    public bool IsLastStep { get; private set; }   // the action running is the last one (Loop: after its replays)
    public float ChainDamagePercent => chainDamagePercent;
    public int ChainPosturePerHit => chainPosturePerHit;
    public float CompileNameTime => compileNameTime;

    public event Action<IReadOnlyList<ChainAction>> ChainStarted;
    public event Action<int, ChainAction> ActionStarted;
    public event Action<int, ChainAction> ActionFinished;
    public event Action<ChainAction, int> HitLanded;     // damage of one hit
    public event Action<ChainAction> HitBlocked;         // one hit stopped by the enemy's shield (no damage)
    public event Action<ChainAction> EffectApplied;      // Defense / Buff effect applied
    public event Action<ChainAction> EffectCastStarted;
    public event Action GuardBroken;                     // a Guard Break card pierced a raised shield
    public event Action ChainFinished;
    public event Action<ChainAction, float> CompileAttackStarting;   // the dash to it begins (seconds): camera zooms in
    public event Action<ChainAction> CompileAttackArrived;           // the player is in place: the name slides out
    public event Action<ChainAction> CompileLastHit;                 // its last hit landed and the enemy lives (camera: closer)
    public event Action<ChainAction, float> CompileAttackEnded;      // the attack is over (seconds back): name in, camera out

    private EnemyController CurrentEnemy => enemyTurnManager != null ? enemyTurnManager.CurrentEnemy : null;
    private bool IsEnemyDead => CurrentEnemy == null || CurrentEnemy.EnemyHealth.IsDead;
    private bool IsPlayerDead => player == null || player.PlayerHealth.IsDead;

    private void Start()
    {
        if (player == null) player = FindAnyObjectByType<PlayerController>();
        if (enemyTurnManager == null) enemyTurnManager = FindAnyObjectByType<EnemyTurnManager>();
        if (deck == null) deck = FindAnyObjectByType<DeckSystem>();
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
    }

    public void Run(List<ChainAction> actions, Action onFinished)
    {
        if (isRunning || playerAnimation == null) return;
        StartCoroutine(RunRoutine(actions, onFinished));
    }

    private IEnumerator RunRoutine(List<ChainAction> actions, Action onFinished)
    {
        isRunning = true;
        chainDamagePercent = 0f;
        chainPosturePerHit = 0;
        ChainStarted?.Invoke(actions);
        if (delayBeforeChain > 0f) yield return new WaitForSeconds(delayBeforeChain);

        List<int> order = BuildOrder(actions);   // Loop: the actions before it again, right after it
        for (int step = 0; step < order.Count; step++)
        {
            if (IsEnemyDead || IsPlayerDead) break;

            int i = order[step];
            IsLastStep = step == order.Count - 1;
            currentAction = actions[i];
            CurrentActionIndex = i;
            ReadBuffsBefore(actions, i, out chainDamagePercent, out chainPosturePerHit);   // only the buffs before it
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
        IsLastStep = false;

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
        // Compile: camera in with the dash -> name out -> attack -> name back, camera out with the run home.
        bool isCompile = compileIntro && action.IsCompile && !IsEnemyDead;
        float dashTime = stage != null ? stage.PlayerDashDuration : 0.25f;
        if (isCompile) CompileAttackStarting?.Invoke(action, stage != null && stage.IsPlayerForward ? 0.2f : dashTime);
        if (stage != null) yield return stage.MovePlayerForward();
        if (isCompile)
        {
            CompileAttackArrived?.Invoke(action);
            if (compileNameTime > 0f) yield return new WaitForSeconds(compileNameTime);
        }
        yield return HitRoutine(action);
        if (!isCompile) yield break;

        bool goesHome = compileReturnHome && stage != null && !IsEnemyDead && !IsPlayerDead;
        CompileAttackEnded?.Invoke(action, goesHome ? dashTime : 0.35f);
        if (goesHome) yield return stage.MovePlayerHome();
    }

    private IEnumerator HitRoutine(ChainAction action)
    {
        int[] hits = action.Data.HitDamages;
        if (playerAnimation.PlayAction(action.Data.AnimationState)) yield return WaitForAction();

        // Fallback: hits that had no AnimEvent_Hit.
        while (hitsLanded < hits.Length && !IsEnemyDead)
        {
            LandHit(RunUpgrades.ApplyAttack(hits[hitsLanded], chainDamagePercent));
            if (hitsLanded < hits.Length) yield return new WaitForSeconds(fallbackInterval);
        }
    }

    private void HandleActionHitFrame()
    {
        if (currentAction == null || currentAction.Data.CardType != CardType.Attack) return;

        int[] hits = currentAction.Data.HitDamages;
        if (hitsLanded < hits.Length) LandHit(RunUpgrades.ApplyAttack(hits[hitsLanded], chainDamagePercent));   // + ATTACK upgrade + chain %
    }

    private void LandHit(int damage)
    {
        EnemyController enemy = CurrentEnemy;
        if (enemy == null || enemy.EnemyHealth.IsDead) return;

        CardDataSO data = currentAction.Data;
        EnemyShield shield = enemy.EnemyShield;
        if (shield != null && shield.IsUp && !data.BreaksGuard)
        {
            BlockHit(enemy);
            return;
        }

        if (data.BreaksGuard && hitsLanded == 0 && shield != null && shield.IsUp)
        {
            shield.Break();
            GuardBroken?.Invoke();
        }
        enemy.EnemyHealth.TakeDamage(damage);
        if (enemy.EnemyPosture != null) enemy.EnemyPosture.AddFromAttack(damage, chainPosturePerHit);
        hitsLanded++;
        HitLanded?.Invoke(currentAction, damage);

        bool isDead = enemy.EnemyHealth.IsDead;
        if (!isDead && currentAction.IsCompile && hitsLanded >= data.HitDamages.Length) CompileLastHit?.Invoke(currentAction);
        if (data.MomentumPerHit > 0 && momentum != null) momentum.Add(data.MomentumPerHit);

        enemy.EnemyAttackController.PlayHitReaction(isDead);

        if (slowMotion != null)
        {
            bool isFinisher = isDead || (currentAction.IsCompile && hitsLanded >= data.HitDamages.Length);
            slowMotion.PlayImpact(isFinisher ? SlowMotionController.ImpactType.CounterHit : SlowMotionController.ImpactType.ChargedDeflectLight, true);
        }
    }

    // Shield: this one hit deals no damage, no Momentum per hit, and the shield breaks.
    private void BlockHit(EnemyController enemy)
    {
        hitsLanded++;
        EnemyShield shield = enemy.EnemyShield;
        if (shield != null) shield.Block();
        HitBlocked?.Invoke(currentAction);
        enemy.EnemyAttackController.PlayBlock(false);

        if (shield != null) shield.Break();   // one hit only
        if (slowMotion != null) slowMotion.PlayImpact(SlowMotionController.ImpactType.ChargedDeflectLight, true);
    }

    // ---------- Defense / Buff ----------

    private IEnumerator EffectRoutine(ChainAction action)
    {
        if (stage != null) yield return stage.MovePlayerHome();

        EffectCastStarted?.Invoke(action);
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
        else if (isBuff && (data.BuffKind == BuffKind.Sharpen || data.BuffKind == BuffKind.Empower))
        {
            // chain buff: read by every later Attack (ReadBuffsBefore); Empower = old cards, no effect
        }
        else if (isBuff && data.BuffKind == BuffKind.Regen)
        {
            if (data.BuffValue > 0) player.PlayerHealth.Heal(data.BuffValue);
            if (modifiers != null) modifiers.AddRegen(data.RegenPerTurn, data.RegenTurns);
        }
        else
        {
            if (data.CardType == CardType.Defense && data.ShieldAmount > 0 && player.PlayerShield != null)
                player.PlayerShield.Add(data.ShieldAmount);
            if (isBuff && data.BuffKind == BuffKind.Recycle && deck != null) deck.RecycleDiscard();   // Regroup, now
            if (isBuff && data.BuffKind == BuffKind.Loop) ApplyLoopCurse(action);
            if (modifiers != null) modifiers.ApplyCard(data);
        }

        EffectApplied?.Invoke(action);
    }

    public static List<int> BuildOrder(IReadOnlyList<ChainAction> actions)
    {
        List<int> order = new List<int>(actions.Count * 2);
        bool hasLooped = false;
        for (int i = 0; i < actions.Count; i++)
        {
            order.Add(i);
            if (hasLooped || i == 0 || !IsLoop(actions[i].Data)) continue;
            hasLooped = true;
            for (int j = 0; j < i; j++) order.Add(j);
        }
        return order;
    }

    public static bool IsLoop(CardDataSO data) => data != null && data.CardType == CardType.Buff && data.BuffKind == BuffKind.Loop;

    // The price, only when the Loop really replays something (not in slot 1, once per chain).
    private void ApplyLoopCurse(ChainAction action)
    {
        if (CurrentActionIndex <= 0 || action.Cards.Count == 0) return;
        switch (action.Cards[0].Curse)
        {
            case LoopCurse.LoseHealth:
                Health health = player.PlayerHealth;
                float cost = Mathf.Min(Mathf.Round(health.MaxHP * LoopCurses.HealthCost), health.CurrentHP - 1f);   // never kills
                if (cost > 0f) health.TakeDamage(cost);   // straight to the HP, the Shield doesn't take it
                break;
            case LoopCurse.Vulnerable:
                if (modifiers != null) modifiers.AddDamageTaken(LoopCurses.DamageTakenBonus);
                break;
            case LoopCurse.NoMomentum:
                if (modifiers != null) modifiers.BlockMomentum();
                break;
        }
    }

    // Whetstone / Focus / Fury boost only the Attacks placed AFTER them in the chain: the buffs in slots before index.
    // (A Loop replay keeps its card's slot, so it gets the same buffs as the first time.)
    public static void ReadBuffsBefore(IReadOnlyList<ChainAction> actions, int index, out float damagePercent, out int posturePerHit)
    {
        BuffStack damage = new BuffStack(), posture = new BuffStack();
        for (int i = 0; i < index && i < actions.Count; i++)
        {
            ChainAction action = actions[i];
            CardDataSO data = action != null ? action.Data : null;
            if (data == null || data.CardType != CardType.Buff || data.BuffKind != BuffKind.Sharpen) continue;
            damage.Add(data.BuffValue);
            posture.Add(data.PosturePerHit);
        }
        damagePercent = damage.Total / 100f;
        posturePerHit = posture.TotalRounded;
    }

    // ---------- Helpers ----------

    private IEnumerator WaitForAction()
    {
        float giveUpTime = Time.time + actionTimeout;
        yield return null;   // the Animator enters the state on its next update
        while (playerAnimation.IsPlayingAction && Time.time < giveUpTime) yield return null;
    }
}
