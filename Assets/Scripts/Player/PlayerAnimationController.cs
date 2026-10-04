using UnityEngine;

// Plays player animations by listening to deflect / defense / health events.
// Visual only: it never decides whether a deflect succeeds (PlayerDefense does that with Time.time).
[RequireComponent(typeof(Animator))]
public class PlayerAnimationController : MonoBehaviour
{
    // State names must match the Animator states (= clip names).
    private const string IdleState = "Idle";
    private const string DeflectTapState = "DeflectTap";
    private const string ChargeStartState = "ChargeStart";
    private const string ChargeHoldState = "ChargeHold";
    private const string ChargedReleaseState = "ChargeRelease";
    private const string ParrySuccessState = "DeflectSuccess";
    private const string HurtState = "Hurt";
    private const string CounterAttackState = "CounterAttack";
    private const string DeathState = "Death";

    // Higher number = higher priority. A lower-priority animation can't interrupt a higher one.
    private enum Priority { Idle = 0, DeflectTap = 1, Charge = 2, ChargedRelease = 3, Hurt = 4, ParrySuccess = 5, CounterAttack = 6, Death = 7 }

    [SerializeField] private Animator animator;
    [SerializeField] private PlayerController playerController;

    [Tooltip("Hold the deflect button this long before switching from DeflectTap to the charge pose.")]
    [SerializeField, Min(0f)] private float holdAnimDelay = 0.1f;

    private PlayerDeflectInput deflectInput;
    private PlayerDefense defense;
    private Health health;

    private Priority currentPriority = Priority.Idle;
    private string currentState = IdleState;

    private bool isHolding;
    private bool isCharging;
    private float pressTime = -999f;
    private bool isCounterQueued;
    private bool isDead;

    private void Awake()
    {
        if (animator == null) animator = GetComponent<Animator>();
        if (playerController == null) playerController = GetComponent<PlayerController>();
        if (playerController == null)
        {
            Debug.LogError("PlayerAnimationController can't find PlayerController", this);
            return;
        }

        deflectInput = playerController.PlayerDeflectInput;
        defense = playerController.PlayerDefense;
        health = playerController.PlayerHealth;
    }

    private void OnEnable()
    {
        if (deflectInput != null)
        {
            deflectInput.DeflectTapped += HandleDeflectTapped;
            deflectInput.DeflectReleased += HandleDeflectReleased;
            deflectInput.ChargeCanceled += HandleChargeCanceled;
            deflectInput.ChargeReleased += HandleChargeReleased;
        }
        if (defense != null)
        {
            defense.Deflected += HandleDeflected;
            defense.HitTaken += HandleHitTaken;
            defense.CounterTriggered += HandleCounterTriggered;
        }
        if (health != null) health.Died += HandleDied;
    }

    private void OnDisable()
    {
        if (deflectInput != null)
        {
            deflectInput.DeflectTapped -= HandleDeflectTapped;
            deflectInput.DeflectReleased -= HandleDeflectReleased;
            deflectInput.ChargeCanceled -= HandleChargeCanceled;
            deflectInput.ChargeReleased -= HandleChargeReleased;
        }
        if (defense != null)
        {
            defense.Deflected -= HandleDeflected;
            defense.HitTaken -= HandleHitTaken;
            defense.CounterTriggered -= HandleCounterTriggered;
        }
        if (health != null) health.Died -= HandleDied;
    }

    private void Update()
    {
        if (isDead) return;

        // 1. Still holding after the delay -> switch to the charge pose.
        if (isHolding && !isCharging && Time.time - pressTime >= holdAnimDelay)
        {
            if (TryPlay(ChargeStartState, Priority.Charge)) isCharging = true;
        }

        // 2. A one-shot animation finished -> decide what comes next.
        if (currentPriority != Priority.Idle && currentPriority != Priority.Charge && IsCurrentFinished())
        {
            OnOneShotFinished();
        }

        // 3. ChargeStart finished -> loop ChargeHold.
        if (currentState == ChargeStartState && IsCurrentFinished())
        {
            ForcePlay(ChargeHoldState, Priority.Charge);
        }
    }

    // ---------- Event handlers ----------

    private void HandleDeflectTapped(float pressTime, float window)
    {
        this.pressTime = pressTime;
        isHolding = true;
        isCharging = false;
        TryPlay(DeflectTapState, Priority.DeflectTap);
    }

    private void HandleDeflectReleased(float heldTime) => StopHolding();
    private void HandleChargeCanceled() => StopHolding();

    private void HandleChargeReleased(float releaseTime, float window)
    {
        isHolding = false;
        isCharging = false;
        TryPlay(ChargedReleaseState, Priority.ChargedRelease);
    }

    private void HandleDeflected(AttackDataSO attack)
    {
        // Deflected by the charged release: the shield push IS the deflect animation, don't interrupt it.
        if (currentState == ChargedReleaseState && !IsCurrentFinished()) return;

        TryPlay(ParrySuccessState, Priority.ParrySuccess);
    }

    // Fires in the same frame as Deflected: let ParrySuccess finish first, then counter.
    private void HandleCounterTriggered(AttackDataSO attack) => isCounterQueued = true;

    private void HandleHitTaken(AttackDataSO attack) => TryPlay(HurtState, Priority.Hurt);

    private void HandleDied()
    {
        isDead = true;
        isCounterQueued = false;
        isHolding = false;
        isCharging = false;
        ForcePlay(DeathState, Priority.Death);
    }

    // ---------- Helpers ----------

    private void StopHolding()
    {
        isHolding = false;

        // Only leave the charge pose; let one-shots (DeflectTap, Parry, Hurt...) finish on their own.
        if (currentPriority == Priority.Charge)
        {
            isCharging = false;
            ForcePlay(IdleState, Priority.Idle);
        }
        isCharging = false;
    }

    private void OnOneShotFinished()
    {
        if (isCounterQueued && (currentState == ParrySuccessState || currentState == ChargedReleaseState))
        {
            isCounterQueued = false;
            ForcePlay(CounterAttackState, Priority.CounterAttack);
            return;
        }

        // Still holding the button (e.g. got hit or deflected a Light while charging) -> back to the charge loop.
        if (isHolding && isCharging)
        {
            ForcePlay(ChargeHoldState, Priority.Charge);
            return;
        }

        ForcePlay(IdleState, Priority.Idle);
    }

    private bool TryPlay(string state, Priority priority)
    {
        if (isDead) return false;
        if (priority < currentPriority && !IsCurrentFinished()) return false;

        ForcePlay(state, priority);
        return true;
    }

    private void ForcePlay(string state, Priority priority)
    {
        if (!animator.HasState(0, Animator.StringToHash(state)))
        {
            Debug.LogError($"PlayerAnimationController: Animator has no state named '{state}' (layer 0). Check the state name in the Animator window.", this);
            return;
        }

        animator.Play(state, 0, 0f);   // 0f = restart from the first frame, even if already in this state
        currentState = state;
        currentPriority = priority;
    }

    private bool IsCurrentFinished()
    {
        AnimatorStateInfo info = animator.GetCurrentAnimatorStateInfo(0);
        return info.IsName(currentState) && !info.loop && info.normalizedTime >= 1f;
    }
}