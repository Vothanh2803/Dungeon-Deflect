using System;
using UnityEngine;

[RequireComponent(typeof(Health))]
public class EnemyShield : MonoBehaviour
{
    [Tooltip("Shields it can stack (1 for now). The count shows left of the shield icon on the HP bar.")]
    [SerializeField, Min(1)] private int maxCharges = 1;

    private Health health;
    private int charges;

    public bool IsUp => charges > 0;
    public int Charges => charges;

    public event Action Raised;
    public event Action Blocked;   // one blocked hit, or the blocked Counter
    public event Action Broken;    // one shield lost (IsUp stays true while others are left)
    public event Action<int> ChargesChanged;

    private void Awake()
    {
        health = GetComponent<Health>();
    }

    private void OnEnable()
    {
        if (health != null) health.Died += HandleDied;
    }

    private void OnDisable()
    {
        if (health != null) health.Died -= HandleDied;
    }

    public void Raise()
    {
        if (charges >= maxCharges) return;
        charges++;
        Raised?.Invoke();
        ChargesChanged?.Invoke(charges);
    }

    public void Block()
    {
        if (IsUp) Blocked?.Invoke();
    }

    public void Break()
    {
        if (charges <= 0) return;
        charges--;
        Broken?.Invoke();
        ChargesChanged?.Invoke(charges);
    }

    private void HandleDied()
    {
        if (charges <= 0) return;
        charges = 1;   // one break fx for all of them
        Break();
    }
}
