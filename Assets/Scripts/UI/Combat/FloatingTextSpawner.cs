using System.Collections.Generic;
using DG.Tweening;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

// Short-lived combat texts (unscaled time, so they move during hitstop / slow motion):
//   enemy damage, player damage, heal, +Momentum (only without MomentumGainFxView), MOMENTUM MAX, GUARD BREAK, BLOCKED
//   (enemy shield), Defense / Buff effects, PERFECT! (27/10: a whole enemy combo deflected; the +3★ itself flies with
//   MomentumGainFxView like any Momentum gain),
//   and a one-line Toast at the bottom of the arena ("The chain is full").
// Chain hits climb (22/10, DISPLAY ONLY - the damage dealt is not changed): every hit of a running chain draws its
// number a little bigger and warmer (white -> yellow -> orange, 2 steps, quiet on purpose) and pops a little harder.
// Damage dealt to the enemy uses the same font size as damage taken by the player (fontLarge), +15 % at most.
// Counter / other damage: as before.
public class FloatingTextSpawner : MonoBehaviour
{
    private static FloatingTextSpawner instance;

    [SerializeField] private CombatUISkinSO skin;
    [SerializeField] private TMP_Text template;
    [SerializeField] private TMP_Text toastText;

    [Header("World offsets (from the fighter's position)")]
    [SerializeField] private Vector3 enemyOffset = new Vector3(-0.4f, 3.6f, 0f);
    [SerializeField] private Vector3 playerOffset = new Vector3(0f, 2.2f, 0f);

    [Header("Motion (real seconds)")]
    [SerializeField] private float rise = 90f;
    [SerializeField, Min(0.1f)] private float lifetime = 0.9f;

    [Header("PERFECT! (whole combo deflected)")]
    [Tooltip("World units above the player's text point (clear of the +★ and damage numbers).")]
    [SerializeField] private float perfectHeight = 1.5f;
    [SerializeField, Min(1f)] private float perfectSizeScale = 1.3f;
    [Tooltip("Real seconds the word stays still before it rises and fades.")]
    [SerializeField, Min(0f)] private float perfectHold = 0.55f;

    [Header("Chain hits climb (display only)")]
    [Tooltip("Font size added per hit of the chain, as a fraction of the base size (2 steps x 0.075 = +15 %).")]
    [SerializeField, Min(0f)] private float climbSizePercent = 0.075f;
    [Tooltip("Pop scale added per hit (the first hit pops from 1.4).")]
    [SerializeField, Min(0f)] private float climbPopStep = 0.05f;
    [Tooltip("Steps after which the number stops growing (2: 48 -> 55).")]
    [SerializeField, Min(0)] private int climbMaxSteps = 2;

    private readonly Stack<TMP_Text> pool = new Stack<TMP_Text>();
    private PlayerController player;
    private PlayerShield playerShield;
    private EnemyController enemy;
    private EnemyShield enemyShield;   // null when the enemy has none
    private ChainExecutor executor;
    private EnemyTurnManager turnManager;   // the stage's next enemy
    private Sequence toastSequence;
    private int chainHits;   // hits of the running chain so far

    private void Awake()
    {
        if (instance != null && instance != this)
        {
            Destroy(this);
            return;
        }
        instance = this;
        if (template != null) template.gameObject.SetActive(false);
        if (toastText != null) toastText.alpha = 0f;
    }

    private void OnDestroy()
    {
        if (instance == this) instance = null;
        Unsubscribe();
        toastSequence?.Kill();
    }

    private void Start()
    {
        player = FindAnyObjectByType<PlayerController>();
        enemy = FindAnyObjectByType<EnemyController>();
        executor = FindAnyObjectByType<ChainExecutor>();
        turnManager = FindAnyObjectByType<EnemyTurnManager>();
        if (turnManager != null) turnManager.EnemyChanged += HandleEnemyChanged;

        if (enemy != null) enemy.EnemyHealth.Damaged += HandleEnemyDamaged;
        BindShield(enemy);
        if (player != null)
        {
            player.PlayerHealth.Damaged += HandlePlayerDamaged;
            player.PlayerHealth.Healed += HandlePlayerHealed;
            playerShield = player.PlayerShield;
            if (playerShield != null) playerShield.Absorbed += HandleShieldAbsorbed;
            if (player.MomentumSystem != null)
            {
                player.MomentumSystem.MomentumChanged += HandleMomentumChanged;
                player.MomentumSystem.MomentumCapped += HandleMomentumCapped;
                player.MomentumSystem.MomentumBlocked += HandleMomentumBlocked;
                player.MomentumSystem.PerfectCombo += HandlePerfectCombo;
            }
        }
        if (executor != null)
        {
            executor.GuardBroken += HandleGuardBroken;
            executor.EffectApplied += HandleEffectApplied;
            executor.ChainStarted += HandleChainStarted;
        }
    }

