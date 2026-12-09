using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

public static class BlueButtonTool
{
    // CombatDemo (open): RESUME of the pause menu. Called before the scene is saved.
    public static string ApplyCombatScene()
    {
        CombatUISkinSO skin = LoadSkin(out string problem);
        if (skin == null) return problem;
        PauseMenuView pause = Object.FindAnyObjectByType<PauseMenuView>(FindObjectsInactive.Include);
        if (pause == null) return "Blue buttons: no PauseMenuView in the open scene.";
        Button resume = new SerializedObject(pause).FindProperty("resumeButton").objectReferenceValue as Button;
        if (resume == null) return "Blue buttons: the pause menu has no RESUME button.";
        Recolour(resume, skin);
        EditorSceneManager.MarkSceneDirty(pause.gameObject.scene);
        return "Blue buttons: RESUME.";
    }

    // MainMenu: opened, changed, saved, then the scene that was open comes back (like MenuMusicTool).
    public static string ApplyMainMenu()
    {
        CombatUISkinSO skin = LoadSkin(out string problem);
        if (skin == null) return problem;
        if (!System.IO.File.Exists(MenuSetupTool.MenuScenePath)) return "Blue buttons: no " + MenuSetupTool.MenuScenePath + ".";

        string previous = EditorSceneManager.GetActiveScene().path;
        bool isOpen = previous == MenuSetupTool.MenuScenePath;
        if (!isOpen) EditorSceneManager.OpenScene(MenuSetupTool.MenuScenePath, OpenSceneMode.Single);
        string report = "Blue buttons:";

        MainMenuView menu = Object.FindAnyObjectByType<MainMenuView>(FindObjectsInactive.Include);
        Button play = menu != null ? new SerializedObject(menu).FindProperty("playButton").objectReferenceValue as Button : null;
        if (play != null) { Recolour(play, skin); report += " PLAY"; }

        StageSelectView select = Object.FindAnyObjectByType<StageSelectView>(FindObjectsInactive.Include);
        if (select != null)
        {
            SerializedObject data = new SerializedObject(select);
            Button start = data.FindProperty("startButton").objectReferenceValue as Button;
            if (start != null)
            {
                UIFactory.SetButtonSprites(start, skin.btnBlue, skin.btnBluePressed);
                Dirty(start);
                TMP_Text label = data.FindProperty("startLabel").objectReferenceValue as TMP_Text;
                if (label != null) { label.color = skin.buttonTextBlue; EditorUtility.SetDirty(label); }
                Transform sword = start.transform.Find("Sword");
                Image swordImage = sword != null ? sword.GetComponent<Image>() : null;
                if (swordImage != null && skin.iconSwordBlue != null)
                {
                    swordImage.sprite = skin.iconSwordBlue;   // same 12 x 12 art: size unchanged
                    EditorUtility.SetDirty(swordImage);
                }
                report += " START";
            }
            Transform banner = select.transform.Find("Banner");
            Image bannerImage = banner != null ? banner.GetComponent<Image>() : null;
            if (bannerImage != null && skin.panelBannerBlue != null)
            {
                UIFactory.SetSprite(bannerImage, skin.panelBannerBlue);
                EditorUtility.SetDirty(bannerImage);
                TMP_Text title = banner.GetComponentInChildren<TMP_Text>(true);
                if (title != null) { title.color = skin.buttonTextBlue; EditorUtility.SetDirty(title); }
                report += " SELECT STAGE banner";
            }
        }

        UnityEngine.SceneManagement.Scene scene = EditorSceneManager.GetActiveScene();
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        if (!isOpen && !string.IsNullOrEmpty(previous)) EditorSceneManager.OpenScene(previous, OpenSceneMode.Single);
        return report + " (MainMenu saved).";
    }

    private static CombatUISkinSO LoadSkin(out string problem)
    {
        CombatUISkinSO skin = AssetDatabase.LoadAssetAtPath<CombatUISkinSO>(CardDataTool.SkinPath);
        problem = skin == null ? "Blue buttons: no UI skin (tool 2)."
                : skin.btnBlue == null ? "Blue buttons: the skin has no btnBlue (missing Assets/GameAssets/UI/btn_blue.png?)." : null;
        return problem == null ? skin : null;
    }

    // Frame (normal / hover / selected = blue, pressed = darker blue) + the label in the light blue.
    private static void Recolour(Button button, CombatUISkinSO skin)
    {
        UIFactory.SetButtonSprites(button, skin.btnBlue, skin.btnBluePressed);
        Dirty(button);
        TMP_Text label = button.GetComponentInChildren<TMP_Text>(true);
        if (label != null) { label.color = skin.buttonTextBlue; EditorUtility.SetDirty(label); }
    }

    private static void Dirty(Button button)
    {
        EditorUtility.SetDirty(button);
        if (button.targetGraphic != null) EditorUtility.SetDirty(button.targetGraphic);
    }
}
