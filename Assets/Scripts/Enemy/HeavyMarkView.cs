using System;
using System.Collections.Generic;
using UnityEngine;

// Heavy warning BLOOD MARK, drawn by code (26/10, developer). The H clips keep their baked red outline pulse and eye
// glint (= "this is a Heavy" from the first frame); the blood mark is no longer in the sprites: this view shows it
// when the player should START HOLDING for a charged deflect, with a human reaction time already counted in:
//     lead = chargeTime + chargeTolerance / 2 + chargedWindow / 2 + reactionTime   (PlayerDeflectInput, read live)
//     the mark shows at  hitDelay - lead  after the Heavy starts (hitDelay = AttackData hit time / enemy speed)
//     and hides on the hit. Default numbers: 0.35 + 0.25 + 0.09 + 0.25 = 0.94 s before the strike.
// Reacting to the mark (+ reactionTime) and holding the middle of the charge band lets go in the middle of the
// charged window. The mark only lives inside the Heavy's own clip, so no other hit ever falls between it and the strike;
// when a clip is too short for the lead (hit sooner than lead) it shows on the first frame (warning in the Console).
// Position: the mark follows the enemy's head frame by frame. heavy_mark_anchors.json (art pipeline,
// claude/heavy_mark_build.py) gives, per H strip, the anchor pixel of every frame (-1 = no mark on that frame: the
// strike and after, or a frame where the body is hidden). The frame on screen is read from the body sprite's name
// (<SHEET>_<index>, ArtImportTool slicing), so it stays right at any speed, in slow motion and when the clip changes.
// Sprites: BLOOD_MARK strip (cell 24 x 28, pivot on the anchor pixel's top-left corner): appear frames, then a hold loop.
// Set up by Tools > Project D > Advanced > 15 (HeavyMarkSetupTool), also run by Setup Everything.
// 09/12 (developer): a low thump (CombatUISkinSO.heavyBeatSound, tool 2) plays when the mark appears and each time a
// blink turns it on again, all at the same pitch. It follows the blink clock, not the sprite (a frame without an anchor
// doesn't drop a beat); with the CombatDemo numbers that is 7 beats: -1.10, -0.92, -0.75 ... -0.08 s before the strike.
public class HeavyMarkView : MonoBehaviour
{
    [Serializable]
    private class ClipAnchors
    {
        public string sheet;
        public int[] x = new int[0];
        public int[] y = new int[0];
    }

    [Serializable]
    private class AnchorTable
    {
        public ClipAnchors[] clips = new ClipAnchors[0];
    }

    [SerializeField] private EnemyTurnManager enemyTurnManager;
    [SerializeField] private PlayerDeflectInput deflectInput;
    [Tooltip("heavy_mark_anchors.json from the art pipeline (anchor pixel per H frame).")]
    [SerializeField] private TextAsset anchorTable;
    [Tooltip("BLOOD_MARK strip: the Appear Frames first, then the hold loop.")]
    [SerializeField] private Sprite[] markFrames = new Sprite[0];

    [Header("Timing")]
    [Tooltip("Human reaction time added to the lead: the mark shows this much earlier than the ideal moment to start holding.")]
    [SerializeField, Min(0f)] private float reactionTime = 0.25f;
    [Tooltip("Used when no PlayerDeflectInput is found: lead = this (seconds before the strike).")]
    [SerializeField, Min(0f)] private float fallbackLead = 0.94f;

    [Header("Look")]
    [SerializeField, Min(0)] private int appearFrames = 2;
    [SerializeField, Min(1f)] private float appearFps = 12f;
    [SerializeField, Min(0.1f)] private float holdFps = 6f;
    [Tooltip("After the appear frames the mark BLINKS like the old baked one (developer 28/10): on / off every 1 / Blink "
             + "Rate s, phased on the strike so it is ON on the last moment before the hit. 0 = no blink.")]
    [SerializeField, Min(0f)] private float blinkRate = 12f;
    [Tooltip("Sorting order above the highest sprite of the enemy (body + its FX layers).")]
    [SerializeField] private int orderAboveEnemy = 1;

    private readonly Dictionary<string, ClipAnchors> anchors = new Dictionary<string, ClipAnchors>();
    private SpriteRenderer mark;
    private EnemyController enemy;
    private SpriteRenderer body;
    private SpriteRenderer[] enemySprites = new SpriteRenderer[0];

