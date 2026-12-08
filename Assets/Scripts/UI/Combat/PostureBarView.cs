using UnityEngine;
using UnityEngine.UI;

// Enemy Posture bar under the enemy HP bar (claude/POSTURE_DESIGN.md §7, sketch: Claude outputs/posture_bar_1810).
//   - Fills from the CENTRE out: one centred fill, each half snapped to whole art pixels (43 per side).
//   - Gain: the new piece is white for 1 frame, hot for 1 frame. Loss: the lost piece is grey for 2 frames.
//   - 75-99 %: soft pulse (fill <-> fill_pulse every 2 frames). Full: gold frame + hot fill, waits for a Heavy.
//   - Break (the Counter QTE opens): fx_posture_break (6 frames) over the bar + "BREAK!" over the enemy, then empty.
// Frames step at 12 fps on UNSCALED time: the QTE runs in slow motion.
public class PostureBarView : MonoBehaviour
{
    [Tooltip("Optional. Found in the scene when empty.")]
    [SerializeField] private EnemyPosture target;
    [SerializeField] private CombatUISkinSO skin;

    [Header("Parts (Build Default Layout fills these)")]
    [SerializeField] private GameObject content;      // frame + bar, hidden while the break fx plays (the fx draws the bar)
    [SerializeField] private Image frame;
    [SerializeField] private Image fill;
    [SerializeField] private Image change;            // piece just gained / lost, behind the fill
    [SerializeField] private Image breakFx;
    [SerializeField] private Sprite[] breakFrames = new Sprite[0];

    [Header("Feel")]
    [SerializeField, Min(1)] private int halfPixels = 43;
    [SerializeField, Min(1f)] private float framesPerSecond = 12f;
    [SerializeField, Range(0f, 1f)] private float pulseFrom = 0.75f;
    [Tooltip("World offset from the enemy's position for the BREAK! text (GUARD BREAK uses the same height).")]
    [SerializeField] private Vector3 breakTextOffset = new Vector3(-0.4f, 4.4f, 0f);
    [SerializeField] private string breakText = "BREAK!";

    private int shownHalf;           // half width of the fill, art px
    private int changeHalf;          // half width of the change piece
    private int changeStep = -1;     // -1 = no gain / loss piece showing
    private bool changeIsGain;
    private int breakStep = -1;      // -1 = no break fx playing
    private int lastTick;
    private EnemyTurnManager turnManager;   // the stage's next enemy brings its own Posture
    private bool isHiddenForStage;          // light-only stages (TRAINING I, THE VILLAGE): no bar at all (developer 08/12)

    // The enemy HP bar's Name / Value texts (developer 08/12). PostureSetupTool moved them down by this bar's height + a
    // 1 art px gap when it added the bar: while the bar shows they stay where the scene has them, with no bar (light-only
    // stage, enemy without Posture) they go back up right under the HP bar.
    private const float GapUnits = 4f;      // = PostureSetupTool.GapUnits
    private RectTransform[] enemyBarTexts = new RectTransform[0];
    private Vector2[] textsUnderBar = new Vector2[0];

    private void Start()
    {
        isHiddenForStage = StageProgress.IsLightOnly(StageSession.Played);
        FindEnemyBarTexts();
        turnManager = FindAnyObjectByType<EnemyTurnManager>();
        if (turnManager != null) turnManager.EnemyChanged += HandleEnemyChanged;
        Bind(target != null ? target : FindAnyObjectByType<EnemyPosture>());
    }

    private void OnDestroy()
    {
        if (turnManager != null) turnManager.EnemyChanged -= HandleEnemyChanged;
        Bind(null);
    }

    private void HandleEnemyChanged(EnemyController enemy) => Bind(enemy != null ? enemy.EnemyPosture : null);