    private void HandleEnemyChanged(EnemyController newEnemy)
    {
        if (enemy != null) enemy.EnemyHealth.Damaged -= HandleEnemyDamaged;
        enemy = newEnemy;
        if (enemy != null) enemy.EnemyHealth.Damaged += HandleEnemyDamaged;
        BindShield(enemy);
    }

    private void BindShield(EnemyController target)
    {
        if (enemyShield != null) enemyShield.Blocked -= HandleShieldBlocked;
        enemyShield = target != null ? target.EnemyShield : null;
        if (enemyShield != null) enemyShield.Blocked += HandleShieldBlocked;
    }

    private void Unsubscribe()
    {
        if (turnManager != null) turnManager.EnemyChanged -= HandleEnemyChanged;
        if (enemy != null) enemy.EnemyHealth.Damaged -= HandleEnemyDamaged;
        BindShield(null);
        if (player != null)
        {
            player.PlayerHealth.Damaged -= HandlePlayerDamaged;
            player.PlayerHealth.Healed -= HandlePlayerHealed;
            if (playerShield != null) playerShield.Absorbed -= HandleShieldAbsorbed;
            if (player.MomentumSystem != null)
            {
                player.MomentumSystem.MomentumChanged -= HandleMomentumChanged;
                player.MomentumSystem.MomentumCapped -= HandleMomentumCapped;
                player.MomentumSystem.MomentumBlocked -= HandleMomentumBlocked;
                player.MomentumSystem.PerfectCombo -= HandlePerfectCombo;
            }
        }
        if (executor != null)
        {
            executor.GuardBroken -= HandleGuardBroken;
            executor.EffectApplied -= HandleEffectApplied;
            executor.ChainStarted -= HandleChainStarted;
        }
    }

    // ---------- Event handlers ----------

    private void HandleChainStarted(IReadOnlyList<ChainAction> actions) => chainHits = 0;

    // Only the look changes with the hit count: the number shown is the damage the enemy really took.
    private void HandleEnemyDamaged(float amount)
    {
        int step = 0;
        if (executor != null && executor.IsRunning) step = Mathf.Min(chainHits++, climbMaxSteps);
        Color color = step == 0 ? skin.text : step == 1 ? skin.torchLight : skin.torch;
        Spawn(EnemyPoint(), $"{Mathf.RoundToInt(amount)}", color, skin.fontLarge * (1f + step * climbSizePercent), Random.Range(-40f, 40f),
              1.4f + step * climbPopStep);
    }
    private void HandlePlayerDamaged(float amount) => Spawn(PlayerPoint(), $"-{Mathf.RoundToInt(amount)}", skin.dangerLight, skin.fontLarge, 0f);
    // Damage the Shield took: steel grey, a bit left so a red HP number of the same hit doesn't cover it.
    private void HandleShieldAbsorbed(int amount) => Spawn(PlayerPoint(), $"-{amount}", skin.text, skin.fontLarge, -50f);
    private void HandlePlayerHealed(float amount) => Spawn(PlayerPoint(), $"+{Mathf.RoundToInt(amount)}", skin.heal, skin.fontLarge, 0f);
    private void HandleShieldBlocked() => Spawn(EnemyPoint(), "BLOCKED", skin.text, skin.fontLarge, Random.Range(-40f, 40f));
    private void HandleGuardBroken() => Spawn(EnemyPoint() + Vector3.up * 0.8f, "GUARD BREAK", skin.torchLight, skin.fontLarge, 0f);

    private void HandleMomentumChanged(int value, int delta)
    {
        // The flying "+N ★" (MomentumGainFxView) replaces this text when it is in the scene.
        if (delta > 0 && !MomentumGainFxView.Exists) Spawn(PlayerPoint() + Vector3.up * 0.6f, $"+{delta} <color=#b783ff>MOMENTUM</color>", skin.momentumLight, skin.fontMedium, -60f);
    }

