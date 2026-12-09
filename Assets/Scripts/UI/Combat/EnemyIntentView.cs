using System.Collections.Generic;
using DG.Tweening;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

// Enemy intent (developer 27/10): during the Player turn, above the enemy's head, what its next combo will be -
//   icon_intent_light (2 crossed daggers) = only Light hits, icon_intent_heavy (bloody cleaver) = at least one Heavy;
//   the number right of it = the combo's total damage (Damage Scale included, before Shield / Defense cards), 24 pt,
//   grey for Light, dark red for Heavy, with a dark shadow 1 font px down.
// The combo is picked at the start of the Player turn and locked (EnemyAttackController.PlanNextCombo, through
// EnemyTurnManager.EnemyComboPlanned). Hidden in the Enemy turn and between fights (05/11: shown in the tutorial too).
// 09/12 (developer): it stays while the chain runs and goes only when the Enemy turn starts (= the enemy steps to its
// attack spot), so the tutorial can point at it after EXECUTE. A big enemy (Bramble Knight, Cursed Knight) no longer
// pushes it up behind the enemy HP bar: it stays under the bar's block (bar, Posture bar, name / value line).
// Built under the HUD canvas by Tools > Project D > Advanced > 18 (or Setup Everything). Sketch: claude/intent_icons.py.
public class EnemyIntentView : MonoBehaviour
{
    [Header("Parts (Build Default Layout fills these)")]
    [SerializeField] private CombatUISkinSO skin;
    [SerializeField] private RectTransform content;
    [SerializeField] private Image icon;
    [SerializeField] private TMP_Text valueText;
    [SerializeField] private TMP_Text valueShadow;

    [Header("Place")]
    [Tooltip("Canvas units between the top of the enemy's sprite and the bottom of the intent.")]
    [SerializeField] private float gapAboveHead = 16f;
    [Tooltip("Canvas units kept between the enemy HP bar's block (bar, Posture bar, name / value) and the intent.")]
    [SerializeField] private float gapUnderHud = 8f;

    [Header("Size")]
    [Tooltip("Canvas units per icon pixel (whole numbers keep the pixels even).")]
    [SerializeField] private int iconScale = 6;
    [Tooltip("Font size of the damage number (Galmuri7: multiples of 8).")]
    [SerializeField] private float numberSize = 32f;

    private EnemyTurnManager turnManager;
    private GameStateManager gameState;
    private EnemyController enemy;
    private Vector3 headOffset;     // from the enemy's position to the top-centre of its sprite (measured when shown)
    private Canvas canvas;
    private readonly List<RectTransform> hudBlock = new List<RectTransform>();   // enemy HP bar + its name / value
    private readonly Vector3[] corners = new Vector3[4];

    // Tutorial (09/12): what the intent shows right now, and where.
    public RectTransform ContentRect => content;
    public bool IsShown => content != null && content.gameObject.activeSelf;
    public int Damage { get; private set; }
    public bool IsHeavy { get; private set; }

    private void Start()
    {
        canvas = GetComponentInParent<Canvas>();
        turnManager = FindAnyObjectByType<EnemyTurnManager>();
        gameState = GameStateManager.Instance;
        FindHudBlock();

        if (turnManager != null) turnManager.EnemyComboPlanned += HandleComboPlanned;
        if (gameState != null) gameState.StateChanged += HandleStateChanged;
        Hide();
    }

    private void OnDestroy()
    {
        if (turnManager != null) turnManager.EnemyComboPlanned -= HandleComboPlanned;
        if (gameState != null) gameState.StateChanged -= HandleStateChanged;
        if (content != null) content.DOKill();
    }

    private void HandleComboPlanned(ComboDataSO combo)
    {
        if (combo == null || turnManager == null || turnManager.CurrentEnemy == null) { Hide(); return; }
        if (gameState != null && gameState.CurrentState != GameState.Player) { Hide(); return; }

        enemy = turnManager.CurrentEnemy;
        EnemyAttackController.Describe(combo, out int damage, out bool hasHeavy);
        Damage = damage;
        IsHeavy = hasHeavy;
        icon.sprite = hasHeavy ? skin.iconIntentHeavy : skin.iconIntentLight;
        icon.enabled = icon.sprite != null;
        if (icon.sprite != null) icon.rectTransform.sizeDelta = icon.sprite.rect.size * Mathf.Max(1, iconScale);
        valueText.fontSize = numberSize;
        valueShadow.fontSize = numberSize;
        valueText.text = damage.ToString();
        valueShadow.text = valueText.text;
        valueText.color = hasHeavy ? skin.danger : skin.text;
        LayOut();
        MeasureHead();
        Place();

        content.gameObject.SetActive(true);
        content.DOKill();
        content.localScale = Vector3.one * 0.6f;
        content.DOScale(1f, 0.18f).SetEase(Ease.OutBack).SetUpdate(true).SetLink(content.gameObject);
    }

