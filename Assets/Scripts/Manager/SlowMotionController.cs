using System;
using System.Collections;
using UnityEngine;

// Impact effects for charged deflects — based on the developer's ParryEffectManager.
//   Phase 1  HITSTOP : near-freeze for a few REAL frames + camera shake  → the "KENG!"
//   Phase 2  SLOW-MO : slower time for a while (REAL seconds)              → Heavy only: window to click / tap Counter
//   Phase 3  RECOVER : ease back to 1 with a power curve
//
// Two profiles (tweak in the Inspector):
//   - Heavy charged deflect (PlayerDefense.CounterTriggered)  → full hitstop + slow-mo + recover + strong shake
//   - Light charged deflect (PlayerDefense.ChargedDeflected)  → short hitstop + small shake, no slow-mo
// Tap deflects have no time effect on purpose (they happen often; the button / animation feedback is enough).
//
// Notes:
// - Never sets timeScale to 0 (would freeze Animator, coroutines and WaitForSeconds).
// - All durations use unscaled time.
// - Domain Reload is off: timeScale + camera are restored in OnDisable / OnDestroy.
// - Not a singleton on purpose: it lives on the Manager object, and Destroy(gameObject) on a duplicate would delete the Manager.
public class SlowMotionController : MonoBehaviour
{
    [Serializable]
    private class ImpactProfile
    {
        [Header("Phase 1 - Hitstop")]
        [Range(0.01f, 1f)] public float hitstopTimeScale = 0.05f;
        [Min(0f)] public float hitstopDuration = 0.1f;

        [Header("Phase 2 - Slow motion (0 = skip)")]
        [Range(0.05f, 1f)] public float slowTimeScale = 0.2f;
        [Min(0f)] public float slowDuration = 1.0f;

        [Header("Phase 3 - Recover")]
        [Min(0f)] public float recoverDuration = 0.2f;
        [Min(0.1f)] public float recoverEasePower = 2f;

        [Header("Camera shake")]
        [Min(0f)] public float shakeIntensity = 0.25f;
        [Min(0f)] public float shakeDuration = 0.15f;
    }

    [SerializeField] private ImpactProfile heavyImpact = new ImpactProfile();

    [SerializeField] private ImpactProfile lightChargedImpact = new ImpactProfile
    {
        hitstopTimeScale = 0.1f,
        hitstopDuration = 0.06f,
        slowTimeScale = 1f,
        slowDuration = 0f,
        recoverDuration = 0.08f,
        recoverEasePower = 2f,
        shakeIntensity = 0.1f,
        shakeDuration = 0.1f,
    };

    [SerializeField] private Camera targetCamera;

    private const float NormalTimeScale = 1f;
    private float defaultFixedDeltaTime;

    private PlayerDefense defense;
    private Coroutine slowRoutine;
    private Coroutine shakeRoutine;
    private Vector3 cameraRestPosition;
    private bool isShaking;

    public bool IsSlowMotionActive => slowRoutine != null;

    private void Awake()
    {
        defaultFixedDeltaTime = Time.fixedDeltaTime;
        SetTimeScale(NormalTimeScale);
        if (targetCamera == null) targetCamera = Camera.main;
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
        defense.CounterTriggered += HandleCounterTriggered;
        defense.ChargedDeflected += HandleChargedDeflected;
    }

    private void OnDisable()
    {
        if (defense != null)
        {
            defense.CounterTriggered -= HandleCounterTriggered;
            defense.ChargedDeflected -= HandleChargedDeflected;
        }
        StopSlowMotion();
        StopShake();
    }

    private void OnDestroy()
    {
        SetTimeScale(NormalTimeScale);
    }

    private void HandleCounterTriggered(AttackDataSO attack) => PlayImpact(heavyImpact);

    private void HandleChargedDeflected(AttackDataSO attack)
    {
        // Heavy is handled by CounterTriggered (same frame) — don't play two effects.
        if (attack.AttackType == AttackType.Heavy) return;
        PlayImpact(lightChargedImpact);
    }

    // ---------- Public API (CounterSystem / finishers can reuse) ----------

    public void PlayHeavyImpact() => PlayImpact(heavyImpact);

    // Ends slow motion immediately (e.g. the player pressed Counter).
    public void StopSlowMotion()
    {
        if (slowRoutine != null)
        {
            StopCoroutine(slowRoutine);
            slowRoutine = null;
        }
        SetTimeScale(NormalTimeScale);
    }

    public void Shake(float intensity, float duration)
    {
        if (targetCamera == null) targetCamera = Camera.main;
        if (targetCamera == null || duration <= 0f || intensity <= 0f) return;

        StopShake();
        shakeRoutine = StartCoroutine(ShakeRoutine(intensity, duration));
    }

    // ---------- Internals ----------

    private void PlayImpact(ImpactProfile profile)
    {
        if (slowRoutine != null) StopCoroutine(slowRoutine);
        slowRoutine = StartCoroutine(ImpactRoutine(profile));
        Shake(profile.shakeIntensity, profile.shakeDuration);
    }

    private IEnumerator ImpactRoutine(ImpactProfile p)
    {
        // Phase 1: hitstop
        SetTimeScale(p.hitstopTimeScale);
        if (p.hitstopDuration > 0f) yield return new WaitForSecondsRealtime(p.hitstopDuration);

        // Phase 2: slow motion
        if (p.slowDuration > 0f && !IsMatchOver())
        {
            SetTimeScale(p.slowTimeScale);
            float endTime = Time.unscaledTime + p.slowDuration;
            while (Time.unscaledTime < endTime && !IsMatchOver()) yield return null;
        }

        // Phase 3: recover with a power curve
        if (p.recoverDuration > 0f && !IsMatchOver())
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
        slowRoutine = null;
    }

    private IEnumerator ShakeRoutine(float intensity, float duration)
    {
        Transform cam = targetCamera.transform;
        cameraRestPosition = cam.localPosition;
        isShaking = true;

        float elapsed = 0f;
        while (elapsed < duration)
        {
            float strength = intensity * (1f - elapsed / duration);   // fades out
            Vector3 offset = UnityEngine.Random.insideUnitCircle * strength;
            cam.localPosition = cameraRestPosition + offset;

            elapsed += Time.unscaledDeltaTime;
            yield return null;
        }

        cam.localPosition = cameraRestPosition;
        isShaking = false;
        shakeRoutine = null;
    }

    private void StopShake()
    {
        if (shakeRoutine != null)
        {
            StopCoroutine(shakeRoutine);
            shakeRoutine = null;
        }
        if (isShaking && targetCamera != null) targetCamera.transform.localPosition = cameraRestPosition;
        isShaking = false;
    }

    private static bool IsMatchOver()
    {
        GameStateManager gsm = GameStateManager.Instance;
        return gsm != null && (gsm.CurrentState == GameState.Win || gsm.CurrentState == GameState.Lose);
    }

    private void SetTimeScale(float scale)
    {
        Time.timeScale = scale;
        Time.fixedDeltaTime = defaultFixedDeltaTime * scale;
    }
}
