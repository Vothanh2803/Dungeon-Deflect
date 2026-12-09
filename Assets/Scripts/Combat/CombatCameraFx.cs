using DG.Tweening;
using Unity.Cinemachine;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;

// Camera feel of the fight (developer 22/10). Everything runs on unscaled time (it plays during hitstops, slow motion
// and the frozen screens).
//   Counter QTE:  BREAK -> the camera eases in a little on the two fighters + a PINCUSHION lens distortion (URP Lens
//                 Distortion, negative intensity = the picture pinched in) and STAYS in through the whole Counter
//                 (developer 22/10): QTE missed -> back out; QTE hit -> held until the Counter hit, which plays the
//                 finisher (no zoom out / in in between).
//   Kill blow:    the enemy dies -> SlowMotionController "Kill" (long hitstop, then slow motion, big shake), the camera
//                 punches in on the enemy, a white flash, the music ducks for a moment.
//   Counter hit:  the thrust after a SUCCESSFUL Counter QTE plays the same finisher, even when the enemy survives
//                 (developer 22/10); a Counter that also kills plays it once.
// Drives the CinemachineCamera's lens / position (the brain would override the Camera itself); without Cinemachine it
// drives Camera.main. The lens distortion lives on its own global Volume made at runtime (any scene Volume stays as it
// is). Added next to the SlowMotionController by Setup Everything (it also adds itself there when missing).
// 09/12 (developer: "dời camera ra xa hơn"): the fight's camera size is View Size (the scene's lens stays 5), the same
// on every phone - the camera keeps its HEIGHT, so a wider screen only shows more of the background on the sides. A
// screen so wide that the view would leave the background (21:9) gets a slightly closer view instead.
public class CombatCameraFx : MonoBehaviour
{
    [Header("View (09/12)")]
    [Tooltip("Camera size of the fight (half the view's height, world units): the scene was framed at 5, more = further " +
             "away. 0 = the CinemachineCamera's lens. Capped so the view stays inside the stage background.")]
    [SerializeField, Min(0f)] private float viewSize = 5.4f;
    [Tooltip("World units of background kept outside the view on every side (room for the shakes).")]
    [SerializeField, Min(0f)] private float backgroundMargin = 0.1f;

    [Header("Counter QTE")]
    [Tooltip("Camera size while the QTE is open (0.9 = 10% closer).")]
    [SerializeField, Range(0.5f, 1f)] private float qteZoom = 0.9f;
    [Tooltip("How far the camera moves toward the middle of the two fighters (0 = stays, 1 = centred on them).")]
    [SerializeField, Range(0f, 1f)] private float qteFocus = 0.5f;
    [Tooltip("URP Lens Distortion intensity: NEGATIVE = pincushion (pinched in), positive = barrel (bulging).")]
    [SerializeField, Range(-1f, 1f)] private float qteDistortion = -0.3f;
    [SerializeField, Min(0f)] private float qteInTime = 0.18f;
    [SerializeField, Min(0f)] private float qteOutTime = 0.25f;

    [Header("Compile attack (developer 27/10)")]
    [Tooltip("Camera size while a compile attack plays (0.86 = 14% closer). Softer than the kill blow.")]
    [SerializeField, Range(0.5f, 1f)] private float compileZoom = 0.86f;
    [Tooltip("How far the camera moves toward the enemy.")]
    [SerializeField, Range(0f, 1f)] private float compileFocus = 0.6f;
    [Tooltip("Its last hit: closer still, then back out when the attack ends.")]
    [SerializeField, Range(0.5f, 1f)] private float compileHitZoom = 0.76f;
    [SerializeField, Range(0f, 1f)] private float compileHitFocus = 0.85f;
    [SerializeField, Min(0f)] private float compileHitInTime = 0.08f;

