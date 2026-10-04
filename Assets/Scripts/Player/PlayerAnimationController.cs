using System;
using UnityEngine;

// Plays player animations by listening to deflect / defense / health events.
// Visual only: it never decides whether a deflect succeeds (PlayerDefense does that with Time.time).
//
// Charge flow:
//   DeflectTap -> (hold) ChargeStart -> ChargeHold (loop) -> release -> ChargeRelease
//     no counter : ChargeRelease -> ChargeReleaseEnd -> Idle
//     counter    : ChargeRelease holds its last frame (counter window)
//                    -> PlayCounterAttack() -> CounterAttack -> Idle
//                    -> CancelCounter()     -> ChargeReleaseEnd -> Idle
[RequireComponent(typeof(Animator))]
public class PlayerAnimationController : MonoBehaviour
{
    // State names must match the Animator states (= clip names).
    private const string IdleState = "Idle";
    private const string DeflectTapState = "DeflectTap";
    private const string ChargeStartState = "ChargeStart";
    private const string ChargeHoldState = "ChargeHold";
    private const string ChargedReleaseState = "ChargeRelease";
    private const string ChargeReleaseEndState = "ChargeReleaseEnd";
    private const string ParrySuccessState = "DeflectSuccess";
    private const string HurtState = "Hurt";
    private const string CounterAttackState = "CounterAttack";
    private const string DeathState = "Death";

    // Higher number = higher priority. A lower-priority animation can't interrupt a higher one.
    // Recovery (ChargeReleaseEnd) is low on purpose: a new deflect or a hit may cut it.
    private enum Priority { Idle = 0, Recovery = 1, DeflectTap = 2, Charge = 3, ChargedRelease = 4, Hurt = 5, ParrySuccess = 6, CounterAttack = 7, Death = 8 }

    [SerializeField] private Animator animator;
    [SerializeField] private PlayerController playerController;

    [Tooltip("Hold the deflect button this long before switching from DeflectTap to the charge pose.")]
    [SerializeField, Min(0f)] private float holdAnimDelay = 0.1f;

    [Header("Counter window (temporary until the counter QTE exists)")]
    [Tooltip("If nothing calls PlayCounterAttack()/CancelCounter(), resolve the counter by itself after the delay below.")]
    [SerializeField] private bool autoResolveCounter = true;
    [Tooltip("Seconds the ChargeRelease last frame is held before auto-resolving.")]
    [SerializeField, Min(0f)] private float counterAutoResolveDelay = 0.3f;
    [Tooltip("Auto-resolve result: true = play CounterAttack, false = play ChargeReleaseEnd (missed).")]
    [SerializeField] private bool autoResolveExecutes = true;

    // Raised when ChargeRelease reaches its last frame with a counter pending (QTE can open here).
    public event Action CounterWindowOpened;
    // Raised from an Animation Event on the CounterAttack HIT frame (F5). Damage/VFX can listen here.
    public event Action CounterHitFrame;

    public bool IsWaitingForCounter => isCounterPending && counterHoldStart >= 0f;

    private PlayerDeflectInput deflectInput;
    private PlayerDefense defense;
    private Health health;

    private Priority currentPriority = Priority.Idle;
    private string currentState = IdleState;

    private bool isHolding;
    private bool isCharging;
    private float pressTime = -999f;
    private bool isDead;

    private bool isCounterPending;       // CounterTriggered received, waiting to be resolved
    private float counterHoldStart = -1f; // Time ChargeRelease reached its last frame (-1 = not holding yet)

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

        // 2. ChargeStart finished -> loop ChargeHold.
        if (currentState == ChargeStartState && IsCurrentFinished())
        {
            ForcePlay(ChargeHoldState, Priority.Charge);
            return;
        }

        // 3. ChargeRelease with a counter pending: hold the last frame until resolved.
        if (currentState == ChargedReleaseState && isCounterPending)
        {
            UpdateCounterWindow();
            return;
        }

        // 4. A one-shot animation finished -> decide what comes next.
        if (currentPriority != Priority.Idle && currentPriority != Priority.Charge && IsCurrentFinished())
        {
            OnOneShotFinished();
        }
    }

    // ---------- Public API (for the future counter QTE / CounterSystem) ----------

    // Counter succeeded: play the thrust. Works while holding the release pose or right after a parry.
    public void PlayCounterAttack()
    {
        if (isDead || !isCounterPending) return;
        ClearCounter();
        ForcePlay(CounterAttackState, Priority.CounterAttack);
    }

    // Counter missed / skipped: recover from the release pose.
    public void CancelCounter()
    {
        if (isDead || !isCounterPending) return;
        ClearCounter();
        if (currentState == ChargedReleaseState) ForcePlay(ChargeReleaseEndState, Priority.Recovery);
    }

    // Animation Event: add it on the CounterAttack clip at the HIT frame (F5 = 0.4167s at 12 FPS).
    public void AnimEvent_CounterHit() => CounterHitFrame?.Invoke();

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
        ClearCounter();
        TryPlay(ChargedReleaseState, Priority.ChargedRelease);
    }

    private void HandleDeflected(AttackDataSO attack)
    {
        // Deflected by the charged release: the shield push IS the deflect animation, don't interrupt it.
        if (currentState == ChargedReleaseState) return;

        TryPlay(ParrySuccessState, Priority.ParrySuccess);
    }

    // Fires in the same frame as Deflected. Resolved when ChargeRelease (or ParrySuccess) ends.
    private void HandleCounterTriggered(AttackDataSO attack)
    {
        isCounterPending = true;
        counterHoldStart = -1f;
    }

    private void HandleHitTaken(AttackDataSO attack) => TryPlay(HurtState, Priority.Hurt);

    private void HandleDied()
    {
        isDead = true;
        isHolding = false;
        isCharging = false;
        ClearCounter();
        ForcePlay(DeathState, Priority.Death);
    }

    // ---------- Helpers ----------

    private void UpdateCounterWindow()
    {
        if (!IsCurrentFinished()) return;   // release still playing

        // First frame on the held pose: open the window.
        if (counterHoldStart < 0f)
        {
            counterHoldStart = Time.time;
            CounterWindowOpened?.Invoke();
            if (!isCounterPending) return;  // a listener already resolved it
        }

        if (autoResolveCounter && Time.time - counterHoldStart >= counterAutoResolveDelay)
        {
            if (autoResolveExecutes) PlayCounterAttack();
            else CancelCounter();
        }
    }

    private void ClearCounter()
    {
        isCounterPending = false;
        counterHoldStart = -1f;
    }

    private void StopHolding()
    {
        isHolding = false;

        // Only leave the charge pose; let one-shots (DeflectTap, Parry, Hurt...) finish on their own.
        if (currentPriority == Priority.Charge) ForcePlay(IdleState, Priority.Idle);
        isCharging = false;
    }

    private void OnOneShotFinished()
    {
        // Counter after a normal parry (no release pose to hold): go straight to the thrust.
        if (isCounterPending && currentState == ParrySuccessState)
        {
            PlayCounterAttack();
            return;
        }

        // Charged release without counter -> recovery clip.
        if (currentState == ChargedReleaseState)
        {
            ForcePlay(ChargeReleaseEndState, Priority.Recovery);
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

        // Anything that interrupts the release pose (Hurt, Death...) drops the pending counter.
        if (state != ChargedReleaseState && state != ParrySuccessState && state != CounterAttackState) ClearCounter();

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
