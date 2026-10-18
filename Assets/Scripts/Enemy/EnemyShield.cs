using System;
using UnityEngine;

// Enemy shield (Gate Warden "Raise Shield", claude/WARDEN_CONCEPT.md §7, 18/10).
// A combo step whose AttackData has "Raises Shield" puts it up at the step's Hit Time (EnemyAttackController).
// While it is up:
//   - the player's NEXT attack action (one card or a whole compile group, every hit of it) deals 0 damage and gives
//     no Momentum per hit; the enemy plays Block instead of Hurt; the shield breaks on the action's last hit (ChainExecutor);
//   - a Counter Attack is blocked the same way and breaks it (EnemyTurnManager; the Counter's Momentum is still gained);
//   - Guard Break cards (Cross Slash...) pierce it: normal damage, the shield breaks on their first hit.
// No time limit, no stacking (raising it while it is up does nothing). Defense / Buff cards don't touch it.
// Views: EnemyShieldView (enemy HP bar), FloatingTextSpawner ("BLOCKED"), the HP preview of the chain (ChainSystem).
[RequireComponent(typeof(Health))]
public class EnemyShield : MonoBehaviour
{
    private Health health;
    private bool isUp;

    public bool IsUp => isUp;

    public event Action Raised;
    public event Action Blocked;   // one blocked hit, or the blocked Counter
    public event Action Broken;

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
        if (isUp) return;
        isUp = true;
        Raised?.Invoke();
    }

    public void Block()
    {
        if (isUp) Blocked?.Invoke();
    }

    public void Break()
    {
        if (!isUp) return;
        isUp = false;
        Broken?.Invoke();
    }

    private void HandleDied() => Break();
}
