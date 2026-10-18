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
    public event Action<float> Damaged;   // amount actually lost (floating damage numbers)
    public event Action<float> Healed;    // amount actually healed

    private void Awake()
    {
        currentHP = maxHP;
    }

    public void TakeDamage(float damage)
    {
        if (IsDead || damage <= 0) return;

        float before = currentHP;
        currentHP = Mathf.Max(currentHP - damage, 0f);
        Damaged?.Invoke(before - currentHP);
        HealthChanged?.Invoke();

        if (IsDead) Died?.Invoke();
    }

    // Stage encounters with another max HP than the prefab: full HP at the new max.
    public void ResetMaxHP(float value)
    {
        maxHP = Mathf.Max(1f, value);
        currentHP = maxHP;
        HealthChanged?.Invoke();
    }

    public void Heal(float amount)
    {
        if (IsDead || amount <= 0f) return;

        float before = currentHP;
        currentHP = Mathf.Min(currentHP + amount, maxHP);
        if (currentHP <= before) return;   // already full: the card is still used, nothing happens

        Healed?.Invoke(currentHP - before);
        HealthChanged?.Invoke();
    }
}
