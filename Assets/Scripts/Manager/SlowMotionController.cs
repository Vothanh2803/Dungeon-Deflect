using System;
using System.Collections;
using Unity.Cinemachine;
using UnityEngine;
using UnityEngine.Serialization;

// Impact feedback (hitstop + slow motion + camera shake) for every hit / deflect.
//   Phase 1  HITSTOP : near-freeze for a few REAL seconds
//   Phase 2  SLOW-MO : slower time for a while (REAL seconds, 0 = skip)
//   Phase 3  RECOVER : ease back to timeScale 1 with a power curve
//   + Cinemachine Impulse shake (each profile has its own force / duration / shape)
//
// One profile per situation (tweak in the Inspector):
//   Tap Deflect            - Light deflected by a tap
//   Charged Deflect Light  - Light deflected by a charged release
//   Charged Deflect Heavy  - Heavy deflected by a charged release WITHOUT counter
//   Counter                - Heavy deflected by a charged release -> counter chance
//   Hit Light / Hit Heavy  - enemy attack hits the player
//   Counter Hit            - the player's counter thrust lands (CounterAttack hit frame)
//   Kill                   - the blow that kills an enemy (CombatCameraFx: + zoom, white flash, music duck; 22/10)
//
// Counter QTE: the "Counter" slow motion ends as soon as the QTE is resolved (success or fail),
// so the thrust / recovery plays at normal speed and the Counter Hit hitstop stands out.
//
// Rules:
// - Several PlayerDefense events fire in the same frame (Deflected + ChargedDeflected + CounterTriggered).
//   They are collected and resolved ONCE in LateUpdate, so only the most specific effect plays.
// - A running time effect is only replaced by a profile with priority >= its own.
//   A lower-priority impact still shakes the camera, but doesn't touch time.
// - Impacts never set timeScale to 0. The only 0 is SetGameFrozen (developer 22/10: the tutorial result and the
//   upgrade pick freeze the whole game - Animator, scaled DOTween, WaitForSeconds; UI runs on unscaled time).
//   All durations are unscaled.
//
// Scene setup: Main Camera has a CinemachineBrain, a CinemachineCamera with the
// "Cinemachine Impulse Listener" extension. No Impulse Source component is needed.
public class SlowMotionController : MonoBehaviour
{
    public enum ImpactType { TapDeflect, ChargedDeflectLight, ChargedDeflectHeavy, Counter, HitLight, HitHeavy, CounterHit, Kill }

    [Serializable]
    private class ImpactProfile
    {
        [Tooltip("A running time effect is only replaced by a profile with priority >= its own.")]
        public int priority;

        [Header("Phase 1 - Hitstop (0 duration = skip)")]
        [Range(0.01f, 1f)] public float hitstopTimeScale = 0.05f;
        [Min(0f)] public float hitstopDuration = 0.1f;

        [Header("Phase 2 - Slow motion (0 duration = skip)")]
        [Range(0.05f, 1f)] public float slowTimeScale = 0.2f;
        [Min(0f)] public float slowDuration = 1.0f;

        [Header("Phase 3 - Recover")]
        [Min(0f)] public float recoverDuration = 0.2f;
        [Min(0.1f)] public float recoverEasePower = 2f;

        [Header("Camera shake (Cinemachine Impulse, 0 force = none)")]
        [FormerlySerializedAs("shakeIntensity")]
        [Min(0f)] public float shakeForce = 0.25f;
        [Min(0.01f)] public float shakeDuration = 0.15f;
        public CinemachineImpulseDefinition.ImpulseShapes shakeShape = CinemachineImpulseDefinition.ImpulseShapes.Explosion;

        [NonSerialized] public CinemachineImpulseDefinition impulse;
    }

    [SerializeField] private ImpactProfile tapDeflect = new ImpactProfile
    {
        priority = 0,
        hitstopTimeScale = 0.1f, hitstopDuration = 0.04f,
        slowTimeScale = 1f, slowDuration = 0f,
        recoverDuration = 0.05f, recoverEasePower = 2f,
        shakeForce = 0.06f, shakeDuration = 0.1f, shakeShape = CinemachineImpulseDefinition.ImpulseShapes.Recoil,
    };

