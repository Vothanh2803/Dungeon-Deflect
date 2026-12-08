using System.Collections;
using UnityEngine;
using System;

public class EnemyAttackController : MonoBehaviour
{
    [SerializeField] private ComboDataSO[] comboDataList;
    [SerializeField] private ComboDataSO currentComboData;
    [SerializeField] private Animator animator;
    [SerializeField] private string enemyName;

    [Tooltip("Animation + timing speed of this enemy (the Animator and every wait of its combos). Tutorial Goblin: 0.8 " +
             "(slower = easier to read). 1 = normal.")]
    [SerializeField, Range(0.3f, 2f)] private float animationSpeed = 1f;

    [Header("Combo Selection")]
    [SerializeField, Min(0.01f)] private float baseWeight = 1f;
    [SerializeField, Range(0f, 1f)] private float usedWeightMultiplier = 0.3f;
    [SerializeField, Min(0f)] private float unusedWeightGain = 0.5f;
    [SerializeField, Min(0.01f)] private float minWeight = 0.05f;
    [SerializeField, Min(0.01f)] private float maxWeight = 3f;
    private float[] comboWeights;

    [Header("Counter QTE")]
    [Tooltip("When the attack gets countered, keep playing the attack this long before Stagger, so the blade hitting the shield is visible. " +
             "Scaled time (follows the animation, so it stays in sync during slow motion).")]
    [SerializeField, Min(0f)] private float staggerDelay = 0.12f;

    private Coroutine comboCoroutine;
    public bool IsComboRunning => comboCoroutine != null;   // pause is refused meanwhile (developer 05/11)
    private ComboDataSO queuedCombo;   // played by the next PlayRandomCombo instead of a random one (tutorial)
    private bool stopRequested = false;

    // Counter QTE: the combo waits while isHeld; enemy reactions (stagger / recover / hurt) run in their own coroutine.
    private bool isHeld;
    private Coroutine reactionCoroutine;

    // Raise Shield steps (AttackDataSO.RaisesShield). Null for enemies without a shield.
    private EnemyShield shield;
    // Combo clips (AttackDataSO.IsComboClip, 27/10): one runtime step per hit, built once per clip.
    private readonly System.Collections.Generic.Dictionary<AttackDataSO, ComboStep[]> comboClipHits =
        new System.Collections.Generic.Dictionary<AttackDataSO, ComboStep[]>();
    // ComboDataSO.PostureFullWeight: picks change while the Posture bar is full.
    private EnemyPosture posture;

    public float AnimationSpeed => animationSpeed;
    // The sprite the clips animate (HeavyMarkView reads its frame to place the blood mark).
    public SpriteRenderer BodySprite => animator != null ? animator.GetComponent<SpriteRenderer>() : GetComponent<SpriteRenderer>();

    // Seconds from the attack start to its hit, at this enemy's speed (SFX, tutorial hints).
    public float GetHitDelay(AttackDataSO attack, int hit) => attack.GetHitTime(hit) / animationSpeed;

    // Tutorial: asked when a combo ends normally; a combo returned here plays at once in the same Enemy turn
    // (null = the turn ends as usual).
    public Func<ComboDataSO> NextComboInTurn { get; set; }
    // Extra rest (seconds, x animationSpeed) before a combo replayed by NextComboInTurn (tutorial).
    public float RepeatRest { get; set; }

    public event Action<ComboStep> AttackStarted;   // the attack animation starts (SFX: the swing sound leads the hit)
    public event Action<ComboStep> AttackHit;   // the step carries AttackData + CanCounter
    public event Action EnemyComboFinished;
    public float CurrentDamageScale => currentComboData != null ? currentComboData.DamageScale : 1f;   // ComboDataSO
    public ComboDataSO PlannedCombo => queuedCombo;   // the next combo, once planned (intent) or queued (tutorial)
    public event Action<int> ComboStarted;   // a combo starts: how many hits it will send (27/10: the PERFECT reward)

