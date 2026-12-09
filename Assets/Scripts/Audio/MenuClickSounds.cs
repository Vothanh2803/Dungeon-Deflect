using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

// Menu click (09/12, developer): every button of the main menu, the stage select (its stage cards too) and the settings
// panel opened there plays the card click - sfx_ui_click, the sound of a card going into the chain - the moment the
// finger / left button goes down, like the cards in a fight. Sliders are left to SettingsPanelView (the volume sliders
// click while they move). Added at run time by MainMenuView (no scene change); the clip is the settings panel's
// (SettingsPanelView.ClickClip, the same sfx_ui_click).
public class MenuClickSounds : MonoBehaviour
{
    // The card click's SoundFeedback in the fight (TempSfxSetupTool: CardChained, volume 0.8, pitch 0.95 - 1.08).
    private const float Volume = 0.8f;
    private const float MinPitch = 0.95f;
    private const float MaxPitch = 1.08f;

    private AudioClip clip;
    private readonly List<RaycastResult> hits = new List<RaycastResult>();

    public void Setup(AudioClip clickClip) => clip = clickClip;

    private void Update()
    {
        Pointer pointer = Pointer.current;
        if (clip == null || pointer == null || !pointer.press.wasPressedThisFrame) return;
        EventSystem events = EventSystem.current;
        if (events == null) return;
        PointerEventData press = new PointerEventData(events) { position = pointer.position.ReadValue() };
        hits.Clear();
        events.RaycastAll(press, hits);
        if (hits.Count == 0) return;
        // Only the topmost hit: a button under another panel stays silent; a disabled one (locked START) too.
        Selectable target = hits[0].gameObject.GetComponentInParent<Selectable>();
        if (target == null || target is Slider || !target.IsInteractable()) return;
        Play(clip);
    }

    public static void Play(AudioClip clickClip)
    {
        if (clickClip != null && AudioManager.Instance != null)
            AudioManager.Instance.PlaySFX(clickClip, Volume, Random.Range(MinPitch, MaxPitch));
    }
}
