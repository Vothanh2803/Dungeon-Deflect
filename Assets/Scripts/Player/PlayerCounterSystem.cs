using System;
using UnityEngine;

public class PlayerCounterSystem : MonoBehaviour
{
    [SerializeField] private PlayerController playerController;
    [SerializeField, Min(0.01f)] private float approachDuration = 0.6f;
    [SerializeField, Min(0.01f)] private float successWindow = 0.3f;
    [SerializeField, Min(0f)] private float earlyTolerance = 0.05f;
    [Tooltip("Damage dealt to the enemy on the CounterAttack hit frame.")]
    [SerializeField, Min(0f)] private float counterDamage = 25f;

    public float CounterDamage => counterDamage;

    private float startTime;
    private float TouchTime => startTime + approachDuration;
    private float VanishTime => TouchTime + successWindow;
    
    private bool isActive;
    public bool IsActive => isActive;

    public event Action<float, float> CounterStarted;
    public event Action CounterExecuted;
    public event Action CounterMissed;

    void Awake()
    {
        if (playerController == null) playerController = GetComponent<PlayerController>();
    }

    void OnEnable()
    {
        playerController.PlayerDefense.CounterTriggered += HandleCounterTriggered;
    }

    void OnDisable()
    {
        playerController.PlayerDefense.CounterTriggered -= HandleCounterTriggered;
        if (isActive) isActive = false;
    }

    void Update()
    {
        if (isActive && Time.unscaledTime >= VanishTime)
        {
            Resolve(false);
        }
    }

    private void HandleCounterTriggered(AttackDataSO attackData)
    {
        if (isActive) return;

        startTime = Time.unscaledTime;
        isActive = true;
        CounterStarted?.Invoke(approachDuration, successWindow);
    }

    public void TryPress()
    {
        if (!isActive) return;

        float pressTime = Time.unscaledTime;
        Resolve(pressTime >= TouchTime - earlyTolerance && pressTime < VanishTime);
    }

    private void Resolve(bool isSuccess)
    {
        if (!isActive) return;

        isActive = false;

        if (isSuccess) CounterExecuted?.Invoke();
        else CounterMissed?.Invoke();
    }

}
