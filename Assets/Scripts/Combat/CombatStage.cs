using System.Collections;
using System.Collections.Generic;
using DG.Tweening;
using UnityEngine;

// Where the fighters stand + the short moves of the fight (DOTween, scaled time so slow motion slows them too).
//  - Enemy turn : the enemy steps in to its attack spot; it steps back home when the Player turn starts.
//  - Player turn: ChainExecutor calls MovePlayerForward() before an Attack card and MovePlayerHome()
//                 before a Defense / Buff card and at the end of the chain.
//  - Draw order: the fighter whose turn it is is drawn in front (Enemy turn: the enemy over the player, Player turn:
//    the player over the enemy). All its sprites (body, FX layers, charge bar) are moved up by frontOrderBoost.
// Tune the X positions in the Inspector with the scene running (the gizmos show them).
public class CombatStage : MonoBehaviour
{
    [SerializeField] private PlayerController player;
    [Tooltip("Optional. The current enemy of the EnemyTurnManager when empty.")]
    [SerializeField] private Transform enemy;
    [SerializeField] private EnemyTurnManager enemyTurnManager;

    [Header("Positions (world X)")]
    [SerializeField] private float playerHomeX = -5.4f;
    [Tooltip("Where the player stands to hit the enemy (enemy at home).")]
    [SerializeField] private float playerAttackX = 2.25f;
    [SerializeField] private float enemyHomeX = 5.45f;
    [Tooltip("Where the enemy stands to hit the player (player at home).")]
    [SerializeField] private float enemyAttackX = -1.0f;

    [Header("Moves (scaled seconds)")]
    [SerializeField, Min(0.01f)] private float playerDashDuration = 0.28f;
    [SerializeField, Min(0.01f)] private float enemyStepDuration = 0.45f;

    [Header("Draw order")]
    [Tooltip("Added to the Order in Layer of every sprite of the fighter whose turn it is. Keep it above the gap " +
             "between the two fighters (player 9-11, enemy 5) and the result under the vignette (40).")]
    [SerializeField, Min(0)] private int frontOrderBoost = 20;

    private PlayerAnimationController playerAnimation;
    private SpriteRenderer playerSprite;
    private GameStateManager gameStateManager;
    private Tween playerTween;
    private Tween enemyTween;
    private bool isPlayerForward;
    private readonly Dictionary<SpriteRenderer, int> baseOrders = new Dictionary<SpriteRenderer, int>();

    public bool IsPlayerForward => isPlayerForward;
    public float PlayerDashDuration => playerDashDuration;
    public float EnemyStepDuration => enemyStepDuration;

    private void Start()
    {
        if (player == null) player = FindAnyObjectByType<PlayerController>();
        if (enemyTurnManager == null) enemyTurnManager = FindAnyObjectByType<EnemyTurnManager>();
        if (enemy == null && enemyTurnManager != null && enemyTurnManager.CurrentEnemy != null) enemy = enemyTurnManager.CurrentEnemy.transform;

        if (player != null)
        {
            playerAnimation = player.PlayerAnimationController;
            playerSprite = player.GetComponent<SpriteRenderer>();
            SetX(player.transform, playerHomeX);
        }
        if (enemy != null) SetX(enemy, enemyHomeX);

        gameStateManager = GameStateManager.Instance;
        if (gameStateManager != null)
        {
            gameStateManager.StateChanged += HandleStateChanged;
            SetFrontFighter(gameStateManager.CurrentState == GameState.Enemy);
        }
    }

    private void OnDestroy()
    {
        if (gameStateManager != null) gameStateManager.StateChanged -= HandleStateChanged;
        playerTween?.Kill();
        enemyTween?.Kill();
    }

    private void HandleStateChanged(GameState state)
    {
        if (state == GameState.Enemy || state == GameState.Player) SetFrontFighter(state == GameState.Enemy);
        if (enemy == null) return;
        if (state == GameState.Enemy) MoveEnemy(enemyAttackX + GetAttackOffset(), TurnTransition.EnemyAdvanceDelay);
        else if (state == GameState.Player) MoveEnemy(enemyHomeX);
        // Win / Lose: everyone stays where they are.
    }