    private void Awake()
    {
        if (animator == null) animator = GetComponent<Animator>();
        if (animator != null) animator.speed = animationSpeed;
        shield = GetComponent<EnemyShield>();
        posture = GetComponent<EnemyPosture>();

        enemyName = gameObject.name.Replace("(Clone)", "").Trim();
    }

    private void ResetComboWeights()
    {
        comboWeights = new float[comboDataList.Length];
        for (int i = 0; i < comboWeights.Length; i++) comboWeights[i] = baseWeight;
    }

    // Weight of combo i for this pick: the rotation weight x the combo's own Pick Weight (x Posture Full Weight while
    // the bar is full).
    private float PickWeightOf(int i)
    {
        ComboDataSO combo = comboDataList[i];
        if (combo == null) return 0f;
        float weight = comboWeights[i] * combo.PickWeight;
        if (posture != null && posture.IsFull) weight *= combo.PostureFullWeight;
        return weight;
    }

    private ComboDataSO ChooseRandomCombo()
    {
        if (comboWeights == null || comboWeights.Length != comboDataList.Length) ResetComboWeights();

        float total = 0f;
        for (int i = 0; i < comboWeights.Length; i++) total += PickWeightOf(i);

        float roll = UnityEngine.Random.Range(0f, total);
        int chosen = comboWeights.Length - 1;
        for (int i = 0; i < comboWeights.Length; i++)
        {
            float weight = PickWeightOf(i);
            if (roll < weight) { chosen = i; break; }
            roll -= weight;
        }

        UpdateComboWeights(chosen);
        return comboDataList[chosen];
    }

    private void UpdateComboWeights(int usedIndex)
    {
        for (int i = 0; i < comboWeights.Length; i++)
        {
            if (i == usedIndex) comboWeights[i] *= usedWeightMultiplier;
            else comboWeights[i] += unusedWeightGain;

            comboWeights[i] = Mathf.Clamp(comboWeights[i], minWeight, maxWeight);
        }
    }

    public void PlayRandomCombo()
    {
        if (comboCoroutine != null)
        {
            return;
        }

        bool hasList = comboDataList != null && comboDataList.Length > 0;
        if (queuedCombo == null && !hasList)
        {
            EnemyComboFinished?.Invoke();
            return;
        }

        currentComboData = queuedCombo != null ? queuedCombo : ChooseRandomCombo();
        queuedCombo = null;
        stopRequested = false;
        isHeld = false;
        comboCoroutine = StartCoroutine(PlayComboRoutine(currentComboData));
    }

    public void StopCombo()
    {
        stopRequested = true;
        isHeld = false;   // let a held combo exit
    }

    // ---------- Counter QTE (called by EnemyTurnManager) ----------

    // QTE opened: pause the combo right after the countered hit, play Stagger -> StaggerLoop.
    public void HoldForCounter()
    {
        isHeld = true;
        StartReaction(StaggerRoutine());
    }

    // QTE failed: Recover -> Idle, then the combo continues.
    public void ResumeAfterCounterMissed()
    {
        StartReaction(RecoverRoutine());
    }

    // QTE succeeded: the combo is over. Keep staggering until the counter hits (PlayHurt).
    public void EndComboByCounter()
    {
        stopRequested = true;
        isHeld = false;
    }

    // Counter hit frame: Hurt -> Idle -> end the enemy turn. Death instead if the counter killed the enemy.
    public void PlayHurt(bool isDead)
    {
        StartReaction(HurtRoutine(isDead, true));
    }

    // Player turn (card attack hit): Hurt -> Idle, the turn does NOT end. Death if the hit killed the enemy.
    public void PlayHitReaction(bool isDead)
    {
        StartReaction(HurtRoutine(isDead, false));
    }

    // Shield up: a card hit (endsEnemyTurn false) or the Counter (true) was blocked. Block -> Idle instead of Hurt.
    public void PlayBlock(bool endsEnemyTurn)
    {
        StartReaction(BlockRoutine(endsEnemyTurn));
    }