    private void HandleMomentumBlocked(int lostAmount) =>   // Loop curse
        Spawn(PlayerPoint() + Vector3.up * 0.6f, "NO MOMENTUM", skin.textDim, skin.fontSmall, -60f);

    private void HandleMomentumCapped(int lostAmount) =>
        Spawn(PlayerPoint() + Vector3.up * 1.2f, "MOMENTUM MAX", skin.momentumLight, skin.fontMedium, 60f);

    // Gold PERFECT! above the player's head: pops in big, holds, then rises and fades (the +★ flies on its own).
    private void HandlePerfectCombo(int gain) =>
        SpawnBanner(PlayerPoint() + Vector3.up * perfectHeight, "PERFECT!", skin.torchLight, skin.fontLarge * perfectSizeScale);

    private void HandleEffectApplied(ChainAction action)
    {
        string label = ChainExecutor.IsLoop(action.Data) ? GetLoopLabel(action) : GetEffectLabel(action.Data);
        if (!string.IsNullOrEmpty(label)) Spawn(PlayerPoint() + Vector3.up * 0.4f, label, skin.GetTypeColor(action.Data), skin.fontMedium, 0f);
    }

    private string GetLoopLabel(ChainAction action)
    {
        if (executor == null || executor.CurrentActionIndex <= 0 || action.Cards.Count == 0) return "NOTHING TO LOOP";
        return "LOOP!\n<color=#c64524>" + LoopCurses.Text(action.Cards[0].Curse) + "</color>";
    }

    private static string GetEffectLabel(CardDataSO data)
    {
        if (data.CardType == CardType.Defense)
        {
            List<string> parts = new List<string>();
            if (data.ShieldAmount > 0) parts.Add($"+{data.ShieldAmount} SHIELD");
            if (data.DamageReduction > 0f) parts.Add($"-{Mathf.RoundToInt(data.DamageReduction * 100f)}% DMG");
            if (data.PostureGainBonus > 0f) parts.Add($"POSTURE +{Mathf.RoundToInt(data.PostureGainBonus * 100f)}%");
            if (data.DeflectWindowBonus > 0f) parts.Add($"DEFLECT TIME +{CardDataSO.FormatSeconds(data.DeflectWindowBonus)}");
            if (data.TapDeflectsHeavy) parts.Add("TAP BLOCKS HEAVY");
            return string.Join("\n", parts);
        }

        switch (data.BuffKind)
        {
            case BuffKind.Sharpen:   // chain buff (27/10)
                string damage = data.BuffValue > 0 ? $"CHAIN DAMAGE +{data.BuffValue}%" : null;
                string posture = data.PosturePerHit > 0 ? $"+{data.PosturePerHit} POSTURE PER HIT" : null;
                return damage != null && posture != null ? damage + "\n" + posture : damage != null ? damage : posture;
            case BuffKind.Momentum: return $"+{data.BuffValue} MOMENTUM PER DEFLECT";
            case BuffKind.Draw: return $"+{data.BuffValue} {(data.BuffValue == 1 ? "CARD" : "CARDS")} NEXT TURN";
            case BuffKind.Recycle: return $"RESHUFFLE\n+{data.BuffValue} {(data.BuffValue == 1 ? "CARD" : "CARDS")} NEXT TURN";
            case BuffKind.Regen: return $"REGEN +{data.RegenPerTurn} x{data.RegenTurns} TURNS";
            case BuffKind.Empower:
                string bonus = data.GetBoostText(false);
                string next = data.BoostedHits > 1 ? $"NEXT {data.BoostedHits} HITS {bonus}" : $"NEXT HIT {bonus}";
                return data.LastingSharpen > 0 ? $"+{data.LastingSharpen} DMG PER HIT\n{next}" : next;   // Fury
            default: return null;   // Heal shows its own number
        }
    }

    // ---------- Spawning ----------

    private Vector3 EnemyPoint() => enemy != null ? enemy.transform.position + enemyOffset : Vector3.zero;
    private Vector3 PlayerPoint() => player != null ? player.transform.position + playerOffset : Vector3.zero;

