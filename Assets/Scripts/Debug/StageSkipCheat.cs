using UnityEngine;
using UnityEngine.InputSystem;

// Skip cheat (09/12, developer: "làm tool để skip màn chơi nhanh"), for testing:
//   Keyboard: F8 = win this fight (the enemy takes its whole HP: death, CHOOSE AN UPGRADE, the next enemy - the normal
//             flow), F9 = win the whole stage at once (cleared + the win screen / the tutorial's completion panel).
//   Phone:    on the stage progress box at the top centre ("0-1"): 3 quick taps, a pause, then 5 quick taps = win
//             this fight; hold it 5 s = win the stage (09/12: was 3 taps / 1.5 s - too easy to hit by accident).
// Works in the Player and Enemy turns. In a tutorial the Master never dies (MinHP 1): "win this fight" wins the stage.
// Added by StageManager.Awake (no scene change). Console: [Skip] ...
public class StageSkipCheat : MonoBehaviour
{
    private const float TapGap = 0.5f;       // max real seconds between two taps of one group
    private const float PauseMax = 2.5f;     // the pause between the 2 groups: longer than TapGap, at most this
    private const int FirstGroup = 3;
    private const int SecondGroup = 5;
    private const float HoldToSkipStage = 5f;

    private RectTransform progress;
    private Canvas canvas;
    private int taps;                // taps of the running group
    private int previousGroup;       // taps of the group before the pause (0 = none)
    private float lastTapTime = -999f;
    private float pressStart = -1f;
    private bool isHoldDone;

    private void Start()
    {
        StageProgressView view = FindAnyObjectByType<StageProgressView>(FindObjectsInactive.Include);
        progress = view != null ? (RectTransform)view.transform : null;
        canvas = progress != null ? progress.GetComponentInParent<Canvas>() : null;
    }

    private void Update()
    {
        Keyboard keyboard = Keyboard.current;
        if (keyboard != null)
        {
            if (keyboard.f8Key.wasPressedThisFrame) SkipFight();
            if (keyboard.f9Key.wasPressedThisFrame) SkipStage();
        }

        Pointer pointer = Pointer.current;
        if (pointer == null || progress == null || !progress.gameObject.activeInHierarchy) return;
        if (!pointer.press.isPressed)
        {
            pressStart = -1f;
            return;
        }
        bool isOver = IsOver(pointer.position.ReadValue());
        if (pointer.press.wasPressedThisFrame && isOver)
        {
            pressStart = Time.unscaledTime;
            isHoldDone = false;
            float gap = Time.unscaledTime - lastTapTime;
            lastTapTime = Time.unscaledTime;
            if (gap <= TapGap) taps++;
            else
            {
                previousGroup = gap <= PauseMax ? taps : 0;   // a group ended with a pause (or the old one is forgotten)
                taps = 1;
            }
            if (previousGroup == FirstGroup && taps == SecondGroup)
            {
                taps = 0;
                previousGroup = 0;
                SkipFight();
            }
        }
        if (pressStart >= 0f && !isHoldDone && isOver && Time.unscaledTime - pressStart >= HoldToSkipStage)
        {
            isHoldDone = true;
            taps = 0;
            previousGroup = 0;
            SkipStage();
        }
    }

    private bool IsOver(Vector2 screen)
    {
        Camera uiCamera = canvas != null && canvas.renderMode != RenderMode.ScreenSpaceOverlay ? canvas.worldCamera : null;
        return RectTransformUtility.RectangleContainsScreenPoint(progress, screen, uiCamera);
    }

    private static bool CanSkip(out GameStateManager state)
    {
        state = GameStateManager.Instance;
        return state != null && (state.CurrentState == GameState.Player || state.CurrentState == GameState.Enemy);
    }

    private static void SkipFight()
    {
        if (!CanSkip(out _)) return;
        EnemyTurnManager turns = FindAnyObjectByType<EnemyTurnManager>();
        EnemyController enemy = turns != null ? turns.CurrentEnemy : null;
        if (enemy == null || enemy.EnemyHealth.IsDead) return;
        Health health = enemy.EnemyHealth;
        if (health.MinHP > 0f)   // tutorial: he can't die - the fight is the stage
        {
            SkipStage();
            return;
        }
        Debug.Log($"[Skip] fight won: {enemy.name}");
        health.TakeDamage(health.CurrentHP);
    }

    private static void SkipStage()
    {
        if (!CanSkip(out GameStateManager state)) return;
        Debug.Log("[Skip] stage won");
        state.SetWin();
    }
}