    // Enemy intent (27/10): the next combo is picked at the start of the Player turn (EnemyTurnManager) and locked: the
    // Enemy turn plays exactly it (PlayRandomCombo takes the queued combo). A combo already queued (tutorial) is kept.
    public ComboDataSO PlanNextCombo()
    {
        if (queuedCombo == null && comboDataList != null && comboDataList.Length > 0) queuedCombo = ChooseRandomCombo();
        return queuedCombo;
    }

    // Total damage of a combo as it will hit (Damage Scale included, before the player's Shield / Defense cards) and
    // whether any of its hits is Heavy.
    public static void Describe(ComboDataSO combo, out int damage, out bool hasHeavy)
    {
        damage = 0;
        hasHeavy = false;
        if (combo == null || combo.ComboSteps == null) return;
        float scale = combo.DamageScale;
        foreach (ComboStep step in combo.ComboSteps)
        {
            AttackDataSO attack = step != null ? step.AttackData : null;
            if (attack == null || attack.RaisesShield) continue;
            if (attack.IsComboClip)
            {
                for (int i = 0; i < attack.ComboHitCount; i++)
                {
                    ComboHit hit = attack.GetComboHit(i);
                    damage += Scaled(hit.Damage, scale);
                    hasHeavy |= hit.AttackType == AttackType.Heavy;
                }
                continue;
            }
            damage += Scaled(attack.Damage, scale) * attack.HitCount;
            hasHeavy |= attack.AttackType == AttackType.Heavy;
        }
    }

    // Same rounding as PlayerDefense.GetComboDamage.
    private static int Scaled(float damage, float scale) =>
        Mathf.RoundToInt(Mathf.Approximately(scale, 1f) ? damage : Mathf.Max(1f, Mathf.Round(damage * scale)));

    // Tutorial: the next Enemy turn plays this combo (once), not a random one.
    public void QueueCombo(ComboDataSO combo)
    {
        queuedCombo = combo;
    }

    private IEnumerator PlayComboRoutine(ComboDataSO comboData, float extraRest = 0f) {
        ComboStarted?.Invoke(CountHits(comboData));
        yield return Wait(1f + extraRest); //sau khi player danh xong thi doi 1 khoang thoi gian enemy moi danh, tam thoi fix nhu vay, sau nay sua sau

        for (int stepIndex = 0; stepIndex < comboData.ComboSteps.Length; stepIndex++)
        {
            ComboStep step = comboData.ComboSteps[stepIndex];
            if (stopRequested) break;

            AttackDataSO attackData = step.AttackData;
            if (attackData.RaisesShield)
            {
                yield return RaiseShieldRoutine(attackData);
                if (stopRequested) break;
                yield return Wait(step.RecoveryAfterAttack);
                continue;
            }
            if (attackData.IsComboClip)
            {
                yield return ComboClipRoutine(attackData);
                if (stopRequested) break;
                yield return Wait(step.RecoveryAfterAttack);
                continue;
            }

            AnimationClip animClip = attackData.AnimClip;
            string animName = animClip.name;
            // normalizedTime 0: restart even when the same attack is already playing (chained L5 -> L5), else
            // Play() keeps the running state and the second attack has no animation.
            animator.Play(animName, 0, 0f);
            AttackStarted?.Invoke(step);

            // One clip can hold several hits (AttackDataSO.extraHitTimes): each one is its own deflect.
            float hitTime = 0f;
            bool wasHeld = false;
            for (int hit = 0; hit < attackData.HitCount; hit++)
            {
                float nextHit = Mathf.Clamp(attackData.GetHitTime(hit), hitTime, animClip.length);
                yield return Wait(nextHit - hitTime);
                hitTime = nextHit;
                if (stopRequested) break;
                AttackHit?.Invoke(step);

                // A charged deflect on a Can Counter step opens the QTE in the same frame -> HoldForCounter() sets isHeld.
                while (isHeld)
                {
                    wasHeld = true;
                    yield return null;
                }
                if (wasHeld) break;   // after a counter (missed: Recover is back to Idle) the rest of the clip is skipped
            }
            if (stopRequested) break;

            if (!wasHeld)   // after a missed counter the Recover reaction already went back to Idle
            {
                // Chain: a next attack cuts this one's recovery (no Idle in between). The recovery keeps playing
                // during Recovery After Attack, then the next attack starts from its first frame.
                bool hasNextStep = stepIndex < comboData.ComboSteps.Length - 1;
                float chainOutTime = attackData.ChainOutTime;
                if (hasNextStep && chainOutTime > hitTime && chainOutTime < animClip.length)
                {
                    yield return Wait(chainOutTime - hitTime);
                }
                else
                {
                    yield return Wait(animClip.length - hitTime);
                    PlayState("Idle");
                }
            }
            yield return Wait(step.RecoveryAfterAttack);
        }

        comboCoroutine = null;
        if (stopRequested) yield break;

        ComboDataSO again = NextComboInTurn != null ? NextComboInTurn() : null;
        if (again != null)
        {
            currentComboData = again;
            comboCoroutine = StartCoroutine(PlayComboRoutine(again, RepeatRest));
            yield break;
        }
        EnemyComboFinished?.Invoke();
    }

