using System;
using UnityEngine;

public class EnemyTurnManager : MonoBehaviour
{
    private EnemyController currentEnemy;
    private EnemyAttackController attackController;
    private Health health;

    [Tooltip("Optional. Found in the scene when empty.")]
    [SerializeField] private PlayerController playerController;
    private PlayerCounterSystem counterSystem;
    private PlayerAnimationController playerAnimation;
    private bool isCounterHitPending;   // QTE succeeded, waiting for the CounterAttack hit frame

    public EnemyController CurrentEnemy => currentEnemy;

    public event Action<ComboStep> EnemyAttackStarted;   // attack animation started, the hit comes AttackData.HitTime later
    public event Action<ComboStep> EnemyAttackHit;
    public event Action EnemyTurnFinished;
    public event Action EnemyDied;
    public event Action<EnemyController> EnemyChanged;   // a new enemy signed in (stage: the next fight)
    public event Action<int> EnemyComboStarted;          // a combo starts (its number of hits)
    public event Action<ComboDataSO> EnemyComboPlanned;  // Player turn start: the combo of the next Enemy turn (intent)

    private GameStateManager gameState;

    private void Start()
    {
        gameState = GameStateManager.Instance;
        if (gameState != null) gameState.StateChanged += HandleStateChanged;
    }

    private void OnDestroy()
    {
        if (gameState != null) gameState.StateChanged -= HandleStateChanged;
    }

    private void HandleStateChanged(GameState state)
    {
        if (state != GameState.Player || attackController == null || health == null || health.IsDead) return;
        EnemyComboPlanned?.Invoke(attackController.PlanNextCombo());
    }

    public void AnnouncePlan()
    {
        if (gameState == null || gameState.CurrentState != GameState.Player || attackController == null) return;
        if (health == null || health.IsDead) return;
        EnemyComboPlanned?.Invoke(attackController.PlannedCombo);
    }

    public void SignIn(EnemyController newEnemy)
    {
        if (newEnemy == currentEnemy) return;

        UnsignEvent();

        currentEnemy = newEnemy;
        attackController = currentEnemy.EnemyAttackController;
        health = currentEnemy.EnemyHealth;

        attackController.EnemyComboFinished += HandleComboFinished;
        attackController.AttackHit += HandleAttackHit;
        attackController.AttackStarted += HandleAttackStarted;
        attackController.ComboStarted += HandleComboStarted;
        health.Died += HandleEnemyDied;
        EnemyChanged?.Invoke(currentEnemy);
    }

    void UnsignEvent()
    {
        if (attackController != null)
        {
            attackController.EnemyComboFinished -= HandleComboFinished;
            attackController.AttackHit -= HandleAttackHit; 
            attackController.AttackStarted -= HandleAttackStarted;
            attackController.ComboStarted -= HandleComboStarted;
        }  

        if (health != null) health.Died -= HandleEnemyDied;
    }

    void OnEnable()
    {
        if (playerController == null) playerController = FindAnyObjectByType<PlayerController>();
        if (playerController == null)
        {
            Debug.LogError("EnemyTurnManager can't find PlayerController", this);
            return;
        }

        counterSystem = playerController.PlayerCounterSystem;
        playerAnimation = playerController.PlayerAnimationController;

        if (counterSystem != null)
        {
            counterSystem.CounterStarted += HandleCounterStarted;
            counterSystem.CounterExecuted += HandleCounterExecuted;
            counterSystem.CounterMissed += HandleCounterMissed;
        }
        if (playerAnimation != null) playerAnimation.CounterHitFrame += HandleCounterHitFrame;
    }

    void OnDisable()
    {
        UnsignEvent();

        if (counterSystem != null)
        {
            counterSystem.CounterStarted -= HandleCounterStarted;
            counterSystem.CounterExecuted -= HandleCounterExecuted;
            counterSystem.CounterMissed -= HandleCounterMissed;
        }
        if (playerAnimation != null) playerAnimation.CounterHitFrame -= HandleCounterHitFrame;
    }

    // ---------- Counter QTE ----------

    private void HandleCounterStarted(float approachDuration, float successWindow)
    {
        isCounterHitPending = false;
        if (attackController != null) attackController.HoldForCounter();
    }

    private void HandleCounterMissed()
    {
        isCounterHitPending = false;
        if (attackController != null) attackController.ResumeAfterCounterMissed();
    }

    private void HandleCounterExecuted()
    {
        isCounterHitPending = true;
        if (attackController != null) attackController.EndComboByCounter();
    }

    // Animation Event on the player's CounterAttack clip (hit frame).
    private void HandleCounterHitFrame()
    {
        if (!isCounterHitPending || health == null || health.IsDead) return;
        isCounterHitPending = false;

        // Shield up (Gate Warden): the Counter is blocked and breaks it (its Momentum is already gained).
        EnemyShield shield = currentEnemy.EnemyShield;
        if (shield != null && shield.IsUp)
        {
            shield.Block();
            shield.Break();
            attackController.PlayBlock(true);
            return;
        }

        health.TakeDamage(counterSystem.GetCounterDamage(health.MaxHP));
        attackController.PlayHurt(health.IsDead);
    }

    public void StartEnemyTurn()
    {
        if (attackController == null) {
            Debug.LogError("EnemyTurnManager can't find attackController", this);
            return;
        }

        if (startTurnRoutine != null) StopCoroutine(startTurnRoutine);
        startTurnRoutine = StartCoroutine(StartComboLater());
    }

    private Coroutine startTurnRoutine;

    private System.Collections.IEnumerator StartComboLater()
    {
        yield return new WaitForSeconds(TurnTransition.EnemyAdvanceDelay);
        startTurnRoutine = null;
        if (attackController != null) attackController.PlayRandomCombo();
    }

    public void StopEnemyTurn()
    {
        if (startTurnRoutine != null)   // stopped before the combo even started (win / lose / next fight)
        {
            StopCoroutine(startTurnRoutine);
            startTurnRoutine = null;
        }
        if (attackController != null) attackController.StopCombo();
    }

    private void HandleAttackStarted(ComboStep step) => EnemyAttackStarted?.Invoke(step);
    private void HandleComboStarted(int hits) => EnemyComboStarted?.Invoke(hits);

    private void HandleAttackHit(ComboStep step)
    {
        AttackDataSO attackData = step.AttackData;
        Debug.Log($"Enemy Attack hit: {attackData.AttackType} | Damage: {attackData.Damage} | CanCounter: {step.CanCounter}");
        EnemyAttackHit?.Invoke(step);
    }

    private void HandleComboFinished()
    {
        Debug.Log("Enemy combo finished");
        EnemyTurnFinished?.Invoke();
    }

    private void HandleEnemyDied()
    {
        EnemyDied?.Invoke();
    }
}
