using UnityEngine;

[RequireComponent(typeof(Health), typeof(PlayerDefense), typeof(PlayerDeflectInput))]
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

    public Health PlayerHealth => GetCached(ref playerHealth);
    public PlayerDefense PlayerDefense => GetCached(ref playerDefense);
    public PlayerDeflectInput PlayerDeflectInput => GetCached(ref playerDeflectInput);
}
