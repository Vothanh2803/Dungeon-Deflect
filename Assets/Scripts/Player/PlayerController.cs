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

    public Health PlayerHealth => GetCached(ref playerHealth);
    public PlayerDefense PlayerDefense => GetCached(ref playerDefense);
    public PlayerDeflectInput PlayerDeflectInput => GetCached(ref playerDeflectInput);
    public PlayerCounterSystem PlayerCounterSystem => GetCached(ref playerCounterSystem);
    public PlayerCounterInput PlayerCounterInput => GetCached(ref playerCounterInput);
    public PlayerAnimationController PlayerAnimationController => GetCached(ref playerAnimationController);
}
