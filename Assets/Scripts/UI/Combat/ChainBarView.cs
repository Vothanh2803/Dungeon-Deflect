using DG.Tweening;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

// Compact chain (C1 / C3): a strip of 5 chips under the fighters + the sword EXECUTE button.
//   Planning : chips show the cards (compile groups gold, links between linked cards), slots 4-5 locked with their ★ price.
//              Tap the strip -> ChainExpandedView (the sword path) to link compiles and preview the damage.
//   Running  : chips light up one by one (done = dim + check, current = gold and bigger), "2/3" counter.
public class ChainBarView : MonoBehaviour
{
    [SerializeField] private CombatUISkinSO skin;
    [SerializeField] private PlayerTurnController turn;
    [SerializeField] private ChainExpandedView expandedView;

    [Header("Parts (Build Default Layout fills these)")]
    [SerializeField] private Button barButton;
    [SerializeField] private Button executeButton;
    [SerializeField] private TMP_Text titleText;
    [SerializeField] private Image[] chips = new Image[5];
    [SerializeField] private Image[] chipIcons = new Image[5];
    [SerializeField] private TMP_Text[] chipCosts = new TMP_Text[5];
    [SerializeField] private Image[] links = new Image[4];

    private ChainSystem chain;
    private ContextPanel contextPanel;
    private CanvasGroup canvasGroup;
    private ChainExecutor executor;
    private int runningIndex = -1;
    private ChainAction runningAction;

    // Chip of a chain slot (ChainPlaybackView: the cards unfold from here). Null when out of range.
    public RectTransform GetChip(int slot) => slot >= 0 && slot < chips.Length && chips[slot] != null ? chips[slot].rectTransform : null;

    public RectTransform ChipsCenter => chips.Length > 2 && chips[2] != null ? chips[2].rectTransform : (RectTransform)transform;

    private void Start()
    {
        if (turn == null) turn = FindAnyObjectByType<PlayerTurnController>();
        if (turn == null) return;

        chain = turn.Chain;
        executor = turn.Executor;
        chain.ChainChanged += Refresh;
        turn.PlanningStarted += Refresh;
        turn.PlanningEnded += Refresh;
        if (chain.Momentum != null) chain.Momentum.MomentumChanged += HandleMomentumChanged;
        executor.ActionStarted += HandleActionStarted;
        executor.ChainFinished += HandleChainFinished;
        turn.CardChained += HandleCardChained;

        contextPanel = GetComponent<ContextPanel>();
        canvasGroup = GetComponent<CanvasGroup>();
        if (expandedView != null) expandedView.OpenChanged += HandleExpandedOpenChanged;

        barButton.onClick.AddListener(HandleBarClicked);
        executeButton.onClick.AddListener(HandleExecuteClicked);
        Refresh();
    }

    private void OnDestroy()
    {
        if (expandedView != null) expandedView.OpenChanged -= HandleExpandedOpenChanged;
        if (chain != null) chain.ChainChanged -= Refresh;
        if (turn != null)
        {
            turn.PlanningStarted -= Refresh;
            turn.PlanningEnded -= Refresh;
            turn.CardChained -= HandleCardChained;
            if (chain != null && chain.Momentum != null) chain.Momentum.MomentumChanged -= HandleMomentumChanged;
        }
        if (executor != null)
        {
            executor.ActionStarted -= HandleActionStarted;
            executor.ChainFinished -= HandleChainFinished;
        }
    }

    private void HandleMomentumChanged(int value, int delta) => Refresh();

    // The expanded chain (sword path) shows the same cards: the compact bar fades out while it is open.
    private void HandleExpandedOpenChanged(bool isOpen)
    {
        if (contextPanel != null)
        {
            contextPanel.SetSuppressed(isOpen);
            return;
        }
        if (canvasGroup == null) canvasGroup = gameObject.AddComponent<CanvasGroup>();
        canvasGroup.blocksRaycasts = !isOpen;
        canvasGroup.DOKill();
        canvasGroup.DOFade(isOpen ? 0f : 1f, 0.15f).SetUpdate(true).SetLink(gameObject);
    }