    public void Spawn(Vector3 worldPosition, string text, Color color, float size, float xJitter, float pop = 1.4f)
    {
        if (template == null || Camera.main == null) return;

        RectTransform root = (RectTransform)transform;
        Vector2 screen = RectTransformUtility.WorldToScreenPoint(Camera.main, worldPosition);
        RectTransformUtility.ScreenPointToLocalPointInRectangle(root, screen, null, out Vector2 local);
        local.x += xJitter;

        TMP_Text label = pool.Count > 0 ? pool.Pop() : Instantiate(template, transform);
        label.gameObject.SetActive(true);
        label.text = text;
        label.color = color;
        label.fontSize = size;
        label.alpha = 1f;
        label.rectTransform.anchoredPosition = local;
        label.rectTransform.localScale = Vector3.one * pop;
        label.transform.SetAsLastSibling();

        Sequence sequence = DOTween.Sequence().SetUpdate(true).SetLink(label.gameObject);
        sequence.Append(label.rectTransform.DOScale(1f, 0.12f).SetEase(Ease.OutBack));
        sequence.Join(label.rectTransform.DOAnchorPosY(local.y + rise, lifetime).SetEase(Ease.OutCubic));
        sequence.Insert(lifetime * 0.6f, label.DOFade(0f, lifetime * 0.4f));
        sequence.OnComplete(() =>
        {
            label.gameObject.SetActive(false);
            pool.Push(label);
        });
    }

    // A word that stays a moment: pop 1.6 -> 1 (back-out 0.18 s), hold, rise 50 + fade 0.35 s. Real time.
    private void SpawnBanner(Vector3 worldPosition, string text, Color color, float size)
    {
        if (template == null || Camera.main == null) return;
        RectTransform root = (RectTransform)transform;
        Vector2 screen = RectTransformUtility.WorldToScreenPoint(Camera.main, worldPosition);
        RectTransformUtility.ScreenPointToLocalPointInRectangle(root, screen, null, out Vector2 local);

        TMP_Text label = pool.Count > 0 ? pool.Pop() : Instantiate(template, transform);
        label.gameObject.SetActive(true);
        label.text = text;
        label.color = color;
        label.fontSize = size;
        label.alpha = 1f;
        label.rectTransform.anchoredPosition = local;
        label.rectTransform.localScale = Vector3.one * 1.6f;
        label.transform.SetAsLastSibling();

        Sequence sequence = DOTween.Sequence().SetUpdate(true).SetLink(label.gameObject);
        sequence.Append(label.rectTransform.DOScale(1f, 0.18f).SetEase(Ease.OutBack));
        sequence.AppendInterval(perfectHold);
        sequence.Append(label.rectTransform.DOAnchorPosY(local.y + 50f, 0.35f).SetEase(Ease.InCubic));
        sequence.Join(label.DOFade(0f, 0.35f));
        sequence.OnComplete(() =>
        {
            label.gameObject.SetActive(false);
            pool.Push(label);
        });
    }

    public static void Toast(string message)
    {
        if (instance != null) instance.ShowToast(message);
    }

    private void ShowToast(string message)
    {
        if (toastText == null) return;

        toastSequence?.Kill();
        toastText.text = message;
        toastText.alpha = 1f;
        toastText.rectTransform.localScale = Vector3.one * 1.15f;
        toastSequence = DOTween.Sequence().SetUpdate(true).SetLink(toastText.gameObject)
            .Append(toastText.rectTransform.DOScale(1f, 0.1f))
            .AppendInterval(1.2f)
            .Append(toastText.DOFade(0f, 0.3f));
    }

    // ---------- Default layout ----------

    public void BuildDefaultLayout(CombatUISkinSO uiSkin)
    {
        skin = uiSkin;
        UIFactory.DestroyChildren(transform);
        UIFactory.Stretch((RectTransform)transform);

        template = UIFactory.CreateText("TextTemplate", transform, skin, "12", skin.fontLarge, skin.text);
        template.rectTransform.sizeDelta = new Vector2(600f, 120f);
        template.textWrappingMode = TextWrappingModes.NoWrap;
        template.gameObject.SetActive(false);

        toastText = UIFactory.CreateText("Toast", transform, skin, "", skin.fontMedium, skin.torchLight);
        UIFactory.Place(toastText.rectTransform, UIFactory.Bottom, new Vector2(0f, 380f), new Vector2(1000f, 60f));
        toastText.alpha = 0f;

        GraphicRaycasterOff(transform);
    }

    // Floating texts never block clicks.
    private static void GraphicRaycasterOff(Transform root)
    {
        CanvasGroup group = root.GetComponent<CanvasGroup>();
        if (group == null) group = root.gameObject.AddComponent<CanvasGroup>();
        group.blocksRaycasts = false;
        group.interactable = false;
    }
}
