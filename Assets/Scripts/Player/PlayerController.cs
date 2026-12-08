using UnityEngine;

[RequireComponent(typeof(Health), typeof(PlayerDefense), typeof(PlayerDeflectInput))]
[RequireComponent(typeof(PlayerCounterSystem), typeof(PlayerCounterInput), typeof(PlayerAnimationController))]
public class PlayerController : MonoBehaviour
{
    private T GetCached<T>(ref T field) where T : Component
    {
        if (field == null) field = GetComponent<T>();
        return field;
    }

    [SerializeField] private Health playerHealth;
    [SerializeField] private PlayerDefense playerDefense;
    [SerializeField] private PlayerDeflectInput playerDeflectInput;
    [SerializeField] private PlayerCounterSystem playerCounterSystem;
    [SerializeField] private PlayerCounterInput playerCounterInput;
    [SerializeField] private PlayerAnimationController playerAnimationController;
    [Tooltip("Optional (card combat): Defense / Buff effects for the next Enemy turn.")]
    [SerializeField] private PlayerCombatModifiers playerCombatModifiers;
    [Tooltip("Optional (card combat): Momentum earned by deflecting.")]
    [SerializeField] private MomentumSystem momentumSystem;

    public Health PlayerHealth => GetCached(ref playerHealth);
    public PlayerDefense PlayerDefense => GetCached(ref playerDefense);
    public PlayerDeflectInput PlayerDeflectInput => GetCached(ref playerDeflectInput);
    public PlayerCounterSystem PlayerCounterSystem => GetCached(ref playerCounterSystem);
    public PlayerCounterInput PlayerCounterInput => GetCached(ref playerCounterInput);
    public PlayerAnimationController PlayerAnimationController => GetCached(ref playerAnimationController);
    public PlayerCombatModifiers PlayerCombatModifiers => GetCached(ref playerCombatModifiers);   // may be null (old scenes)
    public MomentumSystem MomentumSystem => GetCached(ref momentumSystem);                       // may be null (old scenes)
    public PlayerShield PlayerShield => GetCached(ref playerShield);

    private PlayerShield playerShield;

    private void Awake()
    {
        // 27/10: the Shield of Bulwark & co. Added here so every scene has it without a rebuild.
        if (GetComponent<PlayerShield>() == null) gameObject.AddComponent<PlayerShield>();
        // 08/12: Adaptive Assist (deflect / charge / counter windows follow the player's skill), same way.
        if (GetComponent<AdaptiveAssist>() == null) gameObject.AddComponent<AdaptiveAssist>();
    }
}
