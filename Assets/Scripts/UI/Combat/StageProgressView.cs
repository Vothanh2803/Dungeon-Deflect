using TMPro;
using UnityEngine;
using UnityEngine.UI;

// Stage progress (top middle): "<floor>-<fight>" + one round node per fight, joined by a line.
// Filled from the StageManager's StageDataSO (one node per encounter, icon from its RoundKind) and rebuilt every time
// the next enemy walks in: done fights are dim, the current one is gold and bigger.
// Without a StageManager it shows the Inspector values (rounds / current round / floor), like before.
// Icons: sword = monster, ? = shop / event, skull = mini boss, crowned skull = boss.
public class StageProgressView : MonoBehaviour
{
    public enum RoundKind { Monster, Unknown, MiniBoss, Boss }

    [SerializeField] private CombatUISkinSO skin;
    [SerializeField] private RoundKind[] rounds = { RoundKind.Monster, RoundKind.Monster, RoundKind.Unknown, RoundKind.MiniBoss, RoundKind.Unknown, RoundKind.Boss };
    [SerializeField, Min(0)] private int currentRound = 5;
    [SerializeField] private int floor = 1;

    private const float StartX = 120f;
    private const float Step = 84f;

    private StageManager stage;

    // 22/10 (developer): the route stays on screen in the Enemy turn too (it used to slide away).
    private void Awake()
    {
        ContextPanel panel = GetComponent<ContextPanel>();
        if (panel != null) panel.SetShowInEnemyTurn(true);
    }

    private void Start()
    {
        stage = FindAnyObjectByType<StageManager>();
        if (stage == null || !stage.IsRunning) return;
        stage.EncounterStarted += HandleEncounterStarted;
        HandleEncounterStarted(stage.CurrentIndex);
    }

    private void OnDestroy()
    {
        if (stage != null) stage.EncounterStarted -= HandleEncounterStarted;
    }

    private void HandleEncounterStarted(int index)
    {
        StageDataSO data = stage.StageData;
        rounds = new RoundKind[data.Count];
        for (int i = 0; i < data.Count; i++) rounds[i] = data.Get(i).Kind;
        currentRound = index;
        floor = data.Floor;
        if (skin != null) Build();
        else Debug.LogWarning("StageProgressView has no UI skin (Tools > Project D > Setup Everything sets it)", this);
    }

    public void BuildDefaultLayout(CombatUISkinSO uiSkin)
    {
        skin = uiSkin;
        Build();
    }

    private void Build()
    {
        UIFactory.DestroyChildren(transform);
        RectTransform root = (RectTransform)transform;
        root.sizeDelta = new Vector2(StartX + Mathf.Max(0, rounds.Length - 1) * Step + 60f, 72f);

        Image panel = UIFactory.CreateImage("Panel", transform, skin.panelDark, skin.panelDark != null ? Color.white : new Color(0f, 0f, 0f, 0.6f));
        UIFactory.Stretch(panel.rectTransform);

        TextMeshProUGUI label = UIFactory.CreateText("Floor", transform, skin, $"{floor}-{currentRound + 1}", skin.fontMedium, skin.textDim, TextAlignmentOptions.Left);
        UIFactory.Place(label.rectTransform, UIFactory.Left, new Vector2(20f, 0f), new Vector2(80f, 48f));

        for (int i = 0; i < rounds.Length; i++)
        {
            float x = StartX + i * Step;
            if (i > 0)
            {
                Image line = UIFactory.CreateImage($"Line{i}", transform, skin.nodeLine, i <= currentRound ? skin.stoneLight : skin.stone);
                UIFactory.Place(line.rectTransform, UIFactory.Left, new Vector2(x - Step + 22f, 0f), new Vector2(Step - 44f, skin.artScale));
            }

            bool isCurrent = i == currentRound;
            bool isDone = i < currentRound;
            Sprite nodeSprite = isCurrent ? skin.nodeCurrent : (isDone ? skin.nodeDone : skin.nodeFuture);
            Vector2 nodeSize = UIFactory.ArtSize(skin, nodeSprite, new Vector2(12, 12)) * (isCurrent ? 1.25f : 1f);
            if (nodeSprite != null)
            {
                Image node = UIFactory.CreateImage($"Node{i}", transform, nodeSprite);
                UIFactory.Place(node.rectTransform, UIFactory.Left, new Vector2(x - nodeSize.x * 0.5f, 0f), nodeSize);
            }

            Image icon = UIFactory.CreateImage($"Icon{i}", transform, GetIcon(skin, rounds[i], isCurrent, isDone));
            Vector2 iconSize = UIFactory.ArtSize(skin, icon.sprite, new Vector2(12, 12)) * (isCurrent ? 1.25f : 1f);
            UIFactory.Place(icon.rectTransform, UIFactory.Left, new Vector2(x - iconSize.x * 0.5f, 0f), iconSize);
            if (isDone) icon.color = new Color(1f, 1f, 1f, 0.45f);
        }
    }

    private static Sprite GetIcon(CombatUISkinSO skin, RoundKind kind, bool isCurrent, bool isDone)
    {
        switch (kind)
        {
            case RoundKind.Monster: return isCurrent ? skin.iconSwordGold : skin.iconSwordDim;
            case RoundKind.MiniBoss: return isCurrent ? skin.iconSkullRed : skin.iconSkullDim;
            case RoundKind.Boss: return skin.iconSkullCrown;
            default: return skin.iconQuestion;
        }
    }

#if UNITY_EDITOR
    public void EditorSetSkin(CombatUISkinSO uiSkin) => skin = uiSkin;
#endif
}
