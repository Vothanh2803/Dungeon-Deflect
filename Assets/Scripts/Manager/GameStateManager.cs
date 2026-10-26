using System;
using System.Collections;
using UnityEngine;

[RequireComponent(typeof(EnemyTurnManager))]
public class GameStateManager : MonoBehaviour
{
    public static GameStateManager Instance { get; private set; }
    [SerializeField] private EnemyTurnManager enemyTurnManager;
    [SerializeField] private PlayerController playerController;
    [Tooltip("Optional. Found in the scene when empty. With a stage, killing an enemy brings the next one (Win after the last).")]
    [SerializeField] private StageManager stageManager;
    private GameState currentState;
    public GameState CurrentState => currentState;

    // Raised AFTER the new state is entered (Player turn: cards get drawn, Enemy turn: combo starts...).
    // Run before the very first Player turn (UpgradeDirector: CHOOSE AN UPGRADE before the first fight, developer 27/10).
    public Func<IEnumerator> BeforeFirstTurn { get; set; }

    public event Action<GameState> StateChanged;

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
        if (stageManager == null) stageManager = FindAnyObjectByType<StageManager>();
    }

     void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    void OnEnable()
    {
        enemyTurnManager.EnemyTurnFinished += EndEnemyTurn;    
        enemyTurnManager.EnemyDied += HandleEnemyDied;

        if (playerController != null)
        {
            playerController.PlayerHealth.Died += SetLose;
        }
    }

    void OnDisable()
    {
        enemyTurnManager.EnemyTurnFinished -= EndEnemyTurn;
        enemyTurnManager.EnemyDied -= HandleEnemyDied;

        if (playerController != null)
        {
            playerController.PlayerHealth.Died -= SetLose;
        }
    }

    // Waits one frame so every listener has subscribed in its own Start() before the first StateChanged.
    IEnumerator Start()
    {
        yield return null;
        if (BeforeFirstTurn != null) yield return BeforeFirstTurn();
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

    // The enemy died: the stage's next fight (Intermission until it walks in), or Win after the last one.
    private void HandleEnemyDied()
    {
        if (currentState == GameState.Win || currentState == GameState.Lose) return;
        if (stageManager != null && stageManager.TryStartNextEncounter())
        {
            ChangeState(GameState.Intermission);
            return;
        }
        SetWin();
    }

    // StageManager: the next enemy is in place -> a new Player turn (hand, deck, Momentum, HP are kept).
    public void StartNextEncounter()
    {
        if (currentState != GameState.Intermission) return;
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
            case GameState.Intermission:
                enemyTurnManager.StopEnemyTurn();
                break;
            default:
                break;
        }

        // Skip if an Enter... call already moved on to another state (e.g. an enemy with no combo ends its turn at once).
        if (currentState == newState) StateChanged?.Invoke(newState);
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