    [Header("Kill blow")]
    [SerializeField, Range(0.5f, 1f)] private float killZoom = 0.78f;
    [Tooltip("During the hold the camera keeps creeping in to killZoom x this (1 = no creep).")]
    [SerializeField, Range(0.8f, 1f)] private float killCreep = 0.93f;
    [Tooltip("How far the camera moves toward the dying enemy.")]
    [SerializeField, Range(0f, 1f)] private float killFocus = 0.45f;
    [Tooltip("Aim this high above the enemy's feet (world units).")]
    [SerializeField] private float killAimHeight = 1.2f;
    [SerializeField, Min(0f)] private float killInTime = 0.12f;
    [Tooltip("Real seconds the camera stays in (the hitstop + slow motion run meanwhile): about the Kill profile's hitstop + slow motion (0.18 + 1.3 s).")]
    [SerializeField, Min(0f)] private float killHoldTime = 1.4f;
    [SerializeField, Min(0f)] private float killOutTime = 0.7f;
    [SerializeField, Range(0f, 1f)] private float flashAlpha = 0.7f;
    [SerializeField, Min(0f)] private float flashTime = 0.25f;
    [Tooltip("Counter hit (developer 27/10: a bit softer than a kill, it was too bright): white at this alpha, held, then fading.")]
    [SerializeField, Range(0f, 1f)] private float counterFlashPeak = 0.45f;
    [SerializeField, Min(0f)] private float counterFlashHoldTime = 0f;
    [SerializeField, Min(0f)] private float counterFlashFadeTime = 0.3f;
    [Tooltip("Music volume during the kill (1 = no duck).")]
    [SerializeField, Range(0f, 1f)] private float musicDuck = 0.3f;
    [SerializeField, Min(0f)] private float musicDuckTime = 2.2f;
    [Tooltip("The Counter hit (after a successful QTE) plays the kill blow too, even when the enemy survives.")]
    [SerializeField] private bool counterHitIsFinisher = true;
    [Tooltip("QTE hit but no Counter hit frame after this many real seconds (missing animation event): zoom back out.")]
    [SerializeField, Min(0.1f)] private float counterHitTimeout = 3f;

    private CinemachineCamera virtualCamera;
    private Camera mainCamera;
    private float baseSize;
    private Vector3 basePosition;
    private float zoom = 1f;
    private Vector2 offset;
    private Tween zoomTween, offsetTween, distortionTween, duckTween;

    private LensDistortion distortion;
    private VolumeProfile profile;
    private GameObject volumeObject;
    private Image flash;

    private PlayerController player;
    private PlayerCounterSystem counterSystem;
    private EnemyTurnManager enemyTurns;
    private SlowMotionController slowMotion;
    private bool isKilling;
    private PlayerAnimationController playerAnimation;
    private float lastFinisherTime = -999f;
    private Tween counterTimeout;
    private ChainExecutor executor;
    private ChainAction compileAction;   // the compile attack the camera is zoomed in on

    private void Start()
    {
        virtualCamera = FindAnyObjectByType<CinemachineCamera>();
        mainCamera = Camera.main;
        if (virtualCamera == null && mainCamera == null)
        {
            enabled = false;
            return;
        }
        baseSize = virtualCamera != null ? virtualCamera.Lens.OrthographicSize : mainCamera.orthographicSize;
        basePosition = virtualCamera != null ? virtualCamera.transform.position : mainCamera.transform.position;
        if (viewSize > 0f) baseSize = viewSize;
        baseSize = FitInsideBackground(baseSize);
        Apply();

        BuildVolume();
        slowMotion = FindAnyObjectByType<SlowMotionController>();
        player = FindAnyObjectByType<PlayerController>();
        counterSystem = player != null ? player.PlayerCounterSystem : null;
        if (counterSystem != null)
        {
            counterSystem.CounterStarted += HandleCounterStarted;
            counterSystem.CounterExecuted += HandleCounterSucceeded;
            counterSystem.CounterMissed += HandleCounterResolved;
        }
        enemyTurns = FindAnyObjectByType<EnemyTurnManager>();
        if (enemyTurns != null) enemyTurns.EnemyDied += HandleEnemyDied;
        playerAnimation = player != null ? player.PlayerAnimationController : null;
        if (playerAnimation != null) playerAnimation.CounterHitFrame += HandleCounterHitFrame;
        executor = FindAnyObjectByType<ChainExecutor>();
        if (executor != null)
        {
            executor.CompileAttackStarting += HandleCompileStarting;
            executor.CompileLastHit += HandleCompileLastHit;
            executor.CompileAttackEnded += HandleCompileEnded;
            executor.ActionFinished += HandleActionFinished;
            executor.ChainFinished += HandleChainFinished;
        }
    }

