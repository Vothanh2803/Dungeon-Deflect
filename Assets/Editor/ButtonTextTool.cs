using System.Collections.Generic;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

// Tools > Project D > Advanced > 20. Soften Button Text In Open Scene (also run by Setup Everything, on CombatDemo and
// MainMenu) (21/11). The flat button frames come with softer labels: on every button using one of the skin's button
// frames, and in every title banner (panelBanner), a text coloured torchLight becomes buttonTextTorch and a text coloured
// text becomes buttonText (CombatUISkinSO.SoftenButtonText). Only colours change: no object moves, other colours stay.
public static class ButtonTextTool
{
    [MenuItem("Tools/Project D/Advanced/20. Soften Button Text In Open Scene", priority = 120)]
    public static void Menu()
    {
        string report = SoftenOpenScene();
        Debug.Log("[Button Text] " + report);
        EditorUtility.DisplayDialog("Project D - Button Text", report, "OK");
    }

    public static string SoftenOpenScene()
    {
        CombatUISkinSO skin = AssetDatabase.LoadAssetAtPath<CombatUISkinSO>(CardDataTool.SkinPath);
        if (skin == null) return "Button text: no UI skin (run tool 2).";

        HashSet<Sprite> frames = new HashSet<Sprite>();
        foreach (Sprite sprite in new[] { skin.btnTorch, skin.btnTorchPressed, skin.btnStone, skin.btnStonePressed,
                                          skin.btnPurple, skin.btnPurplePressed, skin.btnDisabled })
            if (sprite != null) frames.Add(sprite);

        int changed = 0;
        foreach (Button button in Object.FindObjectsByType<Button>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            Image image = button.targetGraphic as Image;
            if (image != null && image.sprite != null && frames.Contains(image.sprite)) changed += Soften(skin, image.transform);
        }
        if (skin.panelBanner != null)
            foreach (Image image in Object.FindObjectsByType<Image>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (image.sprite == skin.panelBanner) changed += Soften(skin, image.transform);

        if (changed > 0) EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        return $"Button text: {changed} label(s) softened in {EditorSceneManager.GetActiveScene().name}.";
    }

    private static int Soften(CombatUISkinSO skin, Transform root)
    {
        int changed = 0;
        foreach (TMP_Text label in root.GetComponentsInChildren<TMP_Text>(true))
        {
            Color soft = skin.SoftenButtonText(label.color);
            if (soft == label.color) continue;
            Undo.RecordObject(label, "Soften Button Text");
            label.color = soft;
            PrefabUtility.RecordPrefabInstancePropertyModifications(label);
            changed++;
        }
        return changed;
    }
}