    [FormerlySerializedAs("lightChargedImpact")]
    [SerializeField] private ImpactProfile chargedDeflectLight = new ImpactProfile
    {
        priority = 2,
        hitstopTimeScale = 0.1f, hitstopDuration = 0.06f,
        slowTimeScale = 1f, slowDuration = 0f,
        recoverDuration = 0.08f, recoverEasePower = 2f,
        shakeForce = 0.1f, shakeDuration = 0.1f, shakeShape = CinemachineImpulseDefinition.ImpulseShapes.Recoil,
    };

    [SerializeField] private ImpactProfile chargedDeflectHeavy = new ImpactProfile
    {
        priority = 4,
        hitstopTimeScale = 0.05f, hitstopDuration = 0.1f,
        slowTimeScale = 0.4f, slowDuration = 0.25f,
        recoverDuration = 0.15f, recoverEasePower = 2f,
        shakeForce = 0.2f, shakeDuration = 0.15f, shakeShape = CinemachineImpulseDefinition.ImpulseShapes.Explosion,
    };

    [FormerlySerializedAs("heavyImpact")]
    [SerializeField] private ImpactProfile counter = new ImpactProfile
    {
        priority = 5,
        hitstopTimeScale = 0.05f, hitstopDuration = 0.1f,
        slowTimeScale = 0.2f, slowDuration = 1.0f,
        recoverDuration = 0.2f, recoverEasePower = 2f,
        shakeForce = 0.25f, shakeDuration = 0.15f, shakeShape = CinemachineImpulseDefinition.ImpulseShapes.Explosion,
    };

    [SerializeField] private ImpactProfile hitLight = new ImpactProfile
    {
        priority = 1,
        hitstopTimeScale = 0.1f, hitstopDuration = 0.05f,
        slowTimeScale = 1f, slowDuration = 0f,
        recoverDuration = 0.05f, recoverEasePower = 2f,
        shakeForce = 0.12f, shakeDuration = 0.12f, shakeShape = CinemachineImpulseDefinition.ImpulseShapes.Bump,
    };

    [SerializeField] private ImpactProfile hitHeavy = new ImpactProfile
    {
        priority = 3,
        hitstopTimeScale = 0.05f, hitstopDuration = 0.1f,
        slowTimeScale = 0.5f, slowDuration = 0.2f,
        recoverDuration = 0.15f, recoverEasePower = 2f,
        shakeForce = 0.3f, shakeDuration = 0.2f, shakeShape = CinemachineImpulseDefinition.ImpulseShapes.Explosion,
    };

    [SerializeField] private ImpactProfile counterHit = new ImpactProfile
    {
        priority = 6,
        hitstopTimeScale = 0.02f, hitstopDuration = 0.12f,
        slowTimeScale = 1f, slowDuration = 0f,
        recoverDuration = 0.1f, recoverEasePower = 2f,
        shakeForce = 0.35f, shakeDuration = 0.2f, shakeShape = CinemachineImpulseDefinition.ImpulseShapes.Explosion,
    };

    [Tooltip("The killing blow / the Counter hit (developer 22/10: longer, the slow motion after the hitstop is the star): " +
             "a short freeze, then a long slow motion that eases back - plays even when the match is over.")]
    [SerializeField] private ImpactProfile kill = new ImpactProfile
    {
        priority = 10,
        hitstopTimeScale = 0.02f, hitstopDuration = 0.18f,
        slowTimeScale = 0.15f, slowDuration = 1.3f,
        recoverDuration = 0.7f, recoverEasePower = 2.5f,
        shakeForce = 0.55f, shakeDuration = 0.3f, shakeShape = CinemachineImpulseDefinition.ImpulseShapes.Explosion,
    };

#if UNITY_EDITOR
    // Setup Everything (22/10): a scene still holding the first Kill numbers gets the longer finisher.
    public bool EditorUpgradeKillProfile()
    {
        if (!Mathf.Approximately(kill.hitstopDuration, 0.25f) || !Mathf.Approximately(kill.slowDuration, 0.5f)) return false;
        kill.hitstopDuration = 0.18f;
        kill.slowTimeScale = 0.15f; kill.slowDuration = 1.3f;
        kill.recoverDuration = 0.7f; kill.recoverEasePower = 2.5f;
        kill.shakeForce = 0.55f; kill.shakeDuration = 0.3f;
        return true;
    }
#endif

