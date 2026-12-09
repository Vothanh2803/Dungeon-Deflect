using DG.Tweening;
using UnityEngine;
using UnityEngine.UI;

// Whose turn: helmet (player) <-> skull (enemy). The side that acts is lit and slightly bigger. Icons only, no text.
// The swap arrows spin once when the turn changes side, always from and back to level (0 deg).
public class TurnIndicatorView : MonoBehaviour
{
    [SerializeField] private CombatUISkinSO skin;
    [SerializeField] private Image playerIcon;
    [SerializeField] private Image enemyIcon;
    [SerializeField] private Image swapIcon;

    [Header("Enemy turn: HUD cluster out of the screen")]
    [Tooltip("Canvas units the cluster (stage progress + these arrows) rises during the Enemy turn: enough to leave the screen.")]
    [SerializeField, Min(0f)] private float hudHideDistance = 220f;

    private GameStateManager gameStateManager;
    private int shownSide = -1;   // -1 = nothing shown yet, 0 = player turn, 1 = enemy turn
    private readonly System.Collections.Generic.List<RectTransform> cluster = new System.Collections.Generic.List<RectTransform>();
    private readonly System.Collections.Generic.List<float> clusterHomeY = new System.Collections.Generic.List<float>();
    private bool isClusterUp;

    private void Start()
    {
        gameStateManager = GameStateManager.Instance;
        if (gameStateManager == null) return;
        FindCluster();

        gameStateManager.StateChanged += Apply;
        Apply(gameStateManager.CurrentState);
    }

    private void OnDestroy()
    {
        if (gameStateManager != null) gameStateManager.StateChanged -= Apply;
        foreach (RectTransform part in cluster) if (part != null) part.DOKill();
    }

    // The HUD cluster at the top centre: this view and the stage progress box.
    private void FindCluster()
    {
        cluster.Clear();
        clusterHomeY.Clear();
        AddToCluster((RectTransform)transform);
        StageProgressView progress = FindAnyObjectByType<StageProgressView>();
        if (progress != null) AddToCluster((RectTransform)progress.transform);
    }

    private void AddToCluster(RectTransform part)
    {
        cluster.Add(part);
        clusterHomeY.Add(part.anchoredPosition.y);
    }

    private void SlideCluster(bool up)
    {
        if (up == isClusterUp) return;
        isClusterUp = up;
        float delay = up ? TurnTransition.HudHideDelay : ReturnDelay();
        for (int i = 0; i < cluster.Count; i++)
        {
            RectTransform part = cluster[i];
            if (part == null) continue;
            part.DOKill();
            part.DOAnchorPosY(clusterHomeY[i] + (up ? hudHideDistance : 0f), TurnTransition.HudSlideTime)
                .SetEase(up ? Ease.InBack : Ease.OutBack).SetDelay(delay).SetLink(part.gameObject);
        }
    }

    private static float ReturnDelay()
    {
        CombatStage stage = FindAnyObjectByType<CombatStage>();
        return stage != null ? stage.EnemyStepDuration : 0f;
    }

    private void Apply(GameState state)
    {
        if (skin == null) return;
        bool isEnemyTurn = state == GameState.Enemy;

        playerIcon.sprite = isEnemyTurn ? skin.iconHelmetDim : skin.iconHelmetLit;
        enemyIcon.sprite = isEnemyTurn ? skin.iconSkullRed : skin.iconSkullDim;
        Pop(isEnemyTurn ? enemyIcon.rectTransform : playerIcon.rectTransform, 1.25f);
        Pop(isEnemyTurn ? playerIcon.rectTransform : enemyIcon.rectTransform, 1f);

        SlideCluster(isEnemyTurn);

        int side = isEnemyTurn ? 1 : 0;
        bool isFirst = shownSide < 0;
        if (side == shownSide) return;
        shownSide = side;
        if (!isFirst) SpinSwap();
    }

    // A punch rotation ends where it started: started mid-spin (a second state change within 0.3 s), it would end
    // tilted, and two punches on the same transform add up. So: kill the old one, level the icon, then spin.
    private void SpinSwap()
    {
        if (swapIcon == null) return;
        RectTransform swap = swapIcon.rectTransform;
        swap.DOKill();
        swap.localRotation = Quaternion.identity;
        swap.DOPunchRotation(new Vector3(0f, 0f, 180f), 0.3f, 1, 0f).SetUpdate(true).SetLink(swap.gameObject)
            .OnKill(() => { if (swap != null) swap.localRotation = Quaternion.identity; });
    }

    private void Pop(RectTransform icon, float scale)
    {
        icon.DOKill();
        icon.DOScale(scale, 0.15f).SetEase(Ease.OutBack).SetUpdate(true).SetLink(icon.gameObject);
    }

    public void BuildDefaultLayout(CombatUISkinSO uiSkin)
    {
        skin = uiSkin;
        UIFactory.DestroyChildren(transform);
        ((RectTransform)transform).sizeDelta = new Vector2(200f, 64f);

        Vector2 iconSize = UIFactory.ArtSize(skin, skin.iconHelmetLit, new Vector2(12, 12));
        playerIcon = UIFactory.CreateImage("Player", transform, skin.iconHelmetLit);
        UIFactory.Place(playerIcon.rectTransform, UIFactory.Center, new Vector2(-64f, 0f), iconSize);
        swapIcon = UIFactory.CreateImage("Swap", transform, skin.iconSwap, skin.textDim);
        UIFactory.Place(swapIcon.rectTransform, UIFactory.Center, Vector2.zero, UIFactory.ArtSize(skin, skin.iconSwap, new Vector2(12, 12)));
        enemyIcon = UIFactory.CreateImage("Enemy", transform, skin.iconSkullDim);
        UIFactory.Place(enemyIcon.rectTransform, UIFactory.Center, new Vector2(64f, 0f), iconSize);
    }
}
