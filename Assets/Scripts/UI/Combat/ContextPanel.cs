using DG.Tweening;
using UnityEngine;

// Context HUD (ART_BIBLE §7): shows / hides a panel by sliding it, depending on the game state.
//   Hand + deck: Player turn while planning. Chain bar: Player turn. Deflect button: Enemy turn. Floor progress: Player turn.
[RequireComponent(typeof(CanvasGroup))]
public class ContextPanel : MonoBehaviour
{
    [SerializeField] private bool showInPlayerTurn = true;
    [Tooltip("Player turn: only while cards can be moved (hidden while the chain runs).")]
    [SerializeField] private bool onlyWhilePlanning;
    [SerializeField] private bool showInEnemyTurn;
    [SerializeField] private bool showAfterMatch;
    [Tooltip("Offset (canvas units) when hidden, e.g. (0,-300) = slides down out of the screen.")]
    [SerializeField] private Vector2 hiddenOffset = new Vector2(0f, -300f);
    [SerializeField, Min(0f)] private float duration = 0.22f;

    private RectTransform rect;
    private CanvasGroup group;
    private Vector2 shownPosition;
    private bool isShown = true;
    private bool isSuppressed;   // hidden on top of the state rule (chain bar while the expanded chain is open)
    private bool isHeld;         // shown on top of the state rule (hand panel while the chain cards play, 22/10)
    private GameStateManager gameStateManager;
    private PlayerTurnController turn;

    public bool IsShown => isShown;

    public void Configure(bool playerTurn, bool planningOnly, bool enemyTurn, bool afterMatch, Vector2 offset)
    {
        showInPlayerTurn = playerTurn;
        onlyWhilePlanning = planningOnly;
        showInEnemyTurn = enemyTurn;
        showAfterMatch = afterMatch;
        hiddenOffset = offset;
    }

    private void Awake()
    {
        rect = (RectTransform)transform;
        group = GetComponent<CanvasGroup>();
        shownPosition = rect.anchoredPosition;
    }

    private void Start()
    {
        gameStateManager = GameStateManager.Instance;
        turn = FindAnyObjectByType<PlayerTurnController>();

        if (gameStateManager != null) gameStateManager.StateChanged += HandleStateChanged;
        if (turn != null)
        {
            turn.PlanningStarted += Refresh;
            turn.PlanningEnded += Refresh;
        }

        SetShown(ShouldShow(), true);
    }

    private void OnDestroy()
    {
        if (gameStateManager != null) gameStateManager.StateChanged -= HandleStateChanged;
        if (turn != null)
        {
            turn.PlanningStarted -= Refresh;
            turn.PlanningEnded -= Refresh;
        }
        rect.DOKill();
        group.DOKill();
    }

    private void HandleStateChanged(GameState state) => Refresh();

    private void Refresh() => SetShown(ShouldShow(), false);

    // Hides the panel whatever the game state says, with a fade only (it stays where it is), until released.
    public void SetSuppressed(bool suppressed)
    {
        if (isSuppressed == suppressed) return;
        isSuppressed = suppressed;
        SetShown(ShouldShow(), false, slide: false);
    }

    // Code-side override of the Inspector rule (scenes built earlier keep their old setting otherwise).
    // Call it in Awake (before this panel's Start), or it applies at the next state change.
    public void SetShowInEnemyTurn(bool show) => showInEnemyTurn = show;

    // Keeps the panel shown whatever the game state says, until released (then it follows the state again).
    public void SetHeld(bool held)
    {
        if (isHeld == held) return;
        isHeld = held;
        SetShown(ShouldShow(), false);
    }

    private bool ShouldShow()
    {
        if (isSuppressed) return false;
        if (isHeld) return true;
        GameState state = gameStateManager != null ? gameStateManager.CurrentState : GameState.Player;
        switch (state)
        {
            case GameState.Player:
                if (!showInPlayerTurn) return false;
                return !onlyWhilePlanning || (turn != null && turn.IsPlanning);
            case GameState.Enemy:
                return showInEnemyTurn;
            default:
                return showAfterMatch;
        }
    }

    private void SetShown(bool shown, bool instant, bool slide = true)
    {
        if (shown == isShown && !instant) return;
        isShown = shown;

        group.blocksRaycasts = shown;
        group.interactable = shown;
        Vector2 target = shown || !slide ? shownPosition : shownPosition + hiddenOffset;

        rect.DOKill();
        group.DOKill();
        if (instant)
        {
            rect.anchoredPosition = target;
            group.alpha = shown ? 1f : 0f;
            return;
        }

        rect.DOAnchorPos(target, duration).SetEase(shown ? Ease.OutCubic : Ease.InCubic).SetUpdate(true).SetLink(gameObject);
        group.DOFade(shown ? 1f : 0f, duration).SetUpdate(true).SetLink(gameObject);
    }
}
