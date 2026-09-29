using System.Collections;
using UnityEngine;

public class GameStateDebug : MonoBehaviour
{
    [SerializeField] private GameStateManager gameStateManager;

    public void SimulatePlayerAttack()
    {
        if (gameStateManager == null)
        {
            Debug.LogError("GameStateDebug is missing a GameStateManager reference.", this);
            return;
        }

        if (gameStateManager.CurrentState != GameState.Player)
        {
            return;
        }

        gameStateManager.EndPlayerTurn();
        StartCoroutine(ReturnToPlayerTurnAfterDelay());
    }

    private IEnumerator ReturnToPlayerTurnAfterDelay()
    {
        yield return new WaitForSeconds(2f);
        gameStateManager.EndEnemyTurn();
    }
}