    private void OnDestroy()
    {
        if (counterSystem != null)
        {
            counterSystem.CounterStarted -= HandleCounterStarted;
            counterSystem.CounterExecuted -= HandleCounterSucceeded;
            counterSystem.CounterMissed -= HandleCounterResolved;
        }
        if (enemyTurns != null) enemyTurns.EnemyDied -= HandleEnemyDied;
        if (playerAnimation != null) playerAnimation.CounterHitFrame -= HandleCounterHitFrame;
        if (executor != null)
        {
            executor.CompileAttackStarting -= HandleCompileStarting;
            executor.CompileLastHit -= HandleCompileLastHit;
            executor.CompileAttackEnded -= HandleCompileEnded;
            executor.ActionFinished -= HandleActionFinished;
            executor.ChainFinished -= HandleChainFinished;
        }
        zoomTween?.Kill();
        offsetTween?.Kill();
        distortionTween?.Kill();
        duckTween?.Kill();
        counterTimeout?.Kill();
        if (AudioManager.Instance != null) AudioManager.Instance.SetMusicDuck(1f);
        if (profile != null) Destroy(profile);
        if (volumeObject != null) Destroy(volumeObject);
    }

    // ---------- Counter QTE ----------

    private void HandleCounterStarted(float approach, float window)
    {
        if (isKilling) return;
        Vector2 middle = Midpoint();
        ZoomTo(qteZoom, (middle - (Vector2)basePosition) * qteFocus, qteInTime, Ease.OutCubic);
        DistortTo(qteDistortion, qteInTime);
    }

    // QTE hit: keep the camera in until the Counter hit frame plays the finisher.
    private void HandleCounterSucceeded()
    {
        if (!counterHitIsFinisher)
        {
            HandleCounterResolved();
            return;
        }
        counterTimeout?.Kill();
        counterTimeout = DOVirtual.DelayedCall(counterHitTimeout, HandleCounterResolved, ignoreTimeScale: true).SetLink(gameObject);
    }

    // QTE missed (or the Counter hit never came): back out.
    private void HandleCounterResolved()
    {
        counterTimeout?.Kill();
        counterTimeout = null;
        DistortTo(0f, qteOutTime);
        if (!isKilling) ZoomTo(1f, Vector2.zero, qteOutTime, Ease.InOutQuad);
    }

    private Vector2 Midpoint()
    {
        EnemyController enemy = enemyTurns != null ? enemyTurns.CurrentEnemy : null;
        Vector2 a = player != null ? (Vector2)player.transform.position : (Vector2)basePosition;
        Vector2 b = enemy != null ? (Vector2)enemy.transform.position : a;
        return (a + b) * 0.5f + Vector2.up * killAimHeight * 0.5f;
    }

    // ---------- Compile attack ----------

    // In toward the enemy during the dash, closer on the last hit, out while the player runs home (same durations as the
    // moves). The kill blow wins over all of it.
    private void HandleCompileStarting(ChainAction action, float dashTime)
    {
        compileAction = action;
        if (!isKilling) ZoomTo(compileZoom, EnemyAimOffset(compileFocus), dashTime, Ease.OutQuad);
    }

