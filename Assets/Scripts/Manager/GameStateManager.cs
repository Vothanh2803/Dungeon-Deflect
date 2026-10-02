using UnityEngine;

[RequireComponent(typeof(EnemyTurnManager))]
public class GameStateManager : MonoBehaviour
{
    public static GameStateManager Instance { get; private set; }
    [SerializeField] private EnemyTurnManager enemyTurnManager;
    [SerializeField] private PlayerController playerController;
    private GameState currentState;
    public GameState CurrentState => currentState;

    void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Debug.LogError($"Duplicate GameStateManager on '{gameObject.name}', destroying this one.", this);
            Destroy(this);
            return;  
        }

        Instance = this;

        if (enemyTurnManager == null) enemyTurnManager = GetComponent<EnemyTurnManager>();
        
        if (playerController == null) playerController = FindAnyObjectByType<PlayerController>();
        if (playerController == null) Debug.LogError("GameStateManager can't find PlayerController", this);
    }

     void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    void OnEnable()
    {
        enemyTurnManager.EnemyTurnFinished += EndEnemyTurn;    
        enemyTurnManager.EnemyDied += SetWin;

        if (playerController != null)
        {
            playerController.PlayerHealth.Died += SetLose;
        }
    }

    void OnDisable()
    {
        enemyTurnManager.EnemyTurnFinished -= EndEnemyTurn;
        enemyTurnManager.EnemyDied -= SetWin;

        if (playerController != null)
        {
            playerController.PlayerHealth.Died -= SetLose;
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
