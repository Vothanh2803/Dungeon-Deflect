using System;
using UnityEngine;

// Enemy shield (Gate Warden "Raise Shield", claude/WARDEN_CONCEPT.md §7, 18/10).
// A combo step whose AttackData has "Raises Shield" puts it up at the step's Hit Time (EnemyAttackController).
// While it is up:
//   - the player's NEXT attack HIT deals 0 damage and gives no Momentum; the enemy plays Block instead of Hurt; the shield
//     breaks on that hit and the rest of the card / compile hits normally (developer 25/10; ChainExecutor);
//   - a Counter Attack is blocked the same way and breaks it (EnemyTurnManager; the Counter's Momentum is still gained);
//   - Guard Break cards (Cross Slash...) pierce it: normal damage, the shield breaks on their first hit.
// No time limit. Stacks up to Max Charges (developer 27/10, 1 for now): each Raise Shield adds one (none at the max), each
// blocked hit / Guard Break takes one. Defense / Buff cards don't touch it.
// Views: EnemyShieldView (enemy HP bar), FloatingTextSpawner ("BLOCKED"), the HP preview of the chain (ChainSystem).
[RequireComponent(typeof(Health))]
public class EnemyShield : MonoBehaviour
{
    [Tooltip("Shields it can stack (27/10: 1 for now). The count shows left of the shield icon on the HP bar.")]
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
