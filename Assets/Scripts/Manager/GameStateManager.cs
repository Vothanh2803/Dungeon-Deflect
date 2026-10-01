using UnityEngine;

public class GameStateManager : MonoBehaviour
{
    [SerializeField] private EnemyTurnManager enemyTurnManager;
    [SerializeField] private Health enemyHealth;
    [SerializeField] private Health playerHealth;
    private GameState currentState;
    public GameState CurrentState => currentState;

    void OnEnable()
    {
        if (enemyTurnManager != null)
        {
            enemyTurnManager.EnemyTurnFinished += EndEnemyTurn;    
        }

        if (enemyHealth != null)
        {
            enemyHealth.Died += SetWin;
        }

        if (playerHealth != null)
        {
            playerHealth.Died += SetLose;
        }
    }

    void OnDisable()
    {
        if (enemyTurnManager != null)
        {
            enemyTurnManager.EnemyTurnFinished -= EndEnemyTurn;
        }

        if (enemyHealth != null)
        {
            enemyHealth.Died -= SetWin;
        }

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
    }

    private void EnterLoseState()
    {
        Debug.Log("Lose");
    }


}