    private void HandleBarClicked()
    {
        if (turn.IsPlanning && expandedView != null) expandedView.Open();
    }

    private void HandleExecuteClicked()
    {
        if (expandedView != null) expandedView.Close();
        turn.ExecuteChain();
    }

    private void HandleActionStarted(int index, ChainAction action)
    {
        runningIndex = index;
        runningAction = action;
        Refresh();
        for (int i = action.SlotStart; i < action.SlotStart + action.SlotCount && i < chips.Length; i++)
            chips[i].rectTransform.DOPunchScale(Vector3.one * 0.3f, 0.25f, 6, 0.5f).SetUpdate(true).SetLink(chips[i].gameObject);
    }

    // The card lands in its slot (22/10): the chip sinks and springs back when the flying card arrives.
    private void HandleCardChained(CardInstance card)
    {
        int index = chain.IndexOf(card);
        if (index < 0 || index >= chips.Length || chips[index] == null) return;
        RectTransform chip = chips[index].rectTransform;
        chip.DOKill(true);
        chip.localScale = Vector3.one;
        chip.DOPunchScale(new Vector3(0.22f, -0.22f, 0f), 0.3f, 5, 0.6f).SetDelay(0.2f).SetUpdate(true).SetLink(chip.gameObject);
    }

    private void HandleChainFinished()
    {
        runningIndex = -1;
        runningAction = null;
        Refresh();
    }

    private void Refresh()
    {
        if (chain == null || skin == null) return;

        bool isRunning = runningAction != null;
        int actionCount = isRunning ? chain.BuildActions().Count : 0;
        titleText.text = isRunning ? $"{runningIndex + 1}/{actionCount}" : "CHAIN";
        titleText.color = isRunning ? skin.torchLight : skin.textDim;
        executeButton.interactable = turn.IsPlanning;

        for (int i = 0; i < chips.Length; i++)
        {
            Image chip = chips[i];
            Image icon = chipIcons[i];
            chip.rectTransform.localScale = Vector3.one;
            chip.color = Color.white;
            icon.color = Color.white;
            chipCosts[i].gameObject.SetActive(false);

            if (i < chain.Count)
            {
                CardDataSO data = chain.Cards[i].Data;
                chain.GetGroup(i, out int groupStart, out int groupLength);
                chip.sprite = groupLength > 1 ? skin.chipCompile : skin.GetChip(data);
                icon.sprite = skin.GetTypeIcon(data);
                icon.enabled = icon.sprite != null;

                if (isRunning)
                {
                    bool isDone = i < runningAction.SlotStart;
                    bool isCurrent = i >= runningAction.SlotStart && i < runningAction.SlotStart + runningAction.SlotCount;
                    if (isDone)
                    {
                        chip.color = new Color(1f, 1f, 1f, 0.4f);
                        icon.sprite = skin.iconCheck;
                    }
                    else if (isCurrent) chip.rectTransform.localScale = Vector3.one * 1.2f;
                    else chip.color = new Color(0.7f, 0.7f, 0.75f, 1f);
                }
            }
            else
            {
                bool isLocked = chain.GetSlotCost(i) > 0;
                chip.sprite = isLocked ? skin.chipLock : skin.chipEmpty;
                icon.enabled = false;
                if (isLocked && !isRunning)
                {
                    chipCosts[i].gameObject.SetActive(true);
                    chipCosts[i].text = chain.GetSlotCost(i).ToString();
                    chipCosts[i].color = chain.Momentum != null && chain.Momentum.CanAfford(chain.GetSlotCost(i)) && i == chain.Count
                        ? skin.momentumLight : skin.textDim;
                }
            }
        }

        for (int i = 0; i < links.Length; i++)
        {
            bool isLinked = chain.IsLinked(i);
            links[i].sprite = isLinked ? skin.iconLink : skin.nodeLine;
            // Plain line = the border colour of the card it leads to, a little darker (like the sword path dots).
            links[i].color = isLinked ? skin.momentumLight : (i + 1 < chain.Count ? GetLeadColor(i + 1) : skin.stone);
            links[i].rectTransform.sizeDelta = isLinked ? UIFactory.ArtSize(skin, skin.iconLink, new Vector2(8, 8)) * 0.75f : new Vector2(20f, skin.artScale);
        }
    }

