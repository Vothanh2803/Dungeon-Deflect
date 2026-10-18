using System;
using UnityEngine;
using UnityEngine.EventSystems;

// Hold (or right click) a UI element -> LongPressed.
// On a Button: the click that ends a long press must do nothing -> check ConsumeLongPress() in the click handler.
public class LongPressTrigger : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IPointerExitHandler
{
    [SerializeField, Min(0.1f)] private float holdTime = 0.4f;

    private bool isPressed;
    private bool wasLongPressed;
    private float pressTime;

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

    private void OnDisable() => isPressed = false;

    private void Update()
    {
        if (!isPressed || Time.unscaledTime - pressTime < holdTime) return;

        isPressed = false;
        wasLongPressed = true;
        LongPressed?.Invoke();
    }
}
