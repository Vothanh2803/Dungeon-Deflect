using System.Text;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

// Tools > Project D > Advanced > 24 (09/12, developer): main menu title + music + the menu button sound.
//   - title: the "Dungeon Deflect" logo (title_logo.png, 95 x 41 art px, medieval letters, x6) above the buttons, in the
//     buttons' group (it hides with them when the stage select opens); PLAY / SETTINGS / QUIT moved down and smaller;
//   - button press (main menu, stage select, settings): sfx_ui_button (the last click of click_button.mp3, one beat);
//   - title (PLAY / SETTINGS / QUIT): bgm_menu_title_dungeon_piano or bgm_menu_title_echoes_stone, picked at random;
//   - stage select: bgm_menu_stage_select (montogoronto, fade-out at the end for the loop), over and over.
// Sets the 3 clips' import (Streaming, Vorbis 0.7, no preload - like the other BGM) and fills MainMenuView's Title Music
// / Stage Select Music in Assets/Scenes/MainMenu.unity. Nothing else in the scene is touched (only the title and the 3
// buttons' place / size); the scene that was open is opened again after.
public static class MenuMusicTool
{
    private const string Folder = "Assets/GameAssets/Audio/BGM";
    private static readonly string[] TitleClips = { "bgm_menu_title_dungeon_piano", "bgm_menu_title_echoes_stone" };
    private const string StageSelectClip = "bgm_menu_stage_select";
    private const string ButtonSoundPath = "Assets/GameAssets/Audio/SFX/UI/sfx_ui_button.wav";
    private const string TitlePath = "Assets/GameAssets/UI/title_logo.png";
    private const int TitleScale = 6;                                   // canvas units per art px
    private static readonly Vector2 TitlePosition = new Vector2(0f, 250f);
    // PLAY / SETTINGS / QUIT (09/12: lower and ~15 % smaller; were 0,100 440x112 / 0,-40 / 0,-156 440x88)
    private static readonly Vector2 PlayPosition = new Vector2(0f, -30f), PlaySize = new Vector2(376f, 96f);
    private static readonly Vector2 SettingsPosition = new Vector2(0f, -150f), QuitPosition = new Vector2(0f, -250f);
    private static readonly Vector2 SmallSize = new Vector2(376f, 76f);
    private const float PlayFontSize = 48f;   // Galmuri7: multiples of 8 (was 56)

    [MenuItem("Tools/Project D/Advanced/24. Set Up Main Menu (title, music, button sound)", priority = 124)]
    public static void Menu()
    {
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        string report = Apply();
        Debug.Log("[Menu Music] " + report);
        EditorUtility.DisplayDialog("Project D - Main Menu Music", report, "OK");
    }

    // Also the last step of Setup Everything (09/12). The open scene must be saved before.
    public static string Apply()
    {
        StringBuilder report = new StringBuilder();
        AudioClip[] titles = new AudioClip[TitleClips.Length];
        for (int i = 0; i < TitleClips.Length; i++) titles[i] = LoadClip(TitleClips[i], report);
        AudioClip stageSelect = LoadClip(StageSelectClip, report);
        AudioClip buttonSound = LoadButtonSound(report);

        string previous = EditorSceneManager.GetActiveScene().path;
        bool isOpen = previous == MenuSetupTool.MenuScenePath;
        if (!isOpen) EditorSceneManager.OpenScene(MenuSetupTool.MenuScenePath, OpenSceneMode.Single);
        MainMenuView menu = Object.FindAnyObjectByType<MainMenuView>(FindObjectsInactive.Include);
        if (menu == null) report.AppendLine("No MainMenuView in " + MenuSetupTool.MenuScenePath + ".");
        else
        {
            SerializedObject so = new SerializedObject(menu);
            Fill(so.FindProperty("titleMusic"), titles);
            Fill(so.FindProperty("stageSelectMusic"), new[] { stageSelect });
            SerializedProperty button = so.FindProperty("buttonSound");
            if (button != null) button.objectReferenceValue = buttonSound;
            so.ApplyModifiedProperties();
            report.AppendLine(PlaceTitleAndButtons(so));
            EditorSceneManager.MarkSceneDirty(menu.gameObject.scene);
            EditorSceneManager.SaveScene(menu.gameObject.scene);
            report.AppendLine("MainMenuView: title music x" + titles.Length + ", stage select music, button sound set.");
        }
        if (!isOpen && !string.IsNullOrEmpty(previous)) EditorSceneManager.OpenScene(previous, OpenSceneMode.Single);
        return report.ToString();
    }

