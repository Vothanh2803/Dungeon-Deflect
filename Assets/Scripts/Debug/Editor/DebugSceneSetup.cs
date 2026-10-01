using UnityEditor;
using UnityEditor.Events;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

// Debug tooling (AI-owned). Menu: Tools > Debug > Create Damage Player Button
public static class DebugSceneSetup
{
    private const string SourceButtonName = "Debug_PlayerAttackButton";
    private const string NewButtonName = "Debug_DamagePlayerButton";
    private const string PlayerName = "Player";

    [MenuItem("Tools/Debug/Create Damage Player Button")]
    private static void CreateDamagePlayerButton()
    {
        GameObject source = GameObject.Find(SourceButtonName);
        if (source == null)
        {
            Debug.LogError($"[DebugSceneSetup] Khong tim thay '{SourceButtonName}' trong scene.");
            return;
        }

        GameStateDebug debug = source.GetComponent<GameStateDebug>();
        if (debug == null)
        {
            Debug.LogError($"[DebugSceneSetup] '{SourceButtonName}' khong co GameStateDebug.");
            return;
        }

        // 1. Gan Player Health vao GameStateDebug neu dang trong
        SerializedObject so = new SerializedObject(debug);
        SerializedProperty healthProp = so.FindProperty("playerHealth");
        if (healthProp.objectReferenceValue == null)
        {
            GameObject player = GameObject.Find(PlayerName);
            Health health = player != null ? player.GetComponent<Health>() : null;
            if (health != null)
            {
                healthProp.objectReferenceValue = health;
                so.ApplyModifiedProperties();
                Debug.Log("[DebugSceneSetup] Da gan Player Health vao GameStateDebug.");
            }
            else
            {
                Debug.LogWarning("[DebugSceneSetup] Khong tim thay Health tren 'Player'. Hay gan tay vao GameStateDebug.");
            }
        }

        // 2. Tao (hoac lay lai) nut
        GameObject buttonGO = GameObject.Find(NewButtonName);
        if (buttonGO == null)
        {
            buttonGO = Object.Instantiate(source, source.transform.parent);
            buttonGO.name = NewButtonName;
            Undo.RegisterCreatedObjectUndo(buttonGO, "Create Damage Player Button");

            // Ban sao khong can GameStateDebug rieng
            GameStateDebug copiedDebug = buttonGO.GetComponent<GameStateDebug>();
            if (copiedDebug != null) Object.DestroyImmediate(copiedDebug);

            // Dat phia tren nut Enemy Combo (y = 150)
            RectTransform rt = buttonGO.GetComponent<RectTransform>();
            rt.anchoredPosition = new Vector2(rt.anchoredPosition.x, 240f);
        }

        Text label = buttonGO.GetComponentInChildren<Text>();
        if (label != null) label.text = "Damage Player";

        // 3. OnClick -> GameStateDebug.DealDebugDamage (tren nut goc)
        Button button = buttonGO.GetComponent<Button>();
        for (int i = button.onClick.GetPersistentEventCount() - 1; i >= 0; i--)
        {
            UnityEventTools.RemovePersistentListener(button.onClick, i);
        }
        UnityEventTools.AddPersistentListener(button.onClick, debug.DealDebugDamage);

        EditorSceneManager.MarkSceneDirty(buttonGO.scene);
        Selection.activeGameObject = buttonGO;
        Debug.Log("[DebugSceneSetup] Xong. Nho Ctrl+S de luu scene.");
    }
}
