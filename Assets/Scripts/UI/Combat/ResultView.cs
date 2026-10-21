using System.Collections;
using DG.Tweening;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

// End of the fight: VICTORY (warm) or YOU DIED (red, souls style) after the death animation, + RESTART / MENU
// (MENU = back to the main menu when it is in the build, else quit). The tutorial shows its own end panel instead.
[RequireComponent(typeof(CanvasGroup))]
public class ResultView : MonoBehaviour
{
    [SerializeField] private CombatUISkinSO skin;
    [SerializeField, Min(0f)] private float showDelay = 1.8f;

    [Header("Parts (Build Default Layout fills these)")]
    [SerializeField] private Image background;
    [SerializeField] private TMP_Text titleText;
    [SerializeField] private TMP_Text subtitleText;
    [SerializeField] private Button restartButton;
    [SerializeField] private Button quitButton;

    private CanvasGroup group;
    private GameStateManager gameStateManager;

    public bool IsSuppressed { get; set; }   // tutorial: its completion panel replaces this screen

    private void Awake()
    {
        group = GetComponent<CanvasGroup>();
        group.alpha = 0f;
        group.blocksRaycasts = false;
        group.interactable = false;
    }

    private void Start()
    {
        restartButton.onClick.AddListener(CombatSceneUtility.Restart);
        quitButton.onClick.AddListener(CombatSceneUtility.BackToMenu);

        gameStateManager = GameStateManager.Instance;
        if (gameStateManager != null) gameStateManager.StateChanged += HandleStateChanged;
    }

    private void OnDestroy()
    {
        if (gameStateManager != null) gameStateManager.StateChanged -= HandleStateChanged;
    }

    private void HandleStateChanged(GameState state)
    {
        if (IsSuppressed) return;
        if (state == GameState.Win || state == GameState.Lose) StartCoroutine(ShowRoutine(state == GameState.Win));
    }

    private IEnumerator ShowRoutine(bool isWin)
    {
        yield return new WaitForSecondsRealtime(showDelay);

        titleText.text = isWin ? "VICTORY" : "YOU DIED";
        titleText.color = isWin ? skin.torchLight : skin.danger;
        // Stage: "Floor 1 cleared." / "<enemy of this fight> still stands."
        StageManager stage = FindAnyObjectByType<StageManager>();
        string enemyName = stage != null && !string.IsNullOrEmpty(stage.CurrentDisplayName) ? stage.CurrentDisplayName : "The Cursed Knight";
        subtitleText.text = isWin ? (stage != null && stage.IsRunning ? $"Floor {stage.StageData.Floor} cleared." : "The Cursed Knight has fallen.")
                                  : $"{enemyName} still stands.";
        background.color = isWin ? new Color(0.12f, 0.08f, 0.02f, 0.75f) : new Color(0f, 0f, 0f, 0.85f);

        group.blocksRaycasts = true;
        group.interactable = true;
        titleText.rectTransform.localScale = Vector3.one * 1.3f;
        DOTween.Sequence().SetUpdate(true).SetLink(gameObject)
            .Append(group.DOFade(1f, 0.6f))
            .Join(titleText.rectTransform.DOScale(1f, 1.2f).SetEase(Ease.OutCubic));
    }

    // ---------- Default layout ----------

    public void BuildDefaultLayout(CombatUISkinSO uiSkin)
    {
        skin = uiSkin;
        UIFactory.DestroyChildren(transform);
        UIFactory.Stretch((RectTransform)transform);

        background = UIFactory.CreateImage("Background", transform, null, new Color(0f, 0f, 0f, 0.85f), true);
        UIFactory.Stretch(background.rectTransform);

        Image band = UIFactory.CreateImage("Band", transform, null, new Color(0f, 0f, 0f, 0.6f));
        UIFactory.Place(band.rectTransform, UIFactory.Center, new Vector2(0f, 80f), new Vector2(4000f, 220f));

        titleText = UIFactory.CreateText("Title", transform, skin, "YOU DIED", skin.fontHuge * 1.5f, skin.danger);
        UIFactory.Place(titleText.rectTransform, UIFactory.Center, new Vector2(0f, 100f), new Vector2(1400f, 180f));
        titleText.textWrappingMode = TextWrappingModes.NoWrap;

        subtitleText = UIFactory.CreateText("Subtitle", transform, skin, "", skin.fontMedium, skin.textDim);
        UIFactory.Place(subtitleText.rectTransform, UIFactory.Center, new Vector2(0f, 10f), new Vector2(1200f, 60f));

        restartButton = UIFactory.CreateButton("RestartButton", transform, skin, skin.btnTorch, skin.btnTorchPressed, "RESTART", skin.fontMedium, skin.torchLight, out _);
        UIFactory.Place((RectTransform)restartButton.transform, UIFactory.Center, new Vector2(-170f, -160f), new Vector2(300f, 88f));
        quitButton = UIFactory.CreateButton("QuitButton", transform, skin, skin.btnStone, skin.btnStonePressed, "MENU", skin.fontMedium, skin.text, out _);
        UIFactory.Place((RectTransform)quitButton.transform, UIFactory.Center, new Vector2(170f, -160f), new Vector2(300f, 88f));
    }
}