    // Hits a combo sends (one AttackHit each): every hit of a combo clip, every hit of an attack, none for Raise Shield.
    public static int CountHits(ComboDataSO combo)
    {
        if (combo == null || combo.ComboSteps == null) return 0;
        int hits = 0;
        foreach (ComboStep step in combo.ComboSteps)
        {
            AttackDataSO attack = step != null ? step.AttackData : null;
            if (attack == null || attack.RaisesShield) continue;
            hits += attack.IsComboClip ? attack.ComboHitCount : attack.HitCount;
        }
        return hits;
    }

    // COMBO CLIP (27/10, Bone Knight C1-C4): the whole combo is ONE clip. It plays once; every hit is sent as its own
    // step (runtime AttackData with that hit's type / damage, Can Counter of the hit): AttackStarted right after the
    // previous hit (or at the clip start) with HitTime = the time left to the hit, then AttackHit on the hit - so the
    // SFX, the heavy blood mark, the deflect, Posture and Momentum treat each hit like a normal attack. A countered
    // hit ends the clip (missed counter: Recover is back to Idle).
    private IEnumerator ComboClipRoutine(AttackDataSO clipData)
    {
        AnimationClip animClip = clipData.AnimClip;
        float clipLength = animClip != null ? animClip.length : 0f;
        if (animClip != null) animator.Play(animClip.name, 0, 0f);

        ComboStep[] hits = GetComboClipHits(clipData);
        float clipTime = 0f;
        for (int i = 0; i < hits.Length; i++)
        {
            float hitTime = Mathf.Clamp(clipData.GetComboHit(i).Time, clipTime, Mathf.Max(clipTime, clipLength));
            AttackStarted?.Invoke(hits[i]);
            yield return Wait(hitTime - clipTime);
            clipTime = hitTime;
            if (stopRequested) yield break;
            AttackHit?.Invoke(hits[i]);

            bool wasHeld = false;
            while (isHeld)
            {
                wasHeld = true;
                yield return null;
            }
            if (wasHeld || stopRequested) yield break;
        }
        if (clipLength > clipTime) yield return Wait(clipLength - clipTime);
        PlayState("Idle");
    }

    private ComboStep[] GetComboClipHits(AttackDataSO clipData)
    {
        if (comboClipHits.TryGetValue(clipData, out ComboStep[] hits)) return hits;
        hits = new ComboStep[clipData.ComboHitCount];
        float previous = 0f;
        for (int i = 0; i < hits.Length; i++)
        {
            ComboHit hit = clipData.GetComboHit(i);
            AttackDataSO data = AttackDataSO.CreateComboHit(clipData, i, Mathf.Max(0f, hit.Time - previous));
            hits[i] = new ComboStep(data, 0f, hit.AttackType == AttackType.Heavy && hit.CanCounter);
            previous = Mathf.Max(previous, hit.Time);
        }
        comboClipHits.Add(clipData, hits);
        return hits;
    }

    private void OnDestroy()
    {
        foreach (ComboStep[] hits in comboClipHits.Values)
            foreach (ComboStep hit in hits)
                if (hit.AttackData != null) Destroy(hit.AttackData);
        comboClipHits.Clear();
    }

