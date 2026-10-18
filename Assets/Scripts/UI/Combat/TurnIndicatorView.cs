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

    private GameStateManager gameStateManager;
    private int shownSide = -1;   // -1 = nothing shown yet, 0 = player turn, 1 = enemy turn

    private void Start()
    {
        gameStateManager = GameStateManager.Instance;
        if (gameStateManager == null) return;

        gameStateManager.StateChanged += Apply;
        Apply(gameStateManager.CurrentState);
    }

    private void OnDestroy()
    {
        if (gameStateManager != null) gameStateManager.StateChanged -= Apply;
    }

    private void Apply(GameState state)
    {
        if (skin == null) return;
        bool isEnemyTurn = state == GameState.Enemy;

        playerIcon.sprite = isEnemyTurn ? skin.iconHelmetDim : skin.iconHelmetLit;
        enemyIcon.sprite = isEnemyTurn ? skin.iconSkullRed : skin.iconSkullDim;
        Pop(isEnemyTurn ? enemyIcon.rectTransform : playerIcon.rectTransform, 1.25f);
        Pop(isEnemyTurn ? playerIcon.rectTransform : enemyIcon.rectTransform, 1f);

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