    // Enemy without Posture: the bar is hidden (frame and fx), it comes back with the next enemy that has one.
    // A light-only stage binds nothing: the bar stays hidden for every enemy of the stage.
    private void Bind(EnemyPosture posture)
    {
        if (target != null)
        {
            target.PostureChanged -= HandlePostureChanged;
            target.PostureBroken -= HandlePostureBroken;
        }
        target = isHiddenForStage ? null : posture;

        HideChange();
        breakStep = -1;
        if (breakFx != null) breakFx.gameObject.SetActive(false);
        if (content != null) content.SetActive(target != null);
        PlaceEnemyBarTexts(target != null);
        if (target == null) return;

        target.PostureChanged += HandlePostureChanged;
        target.PostureBroken += HandlePostureBroken;
        shownHalf = ToHalf(target.Ratio);
        lastTick = CurrentTick();
        Refresh();
    }

    // The enemy HP bar is this bar's sibling (PostureSetupTool builds them side by side).
    private void FindEnemyBarTexts()
    {
        if (transform.parent == null) return;
        foreach (PixelHealthBarView hpBar in transform.parent.GetComponentsInChildren<PixelHealthBarView>(true))
        {
            if (!hpBar.IsEnemyBar) continue;
            RectTransform nameRect = hpBar.NameRect;
            RectTransform valueRect = hpBar.ValueRect;
            if (nameRect != null && valueRect != null) enemyBarTexts = new[] { nameRect, valueRect };
            else if (nameRect != null) enemyBarTexts = new[] { nameRect };
            else if (valueRect != null) enemyBarTexts = new[] { valueRect };
            textsUnderBar = new Vector2[enemyBarTexts.Length];
            for (int i = 0; i < enemyBarTexts.Length; i++) textsUnderBar[i] = enemyBarTexts[i].anchoredPosition;
            return;
        }
    }

    private void PlaceEnemyBarTexts(bool isBarShown)
    {
        float lift = isBarShown ? 0f : ((RectTransform)transform).sizeDelta.y + GapUnits;   // what the tool moved them by
        for (int i = 0; i < enemyBarTexts.Length; i++)
            if (enemyBarTexts[i] != null) enemyBarTexts[i].anchoredPosition = textsUnderBar[i] + new Vector2(0f, lift);
    }

    private void Update()
    {
        if (target == null) return;
        int tick = CurrentTick();
        if (tick == lastTick) return;
        lastTick = tick;

        if (breakStep >= 0) StepBreak();
        if (changeStep >= 0) StepChange();
        Refresh();
    }

    private int CurrentTick() => Mathf.FloorToInt(Time.unscaledTime * framesPerSecond);

    // ---------- Events ----------

    private void HandlePostureChanged(int before, int after)
    {
        FinishChange();
        int oldHalf = shownHalf;
        int newHalf = ToHalf(target.Ratio);
        if (newHalf == oldHalf || breakStep >= 0)
        {
            shownHalf = newHalf;
            Refresh();
            return;
        }

        changeIsGain = newHalf > oldHalf;
        changeHalf = changeIsGain ? newHalf : oldHalf;
        shownHalf = changeIsGain ? oldHalf : newHalf;   // gain: the old fill on top, the new piece shows around it
        changeStep = 0;
        if (change != null)
        {
            change.gameObject.SetActive(true);
            SetHalf(change.rectTransform, changeHalf);
            SetChangeLook();
        }
        Refresh();
    }

    private void HandlePostureBroken(int before)
    {
        FinishChange();
        shownHalf = 0;
        if (breakFx != null && breakFrames != null && breakFrames.Length > 0)
        {
            breakStep = 0;
            breakFx.sprite = breakFrames[0];
            breakFx.gameObject.SetActive(true);
            if (content != null) content.SetActive(false);
        }

        FloatingTextSpawner spawner = FindAnyObjectByType<FloatingTextSpawner>();
        if (spawner != null && skin != null)
            spawner.Spawn(target.transform.position + breakTextOffset, breakText, skin.torchLight, skin.fontLarge, 0f);
        Refresh();
    }

    // ---------- Frame steps ----------

    private void StepChange()
    {
        changeStep++;
        if (changeStep >= 2) FinishChange();
        else SetChangeLook();
    }

    private void SetChangeLook()
    {
        if (change == null || skin == null) return;
        if (!changeIsGain) change.sprite = skin.postureFillLost;
        else change.sprite = changeStep == 0 ? null : skin.postureFillHot;   // no sprite = plain white (#ffffff)
        change.color = Color.white;
    }

