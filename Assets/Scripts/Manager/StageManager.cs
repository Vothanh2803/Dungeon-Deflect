using System;
using System.Collections;
using DG.Tweening;
using UnityEngine;
using UnityEngine.UI;

// Runs a StageDataSO in one scene, fight after fight:
//   Awake: the enemy placed in the scene is only a stand-in; it is removed and encounter 0 is spawned at its spot.
//   Enemy killed (GameStateManager asks TryStartNextEncounter): state Intermission -> wait for the death animation and
//   the end of the chain -> heal the player healOnClear of max HP -> the dead enemy fades out -> BetweenEncounters
//   (CHOOSE AN UPGRADE, UpgradeDirector) -> the screen fades to black (developer 27/10) -> the next enemy is spawned and
//   the dead one removed while it is dark -> the screen lights up while the next one walks in
//   -> a new Player turn (hand, deck, Momentum and HP are kept). After the last encounter GameStateManager sets Win.
// Views that show the enemy follow EnemyTurnManager.EnemyChanged; the progress bar and the background follow EncounterStarted.
// The stage played is the one picked in the main menu (StageSession.Selected), else Stage Data below (Play in this scene).
// Win -> the stage is saved as cleared (StageProgress: opens the stages locked behind it).
public class StageManager : MonoBehaviour
{
    [SerializeField] private StageDataSO stageData;
    [Tooltip("Optional. Found in the scene when empty.")]
    [SerializeField] private EnemyTurnManager enemyTurnManager;
    [Tooltip("Optional. Found in the scene when empty.")]
    [SerializeField] private CombatStage combatStage;

    [Header("Between fights (scaled seconds)")]
    [SerializeField, Min(0f)] private float afterDeathDelay = 1.6f;
    [SerializeField, Min(0f)] private float fadeOutDuration = 0.4f;
    [Tooltip("The next enemy starts this far behind its home spot (world units) and walks in.")]
    [SerializeField, Min(0f)] private float walkInDistance = 3f;
    [SerializeField, Min(0f)] private float walkInDuration = 0.8f;
    [SerializeField, Min(0f)] private float delayBeforeNextTurn = 0.4f;

    [Header("Between fights: screen fade (real seconds, 0 = off)")]
    [SerializeField, Min(0f)] private float fadeToBlackTime = 0.35f;
    [SerializeField, Min(0f)] private float blackHoldTime = 0.25f;
    [SerializeField, Min(0f)] private float fadeFromBlackTime = 0.45f;

    private int currentIndex = -1;
    private EnemyController currentEnemy;
    private Vector3 spawnPoint;
    private Transform spawnParent;
    private bool isAdvancing;
    private GameStateManager gameState;
    private Image fadeImage;

    public StageDataSO StageData => stageData;
    public int CurrentIndex => currentIndex;
    public StageDataSO.Encounter CurrentEncounter => stageData != null ? stageData.Get(currentIndex) : null;
    public string CurrentDisplayName => CurrentEncounter != null ? CurrentEncounter.DisplayName : null;
    public bool IsRunning => stageData != null && stageData.Count > 0 && currentIndex >= 0;
    public bool HasNextEncounter => IsRunning && currentIndex + 1 < stageData.Count;

    public event Action<int> EncounterStarted;   // index of the encounter whose enemy was just spawned

    // Between two fights, after the dead enemy faded out, before the next one walks in (UpgradeDirector: pick an
    // upgrade). Gets the index of the fight just won.
    public Func<int, IEnumerator> BetweenEncounters { get; set; }

    private void Awake()
    {
        if (GetComponent<StageSkipCheat>() == null) gameObject.AddComponent<StageSkipCheat>();   // 09/12: F8 / F9, tap / hold the progress box
        if (StageSession.Selected != null) stageData = StageSession.Selected;
        if (stageData == null || stageData.Count == 0 || stageData.Get(0).EnemyPrefab == null)
        {
            Debug.LogWarning("StageManager: no Stage Data (or no enemy in encounter 0): the scene enemy is used alone.", this);
            return;
        }
        if (enemyTurnManager == null) enemyTurnManager = FindAnyObjectByType<EnemyTurnManager>();
        if (combatStage == null) combatStage = FindAnyObjectByType<CombatStage>();

        // The stand-in enemy of the scene: keep its spot, remove it (inactive at once so nobody finds it in Start).
        EnemyController standIn = FindAnyObjectByType<EnemyController>();
        spawnPoint = standIn != null ? standIn.transform.position : new Vector3(5.45f, -1.53f, 0f);
        spawnParent = standIn != null ? standIn.transform.parent : null;
        if (standIn != null)
        {
            standIn.gameObject.SetActive(false);
            Destroy(standIn.gameObject);
        }

        Spawn(0, false);
    }

