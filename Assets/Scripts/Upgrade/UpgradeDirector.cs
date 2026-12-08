using System.Collections;
using System.Collections.Generic;
using UnityEngine;

// Upgrades between fights (claude/UPGRADE_DESIGN.md). On the GameManager of the combat scene (Tools > Project D >
// Setup Everything adds it). A stage run starts with no upgrade (RunUpgrades.Begin); developer 27/10: one pick BEFORE the
// first fight (GameStateManager.BeforeFirstTurn, not in the tutorial stage). After every fight but the last
// one StageManager waits on PickRoutine: CHOOSE AN UPGRADE (3 kinds still below level III, each at its next level) ->
// the pick is applied -> the next enemy walks in. Builds its two views at runtime (no scene objects to keep in sync):
// UpgradePickView on the combat canvas (under the card details / pause / result) and UpgradeHudView above DISCARD.
public class UpgradeDirector : MonoBehaviour
{
    [SerializeField] private UpgradeCatalogSO catalog;
    [SerializeField] private CombatUISkinSO skin;
    [Tooltip("Cards offered after a fight.")]
    [SerializeField, Range(1, 3)] private int choiceCount = 3;
    [Tooltip("x of the chip row in the hand panel (= left of the DISCARD box).")]
    [SerializeField] private float hudX = 56f;
    [Tooltip("One pick before the first fight too (never in the tutorial stage).")]
    [SerializeField] private bool pickBeforeFirstFight = true;

    private StageManager stage;
    private GameStateManager gameState;
    private PlayerController player;
    private UpgradePickView pickView;
    private float baseMaxHP;
    private bool isPicked;
    // Light-only stages (TRAINING I, THE VILLAGE, developer 08/12): no Posture / Counter there, so never offered.
    private static readonly UpgradeKind[] LightOnlyExcluded = { UpgradeKind.Posture, UpgradeKind.Counter };
    private UpgradeKind[] excludedKinds = new UpgradeKind[0];

    private void Awake()
    {
        RunUpgrades.Begin(catalog);   // every run of a stage starts with nothing
    }

    private void Start()
    {
        stage = FindAnyObjectByType<StageManager>();
        player = FindAnyObjectByType<PlayerController>();
        if (catalog == null || skin == null || stage == null || player == null)
        {
            if (catalog == null || skin == null) Debug.LogWarning("UpgradeDirector: no catalog / skin (run Setup Everything).", this);
            enabled = false;
            return;
        }
        baseMaxHP = player.PlayerHealth.MaxHP;
        if (StageProgress.IsLightOnly(stage.StageData)) excludedKinds = LightOnlyExcluded;
        stage.BetweenEncounters = PickRoutine;
        gameState = GameStateManager.Instance;
        if (pickBeforeFirstFight && gameState != null && stage.StageData != null && !stage.StageData.IsTutorial)
            gameState.BeforeFirstTurn = OpeningPickRoutine;
        BuildViews();
    }

    private void OnDestroy()
    {
        if (pickView != null && pickView.IsOpen) SlowMotionController.SetGameFrozen(false);
        if (stage != null && stage.BetweenEncounters == (System.Func<int, IEnumerator>)PickRoutine) stage.BetweenEncounters = null;
        if (gameState != null && gameState.BeforeFirstTurn == (System.Func<IEnumerator>)OpeningPickRoutine) gameState.BeforeFirstTurn = null;
    }

    private void BuildViews()
    {
        HandView hand = FindAnyObjectByType<HandView>(FindObjectsInactive.Include);
        Canvas canvas = hand != null ? hand.GetComponentInParent<Canvas>() : FindAnyObjectByType<Canvas>();
        if (canvas == null) return;
        canvas = canvas.rootCanvas;

        RectTransform pickRect = UIFactory.CreateRect("UpgradePick", canvas.transform);
        CardDetailView details = FindAnyObjectByType<CardDetailView>(FindObjectsInactive.Include);
        if (details != null && details.transform.parent == canvas.transform) pickRect.SetSiblingIndex(details.transform.GetSiblingIndex());
        pickView = pickRect.gameObject.AddComponent<UpgradePickView>();
        pickView.Build(skin, catalog);

        if (hand != null)
        {
            RectTransform hudRect = UIFactory.CreateRect("Upgrades", hand.transform);
            hudRect.gameObject.AddComponent<UpgradeHudView>().Build(skin, catalog, (RectTransform)hand.transform, hudX);
        }
    }

    // GameStateManager, before the first Player turn (the first enemy is already in place).
    private IEnumerator OpeningPickRoutine() => Pick("BEFORE THE FIRST FIGHT");

    // StageManager, after the dead enemy faded out (index = the fight just won).
    private IEnumerator PickRoutine(int defeatedIndex)
    {
        string defeated = stage.CurrentDisplayName;
        yield return Pick(string.IsNullOrEmpty(defeated) ? "" : defeated.ToUpperInvariant() + " DEFEATED");
    }

    private IEnumerator Pick(string subtitle)
    {
        if (pickView == null || player.PlayerHealth.IsDead) yield break;
        List<UpgradeKind> kinds = RunUpgrades.Roll(choiceCount, excludedKinds);
        if (kinds.Count == 0) yield break;

        isPicked = false;
        SlowMotionController.SetGameFrozen(true);   // developer 22/10: the game stands still while picking
        pickView.Show(kinds, subtitle, HandlePicked);
        while (!isPicked) yield return null;
        SlowMotionController.SetGameFrozen(false);
        yield return new WaitForSeconds(0.2f);
    }

    private void HandlePicked(UpgradeKind kind)
    {
        RunUpgrades.Apply(kind);
        if (kind == UpgradeKind.MaxHP)
            player.PlayerHealth.SetMaxHP(Mathf.Round(baseMaxHP * (1f + RunUpgrades.Percent(UpgradeKind.MaxHP))));
        isPicked = true;
    }

#if UNITY_EDITOR
    public void EditorSetup(UpgradeCatalogSO upgradeCatalog, CombatUISkinSO uiSkin)
    {
        catalog = upgradeCatalog;
        skin = uiSkin;
    }
#endif
}
