using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// Tools > Project D > 9. Add Hand Pips To Open Scene (10/10), without rebuilding the scene (tool 3 builds the same):
//   1. the hand panel gets 4 art px taller (HandView.PanelHeight) - only the first time, the cards / deck / discard
//      keep their place (they are anchored to the bottom);
//   2. the hand-size tab (HandPipsView) is (re)built centred on the panel's top edge;
//   3. if the chain bar's lowest part (the slot costs "10 15") is now closer than ChainGap to the tab, the chain bar
//      moves up just enough. Everything else of the scene is left as it is. Save the scene afterwards.
public static class HandPipsTool
{
    private const float ChainGap = 10f;   // canvas units = 2.5 art px between the tab and the slot costs

    [MenuItem("Tools/Project D/Advanced/9. Add Hand Pips To Open Scene", priority = 109)]
    public static void AddToOpenScene()
    {
        string report = Setup();
        Debug.Log("[Hand Pips] " + report);
        EditorUtility.DisplayDialog("Project D - Hand Pips", report, "OK");
    }

    private static string Setup()
    {
        HandView hand = Object.FindAnyObjectByType<HandView>(FindObjectsInactive.Include);
        if (hand == null) return "No HandView in the scene.";
        CombatUISkinSO skin = AssetDatabase.LoadAssetAtPath<CombatUISkinSO>(CardDataTool.SkinPath);
        if (skin == null) return $"UI skin missing at {CardDataTool.SkinPath} (run tool 2).";
        PlayerTurnController turn = Object.FindAnyObjectByType<PlayerTurnController>(FindObjectsInactive.Include);

        string report = "";
        RectTransform handRect = (RectTransform)hand.transform;
        Undo.RegisterFullObjectHierarchyUndo(hand.gameObject, "Add Hand Pips");
        if (handRect.sizeDelta.y < HandView.PanelHeight - 0.5f)
        {
            float before = handRect.sizeDelta.y;
            handRect.sizeDelta = new Vector2(handRect.sizeDelta.x, handRect.sizeDelta.y + 16f);
            report += $"Hand panel height {before} -> {handRect.sizeDelta.y}.\n";
        }
        else report += "Hand panel already tall enough: kept.\n";

        HandPipsView pips = hand.BuildHandPips(skin, turn);
        report += "Hand pips tab built.\n";

        ChainBarView chainBar = Object.FindAnyObjectByType<ChainBarView>(FindObjectsInactive.Include);
        if (chainBar != null)
        {
            Canvas.ForceUpdateCanvases();
            RectTransform chainRect = (RectTransform)chainBar.transform;
            float tabTop = WorldTop((RectTransform)pips.transform);
            float chainBottom = LowestBottom(chainRect);
            float scale = chainRect.lossyScale.y;   // world units per canvas unit
            float missing = (tabTop + ChainGap * scale - chainBottom) / scale;
            if (missing > 0.5f)
            {
                Undo.RecordObject(chainRect, "Move Chain Bar");
                chainRect.anchoredPosition += new Vector2(0f, Mathf.Ceil(missing));
                report += $"Chain bar moved up {Mathf.Ceil(missing)} (gap {ChainGap} under its slot costs).\n";
            }
            else report += "Chain bar already clear of the tab: kept.\n";
        }

        EditorSceneManager.MarkSceneDirty(hand.gameObject.scene);
        return report + "\nSave the scene to keep it.";
    }

    private static float WorldTop(RectTransform rect)
    {
        Vector3[] corners = new Vector3[4];
        rect.GetWorldCorners(corners);
        return corners[1].y;
    }

    // Bottom of the lowest visible child (the slot cost labels hang below the bar itself).
    private static float LowestBottom(RectTransform root)
    {
        Vector3[] corners = new Vector3[4];
        float lowest = float.MaxValue;
        foreach (RectTransform rect in root.GetComponentsInChildren<RectTransform>(true))
        {
            if (!rect.gameObject.activeInHierarchy && rect != root) continue;
            rect.GetWorldCorners(corners);
            lowest = Mathf.Min(lowest, corners[0].y);
        }
        return lowest;
    }
}
