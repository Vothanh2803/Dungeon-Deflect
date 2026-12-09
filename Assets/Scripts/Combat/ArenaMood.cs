using DG.Tweening;
using UnityEngine;
using UnityEngine.Rendering;

// Light of the arena by state (ART_BIBLE §2): cold stone in the Player turn, dark red in the Enemy turn,
// warm after a victory, almost black after a defeat. Fades sprite overlays placed over the background.
public class ArenaMood : MonoBehaviour
{
    [Tooltip("Red overlay shown during the Enemy turn (bg_enemy_tint).")]
    [SerializeField] private SpriteRenderer enemyTint;
    [Tooltip("Dark edges (bg_vignette): stronger during the Enemy turn.")]
    [SerializeField] private SpriteRenderer vignette;
    [SerializeField, Range(0f, 1f)] private float enemyTintAlpha = 0.6f;
    [SerializeField, Range(0f, 1f)] private float vignetteAlphaPlayer = 0.55f;
    [SerializeField, Range(0f, 1f)] private float vignetteAlphaEnemy = 0.9f;
    [SerializeField, Min(0f)] private float fadeDuration = 0.4f;

    private GameStateManager gameStateManager;
    private float vignetteScale = 1f;   // StageDataSO.VignetteScale of the running stage

    private Camera viewCamera;
    private Vector3 vignetteOffset;     // vignette - camera, at the scene's framing (camera size baseSize)
    private Vector3 vignetteBaseScale;
    private float baseSize;

    public void Setup(SpriteRenderer tint, SpriteRenderer edges)
    {
        enemyTint = tint;
        vignette = edges;
    }

    private void Start()
    {
        StageManager stage = FindAnyObjectByType<StageManager>();
        if (stage != null && stage.StageData != null) vignetteScale = stage.StageData.VignetteScale;

        SetAlpha(enemyTint, 0f, true);
        SetAlpha(vignette, vignetteAlphaPlayer * vignetteScale, true);

        viewCamera = Camera.main;
        if (vignette != null && viewCamera != null && viewCamera.orthographic && viewCamera.orthographicSize > 0f)
        {
            vignetteOffset = vignette.transform.position - viewCamera.transform.position;
            vignetteBaseScale = vignette.transform.localScale;
            baseSize = viewCamera.orthographicSize;
            RenderPipelineManager.beginCameraRendering += FollowCamera;
        }

        gameStateManager = GameStateManager.Instance;
        if (gameStateManager != null) gameStateManager.StateChanged += HandleStateChanged;
    }

    private void OnDestroy()
    {
        RenderPipelineManager.beginCameraRendering -= FollowCamera;
        if (gameStateManager != null) gameStateManager.StateChanged -= HandleStateChanged;
        if (enemyTint != null) enemyTint.DOKill();
        if (vignette != null) vignette.DOKill();
    }

    private void HandleStateChanged(GameState state)
    {
        switch (state)
        {
            case GameState.Enemy:
                SetAlpha(enemyTint, enemyTintAlpha, false, TurnTransition.HudHideDelay, TurnTransition.HudSlideTime);
                SetAlpha(vignette, vignetteAlphaEnemy * vignetteScale, false, TurnTransition.HudHideDelay, TurnTransition.HudSlideTime);
                break;
            case GameState.Lose:
                SetAlpha(enemyTint, enemyTintAlpha * 0.5f, false);
                SetAlpha(vignette, vignetteScale, false);
                break;
            default:
                float back = wasEnemyTurn ? ReturnDelay() : 0f;
                float time = wasEnemyTurn ? TurnTransition.HudSlideTime : -1f;   // with the HUD coming back down
                SetAlpha(enemyTint, 0f, false, back, time);
                SetAlpha(vignette, vignetteAlphaPlayer * vignetteScale, false, back, time);
                break;
        }
        wasEnemyTurn = state == GameState.Enemy;
    }

    private bool wasEnemyTurn;

    private static float ReturnDelay()
    {
        CombatStage stage = FindAnyObjectByType<CombatStage>();
        return stage != null ? stage.EnemyStepDuration : 0f;
    }

    // Right before the camera renders (after Cinemachine and the impulse shake have moved it this frame).
    private void FollowCamera(ScriptableRenderContext context, Camera rendering)
    {
        if (rendering != viewCamera || vignette == null) return;
        float zoom = rendering.orthographicSize / baseSize;
        Transform edges = vignette.transform;
        Vector3 position = rendering.transform.position + vignetteOffset * zoom;
        position.z = edges.position.z;
        edges.position = position;
        Vector3 scale = vignetteBaseScale * zoom;
        Sprite sprite = vignette.sprite;
        if (sprite != null && sprite.bounds.size.x > 0f && sprite.bounds.size.y > 0f)
        {
            // cover the whole view (+2 %), wherever the sprite sits relative to the camera
            float viewHeight = rendering.orthographicSize * 2f;
            float viewWidth = viewHeight * rendering.aspect;
            Vector3 centre = position + Vector3.Scale(sprite.bounds.center, scale);
            Vector3 cam = rendering.transform.position;
            float needX = (viewWidth * 0.5f + Mathf.Abs(centre.x - cam.x)) * 2f * 1.02f;
            float needY = (viewHeight * 0.5f + Mathf.Abs(centre.y - cam.y)) * 2f * 1.02f;
            scale.x = Mathf.Max(Mathf.Abs(scale.x), needX / sprite.bounds.size.x) * Mathf.Sign(scale.x == 0f ? 1f : scale.x);
            scale.y = Mathf.Max(Mathf.Abs(scale.y), needY / sprite.bounds.size.y) * Mathf.Sign(scale.y == 0f ? 1f : scale.y);
        }
        edges.localScale = scale;
        if (enemyTint != null)
        {
            Transform tint = enemyTint.transform;
            tint.position = new Vector3(position.x, position.y, tint.position.z);
            tint.localScale = scale;
        }
    }

    // duration < 0: Fade Duration. The Enemy-turn red in / out uses TurnTransition.HudSlideTime (same speed as the HUD).
    private void SetAlpha(SpriteRenderer target, float alpha, bool instant, float delay = 0f, float duration = -1f)
    {
        if (target == null) return;
        target.DOKill();
        if (instant)
        {
            Color color = target.color;
            color.a = alpha;
            target.color = color;
        }
        else target.DOFade(alpha, duration >= 0f ? duration : fadeDuration).SetDelay(delay).SetLink(target.gameObject);   // scaled, like TurnTransition
    }
}