    private void Start()
    {
        gameState = GameStateManager.Instance;
        if (gameState != null) gameState.StateChanged += HandleStateChanged;
    }

    private void OnDestroy()
    {
        if (gameState != null) gameState.StateChanged -= HandleStateChanged;
    }

    private void HandleStateChanged(GameState state)
    {
        if (state == GameState.Win && stageData != null) StageProgress.MarkCleared(stageData.StageId);
    }

    // GameStateManager, when the current enemy died: true = a next fight follows (the state goes to Intermission).
    public bool TryStartNextEncounter()
    {
        if (!HasNextEncounter || isAdvancing) return false;
        StartCoroutine(NextEncounterRoutine());
        return true;
    }

    private IEnumerator NextEncounterRoutine()
    {
        isAdvancing = true;
        if (afterDeathDelay > 0f) yield return new WaitForSeconds(afterDeathDelay);

        ChainExecutor executor = FindAnyObjectByType<ChainExecutor>();
        while (executor != null && executor.IsRunning) yield return null;   // the player walks home first
        if (IsMatchOver()) yield break;

        PlayerController player = FindAnyObjectByType<PlayerController>();
        if (player != null && !player.PlayerHealth.IsDead)
            player.PlayerHealth.Heal(Mathf.Round(player.PlayerHealth.MaxHP * stageData.HealOnClear));

        EnemyController dead = currentEnemy;
        if (dead != null && fadeOutDuration > 0f)
        {
            foreach (SpriteRenderer sprite in dead.GetComponentsInChildren<SpriteRenderer>())
                sprite.DOFade(0f, fadeOutDuration).SetLink(sprite.gameObject);
            yield return new WaitForSeconds(fadeOutDuration);
        }

        if (BetweenEncounters != null) yield return BetweenEncounters(currentIndex);
        if (IsMatchOver()) yield break;

        bool isFading = fadeToBlackTime + fadeFromBlackTime > 0f;
        if (isFading) yield return FadeTo(1f, fadeToBlackTime);
        Spawn(currentIndex + 1, true);
        if (dead != null) Destroy(dead.gameObject);
        if (isFading)
        {
            if (blackHoldTime > 0f) yield return new WaitForSecondsRealtime(blackHoldTime);
            yield return FadeTo(0f, fadeFromBlackTime);   // the next enemy is already walking in
        }

        float wait = walkInDuration + delayBeforeNextTurn;
        if (wait > 0f) yield return new WaitForSeconds(wait);
        isAdvancing = false;
        if (!IsMatchOver() && GameStateManager.Instance != null) GameStateManager.Instance.StartNextEncounter();
    }

    private void Spawn(int index, bool walkIn)
    {
        StageDataSO.Encounter encounter = stageData.Get(index);
        currentIndex = index;
        currentEnemy = Instantiate(encounter.EnemyPrefab, spawnPoint, Quaternion.identity, spawnParent);
        currentEnemy.name = encounter.EnemyPrefab.name;   // EnemyAttackController builds its state names from it
        if (encounter.MaxHPOverride > 0f) currentEnemy.EnemyHealth.ResetMaxHP(encounter.MaxHPOverride);
        if (combatStage != null) combatStage.SetEnemy(currentEnemy.transform, walkIn ? walkInDistance : 0f, walkInDuration);
        EncounterStarted?.Invoke(index);
    }

    // Black full-screen image above every canvas (sorting order 9990, under SceneTransition's 9999). Blocks clicks while
    // it is not clear. Made at runtime: no scene object to keep in sync.
    private IEnumerator FadeTo(float alpha, float time)
    {
        if (fadeImage == null)
        {
            GameObject root = new GameObject("StageFade", typeof(RectTransform), typeof(Canvas), typeof(GraphicRaycaster));
            root.transform.SetParent(transform, false);
            Canvas canvas = root.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 9990;
            fadeImage = UIFactory.CreateImage("Black", root.transform, null, new Color(0f, 0f, 0f, 0f));
            UIFactory.Stretch(fadeImage.rectTransform);
        }
        fadeImage.raycastTarget = true;
        fadeImage.DOKill();
        if (time > 0f) yield return fadeImage.DOFade(alpha, time).SetEase(Ease.InOutQuad).SetUpdate(true).SetLink(fadeImage.gameObject).WaitForCompletion();
        fadeImage.color = new Color(0f, 0f, 0f, alpha);
        fadeImage.raycastTarget = alpha > 0f;
    }

    private static bool IsMatchOver()
    {
        GameStateManager state = GameStateManager.Instance;
        return state != null && (state.CurrentState == GameState.Win || state.CurrentState == GameState.Lose);
    }
}
