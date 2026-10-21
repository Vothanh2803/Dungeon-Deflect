using DG.Tweening;
using UnityEngine;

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

        gameStateManager = GameStateManager.Instance;
        if (gameStateManager != null) gameStateManager.StateChanged += HandleStateChanged;
    }

    private void OnDestroy()
    {
        if (gameStateManager != null) gameStateManager.StateChanged -= HandleStateChanged;
        if (enemyTint != null) enemyTint.DOKill();
        if (vignette != null) vignette.DOKill();
    }

    private void HandleStateChanged(GameState state)
    {
        switch (state)
        {
            case GameState.Enemy:
                SetAlpha(enemyTint, enemyTintAlpha, false);
                SetAlpha(vignette, vignetteAlphaEnemy * vignetteScale, false);
                break;
            case GameState.Lose:
                SetAlpha(enemyTint, enemyTintAlpha * 0.5f, false);
                SetAlpha(vignette, vignetteScale, false);
                break;
            default:
                SetAlpha(enemyTint, 0f, false);
                SetAlpha(vignette, vignetteAlphaPlayer * vignetteScale, false);
                break;
        }
    }

    private void SetAlpha(SpriteRenderer target, float alpha, bool instant)
    {
        if (target == null) return;
        target.DOKill();
        if (instant)
        {
            Color color = target.color;
            color.a = alpha;
            target.color = color;
        }
        else target.DOFade(alpha, fadeDuration).SetUpdate(true).SetLink(target.gameObject);
    }
}
