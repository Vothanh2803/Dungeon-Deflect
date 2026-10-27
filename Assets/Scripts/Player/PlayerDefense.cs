using System;
using UnityEngine;

public class PlayerDefense : MonoBehaviour
{
    [SerializeField] private PlayerController playerController;
    [SerializeField] private EnemyTurnManager enemyTurnManager;

    private float tapTime = -9999f;
    private float tapWindow;
    private float chargedReleaseTime;
    private float chargeWindow;

    public event Action<AttackDataSO> Deflected;
    public event Action<AttackDataSO> HitTaken;
    public event Action<AttackDataSO> CounterTriggered;
    public event Action<AttackDataSO> ChargedDeflected;   // any attack deflected by a charged release (Light or Heavy)

    // Set right before Deflected is raised: true = charged release, false = tap (MomentumSystem reads it).
    public bool LastDeflectWasCharged { get; private set; }

    // Tutorial lessons: a hit still counts (HitTaken, Hurt) but costs no HP.
    public bool IsDamageIgnored { get; set; }

    void Awake()
    {
        if (playerController == null) playerController = GetComponent<PlayerController>();

        if (enemyTurnManager == null) enemyTurnManager = FindAnyObjectByType<EnemyTurnManager>();
        if (enemyTurnManager == null) Debug.LogError($"PlayerDefense can't find EnemyTurnManager", this);
    }

    void OnEnable()
    {
        if (enemyTurnManager != null) enemyTurnManager.EnemyAttackHit += HandleEnemyAttackHit;
        if (playerController != null) {
            playerController.PlayerDeflectInput.DeflectTapped += HandleDeflectTapped; 
            playerController.PlayerDeflectInput.ChargeReleased += HandleDeflectCharged;
        }
    }

    void OnDisable()
    {
        if (enemyTurnManager != null) enemyTurnManager.EnemyAttackHit -= HandleEnemyAttackHit;
        if (playerController != null) {
            playerController.PlayerDeflectInput.DeflectTapped -= HandleDeflectTapped; 
            playerController.PlayerDeflectInput.ChargeReleased -= HandleDeflectCharged;
        }
    }

    void HandleEnemyAttackHit(ComboStep step)
    {
        AttackDataSO enemyAttackData = step.AttackData;
        float tapElapsed = Time.time - tapTime;
        float chargeElapsed = Time.time - chargedReleaseTime;

        PlayerCombatModifiers modifiers = playerController.PlayerCombatModifiers;
        // Immovable (Defense 1+2+3): a tap also deflects Heavy attacks, without opening the counter.
        bool tapCanDeflect = enemyAttackData.AttackType == AttackType.Light || (modifiers != null && modifiers.TapDeflectsHeavy);

        if (tapCanDeflect && tapElapsed <= tapWindow)
        {
            tapTime = -9999f;
            LastDeflectWasCharged = false;
            playerController.PlayerDeflectInput.ForgiveSpam();   // a tap on the beat is not spam
            Deflected?.Invoke(enemyAttackData);
        }
        else if (chargeElapsed <= chargeWindow)
        {
            chargedReleaseTime = -9999f;
            LastDeflectWasCharged = true;
            playerController.PlayerDeflectInput.ForgiveSpam();
            Deflected?.Invoke(enemyAttackData);
            ChargedDeflected?.Invoke(enemyAttackData);
            // Counter only on Heavy steps ticked "Can Counter" in the ComboData, and only when the enemy's Posture is full
            // (18/10). EnemyPosture adds this deflect's Posture in its Deflected handler above, so the deflect that fills
            // the bar opens the Counter.
            if (enemyAttackData.AttackType == AttackType.Heavy && step.CanCounter && IsEnemyPostureFull())
                CounterTriggered?.Invoke(enemyAttackData);
        }
        else
        {
            // Getting hit cancels any hold / charge and clears the tap spam penalty (before Hurt plays).
            playerController.PlayerDeflectInput.InterruptHold();
            if (!IsDamageIgnored)
            {
                float damage = GetDamageTaken(GetComboDamage(enemyAttackData.Damage), modifiers);
                PlayerShield shield = playerController.PlayerShield;
                if (shield != null) damage = shield.Absorb(damage);   // 27/10: Shield first, the rest to the HP
                playerController.PlayerHealth.TakeDamage(damage);      // 0: nothing happens
            }
            HitTaken?.Invoke(enemyAttackData);
        }
    }

    // Enemy without EnemyPosture (old prefabs): no Posture rule, the Counter opens like before.
    private bool IsEnemyPostureFull()
    {
        EnemyController enemy = enemyTurnManager != null ? enemyTurnManager.CurrentEnemy : null;
        EnemyPosture posture = enemy != null ? enemy.EnemyPosture : null;
        return posture == null || posture.IsFull;
    }

    // The combo's Damage Scale (ComboDataSO, 27/10: Cursed Knight's 18-hit combo), rounded, at least 1.
    private float GetComboDamage(float damage)
    {
        EnemyController enemy = enemyTurnManager != null ? enemyTurnManager.CurrentEnemy : null;
        float scale = enemy != null && enemy.EnemyAttackController != null ? enemy.EnemyAttackController.CurrentDamageScale : 1f;
        return Mathf.Approximately(scale, 1f) ? damage : Mathf.Max(1f, Mathf.Round(damage * scale));
    }

    // Defense cards: x (1 - reduction); Loop curse (27/10): x (1 + damage taken bonus). Rounded, at least 1.
    private static float GetDamageTaken(float damage, PlayerCombatModifiers modifiers)
    {
        float reduction = modifiers != null ? modifiers.DamageReduction : 0f;
        float bonus = modifiers != null ? modifiers.DamageTakenBonus : 0f;
        if (reduction <= 0f && bonus <= 0f) return damage;
        return Mathf.Max(1f, Mathf.Round(damage * (1f - reduction) * (1f + bonus)));
    }

    void HandleDeflectTapped(float tapTime, float tapWindow)
    {
        this.tapTime = tapTime;
        this.tapWindow = tapWindow;
    }

    void HandleDeflectCharged(float chargedReleaseTime, float chargeWindow)
    {
        this.chargedReleaseTime = chargedReleaseTime;
        this.chargeWindow = chargeWindow;
    }
}