    // The Enemy turn starts = CombatStage steps the enemy to its attack spot: the intent goes (09/12: not at EXECUTE).
    private void HandleStateChanged(GameState state)
    {
        if (state != GameState.Player) Hide();
    }

    private void Hide()
    {
        if (content != null) content.gameObject.SetActive(false);
    }

    private void LateUpdate()
    {
        if (content == null || !content.gameObject.activeSelf) return;
        if (enemy == null || enemy.EnemyHealth.IsDead) { Hide(); return; }
        Place();
    }

    // Icon left, number right of it (1 art px gap), the whole thing centred on the content's pivot.
    private void LayOut()
    {
        int gap = Mathf.Max(1, iconScale);
        float width = icon.rectTransform.sizeDelta.x + gap + valueText.GetPreferredValues(valueText.text).x;
        float left = -width * 0.5f;
        icon.rectTransform.anchoredPosition = new Vector2(left, 0f);
        Vector2 textPosition = new Vector2(left + icon.rectTransform.sizeDelta.x + gap, 0f);
        valueText.rectTransform.anchoredPosition = textPosition;
        valueShadow.rectTransform.anchoredPosition = textPosition + new Vector2(0f, -numberSize / 8f);   // 1 font px down
        content.sizeDelta = new Vector2(width, icon.rectTransform.sizeDelta.y);
    }

    // Top of the enemy's head (EnemyController.headOffset, from its idle sprite), relative to its position. Not measured:
    // the top of its sprite cells (too high: the cells leave room for the attacks).
    private void MeasureHead()
    {
        headOffset = Vector3.up * 2.5f;
        if (enemy == null) return;
        if (enemy.TryGetHeadPoint(out Vector3 head))
        {
            headOffset = head - enemy.transform.position;
            return;
        }
        // 08/12: enemies whose prefab has no measured head yet (Village / Training: Apprentice, Woodcutter, Bramble Knight,
        // Master-at-Arms): the top of the body sprite's TIGHT mesh = its top opaque pixels, not the top of its cell (the
        // cells leave room for the attacks, so the intent went up behind the HUD and was never seen).
        if (TryGetTightTop(enemy.BodySprite, out Vector3 top))
        {
            headOffset = top - enemy.transform.position;
            return;
        }
        bool hasBounds = false;
        Bounds bounds = default;
        foreach (SpriteRenderer sprite in enemy.GetComponentsInChildren<SpriteRenderer>())
        {
            if (!sprite.enabled || sprite.sprite == null) continue;
            if (!hasBounds) { bounds = sprite.bounds; hasBounds = true; }
            else bounds.Encapsulate(sprite.bounds);
        }
        if (hasBounds) headOffset = new Vector3(bounds.center.x, bounds.max.y, 0f) - enemy.transform.position;
    }

    // Top-centre of the sprite's opaque pixels (Mesh Type Tight: its vertices hug them): the highest vertex, x = the middle
    // of the vertices in the top 6 px.
    private static bool TryGetTightTop(SpriteRenderer body, out Vector3 point)
    {
        point = default;
        if (body == null || body.sprite == null) return false;
        Vector2[] vertices = body.sprite.vertices;
        if (vertices == null || vertices.Length == 0) return false;
        float top = float.MinValue;
        foreach (Vector2 vertex in vertices) top = Mathf.Max(top, vertex.y);
        float band = 6f / body.sprite.pixelsPerUnit;
        float minX = float.MaxValue, maxX = float.MinValue;
        foreach (Vector2 vertex in vertices)
        {
            if (vertex.y < top - band) continue;
            minX = Mathf.Min(minX, vertex.x);
            maxX = Mathf.Max(maxX, vertex.x);
        }
        float x = (minX + maxX) * 0.5f;
        point = body.transform.TransformPoint(new Vector3(body.flipX ? -x : x, top, 0f));
        return true;
    }