    private static string PlaceTitleAndButtons(SerializedObject menu)
    {
        Sprite title = LoadTitleSprite();
        CanvasGroup group = menu.FindProperty("buttonsGroup").objectReferenceValue as CanvasGroup;
        if (group == null) return "Title: MainMenuView has no Buttons group.";
        Transform existing = group.transform.Find("Title");
        Image image = existing != null ? existing.GetComponent<Image>() : null;
        if (image == null)
        {
            image = UIFactory.CreateImage("Title", group.transform, title);
            image.transform.SetAsFirstSibling();
        }
        image.sprite = title;
        image.raycastTarget = false;
        Vector2 size = title != null ? title.rect.size * TitleScale : new Vector2(570f, 246f);
        UIFactory.Place(image.rectTransform, UIFactory.Center, TitlePosition, size);
        EditorUtility.SetDirty(image);

        PlaceButton(menu.FindProperty("playButton").objectReferenceValue as Button, PlayPosition, PlaySize, PlayFontSize);
        PlaceButton(menu.FindProperty("settingsButton").objectReferenceValue as Button, SettingsPosition, SmallSize, 0f);
        PlaceButton(menu.FindProperty("quitButton").objectReferenceValue as Button, QuitPosition, SmallSize, 0f);
        return title != null ? "Title logo placed, buttons moved down / smaller." : "Missing " + TitlePath + " (buttons moved).";
    }

    private static void PlaceButton(Button button, Vector2 position, Vector2 size, float fontSize)
    {
        if (button == null) return;
        RectTransform rect = (RectTransform)button.transform;
        UIFactory.Place(rect, UIFactory.Center, position, size);
        TMP_Text label = button.GetComponentInChildren<TMP_Text>(true);
        if (label != null && fontSize > 0f) label.fontSize = fontSize;
        EditorUtility.SetDirty(rect);
        if (label != null) EditorUtility.SetDirty(label);
    }

    // Pixel art: Sprite, Point, no compression, no mipmaps.
    private static Sprite LoadTitleSprite()
    {
        TextureImporter importer = AssetImporter.GetAtPath(TitlePath) as TextureImporter;
        if (importer == null) return null;
        if (importer.textureType != TextureImporterType.Sprite || importer.filterMode != FilterMode.Point
            || importer.textureCompression != TextureImporterCompression.Uncompressed || importer.mipmapEnabled)
        {
            importer.textureType = TextureImporterType.Sprite;
            importer.spriteImportMode = SpriteImportMode.Single;
            importer.filterMode = FilterMode.Point;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.mipmapEnabled = false;
            importer.alphaIsTransparency = true;
            importer.SaveAndReimport();
        }
        return AssetDatabase.LoadAssetAtPath<Sprite>(TitlePath);
    }

    private static AudioClip LoadClip(string name, StringBuilder report)
    {
        string path = $"{Folder}/{name}.mp3";
        AudioImporter importer = AssetImporter.GetAtPath(path) as AudioImporter;
        if (importer == null)
        {
            report.AppendLine("Missing: " + path);
            return null;
        }
        AudioImporterSampleSettings settings = importer.defaultSampleSettings;
        if (settings.loadType != AudioClipLoadType.Streaming || settings.compressionFormat != AudioCompressionFormat.Vorbis
            || settings.preloadAudioData)
        {
            settings.loadType = AudioClipLoadType.Streaming;   // long music: streamed, not decoded into memory
            settings.compressionFormat = AudioCompressionFormat.Vorbis;
            settings.quality = 0.7f;
            settings.preloadAudioData = false;
            importer.defaultSampleSettings = settings;
            importer.SaveAndReimport();
            report.AppendLine(name + ": import set to Streaming / Vorbis 0.7.");
        }
        return AssetDatabase.LoadAssetAtPath<AudioClip>(path);
    }

    // A short click: decoded on load and preloaded (no delay on the first press).
    private static AudioClip LoadButtonSound(StringBuilder report)
    {
        AudioImporter importer = AssetImporter.GetAtPath(ButtonSoundPath) as AudioImporter;
        if (importer == null)
        {
            report.AppendLine("Missing: " + ButtonSoundPath);
            return null;
        }
        AudioImporterSampleSettings settings = importer.defaultSampleSettings;
        if (settings.loadType != AudioClipLoadType.DecompressOnLoad || !settings.preloadAudioData)
        {
            settings.loadType = AudioClipLoadType.DecompressOnLoad;
            settings.preloadAudioData = true;
            importer.defaultSampleSettings = settings;
            importer.SaveAndReimport();
            report.AppendLine("sfx_ui_button: Decompress On Load + Preload.");
        }
        return AssetDatabase.LoadAssetAtPath<AudioClip>(ButtonSoundPath);
    }

    private static void Fill(SerializedProperty list, AudioClip[] clips)
    {
        if (list == null) return;
        list.arraySize = clips.Length;
        for (int i = 0; i < clips.Length; i++)
        {
            SerializedProperty track = list.GetArrayElementAtIndex(i);
            track.FindPropertyRelative("trackName").stringValue = clips[i] != null ? clips[i].name : "";
            track.FindPropertyRelative("clip").objectReferenceValue = clips[i];
            track.FindPropertyRelative("baseVolume").floatValue = 1f;
        }
    }
}