    [Header("Counter QTE")]
    [Tooltip("When the Counter QTE is resolved, ease time back to normal over this many real seconds (0 = instant).")]
    [SerializeField, Min(0f)] private float counterResolveRecoverDuration = 0.05f;

    // Rest speed: 1, or the tutorial's teaching speed (SetTeachingScale). Impacts always come back to it.
    private float teachingScale = 1f;
    private float NormalTimeScale => teachingScale;
    private float defaultFixedDeltaTime;

    private PlayerDefense defense;
    private PlayerCounterSystem counterSystem;
    private PlayerAnimationController playerAnimation;
    private Coroutine slowRoutine;
    private int runningPriority = int.MinValue;
    private bool isFrozen;

    // Events collected this frame, resolved in LateUpdate.
    private bool pendingDeflect, pendingCharged, pendingCounter, pendingHit;
    private AttackType pendingAttackType;

    public bool IsSlowMotionActive => slowRoutine != null;
    public bool IsFrozen => isFrozen;

    // Freeze / unfreeze the whole game (timeScale 0). Works without a SlowMotionController in the scene too.
    public static void SetGameFrozen(bool frozen)
    {
        SlowMotionController controller = FindAnyObjectByType<SlowMotionController>();
        if (controller != null) controller.SetFrozen(frozen);
        else Time.timeScale = frozen ? 0f : 1f;
    }

    public void SetFrozen(bool frozen)
    {
        if (isFrozen == frozen) return;
        isFrozen = frozen;
        if (frozen)
        {
            if (slowRoutine != null) StopCoroutine(slowRoutine);
            slowRoutine = null;
            runningPriority = int.MinValue;
        }
        SetTimeScale(NormalTimeScale);   // frozen -> 0, else back to the rest speed
    }

    private void Awake()
    {
        defaultFixedDeltaTime = Time.fixedDeltaTime;
        SetTimeScale(NormalTimeScale);

        foreach (ImpactType type in Enum.GetValues(typeof(ImpactType)))
            BuildImpulse(GetProfile(type));

        // Shake must keep running during hitstop / slow motion.
        CinemachineImpulseManager.Instance.IgnoreTimeScale = true;

        // Counter QTE zoom / kill blow (22/10): Setup Everything adds it; added here when a scene was not set up yet.
        if (FindAnyObjectByType<CombatCameraFx>() == null) gameObject.AddComponent<CombatCameraFx>();
    }

    private void OnValidate()
    {
        if (!Application.isPlaying) return;
        foreach (ImpactType type in Enum.GetValues(typeof(ImpactType)))
            BuildImpulse(GetProfile(type));
    }

    private void OnEnable()
    {
        PlayerController player = FindAnyObjectByType<PlayerController>();
        if (player == null)
        {
            Debug.LogError("SlowMotionController can't find PlayerController", this);
            return;
        }

        defense = player.PlayerDefense;
        defense.Deflected += HandleDeflected;
        defense.ChargedDeflected += HandleChargedDeflected;
        defense.CounterTriggered += HandleCounterTriggered;
        defense.HitTaken += HandleHitTaken;

        counterSystem = player.PlayerCounterSystem;
        playerAnimation = player.PlayerAnimationController;
        if (counterSystem != null)
        {
            counterSystem.CounterExecuted += HandleCounterResolved;
            counterSystem.CounterMissed += HandleCounterResolved;
        }
        if (playerAnimation != null) playerAnimation.CounterHitFrame += HandleCounterHitFrame;
    }

