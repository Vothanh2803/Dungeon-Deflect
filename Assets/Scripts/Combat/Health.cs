using System;
using UnityEngine;

public class Health : MonoBehaviour
{
    [SerializeField] [Min(1f)] private float maxHP;
    private float currentHP;

    public float MaxHP => maxHP;
    public float CurrentHP => currentHP;
    public bool IsDead => (currentHP <= 0);

    public event Action HealthChanged;
    public event Action Died;

    private void Awake()
    {
        currentHP = maxHP;
    }

    public void TakeDamage(float damage)
    {
        if (IsDead || damage <= 0) return;

        currentHP = Mathf.Max(currentHP - damage, 0f);
        HealthChanged?.Invoke();

        if (IsDead) Died?.Invoke();
    }
}
