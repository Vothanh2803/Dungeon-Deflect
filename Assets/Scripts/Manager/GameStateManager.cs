using UnityEngine;

[RequireComponent(typeof(EnemyTurnManager))]
public class GameStateManager : MonoBehaviour
{
    [SerializeField] private EnemyTurnManager enemyTurnManager;
    [SerializeField] private Health playerHealth;
    private GameState currentState;
    public GameState CurrentState => currentState;

    void Awake()
    {
        if (enemyTurnManager == null) enemyTurnManager = GetComponent<EnemyTurnManager>();
    }

    void OnEnable()
    {
        enemyTurnManager.EnemyTurnFinished += EndEnemyTurn;    
        enemyTurnManager.EnemyDied += SetWin;

        if (playerHealth != null)
        {
            playerHealth.Died += SetLose;
        }
    }

    void OnDisable()
    {
        enemyTurnManager.EnemyTurnFinished -= EndEnemyTurn;
        enemyTurnManager.EnemyDied -= SetWin;

        if (playerHealth != null)
        {
            playerHealth.Died -= SetLose;
        }
    }

    void Start()
    {
        ChangeState(GameState.Player);
    }

    public void EndPlayerTurn()
    {
        if (currentState != GameState.Player)
        {
            return;
        }

        ChangeState(GameState.Enemy);
    }

    public void EndEnemyTurn()
    {
        if (currentState != GameState.Enemy)
        {
            return;
        }

        ChangeState(GameState.Player);
    }

    public void SetWin()
    {
        ChangeState(GameState.Win);
    }

    public void SetLose()
    {
        ChangeState(GameState.Lose);
    }

    private void ChangeState(GameState newState)
    {
        if (currentState == GameState.Win || currentState == GameState.Lose)
        {
            return;
        }

        currentState = newState;

        switch (currentState)
        {
            case GameState.Player:
                EnterPlayerTurn();
                break;
            case GameState.Enemy:
                EnterEnemyTurn();
                break;
            case GameState.Win:
                EnterWinState();
                break;
            case GameState.Lose:
                EnterLoseState();
                break;
            default:
                break;
        }
        
    }

    private void EnterPlayerTurn()
    {
        Debug.Log("Player turn");
    }

    private void EnterEnemyTurn()
    {
        Debug.Log("Enemy turn");

        enemyTurnManager.StartEnemyTurn();
    }

    private void EnterWinState()
    {
        Debug.Log("Win");

        enemyTurnManager.StopEnemyTurn();
    }

    private void EnterLoseState()
    {
        Debug.Log("Lose");

        enemyTurnManager.StopEnemyTurn();
    }


}
