using System.Collections;
using UnityEngine;
using System;

public class EnemyAttackController : MonoBehaviour
{
    [SerializeField] private ComboDataSO[] comboDataList;
    [SerializeField] private ComboDataSO currentComboData;
    [SerializeField] private Animator animator;

    private Coroutine comboCoroutine;
    private bool stopRequested = false;

    public event Action<AttackDataSO> AttackHit;
    public event Action EnemyComboFinished;

    private void Awake()
    {
        if (animator == null) animator = GetComponent<Animator>();
    }

    private ComboDataSO ChooseRandomCombo()
    {
        int index = UnityEngine.Random.Range(0, comboDataList.Length);
        return comboDataList[index];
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
            if (!stopRequested) AttackHit?.Invoke(attackData);

            yield return new WaitForSeconds(animClip.length - hitTime);
            animator.Play("Idle");
            yield return new WaitForSeconds(step.RecoveryAfterAttack);
        }

        comboCoroutine = null;

        if (!stopRequested) EnemyComboFinished?.Invoke();
    }
}
