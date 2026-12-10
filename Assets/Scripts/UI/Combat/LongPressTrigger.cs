using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

// Hold (or right click) a UI element -> LongPressed.
// On a Button: the click that ends a long press must do nothing -> check ConsumeLongPress() in the click handler.
public class LongPressTrigger : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IPointerExitHandler
{
    [SerializeField, Min(0.1f)] private float holdTime = 0.4f;

    private bool isPressed;
    private bool wasLongPressed;
    private float pressTime;
    private HoldFillOverlay holdFill;   // a light white layer with this graphic's shape fills it while it is held

    public event Action LongPressed;

    // True once after a long press (the Button click that follows should be ignored).
    public bool ConsumeLongPress()
    {
        bool result = wasLongPressed;
        wasLongPressed = false;
        return result;
    }

    public void OnPointerDown(PointerEventData eventData)
    {
        wasLongPressed = false;
        if (eventData.button == PointerEventData.InputButton.Right)
        {
            LongPressed?.Invoke();
            return;
        }
        if (eventData.button != PointerEventData.InputButton.Left) return;

        isPressed = true;
        pressTime = Time.unscaledTime;
    }

    public void OnPointerUp(PointerEventData eventData) => isPressed = false;

    public void OnPointerExit(PointerEventData eventData) => isPressed = false;

    private void OnDisable()
    {
        isPressed = false;
        holdFill?.Set(0f);
    }

    private void Update()
    {
        float held = Time.unscaledTime - pressTime;
        if (isPressed && LongPressed != null)
        {
            if (holdFill == null)
            {
                Image image = GetComponent<Image>();
                if (image != null) holdFill = new HoldFillOverlay((RectTransform)transform, image, 4f);
            }
            holdFill?.SetHeld(held, holdTime);
        }
        else holdFill?.Set(0f);
        if (!isPressed || held < holdTime) return;

        isPressed = false;
        holdFill?.Set(0f);
        wasLongPressed = true;
        LongPressed?.Invoke();
    }
}
