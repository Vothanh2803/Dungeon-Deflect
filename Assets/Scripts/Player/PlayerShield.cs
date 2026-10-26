using System;
using UnityEngine;

// Player Shield (developer 27/10): Bulwark and every Defense compile with card I (Thorn Shield, Steady Shield, Immovable)
// add Shield when the chain plays them. Shield takes the enemy's damage before the HP and STAYS (turns, next enemies)
// until it is used up. Cards stack it up to the player's max HP.
// Added by PlayerController.Awake (every scene has it, no rebuild). Views: PlayerShieldView (player HP bar),
// FloatingTextSpawner (grey "-6" when it absorbs a hit, "+6 SHIELD" when a card adds it).
[RequireComponent(typeof(Health))]
public class PlayerShield : MonoBehaviour
{
    private Health health;
    private int amount;

    public int Amount => amount;
    public int Max => health != null ? Mathf.RoundToInt(health.MaxHP) : 0;

    public event Action<int, int> AmountChanged;   // old, new
    public event Action<int> Absorbed;             // damage the shield took

    private void Awake()
    {
        health = GetComponent<Health>();
    }

    public void Add(int value)
    {
        if (value <= 0) return;
        int old = amount;
        amount = Mathf.Min(amount + value, Max);
        if (amount != old) AmountChanged?.Invoke(old, amount);
    }

    // Takes what it can of a hit; returns the damage left for the HP (0 = the shield took it all).
    public float Absorb(float damage)
    {
        if (amount <= 0 || damage <= 0f) return damage;
        int taken = Mathf.Min(amount, Mathf.CeilToInt(damage));
        int old = amount;
        amount -= taken;
        Absorbed?.Invoke(taken);
        AmountChanged?.Invoke(old, amount);
        return Mathf.Max(0f, damage - taken);
    }
}