    private Color GetLeadColor(int slotIndex)
    {
        Color.RGBToHSV(skin.GetTypeColor(chain.Cards[slotIndex].Data), out float hue, out float saturation, out float value);
        return Color.HSVToRGB(hue, saturation, value * 0.85f);
    }

    // ---------- Default layout ----------

    public void BuildDefaultLayout(CombatUISkinSO uiSkin, PlayerTurnController turnController, ChainExpandedView expanded)
    {
        skin = uiSkin;
        turn = turnController;
        expandedView = expanded;
        UIFactory.DestroyChildren(transform);

        RectTransform root = (RectTransform)transform;
        root.sizeDelta = new Vector2(760f, 88f);

        Image panel = UIFactory.CreateImage("Panel", transform, skin.panelStone, skin.panelStone != null ? Color.white : new Color(0f, 0f, 0f, 0.6f), true);
        UIFactory.Stretch(panel.rectTransform);
        panel.rectTransform.offsetMax = new Vector2(-110f, 0f);
        barButton = panel.gameObject.AddComponent<Button>();
        barButton.transition = Selectable.Transition.None;
        panel.gameObject.AddComponent<ChainDropTarget>().Setup(turnController, -1);   // drop a card here = at the end
        Navigation navigation = barButton.navigation;
        navigation.mode = Navigation.Mode.None;
        barButton.navigation = navigation;

        titleText = UIFactory.CreateText("Title", transform, skin, "CHAIN", skin.fontMedium, skin.textDim, TextAlignmentOptions.Left);
        UIFactory.Place(titleText.rectTransform, UIFactory.Left, new Vector2(20f, 0f), new Vector2(120f, 48f));
        titleText.textWrappingMode = TextWrappingModes.NoWrap;

        Vector2 chipSize = UIFactory.ArtSize(skin, skin.chipEmpty, new Vector2(12, 12));
        const float firstX = 170f;
        const float step = 92f;
        chips = new Image[5];
        chipIcons = new Image[5];
        chipCosts = new TMP_Text[5];
        links = new Image[4];
        for (int i = 0; i < 5; i++)
        {
            float x = firstX + i * step;
            if (i > 0)
            {
                links[i - 1] = UIFactory.CreateImage($"Link{i}", transform, skin.nodeLine, skin.stone);
                UIFactory.Place(links[i - 1].rectTransform, UIFactory.Left, new Vector2(x - step * 0.5f, 0f), new Vector2(20f, skin.artScale));
                links[i - 1].rectTransform.pivot = new Vector2(0.5f, 0.5f);
            }

            chips[i] = UIFactory.CreateImage($"Chip{i + 1}", transform, skin.chipEmpty);
            UIFactory.Place(chips[i].rectTransform, UIFactory.Left, new Vector2(x, 0f), chipSize);
            chips[i].rectTransform.pivot = new Vector2(0.5f, 0.5f);

            chipIcons[i] = UIFactory.CreateImage("Icon", chips[i].transform, null);
            UIFactory.Place(chipIcons[i].rectTransform, UIFactory.Center, Vector2.zero, chipSize * 0.75f);

            chipCosts[i] = UIFactory.CreateText("Cost", chips[i].transform, skin, "10", skin.fontSmall, skin.textDim);
            UIFactory.Place(chipCosts[i].rectTransform, UIFactory.Bottom, new Vector2(0f, -30f), new Vector2(60f, 28f));
            chipCosts[i].gameObject.SetActive(false);
        }

        executeButton = UIFactory.CreateButton("ExecuteButton", transform, skin, skin.btnTorch, skin.btnTorchPressed, null, 0f, skin.text, out _);
        UIFactory.Place((RectTransform)executeButton.transform, UIFactory.Right, Vector2.zero, new Vector2(96f, 88f));
        Image sword = UIFactory.CreateImage("Sword", executeButton.transform, skin.iconSwordGold);
        UIFactory.Place(sword.rectTransform, UIFactory.Center, Vector2.zero, UIFactory.ArtSize(skin, skin.iconSwordGold, new Vector2(12, 12)));
    }
}