    private bool isActive;
    private float showTime = -999f;    // Time.time when the mark appears
    private float hitTime = -999f;     // Time.time of the strike (safety: hide a little after it)
    private bool wasBlinkOn;           // the beat plays on each off -> on
    private CombatUISkinSO soundSkin;

    // Seconds before the strike when the mark shows.
    public float Lead => deflectInput != null
        ? deflectInput.ChargeTime + deflectInput.ChargeTolerance * 0.5f + deflectInput.ChargedWindow * 0.5f + reactionTime
        : fallbackLead;

    private void Awake()
    {
        if (enemyTurnManager == null) enemyTurnManager = FindAnyObjectByType<EnemyTurnManager>();
        if (deflectInput == null) deflectInput = FindAnyObjectByType<PlayerDeflectInput>();
        ReadAnchors();

        GameObject markObject = new GameObject("HeavyBloodMark");   // root: placed in world space every frame
        mark = markObject.AddComponent<SpriteRenderer>();
        mark.enabled = false;
    }

    private void OnEnable()
    {
        if (enemyTurnManager == null) return;
        enemyTurnManager.EnemyAttackStarted += HandleAttackStarted;
        enemyTurnManager.EnemyAttackHit += HandleAttackHit;
        enemyTurnManager.EnemyTurnFinished += HandleTurnFinished;
        enemyTurnManager.EnemyChanged += HandleEnemyChanged;
    }

    private void OnDisable()
    {
        if (enemyTurnManager != null)
        {
            enemyTurnManager.EnemyAttackStarted -= HandleAttackStarted;
            enemyTurnManager.EnemyAttackHit -= HandleAttackHit;
            enemyTurnManager.EnemyTurnFinished -= HandleTurnFinished;
            enemyTurnManager.EnemyChanged -= HandleEnemyChanged;
        }
        HideMark();
    }

    private void OnDestroy()
    {
        if (mark != null) Destroy(mark.gameObject);
    }

    private void ReadAnchors()
    {
        anchors.Clear();
        if (anchorTable == null)
        {
            Debug.LogWarning("HeavyMarkView: no anchor table, the heavy blood mark is off.", this);
            return;
        }
        AnchorTable table = JsonUtility.FromJson<AnchorTable>(anchorTable.text);
        if (table == null || table.clips == null) return;
        foreach (ClipAnchors clip in table.clips)
            if (clip != null && !string.IsNullOrEmpty(clip.sheet)) anchors[clip.sheet] = clip;
    }

    // ---------- Events ----------

    private void HandleAttackStarted(ComboStep step)
    {
        AttackDataSO attack = step.AttackData;
        if (attack == null || attack.AttackType != AttackType.Heavy || attack.RaisesShield) return;
        if (!FindEnemy()) return;

        float hitDelay = enemy.EnemyAttackController.GetHitDelay(attack, 0);
        float lead = Lead;
        if (hitDelay < lead)
            Debug.LogWarning($"HeavyMarkView: {attack.name} hits {hitDelay:0.00} s after it starts, less than the mark lead " +
                             $"{lead:0.00} s: the mark shows late (on the first frame).", attack);
        isActive = true;
        wasBlinkOn = false;
        showTime = Time.time + Mathf.Max(0f, hitDelay - lead);
        hitTime = Time.time + hitDelay;
    }

    private void HandleAttackHit(ComboStep step) => HideMark();
    private void HandleTurnFinished() => HideMark();

    private void HandleEnemyChanged(EnemyController newEnemy)
    {
        HideMark();
        enemy = null;
        FindEnemy();
    }

    private bool FindEnemy()
    {
        EnemyController current = enemyTurnManager != null ? enemyTurnManager.CurrentEnemy : null;
        if (current == null) return false;
        if (current != enemy || body == null)
        {
            enemy = current;
            body = enemy.EnemyAttackController.BodySprite;
            enemySprites = enemy.GetComponentsInChildren<SpriteRenderer>(true);
        }
        return body != null;
    }

    private void HideMark()
    {
        isActive = false;
        if (mark != null) mark.enabled = false;
    }

    // ---------- Every frame ----------