    private void HandleCompileEnded(ChainAction action, float backTime)
    {
        if (action == compileAction) EndCompileZoom(backTime);
    }

    private void HandleCompileLastHit(ChainAction action)
    {
        if (action == compileAction && !isKilling)
            ZoomTo(compileHitZoom, EnemyAimOffset(compileHitFocus), compileHitInTime, Ease.OutCubic);
    }

    private void HandleActionFinished(int index, ChainAction action)   // safety: the end event never came
    {
        if (action == compileAction) EndCompileZoom(0.35f);
    }

    private void HandleChainFinished()
    {
        if (compileAction != null) EndCompileZoom(0.35f);
    }

    private void EndCompileZoom(float duration)
    {
        compileAction = null;
        if (!isKilling) ZoomTo(1f, Vector2.zero, duration, Ease.OutQuad);
    }

    private Vector2 EnemyAimOffset(float focus)
    {
        EnemyController enemy = enemyTurns != null ? enemyTurns.CurrentEnemy : null;
        Vector2 aim = enemy != null ? (Vector2)enemy.transform.position + Vector2.up * killAimHeight : (Vector2)basePosition;
        return (aim - (Vector2)basePosition) * focus;
    }

    // ---------- Kill blow ----------

    private void HandleCounterHitFrame()
    {
        if (counterHitIsFinisher) PlayFinisher();
    }

    private void HandleEnemyDied() => PlayFinisher();

    // Kill blow / Counter hit. Played once when both happen on the same hit.
    private void PlayFinisher()
    {
        if (Time.unscaledTime - lastFinisherTime < 0.3f) return;
        lastFinisherTime = Time.unscaledTime;
        bool isCounterHit = counterTimeout != null;   // a QTE hit is waiting for its Counter hit (also when it kills)
        counterTimeout?.Kill();
        counterTimeout = null;
        EnemyController enemy = enemyTurns != null ? enemyTurns.CurrentEnemy : null;
        isKilling = true;
        if (slowMotion != null) slowMotion.PlayImpact(SlowMotionController.ImpactType.Kill, ignoreMatchOver: true);

        Vector2 aim = enemy != null ? (Vector2)enemy.transform.position + Vector2.up * killAimHeight : (Vector2)basePosition;
        Vector2 aimOffset = (aim - (Vector2)basePosition) * killFocus;
        ZoomTo(killZoom, aimOffset, killInTime, Ease.OutCubic);
        DistortTo(0f, killInTime);
        if (killCreep < 1f)   // the slow motion: the camera keeps pushing in, slowly
            DOVirtual.DelayedCall(killInTime, () => { if (isKilling) ZoomTo(killZoom * killCreep, aimOffset, killHoldTime, Ease.OutSine); },
                                  ignoreTimeScale: true).SetLink(gameObject);
        DOVirtual.DelayedCall(killInTime + killHoldTime, () =>
        {
            ZoomTo(1f, Vector2.zero, killOutTime, Ease.InOutQuad);
            isKilling = false;
        }, ignoreTimeScale: true).SetLink(gameObject);

        if (isCounterHit) Flash(counterFlashPeak, counterFlashHoldTime, counterFlashFadeTime);
        else Flash(flashAlpha, 0f, flashTime);
        DuckMusic();
    }

    private void Flash(float alpha, float hold, float fadeTime)
    {
        if (alpha <= 0f) return;
        if (flash == null) BuildFlash();
        if (flash == null) return;
        flash.DOKill();
        flash.transform.SetAsLastSibling();
        flash.color = new Color(1f, 1f, 1f, alpha);
        flash.DOFade(0f, fadeTime).SetDelay(hold).SetEase(Ease.OutQuad).SetUpdate(true).SetLink(flash.gameObject);
    }

