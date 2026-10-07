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

    private Coroutine comboCoroutine;
    private bool stopRequested = false;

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
        comboCoroutine = StartCoroutine(PlayComboRoutine(currentComboData));
    }

    public void StopCombo()
    {
        stopRequested = true;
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

            yield return new WaitForSeconds(animClip.length - hitTime);
            animator.Play($"Idle_{enemyName}");
            yield return new WaitForSeconds(step.RecoveryAfterAttack);
        }

        comboCoroutine = null;

        if (!stopRequested) EnemyComboFinished?.Invoke();
    }
}
