using UnityEngine;

// Combat UI sounds (temporary, 10/10): a light "clack" when a card goes into the chain (tap, drag or the detail ADD)
// or is taken back out of it,
// when a COMPILE link is toggled on or off, and when EXECUTE starts the chain.
// Listens to PlayerTurnController, so every way of doing it plays the sound once.
// Tools > Project D > 5. Add Temp SFX + BGM To Open Scene builds and wires it (child "UISFX" of PlayerTurnController).
public class CombatUISFXController : MonoBehaviour
{
    [Tooltip("Optional. Found in the scene when empty.")]
    [SerializeField] private PlayerTurnController turnController;

    [Header("SFX")]
    [SerializeField] private SoundFeedback cardChainedSound;
    [SerializeField] private SoundFeedback cardUnchainedSound;
    [SerializeField] private SoundFeedback compileSound;
    [SerializeField] private SoundFeedback executeSound;

    private void Start()
    {
        if (turnController == null) turnController = FindAnyObjectByType<PlayerTurnController>();
        if (turnController == null)
        {
            Debug.LogError("CombatUISFXController can't find PlayerTurnController", this);
            return;
        }

        turnController.CardChained += HandleCardChained;
        turnController.ChainExecuted += HandleChainExecuted;
        turnController.LinkToggled += HandleLinkToggled;
        turnController.CardUnchained += HandleCardUnchained;
    }

    private void OnDestroy()
    {
        if (turnController == null) return;
        turnController.CardChained -= HandleCardChained;
        turnController.ChainExecuted -= HandleChainExecuted;
        turnController.LinkToggled -= HandleLinkToggled;
        turnController.CardUnchained -= HandleCardUnchained;
    }

    private void HandleCardChained(CardInstance card) => Play(cardChainedSound);
    private void HandleCardUnchained(CardInstance card) => Play(cardUnchainedSound);
    private void HandleChainExecuted() => Play(executeSound);
    private void HandleLinkToggled(int slotIndex) => Play(compileSound);

    private static void Play(SoundFeedback sound)
    {
        if (sound != null) sound.PlaySound();
    }
}