    private void DuckMusic()
    {
        AudioManager audio = AudioManager.Instance;
        if (audio == null || musicDuck >= 1f) return;
        duckTween?.Kill();
        float duck = musicDuck;
        audio.SetMusicDuck(duck);
        duckTween = DOTween.To(() => duck, value => { duck = value; if (AudioManager.Instance != null) AudioManager.Instance.SetMusicDuck(value); },
                               1f, musicDuckTime * 0.5f)
            .SetDelay(musicDuckTime * 0.5f).SetUpdate(true).SetLink(gameObject);
    }

    // ---------- Camera ----------

    // The biggest size <= wanted whose view (this screen's aspect) stays inside the stage background, minus the margin.
    private float FitInsideBackground(float wanted)
    {
        StageBackgroundView arena = FindAnyObjectByType<StageBackgroundView>();
        SpriteRenderer background = arena != null ? arena.Background : null;
        Camera view = mainCamera != null ? mainCamera : Camera.main;
        if (background == null || background.sprite == null || view == null || view.aspect <= 0f) return wanted;
        Bounds area = background.bounds;
        float halfWidth = Mathf.Min(basePosition.x - area.min.x, area.max.x - basePosition.x) - backgroundMargin;
        float halfHeight = Mathf.Min(basePosition.y - area.min.y, area.max.y - basePosition.y) - backgroundMargin;
        if (halfWidth <= 0f || halfHeight <= 0f) return wanted;
        return Mathf.Min(wanted, halfHeight, halfWidth / view.aspect);
    }

    private void ZoomTo(float target, Vector2 targetOffset, float duration, Ease ease)
    {
        zoomTween?.Kill();
        offsetTween?.Kill();
        zoomTween = DOTween.To(() => zoom, value => { zoom = value; Apply(); }, target, duration).SetEase(ease).SetUpdate(true).SetLink(gameObject);
        offsetTween = DOTween.To(() => offset, value => { offset = value; Apply(); }, targetOffset, duration).SetEase(ease).SetUpdate(true).SetLink(gameObject);
    }

    private void Apply()
    {
        Vector3 position = basePosition + (Vector3)offset;
        if (virtualCamera != null)
        {
            LensSettings lens = virtualCamera.Lens;
            lens.OrthographicSize = baseSize * zoom;
            virtualCamera.Lens = lens;
            virtualCamera.transform.position = position;
        }
        else
        {
            mainCamera.orthographicSize = baseSize * zoom;
            mainCamera.transform.position = position;
        }
    }

    private void DistortTo(float target, float duration)
    {
        if (distortion == null) return;
        distortionTween?.Kill();
        distortionTween = DOTween.To(() => distortion.intensity.value, value => distortion.intensity.value = value, target, duration)
            .SetEase(Ease.OutCubic).SetUpdate(true).SetLink(gameObject);
    }

    private void BuildVolume()
    {
        volumeObject = new GameObject("CameraFxVolume");
        volumeObject.transform.SetParent(transform, false);
        Volume volume = volumeObject.AddComponent<Volume>();
        volume.isGlobal = true;
        volume.priority = 50f;
        profile = ScriptableObject.CreateInstance<VolumeProfile>();
        distortion = profile.Add<LensDistortion>(true);
        distortion.intensity.Override(0f);
        volume.sharedProfile = profile;

        Camera camera = mainCamera != null ? mainCamera : Camera.main;
        if (camera != null) camera.GetUniversalAdditionalCameraData().renderPostProcessing = true;
    }

    private void BuildFlash()
    {
        HandView hand = FindAnyObjectByType<HandView>(FindObjectsInactive.Include);
        Canvas canvas = hand != null ? hand.GetComponentInParent<Canvas>() : FindAnyObjectByType<Canvas>();
        if (canvas == null) return;
        flash = UIFactory.CreateImage("KillFlash", canvas.rootCanvas.transform, null, new Color(1f, 1f, 1f, 0f));
        UIFactory.Stretch(flash.rectTransform);
    }
}
