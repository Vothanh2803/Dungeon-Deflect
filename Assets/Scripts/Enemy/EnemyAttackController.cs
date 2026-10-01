using System.Collections;
using UnityEngine;
using System;

public class EnemyAttackController : MonoBehaviour
{
    [SerializeField] private ComboDataSO[] comboDataList;
    [SerializeField] private ComboDataSO currentComboData;
    [SerializeField] private Animator animator;

    private Coroutine comboCoroutine;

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
        comboCoroutine = StartCoroutine(PlayComboRoutine(currentComboData));
    }

    private IEnumerator PlayComboRoutine(ComboDataSO comboData) {
        yield return new WaitForSeconds(1f); //sau khi player danh xong thi doi 1 khoang thoi gian enemy moi danh, tam thoi fix nhu vay, sau nay sua sau

        foreach (ComboStep step in comboData.ComboSteps)
        {
            AttackDataSO attackData = step.AttackData;
            AnimationClip animClip = attackData.AnimClip;
            string animName = animClip.name;
            animator.Play(animName);

            float hitTime = Mathf.Clamp(attackData.HitTime, 0f, animClip.length);
            yield return new WaitForSeconds(hitTime);
            AttackHit?.Invoke(attackData);

            yield return new WaitForSeconds(animClip.length - hitTime);
            yield return new WaitForSeconds(step.RecoveryAfterAttack);
        }

        animator.Play("Idle");
        comboCoroutine = null;

        EnemyComboFinished?.Invoke();
    }
}
