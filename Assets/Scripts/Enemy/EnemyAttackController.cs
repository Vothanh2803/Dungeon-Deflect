using System.Collections;
using UnityEngine;
using System;

public class EnemyAttackController : MonoBehaviour
{
    [SerializeField] private ComboDataSO[] comboDataList;
    [SerializeField] private ComboDataSO currentComboData;
    [SerializeField] private Animator animator;
    [SerializeField] private string enemyName;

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
    private bool stopRequested = false;

    // Counter QTE: the combo waits while isHeld; enemy reactions (stagger / recover / hurt) run in their own coroutine.
    private bool isHeld;
    private Coroutine reactionCoroutine;

    public event Action<ComboStep> AttackHit;   // the step carries AttackData + CanCounter
    public event Action EnemyComboFinished;

    private void Awake()
    {
        if (animator == null) animator = GetComponent<Animator>();

        enemyName = gameObject.name.Replace("(Clone)", "").Trim();
    }

    private void ResetComboWeights()
    {
        comboWeights = new float[comboDataList.Length];
        for (int i = 0; i < comboWeights.Length; i++) comboWeights[i] = baseWeight;
    }

    private ComboDataSO ChooseRandomCombo()
    {
        if (comboWeights == null || comboWeights.Length != comboDataList.Length) ResetComboWeights();

        float total = 0f;
        for (int i = 0; i < comboWeights.Length; i++) total += comboWeights[i];

        float roll = UnityEngine.Random.Range(0f, total);
        int chosen = comboWeights.Length - 1;
        for (int i = 0; i < comboWeights.Length; i++)
        {
            if (roll < comboWeights[i]) { chosen = i; break; }
            roll -= comboWeights[i];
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

        if (comboDataList == null || comboDataList.Length == 0)
        {
            EnemyComboFinished?.Invoke();
            return;
        }

        currentComboData = ChooseRandomCombo();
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
        StartReaction(HurtRoutine(isDead));
    }

    private IEnumerator PlayComboRoutine(ComboDataSO comboData) {
        yield return new WaitForSeconds(1f); //sau khi player danh xong thi doi 1 khoang thoi gian enemy moi danh, tam thoi fix nhu vay, sau nay sua sau

        foreach (ComboStep step in comboData.ComboSteps)
        {
            if (stopRequested) break;

            AttackDataSO attackData = step.AttackData;
            AnimationClip animClip = attackData.AnimClip;
            string animName = animClip.name;
            animator.Play(animName);

            float hitTime = Mathf.Clamp(attackData.HitTime, 0f, animClip.length);
            yield return new WaitForSeconds(hitTime);
            if (!stopRequested) AttackHit?.Invoke(step);

            // A charged deflect on a Can Counter step opens the QTE in the same frame -> HoldForCounter() sets isHeld.
            bool wasHeld = false;
            while (isHeld)
            {
                wasHeld = true;
                yield return null;
            }
            if (stopRequested) break;

            if (!wasHeld)   // after a missed counter the Recover reaction already went back to Idle
            {
                yield return new WaitForSeconds(animClip.length - hitTime);
                PlayState("Idle");
            }
            yield return new WaitForSeconds(step.RecoveryAfterAttack);
        }

        comboCoroutine = null;

        if (!stopRequested) EnemyComboFinished?.Invoke();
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
        if (staggerDelay > 0f) yield return new WaitForSeconds(staggerDelay);

        if (PlayState("Stagger")) yield return new WaitForSeconds(GetClipLength("Stagger"));
        if (isHeld) PlayState("StaggerLoop");
        reactionCoroutine = null;
    }

    private IEnumerator RecoverRoutine()
    {
        if (PlayState("Recover")) yield return new WaitForSeconds(GetClipLength("Recover"));
        PlayState("Idle");
        isHeld = false;   // combo continues
        reactionCoroutine = null;
    }

    private IEnumerator HurtRoutine(bool isDead)
    {
        if (isDead)
        {
            PlayState("Death");
            reactionCoroutine = null;
            yield break;
        }

        string hurtState = PlayState("Hurt") ? "Hurt" : (PlayState("Stagger") ? "Stagger" : null);   // Goblin has no Hurt yet
        if (hurtState != null) yield return new WaitForSeconds(GetClipLength(hurtState));

        PlayState("Idle");
        reactionCoroutine = null;
        EnemyComboFinished?.Invoke();   // counter ends the enemy turn
    }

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
