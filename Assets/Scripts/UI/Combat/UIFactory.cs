using TMPro;
using UnityEngine;
using UnityEngine.UI;

// Small helpers used by the views' BuildDefaultLayout(): create UI objects with the pixel skin.
// Layout numbers are canvas units on the 1920x1080 reference (1 art px = skin.artScale units).
public static class UIFactory
{
    public static RectTransform CreateRect(string name, Transform parent)
    {
        GameObject go = new GameObject(name, typeof(RectTransform));
        go.layer = LayerMask.NameToLayer("UI");
        go.transform.SetParent(parent, false);
        RegisterUndo(go);
        return (RectTransform)go.transform;
    }

    public static Image CreateImage(string name, Transform parent, Sprite sprite, Color color, bool raycast = false)
    {
        RectTransform rect = CreateRect(name, parent);
        Image image = rect.gameObject.AddComponent<Image>();
        SetSprite(image, sprite);
        image.color = color;
        image.raycastTarget = raycast;
        return image;
    }

    public static Image CreateImage(string name, Transform parent, Sprite sprite, bool raycast = false)
    {
        return CreateImage(name, parent, sprite, Color.white, raycast);
    }

    // Sets the sprite and picks Sliced when it has 9-slice borders. Missing sprite -> plain dark box (still usable).
    public static void SetSprite(Image image, Sprite sprite)
    {
        image.sprite = sprite;
        image.type = sprite != null && sprite.border != Vector4.zero ? Image.Type.Sliced : Image.Type.Simple;
        image.pixelsPerUnitMultiplier = 1f;
        image.preserveAspect = false;
    }

    public static void SetButtonSprites(Button button, Sprite normal, Sprite pressed)
    {
        if (button == null || normal == null) return;
        if (button.targetGraphic is Image image) SetSprite(image, normal);
        if (pressed == null) return;
        button.transition = Selectable.Transition.SpriteSwap;
        button.spriteState = new SpriteState { pressedSprite = pressed, highlightedSprite = normal, selectedSprite = normal };
    }

    public static TextMeshProUGUI CreateText(string name, Transform parent, CombatUISkinSO skin, string text, float size,
                                             Color color, TextAlignmentOptions alignment = TextAlignmentOptions.Center)
    {
        RectTransform rect = CreateRect(name, parent);
        TextMeshProUGUI label = rect.gameObject.AddComponent<TextMeshProUGUI>();
        if (skin != null && skin.font != null) label.font = skin.font;
        label.text = text;
        label.fontSize = size;
        label.color = color;
        label.alignment = alignment;
        label.raycastTarget = false;
        label.textWrappingMode = TextWrappingModes.Normal;
        label.overflowMode = TextOverflowModes.Overflow;
        label.margin = Vector4.zero;
        return label;
    }

    public static Button CreateButton(string name, Transform parent, CombatUISkinSO skin, Sprite normal, Sprite pressed,
                                      string text, float fontSize, Color textColor, out TextMeshProUGUI label)
    {
        Image image = CreateImage(name, parent, normal, Color.white, true);
        Button button = image.gameObject.AddComponent<Button>();
        button.targetGraphic = image;
        if (pressed != null)
        {
            button.transition = Selectable.Transition.SpriteSwap;
            SpriteState state = new SpriteState { pressedSprite = pressed, highlightedSprite = normal, selectedSprite = normal };
            button.spriteState = state;
        }
        else
        {
            button.transition = Selectable.Transition.ColorTint;
        }

        Navigation navigation = button.navigation;
        navigation.mode = Navigation.Mode.None;   // no keyboard focus (F must stay the deflect key)
        button.navigation = navigation;

        label = null;
        if (text != null)
        {
            if (skin != null) textColor = skin.SoftenButtonText(textColor);
            label = CreateText("Label", image.transform, skin, text, fontSize, textColor);
            Stretch(label.rectTransform);
        }
        return button;
    }

    // ---------- Layout ----------

    public static void Stretch(RectTransform rect, float inset = 0f)
    {
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.offsetMin = new Vector2(inset, inset);
        rect.offsetMax = new Vector2(-inset, -inset);
    }

    // anchor = pivot = the same point of the parent (0,1 = top-left ...), position = offset from it.
    public static void Place(RectTransform rect, Vector2 anchor, Vector2 position, Vector2 size)
    {
        rect.anchorMin = anchor;
        rect.anchorMax = anchor;
        rect.pivot = anchor;
        rect.anchoredPosition = position;
        rect.sizeDelta = size;
    }

    public static void Place(RectTransform rect, Vector2 anchor, Vector2 pivot, Vector2 position, Vector2 size)
    {
        rect.anchorMin = anchor;
        rect.anchorMax = anchor;
        rect.pivot = pivot;
        rect.anchoredPosition = position;
        rect.sizeDelta = size;
    }

    // Native pixel size of a sprite on the canvas (art px x artScale). Fallback when the sprite is missing.
    public static Vector2 ArtSize(CombatUISkinSO skin, Sprite sprite, Vector2 fallbackArtPixels)
    {
        int scale = skin != null ? skin.artScale : 4;
        Vector2 pixels = sprite != null ? sprite.rect.size : fallbackArtPixels;
        return pixels * scale;
    }

    public static readonly Vector2 TopLeft = new Vector2(0f, 1f);
    public static readonly Vector2 Top = new Vector2(0.5f, 1f);
    public static readonly Vector2 TopRight = new Vector2(1f, 1f);
    public static readonly Vector2 Left = new Vector2(0f, 0.5f);
    public static readonly Vector2 Center = new Vector2(0.5f, 0.5f);
    public static readonly Vector2 Right = new Vector2(1f, 0.5f);
    public static readonly Vector2 BottomLeft = new Vector2(0f, 0f);
    public static readonly Vector2 Bottom = new Vector2(0.5f, 0f);
    public static readonly Vector2 BottomRight = new Vector2(1f, 0f);

    public static void RegisterUndo(GameObject go)
    {
#if UNITY_EDITOR
        if (!Application.isPlaying) UnityEditor.Undo.RegisterCreatedObjectUndo(go, "Build Combat UI");
#endif
    }

    public static void DestroyChildren(Transform parent)
    {
        for (int i = parent.childCount - 1; i >= 0; i--)
        {
            GameObject child = parent.GetChild(i).gameObject;
            if (Application.isPlaying) Object.Destroy(child);
            else Object.DestroyImmediate(child);
        }
    }
}