    private void Place()
    {
        Camera worldCamera = Camera.main;
        if (worldCamera == null || enemy == null) return;
        Vector2 screen = RectTransformUtility.WorldToScreenPoint(worldCamera, enemy.transform.position + headOffset);
        Camera uiCamera = canvas != null && canvas.renderMode != RenderMode.ScreenSpaceOverlay ? canvas.worldCamera : null;
        RectTransform parent = (RectTransform)transform;
        if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(parent, screen, uiCamera, out Vector2 local)) return;
        Vector2 half = content.sizeDelta * 0.5f;
        Vector2 position = local + Vector2.up * (gapAboveHead + half.y);
        // 09/12: never behind the enemy HP bar's block (a big enemy's head is close to it) nor above the screen.
        float top = Mathf.Min(HudFloor(position.x - half.x, position.x + half.x) - gapUnderHud, parent.rect.yMax - gapUnderHud);
        if (position.y + half.y > top) position.y = top - half.y;
        content.anchoredPosition = position;
    }

    // The enemy HP bar (PixelHealthBarView, enemy side) and its name / value line (under the Posture bar when there is one).
    private void FindHudBlock()
    {
        hudBlock.Clear();
        foreach (PixelHealthBarView bar in FindObjectsByType<PixelHealthBarView>(FindObjectsSortMode.None))
        {
            if (!bar.IsEnemyBar) continue;
            hudBlock.Add((RectTransform)bar.transform);
            if (bar.NameRect != null) hudBlock.Add(bar.NameRect);
            if (bar.ValueRect != null) hudBlock.Add(bar.ValueRect);
        }
    }

    // Lowest edge, in this object's space, of the HUD block parts over [xMin, xMax]; +infinity when none is over it.
    private float HudFloor(float xMin, float xMax)
    {
        RectTransform parent = (RectTransform)transform;
        float floor = float.PositiveInfinity;
        for (int i = 0; i < hudBlock.Count; i++)
        {
            RectTransform part = hudBlock[i];
            if (part == null || !part.gameObject.activeInHierarchy) continue;
            part.GetWorldCorners(corners);
            Vector2 bottomLeft = parent.InverseTransformPoint(corners[0]);
            Vector2 topRight = parent.InverseTransformPoint(corners[2]);
            if (topRight.x < xMin || bottomLeft.x > xMax) continue;
            floor = Mathf.Min(floor, bottomLeft.y);
        }
        return floor;
    }

    // ---------- Default layout ----------

    // This object: full-screen, no raycasts. Content: icon + number + its shadow.
    public void BuildDefaultLayout(CombatUISkinSO uiSkin)
    {
        skin = uiSkin;
        UIFactory.DestroyChildren(transform);
        RectTransform root = (RectTransform)transform;
        UIFactory.Stretch(root);

        content = UIFactory.CreateRect("Intent", transform);
        content.anchorMin = content.anchorMax = new Vector2(0.5f, 0.5f);
        content.pivot = new Vector2(0.5f, 0.5f);
        content.sizeDelta = new Vector2(120f, 56f);

        icon = UIFactory.CreateImage("Icon", content, skin.iconIntentHeavy);
        icon.raycastTarget = false;
        RectTransform iconRect = icon.rectTransform;
        iconRect.anchorMin = iconRect.anchorMax = new Vector2(0.5f, 0.5f);
        iconRect.pivot = new Vector2(0f, 0.5f);
        iconRect.sizeDelta = skin.iconIntentHeavy != null ? skin.iconIntentHeavy.rect.size * iconScale : new Vector2(84f, 72f);

        valueShadow = CreateNumber("Shadow", skin.shadow);
        valueText = CreateNumber("Value", skin.danger);
        content.gameObject.SetActive(false);
    }

    private TMP_Text CreateNumber(string name, Color color)
    {
        TextMeshProUGUI text = UIFactory.CreateText(name, content, skin, "42", numberSize, color, TextAlignmentOptions.MidlineLeft);
        RectTransform rect = text.rectTransform;
        rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.pivot = new Vector2(0f, 0.5f);
        rect.sizeDelta = new Vector2(120f, 40f);
        text.textWrappingMode = TextWrappingModes.NoWrap;
        text.raycastTarget = false;
        return text;
    }
}
