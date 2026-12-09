using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;

// Combat UI sounds (temporary, 10/10): a light "clack" when a card goes into the chain (tap, drag or the detail ADD)
// or is taken back out of it,
// when a COMPILE link is toggled on or off, and when EXECUTE starts the chain.
// 08/12 (developer): the card click plays the moment a card (hand, chain) is PRESSED (finger / left
// button down), not when it goes into / out of the chain (a tap only counts on release - that sounded late). Going in
// and out of the chain is silent now. The cards dealt into the hand play the same click, a step higher per card;
// 09/12: so do the card backs flying from the discard pile back into the deck (reshuffle).
// Listens to PlayerTurnController, so every way of doing it plays the sound once.
// Tools > Project D > 5. Add Temp SFX + BGM To Open Scene builds and wires it (child "UISFX" of PlayerTurnController).
public class CombatUISFXController : MonoBehaviour
{
    [Tooltip("Optional. Found in the scene when empty.")]
    [SerializeField] private PlayerTurnController turnController;

    [Header("SFX")]
    [Tooltip("The card click: a hand / chain card pressed (08/12), and the cards dealt into the hand.")]
    [SerializeField] private SoundFeedback cardChainedSound;
    [SerializeField] private SoundFeedback cardUnchainedSound;
    [SerializeField] private SoundFeedback compileSound;
    [SerializeField] private SoundFeedback executeSound;
    [Tooltip("A card that can't go in / DRAW 1 that can't be done. Empty = Card Unchained Sound, played low and dull.")]
    [SerializeField] private SoundFeedback deniedSound;
    [SerializeField, Range(0.3f, 1.5f)] private float deniedPitch = 0.6f;
    [Tooltip("08/12: the cards dealt into the hand play the Card Chained sound (the tap sound), this many semitones higher " +
             "for each next card of the same deal.")]
    [SerializeField, Range(0f, 4f)] private float dealSemitoneStep = 2f;
    [Tooltip("Highest step (the 6th card on plays like the 5th).")]
    [SerializeField, Min(0)] private int dealMaxSteps = 5;

    private HandView hand;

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
        hand = FindAnyObjectByType<HandView>();
        if (hand != null)
        {
            hand.CardDenied += HandleCardDenied;
            hand.CardDealt += HandleCardDealt;
            hand.CardReshuffled += HandleCardDealt;   // 09/12: discard -> deck, like a deal
        }
    }

    private void OnDestroy()
    {
        if (hand != null)
        {
            hand.CardDenied -= HandleCardDenied;
            hand.CardDealt -= HandleCardDealt;
            hand.CardReshuffled -= HandleCardDealt;
        }
        if (turnController == null) return;
        turnController.CardChained -= HandleCardChained;
        turnController.ChainExecuted -= HandleChainExecuted;
        turnController.LinkToggled -= HandleLinkToggled;
        turnController.CardUnchained -= HandleCardUnchained;
    }

    // 08/12: silent (the press click covers it).
    private void HandleCardChained(CardInstance card) { }
    private void HandleCardUnchained(CardInstance card) { }

    // ---------- Press click ----------

    private readonly List<RaycastResult> pressHits = new List<RaycastResult>();

    private void Update()
    {
        Pointer pointer = Pointer.current;
        if (pointer == null || !pointer.press.wasPressedThisFrame || cardChainedSound == null) return;
        EventSystem events = EventSystem.current;
        if (events == null) return;
        PointerEventData pressData = new PointerEventData(events) { position = pointer.position.ReadValue() };   // presses only
        pressHits.Clear();
        events.RaycastAll(pressData, pressHits);
        if (pressHits.Count == 0) return;
        // Only the topmost hit: a card under an overlay (tutorial tap catcher, details, pause) stays silent.
        if (pressHits[0].gameObject.GetComponentInParent<CardView>() == null) return;
        cardChainedSound.PlaySound();
    }
    private void HandleChainExecuted() => Play(executeSound);
    private void HandleLinkToggled(int slotIndex) => Play(compileSound);

    private void HandleCardDealt(int index)
    {
        if (cardChainedSound == null) return;
        int step = Mathf.Min(index, dealMaxSteps);
        cardChainedSound.PlayAtPitch(Mathf.Pow(2f, step * dealSemitoneStep / 12f));
    }

    private void HandleCardDenied()
    {
        if (deniedSound != null) deniedSound.PlaySound();
        else if (cardUnchainedSound != null) cardUnchainedSound.PlayAndGetSource(deniedPitch);
    }

    private static void Play(SoundFeedback sound)
    {
        if (sound != null) sound.PlaySound();
    }
}