    private void FinishChange()
    {
        if (changeStep < 0) return;
        if (changeIsGain) shownHalf = changeHalf;
        changeStep = -1;
        HideChange();
    }

    private void HideChange()
    {
        changeStep = -1;
        if (change != null) change.gameObject.SetActive(false);
    }

    private void StepBreak()
    {
        breakStep++;
        if (breakStep < breakFrames.Length)
        {
            breakFx.sprite = breakFrames[breakStep];
            return;
        }
        breakStep = -1;
        breakFx.gameObject.SetActive(false);
        if (content != null) content.SetActive(true);
    }

    // ---------- Look ----------

    private void Refresh()
    {
        if (skin == null) return;
        bool isFull = target.IsFull && changeStep < 0;
        bool pulseOn = (lastTick / 2) % 2 == 0;
        if (frame != null) frame.sprite = isFull ? skin.postureFrameFull : skin.postureFrame;
        if (fill != null)
        {
            fill.sprite = isFull ? skin.postureFillHot
                        : target.Ratio >= pulseFrom && pulseOn ? skin.postureFillPulse
                        : skin.postureFill;
            fill.gameObject.SetActive(shownHalf > 0);
            SetHalf(fill.rectTransform, shownHalf);
        }
    }

    // Never show an empty bar while there is some Posture.
    private int ToHalf(float ratio)
    {
        int half = Mathf.RoundToInt(Mathf.Clamp01(ratio) * halfPixels);
        return ratio > 0f && half < 1 ? 1 : half;
    }

    private void SetHalf(RectTransform bar, int half)
    {
        float width = (float)half / (2 * halfPixels);
        bar.anchorMin = new Vector2(0.5f - width, 0f);
        bar.anchorMax = new Vector2(0.5f + width, 1f);
        bar.offsetMin = Vector2.zero;
        bar.offsetMax = Vector2.zero;
    }

    // ---------- Default layout ----------

    // Root = posture_frame (92 x 8 art px: a 1 px tooth row over a 92 x 7 frame). Inner bar 86 x 3 at (3, 3) from the
    // top-left. The break fx (120 x 36) is centred on the root.
    public void BuildDefaultLayout(CombatUISkinSO uiSkin, Sprite[] fxFrames)
    {
        skin = uiSkin;
        breakFrames = fxFrames ?? new Sprite[0];
        UIFactory.DestroyChildren(transform);

        RectTransform root = (RectTransform)transform;
        int scale = skin.artScale;
        root.sizeDelta = UIFactory.ArtSize(skin, skin.postureFrame, new Vector2(92, 8));

        RectTransform contentRect = UIFactory.CreateRect("Content", transform);
        UIFactory.Stretch(contentRect);
        content = contentRect.gameObject;

        RectTransform inner = UIFactory.CreateRect("Bar", contentRect);
        UIFactory.Stretch(inner);
        inner.offsetMin = new Vector2(3 * scale, 2 * scale);
        inner.offsetMax = new Vector2(-3 * scale, -3 * scale);
        halfPixels = 43;

        Image back = UIFactory.CreateImage("Back", inner, skin.postureBack, skin.postureBack != null ? Color.white : skin.shadow);
        UIFactory.Stretch(back.rectTransform);
        change = UIFactory.CreateImage("Change", inner, null);
        SetHalf(change.rectTransform, 0);
        change.gameObject.SetActive(false);
        fill = UIFactory.CreateImage("Fill", inner, skin.postureFill, skin.postureFill != null ? Color.white : skin.torch);
        SetHalf(fill.rectTransform, 0);

        frame = UIFactory.CreateImage("Frame", contentRect, skin.postureFrame, skin.postureFrame != null ? Color.white : Color.clear);
        UIFactory.Stretch(frame.rectTransform);

        Sprite first = breakFrames.Length > 0 ? breakFrames[0] : null;
        breakFx = UIFactory.CreateImage("BreakFx", transform, first);
        UIFactory.Place(breakFx.rectTransform, UIFactory.Center, Vector2.zero, UIFactory.ArtSize(skin, first, new Vector2(120, 36)));
        breakFx.gameObject.SetActive(false);
    }
}