    private void OnDisable()
    {
        if (defense != null)
        {
            defense.Deflected -= HandleDeflected;
            defense.ChargedDeflected -= HandleChargedDeflected;
            defense.CounterTriggered -= HandleCounterTriggered;
            defense.HitTaken -= HandleHitTaken;
        }
        if (counterSystem != null)
        {
            counterSystem.CounterExecuted -= HandleCounterResolved;
            counterSystem.CounterMissed -= HandleCounterResolved;
        }
        if (playerAnimation != null)
        {
            playerAnimation.CounterHitFrame -= HandleCounterHitFrame;
        }
        ClearPending();
        StopSlowMotion();
    }

    private void OnDestroy()
    {
        SetTimeScale(1f);
    }

    // ---------- Event collection ----------

    private void HandleDeflected(AttackDataSO attack) { pendingDeflect = true; pendingAttackType = attack.AttackType; }
    private void HandleChargedDeflected(AttackDataSO attack) { pendingCharged = true; pendingAttackType = attack.AttackType; }
    private void HandleCounterTriggered(AttackDataSO attack) { pendingCounter = true; pendingAttackType = attack.AttackType; }
    private void HandleHitTaken(AttackDataSO attack) { pendingHit = true; pendingAttackType = attack.AttackType; }

    private void LateUpdate()
    {
        if (!pendingDeflect && !pendingCharged && !pendingCounter && !pendingHit) return;

        bool heavy = pendingAttackType == AttackType.Heavy;
        ImpactType type;
        if (pendingHit) type = heavy ? ImpactType.HitHeavy : ImpactType.HitLight;
        else if (pendingCounter) type = ImpactType.Counter;
        else if (pendingCharged) type = heavy ? ImpactType.ChargedDeflectHeavy : ImpactType.ChargedDeflectLight;
        else type = ImpactType.TapDeflect;

        ClearPending();
        PlayImpact(type);
    }

    private void ClearPending()
    {
        pendingDeflect = pendingCharged = pendingCounter = pendingHit = false;
    }

    // ---------- Public API (CounterSystem / finishers can reuse) ----------

    public void PlayImpact(ImpactType type, bool ignoreMatchOver = false)
    {
        ImpactProfile p = GetProfile(type);

        Shake(p);

        if (IsMatchOver() && !ignoreMatchOver) return;
        if (slowRoutine != null && p.priority < runningPriority) return;   // don't cut a stronger effect

        if (isFrozen) return;
        if (slowRoutine != null) StopCoroutine(slowRoutine);
        runningPriority = p.priority;
        slowRoutine = StartCoroutine(ImpactRoutine(p, ignoreMatchOver));
    }

    // Ends hitstop / slow motion immediately (e.g. the counter QTE resolved).
    // QTE resolved (success or fail): the Counter slow motion is over.
    private void HandleCounterResolved() => EndSlowMotion(counterResolveRecoverDuration);

    // Animation Event on the CounterAttack hit frame.
    // The killing counter must still freeze: ignore "match over" here (the enemy may die on this exact frame).
    private void HandleCounterHitFrame() => PlayImpact(ImpactType.CounterHit, ignoreMatchOver: true);

    // Tutorial: the game runs slower (never 0) until ClearTeachingScale; hitstops / slow motions still play on top.
    public void SetTeachingScale(float scale)
    {
        teachingScale = Mathf.Clamp(scale, 0.05f, 1f);
        if (slowRoutine == null) SetTimeScale(teachingScale);
    }

    public void ClearTeachingScale(float recoverDuration = 0.15f)
    {
        if (Mathf.Approximately(teachingScale, 1f)) return;
        teachingScale = 1f;
        if (slowRoutine == null) EndSlowMotion(recoverDuration);
    }

    // Ends the running time effect, easing back to timeScale 1 over recoverDuration REAL seconds.
    public void EndSlowMotion(float recoverDuration)
    {
        if (slowRoutine != null) StopCoroutine(slowRoutine);
        runningPriority = int.MinValue;   // any new impact may take over
        slowRoutine = recoverDuration > 0f ? StartCoroutine(RecoverRoutine(recoverDuration)) : null;
        if (slowRoutine == null) SetTimeScale(NormalTimeScale);
    }