    // "Raise Shield" step: no hit, no warning, no deflect (AttackStarted / AttackHit are not sent). The shield goes up
    // at Hit Time, then the clip ends -> Idle.
    private IEnumerator RaiseShieldRoutine(AttackDataSO attackData)
    {
        AnimationClip animClip = attackData.AnimClip;
        float clipLength = animClip != null ? animClip.length : 0f;
        if (animClip != null) animator.Play(animClip.name, 0, 0f);

        float raiseTime = Mathf.Clamp(attackData.HitTime, 0f, clipLength);
        if (raiseTime > 0f) yield return Wait(raiseTime);
        if (stopRequested) yield break;

        if (shield != null) shield.Raise();
        else Debug.LogWarning($"EnemyAttackController: {enemyName} has a Raise Shield step but no EnemyShield", this);

        if (clipLength > raiseTime) yield return Wait(clipLength - raiseTime);
        PlayState("Idle");
    }

    // ---------- Reactions ----------

    private void StartReaction(IEnumerator routine)
    {
        if (reactionCoroutine != null) StopCoroutine(reactionCoroutine);
        reactionCoroutine = StartCoroutine(routine);
    }

    private IEnumerator StaggerRoutine()
    {
        // Let the countered hit land first (blade on the shield), then stagger.
        if (staggerDelay > 0f) yield return Wait(staggerDelay);

        if (PlayState("Stagger")) yield return Wait(GetClipLength("Stagger"));
        if (isHeld) PlayState("StaggerLoop");
        reactionCoroutine = null;
    }

    private IEnumerator RecoverRoutine()
    {
        if (PlayState("Recover")) yield return Wait(GetClipLength("Recover"));
        PlayState("Idle");
        isHeld = false;   // combo continues
        reactionCoroutine = null;
    }

    private IEnumerator HurtRoutine(bool isDead, bool endsEnemyTurn)
    {
        if (isDead)
        {
            PlayState("Death");
            reactionCoroutine = null;
            yield break;
        }

        string hurtState = PlayState("Hurt") ? "Hurt" : (PlayState("Stagger") ? "Stagger" : null);   // Goblin has no Hurt yet
        if (hurtState != null) yield return Wait(GetClipLength(hurtState));

        PlayState("Idle");
        reactionCoroutine = null;
        if (endsEnemyTurn) EnemyComboFinished?.Invoke();   // counter ends the enemy turn
    }

    private IEnumerator BlockRoutine(bool endsEnemyTurn)
    {
        string blockState = HasState("Block") ? "Block" : (HasState("Hurt") ? "Hurt" : null);   // only the Warden has Block
        if (blockState != null)
        {
            PlayState(blockState);
            yield return Wait(GetClipLength(blockState));
        }

        PlayState("Idle");
        reactionCoroutine = null;
        if (endsEnemyTurn) EnemyComboFinished?.Invoke();   // blocked counter: the enemy turn ends like after a Hurt
    }

    private bool HasState(string action) => animator.HasState(0, Animator.StringToHash($"{action}_{enemyName}"));

    private WaitForSeconds Wait(float seconds) => new WaitForSeconds(seconds / animationSpeed);

    // State names are "<Action>_<EnemyName>", e.g. Hurt_DarkKnight. Returns false (with a warning) if missing.
    private bool PlayState(string action)
    {
        string stateName = $"{action}_{enemyName}";
        int hash = Animator.StringToHash(stateName);
        if (!animator.HasState(0, hash))
        {
            Debug.LogWarning($"EnemyAttackController: Animator has no state '{stateName}'", this);
            return false;
        }
        animator.Play(hash, 0, 0f);
        return true;
    }

    // Clip names match state names in this project.
    private float GetClipLength(string action)
    {
        string clipName = $"{action}_{enemyName}";
        foreach (AnimationClip clip in animator.runtimeAnimatorController.animationClips)
            if (clip.name == clipName) return clip.length;
        return 0f;
    }
}