    private void LateUpdate()
    {
        if (!isActive || mark == null) return;
        if (body == null || Time.time > hitTime + 0.5f)   // the combo was stopped before the strike
        {
            HideMark();
            return;
        }
        if (Time.time < showTime)
        {
            mark.enabled = false;   // not yet
            return;
        }

        float elapsed = Time.time - showTime;
        bool isBlinkOn = IsBlinkOn(elapsed);
        if (isBlinkOn && !wasBlinkOn) PlayBeat();
        wasBlinkOn = isBlinkOn;

        if (!TryGetAnchor(body.sprite, out int anchorX, out int anchorY))
        {
            mark.enabled = false;   // this enemy frame has no mark (hidden body, another clip)
            return;
        }

        PlaceMark(anchorX, anchorY);
        mark.sprite = FrameAt(elapsed);
        mark.enabled = mark.sprite != null && isBlinkOn;
    }

    private void PlayBeat()
    {
        if (soundSkin == null)
        {
            HandView hand = FindAnyObjectByType<HandView>();
            soundSkin = hand != null ? hand.Skin : null;
        }
        if (soundSkin == null || soundSkin.heavyBeatSound == null || AudioManager.Instance == null) return;
        AudioManager.Instance.PlaySFX(soundSkin.heavyBeatSound, soundSkin.heavyBeatVolume, 1f);
    }

    // <SHEET>_<index> -> anchor pixel of that frame (from the cell's top-left), false when it has none.
    private bool TryGetAnchor(Sprite sprite, out int x, out int y)
    {
        x = y = -1;
        if (sprite == null) return false;
        string name = sprite.name;
        int cut = name.LastIndexOf('_');
        if (cut <= 0 || !int.TryParse(name.Substring(cut + 1), out int index)) return false;
        if (!anchors.TryGetValue(name.Substring(0, cut), out ClipAnchors clip)) return false;
        if (index < 0 || index >= clip.x.Length || index >= clip.y.Length) return false;
        x = clip.x[index];
        y = clip.y[index];
        return x >= 0 && y >= 0;
    }

    // The mark sprite's pivot is the top-left corner of its anchor pixel: put it on the same corner of the enemy pixel.
    private void PlaceMark(int anchorX, int anchorY)
    {
        Sprite sprite = body.sprite;
        float pixelsPerUnit = sprite.pixelsPerUnit;
        Vector2 pivot = sprite.pivot;   // pixels from the bottom-left of the frame
        float localX = (anchorX - pivot.x) / pixelsPerUnit;
        float localY = (sprite.rect.height - anchorY - pivot.y) / pixelsPerUnit;
        if (body.flipX) localX = -localX;

        Transform bodyTransform = body.transform;
        Transform markTransform = mark.transform;
        markTransform.SetPositionAndRotation(bodyTransform.TransformPoint(new Vector3(localX, localY, 0f)), bodyTransform.rotation);
        markTransform.localScale = bodyTransform.lossyScale;
        mark.flipX = body.flipX;

        int top = body.sortingOrder;
        foreach (SpriteRenderer part in enemySprites)
            if (part != null && part.sortingLayerID == body.sortingLayerID) top = Mathf.Max(top, part.sortingOrder);
        mark.sortingLayerID = body.sortingLayerID;
        mark.sortingOrder = top + orderAboveEnemy;
    }

    // Appear frames once, then the rest loops.
    // Appear frames always shown; then on / off steps of 1 / blinkRate counted back from the strike (step 0 = on).
    private bool IsBlinkOn(float elapsed)
    {
        if (blinkRate <= 0f || elapsed < appearFrames / appearFps) return true;
        int stepsToHit = Mathf.FloorToInt(Mathf.Max(0f, hitTime - Time.time) * blinkRate);
        return stepsToHit % 2 == 0;
    }

    private Sprite FrameAt(float elapsed)
    {
        if (markFrames == null || markFrames.Length == 0) return null;
        int appear = Mathf.Clamp(appearFrames, 0, markFrames.Length);
        int frame = Mathf.FloorToInt(elapsed * appearFps);
        if (frame < appear) return markFrames[frame];
        int loop = markFrames.Length - appear;
        if (loop <= 0) return markFrames[markFrames.Length - 1];
        float holdElapsed = elapsed - appear / appearFps;
        return markFrames[appear + Mathf.FloorToInt(holdElapsed * holdFps) % loop];
    }
}