    private IEnumerator RecoverRoutine(float duration)
    {
        float start = Time.timeScale;
        float elapsed = 0f;
        while (elapsed < duration)
        {
            elapsed += Time.unscaledDeltaTime;
            SetTimeScale(Mathf.Lerp(start, NormalTimeScale, Mathf.Clamp01(elapsed / duration)));
            yield return null;
        }
        SetTimeScale(NormalTimeScale);
        slowRoutine = null;
    }

    public void StopSlowMotion()
    {
        if (slowRoutine != null)
        {
            StopCoroutine(slowRoutine);
            slowRoutine = null;
        }
        runningPriority = int.MinValue;
        SetTimeScale(NormalTimeScale);
    }

    // ---------- Internals ----------

    private ImpactProfile GetProfile(ImpactType type) => type switch
    {
        ImpactType.TapDeflect => tapDeflect,
        ImpactType.ChargedDeflectLight => chargedDeflectLight,
        ImpactType.ChargedDeflectHeavy => chargedDeflectHeavy,
        ImpactType.Counter => counter,
        ImpactType.HitLight => hitLight,
        ImpactType.CounterHit => counterHit,
        ImpactType.Kill => kill,
        _ => hitHeavy,
    };

    private static void BuildImpulse(ImpactProfile p)
    {
        p.impulse ??= new CinemachineImpulseDefinition();
        p.impulse.ImpulseType = CinemachineImpulseDefinition.ImpulseTypes.Uniform;   // same strength everywhere (2D, no distance falloff)
        p.impulse.ImpulseShape = p.shakeShape == CinemachineImpulseDefinition.ImpulseShapes.Custom
            ? CinemachineImpulseDefinition.ImpulseShapes.Explosion                      // Custom needs a curve -> not supported here
            : p.shakeShape;
        p.impulse.ImpulseDuration = Mathf.Max(0.01f, p.shakeDuration);
    }

    private void Shake(ImpactProfile p)
    {
        if (p.shakeForce <= 0f) return;

        Vector2 dir = UnityEngine.Random.insideUnitCircle.normalized;
        if (dir == Vector2.zero) dir = Vector2.right;
        p.impulse.CreateEvent(transform.position, dir * p.shakeForce);
    }

    private IEnumerator ImpactRoutine(ImpactProfile p, bool ignoreMatchOver = false)
    {
        bool Over() => !ignoreMatchOver && IsMatchOver();

        // Phase 1: hitstop
        if (p.hitstopDuration > 0f)
        {
            SetTimeScale(p.hitstopTimeScale);
            yield return new WaitForSecondsRealtime(p.hitstopDuration);
        }

        // Phase 2: slow motion
        if (p.slowDuration > 0f && !Over())
        {
            SetTimeScale(p.slowTimeScale);
            float endTime = Time.unscaledTime + p.slowDuration;
            while (Time.unscaledTime < endTime && !Over()) yield return null;
        }

        // Phase 3: recover with a power curve
        if (p.recoverDuration > 0f && !Over())
        {
            float start = Time.timeScale;
            float elapsed = 0f;
            while (elapsed < p.recoverDuration)
            {
                elapsed += Time.unscaledDeltaTime;
                float t = Mathf.Pow(Mathf.Clamp01(elapsed / p.recoverDuration), p.recoverEasePower);
                SetTimeScale(Mathf.Lerp(start, NormalTimeScale, t));
                yield return null;
            }
        }

        SetTimeScale(NormalTimeScale);
        runningPriority = int.MinValue;
        slowRoutine = null;
    }

    private static bool IsMatchOver()
    {
        GameStateManager gsm = GameStateManager.Instance;
        return gsm != null && (gsm.CurrentState == GameState.Win || gsm.CurrentState == GameState.Lose);
    }

    private void SetTimeScale(float scale)
    {
        if (isFrozen)
        {
            Time.timeScale = 0f;   // fixedDeltaTime stays (it must be > 0)
            return;
        }
        Time.timeScale = scale;
        Time.fixedDeltaTime = defaultFixedDeltaTime * scale;
    }
}
