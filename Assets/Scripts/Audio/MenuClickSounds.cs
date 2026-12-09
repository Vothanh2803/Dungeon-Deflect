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
// 09/12: also in the fight, limited to some parts (Setup's onlyUnder / except): the pause menu (PauseMenuView) and the
// upgrade cards (UpgradePickView, not TAKE - it has its own sound). Clip: sfx_ui_button (MainMenuView / UI skin).
public class MenuClickSounds : MonoBehaviour
{
    // The card click's SoundFeedback in the fight (TempSfxSetupTool: CardChained, volume 0.8, pitch 0.95 - 1.08).
    private const float Volume = 0.8f;
    private const float MinPitch = 0.95f;
    private const float MaxPitch = 1.08f;

    private AudioClip clip;
    private Transform[] onlyUnder = new Transform[0];
    private Transform[] except = new Transform[0];
    private readonly List<RaycastResult> hits = new List<RaycastResult>();

    // onlyUnder empty = every button; except = buttons that stay silent here.
    public void Setup(AudioClip clickClip, Transform[] onlyUnderParts = null, Transform[] exceptParts = null)
    {
        clip = clickClip;
        onlyUnder = onlyUnderParts ?? new Transform[0];
        except = exceptParts ?? new Transform[0];
    }

    private static bool IsUnder(Transform target, Transform[] parts)
    {
        foreach (Transform part in parts)
            if (part != null && target.IsChildOf(part)) return true;
        return false;
    }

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
        if (onlyUnder.Length > 0 && !IsUnder(target.transform, onlyUnder)) return;
        if (IsUnder(target.transform, except)) return;
        Play(clip);
    }

    public static void Play(AudioClip clickClip)
    {
        if (clickClip != null && AudioManager.Instance != null)
            AudioManager.Instance.PlaySFX(clickClip, Volume, Random.Range(MinPitch, MaxPitch));
    }
}