    // ---------- Draw order ----------

    private void SetFrontFighter(bool isEnemyInFront)
    {
        if (player != null) SetOrderBoost(player.transform, isEnemyInFront ? 0 : frontOrderBoost);
        if (enemy != null) SetOrderBoost(enemy, isEnemyInFront ? frontOrderBoost : 0);
    }

    // Children are read again every time: the charge bar creates its sprites at runtime.
    private void SetOrderBoost(Transform fighter, int boost)
    {
        foreach (SpriteRenderer sprite in fighter.GetComponentsInChildren<SpriteRenderer>(true))
        {
            if (!baseOrders.TryGetValue(sprite, out int baseOrder))
            {
                baseOrder = sprite.sortingOrder;
                baseOrders.Add(sprite, baseOrder);
            }
            sprite.sortingOrder = baseOrder + boost;
        }
    }

    // StageManager: a new enemy. walkInDistance > 0: it starts that far behind home and walks in (Idle sprite).
    public void SetEnemy(Transform newEnemy, float walkInDistance, float walkInDuration)
    {
        enemyTween?.Kill();
        enemy = newEnemy;
        if (enemy == null) return;
        SetX(enemy, enemyHomeX + walkInDistance);
        if (walkInDistance > 0f && walkInDuration > 0f)
            enemyTween = enemy.DOMoveX(enemyHomeX, walkInDuration).SetEase(Ease.OutQuad).SetLink(enemy.gameObject);
        else SetX(enemy, enemyHomeX);
    }

    public IEnumerator MovePlayerForward()
    {
        if (isPlayerForward || player == null) yield break;
        yield return MovePlayer(playerAttackX, true);
    }

    public IEnumerator MovePlayerHome()
    {
        if (!isPlayerForward || player == null) yield break;
        yield return MovePlayer(playerHomeX, false);
    }

    private IEnumerator MovePlayer(float targetX, bool isForward)
    {
        if (playerAnimation != null) playerAnimation.PlayMove(true);
        if (!isForward && playerSprite != null) playerSprite.flipX = true;   // run back facing the way he goes

        playerTween?.Kill();
        playerTween = player.transform.DOMoveX(targetX, playerDashDuration).SetEase(Ease.OutQuad).SetLink(player.gameObject);
        yield return playerTween.WaitForCompletion();

        if (playerSprite != null) playerSprite.flipX = false;
        isPlayerForward = isForward;
        if (playerAnimation != null) playerAnimation.PlayMove(false);
    }

    // Per enemy (EnemyController.attackOffsetX): bigger bodies / longer weapons stop further away.
    private float GetAttackOffset()
    {
        EnemyController controller = enemy != null ? enemy.GetComponent<EnemyController>() : null;
        return controller != null ? controller.AttackOffsetX : 0f;
    }

    private void MoveEnemy(float targetX, float delay = 0f)
    {
        enemyTween?.Kill();
        enemyTween = enemy.DOMoveX(targetX, enemyStepDuration).SetEase(Ease.InOutQuad).SetDelay(delay).SetLink(enemy.gameObject);
    }

    private static void SetX(Transform target, float x)
    {
        Vector3 position = target.position;
        position.x = x;
        target.position = position;
    }

    private void OnDrawGizmosSelected()
    {
        float y = player != null ? player.transform.position.y : 0f;
        Gizmos.color = Color.cyan;
        Gizmos.DrawLine(new Vector3(playerHomeX, y - 1f), new Vector3(playerHomeX, y + 1f));
        Gizmos.DrawWireSphere(new Vector3(playerAttackX, y), 0.25f);
        Gizmos.color = Color.red;
        Gizmos.DrawLine(new Vector3(enemyHomeX, y - 1f), new Vector3(enemyHomeX, y + 1f));
        Gizmos.DrawWireSphere(new Vector3(enemyAttackX, y), 0.25f);
    }
}
