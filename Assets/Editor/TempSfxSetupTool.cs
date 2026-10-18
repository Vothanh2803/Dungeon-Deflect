using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// Tools > Project D > 5. Add Temp SFX + BGM To Open Scene (also run by tool 3 at the end of the CombatDemo build).
//   - CanvasInAllScene prefab (AudioManager pool, SceneController, SceneTransition): created if missing, one
//     instance added to the scene if the scene has no AudioManager;
//   - Player/PlayerSFX: PlayerSFXController + one SoundFeedback child per sound (deflect light / heavy, hurt, the 4 attack
//     swings) and the card -> hit sound table (only filled while it is empty);
//   - EnemyTurnManager/EnemySFX: EnemySFXController + enemy light / heavy swing (fallback) + one sound per Dark Knight
//     attack (player clips reused at a lower pitch where they fit the move better; table only filled while empty).
//   - PlayerTurnController/UISFX: CombatUISFXController + the UI click (card into / out of the chain, COMPILE, EXECUTE);
//   - "SceneBGM" (only if the scene has none): the 3 combat tracks of the jam game, x0.8, random order (AudioManager).
//   Run again = keeps the existing sound children and their values (tuned in the Inspector), only adds what is missing.
// Only edits the open scene in the editor (marks it dirty): save the scene afterwards.
public static class TempSfxSetupTool
{
    private const string PlayerAudioFolder = "Assets/GameAssets/Audio/SFX/Player";
    private const string EnemyAudioFolder = "Assets/GameAssets/Audio/SFX/Enemy";
    private const string BGMFolder = "Assets/GameAssets/Audio/BGM";
    private const string UIAudioFolder = "Assets/GameAssets/Audio/SFX/UI";
    private const string DarkKnightAttackFolder = "Assets/ScriptableObject/Enemy/DarkKnight/AttackData";
    private const string CanvasPrefabPath = "Assets/Prefab/CanvasInAllScene.prefab";

    private struct SfxSpec
    {
        public string name, clip; public float volume, minPitch, maxPitch;
        public SfxSpec(string name, string clip, float volume, float minPitch, float maxPitch)
        { this.name = name; this.clip = clip; this.volume = volume; this.minPitch = minPitch; this.maxPitch = maxPitch; }
    }

    // Volume / pitch: developer 10/10 (tuned in CombatDemo): deflect heavy 0.8 / 0.95-1.05, hurt 1 / 0.95-1.05.
    // Deflect light: the GMTK jam parry sound, developer's tuning 1 / 1.15-1.25 (kept after trying generated sounds, 10/10).
    private static readonly SfxSpec DeflectLight = new SfxSpec("DeflectLight", "sfx_player_parry_light.mp3", 1f, 1.15f, 1.25f);
    private static readonly SfxSpec DeflectHeavy = new SfxSpec("DeflectHeavy", "sfx_player_parry_heavy.wav", 0.8f, 0.95f, 1.05f);
    private static readonly SfxSpec Hurt = new SfxSpec("Hurt", "sfx_player_hurt.wav", 1f, 0.95f, 1.05f);

    // Attack swings (10/10). Jam game values: 1 / 0.95-1.05, enemy light 1 / 0.75-0.85. Played on the hit frame
    // (the files start right on the sound: leading silence cut 10/10).
    private static readonly SfxSpec LightAttack = new SfxSpec("LightAttack", "sfx_player_light_attack.wav", 1f, 0.95f, 1.05f);
    private static readonly SfxSpec LightAttackAlt = new SfxSpec("LightAttackAlt", "sfx_player_light_attack_alt.wav", 1f, 0.95f, 1.05f);
    private static readonly SfxSpec HeavyAttack = new SfxSpec("HeavyAttack", "sfx_player_heavy_attack.wav", 1f, 0.95f, 1.05f);
    private static readonly SfxSpec RageAttack = new SfxSpec("RageAttack", "sfx_player_rage_attack.wav", 1f, 0.95f, 1.05f);
    private static readonly SfxSpec EnemyLightAttack = new SfxSpec("LightAttack", "sfx_enemy_light_attack.wav", 1f, 0.75f, 0.85f);
    private static readonly SfxSpec EnemyHeavyAttack = new SfxSpec("HeavyAttack", "sfx_enemy_heavy_attack.wav", 1f, 0.95f, 1.05f);

    // UI click (generated 10/10, claude/sfx_ui_click.py): the same clack, EXECUTE a bit lower = weightier.
    private static readonly SfxSpec CardChained = new SfxSpec("CardChained", "sfx_ui_click.wav", 0.8f, 0.95f, 1.08f);
    private static readonly SfxSpec CardUnchained = new SfxSpec("CardUnchained", "sfx_ui_click.wav", 0.8f, 0.88f, 0.94f);   // a bit lower: "back"
    private static readonly SfxSpec Compile = new SfxSpec("Compile", "sfx_ui_click.wav", 0.9f, 1.12f, 1.18f);   // higher: "snap"
    private static readonly SfxSpec Execute = new SfxSpec("Execute", "sfx_ui_click.wav", 1f, 0.82f, 0.86f);

    // Dark Knight attack -> sound (lower pitch = heavier greatsword). Lead = time the clip takes to get loud / pitch,
    // so the loud part lands on the hit (clips measured 10/10 after the silence cut).
    private struct EnemyAttackSpec
    {
        public string attack, folder; public SfxSpec sound; public float lead;
        public EnemyAttackSpec(string attack, string folder, SfxSpec sound, float lead)
        { this.attack = attack; this.folder = folder; this.sound = sound; this.lead = lead; }
    }

    private static readonly EnemyAttackSpec[] DarkKnightAttacks =
    {
        // L1 low sweep along the floor: the light swing with the most low end, pitched down
        new EnemyAttackSpec("L1_DarkKnight", PlayerAudioFolder, new SfxSpec("DK_L1_Sweep", "sfx_player_light_attack.wav", 1f, 0.78f, 0.84f), 0.15f),
        // L2 scrape then flick up: the bright, airy swish
        new EnemyAttackSpec("L2_DarkKnight", PlayerAudioFolder, new SfxSpec("DK_L2_Flick", "sfx_player_light_attack_alt.wav", 1f, 0.82f, 0.88f), 0.06f),
        // L3 thrust: the enemy light swing (jam game values)
        new EnemyAttackSpec("L3_DarkKnight", EnemyAudioFolder, new SfxSpec("DK_L3_Thrust", "sfx_enemy_light_attack.wav", 1f, 0.75f, 0.85f), 0.26f),
        // L4 shoulder ram: bright airy rush (the light alt swish at its own pitch); was rage 0.7, too dull (developer 10/10)
        new EnemyAttackSpec("L4_DarkKnight", PlayerAudioFolder, new SfxSpec("DK_L4_Rush", "sfx_player_light_attack_alt.wav", 1f, 0.95f, 1.05f), 0.05f),
        // L5 overhead chop to the floor (strongest light): the heavy slice, a bit lower
        new EnemyAttackSpec("L5_DarkKnight", PlayerAudioFolder, new SfxSpec("DK_L5_Chop", "sfx_player_heavy_attack.wav", 1f, 0.83f, 0.88f), 0.07f),
        // H1 blade falls, floor cracks: the enemy heavy swing (jam game values)
        new EnemyAttackSpec("H1_DarkKnight", EnemyAudioFolder, new SfxSpec("DK_H1_Crush", "sfx_enemy_heavy_attack.wav", 1f, 0.95f, 1.05f), 0.1f),
        // H2 wide spinning sweep: the heavy slice, much lower
        new EnemyAttackSpec("H2_DarkKnight", PlayerAudioFolder, new SfxSpec("DK_H2_Sweep", "sfx_player_heavy_attack.wav", 1f, 0.74f, 0.78f), 0.08f),
        // H3 curse, rips the blade up out of the floor: the rage slice, lower
        new EnemyAttackSpec("H3_DarkKnight", PlayerAudioFolder, new SfxSpec("DK_H3_Curse", "sfx_player_rage_attack.wav", 1f, 0.78f, 0.82f), 0.05f),
        // H4 jump slam (lands like H1): the enemy heavy swing, lower
        new EnemyAttackSpec("H4_DarkKnight", EnemyAudioFolder, new SfxSpec("DK_H4_Slam", "sfx_enemy_heavy_attack.wav", 1f, 0.78f, 0.82f), 0.12f),
    };

    // Card animation -> sound of each hit (L = light, A = light alt, H = heavy, R = rage). Lighter swings first, the
    // heaviest on the last / biggest hit; Heavenfall: R on the 30-damage slash, H on the explosion. Counter = R.
    private static readonly (string state, string hits)[] CardHits =
    {
        ("CardAttack1", "L"), ("CardAttack2", "LA"), ("CardAttack3", "H"),
        ("Compile12", "LH"), ("Compile13", "LAH"), ("Compile23", "AH"), ("Compile123", "RH"),
    };

    [MenuItem("Tools/Project D/Advanced/5. Add Temp SFX + BGM To Open Scene", priority = 105)]
    public static void AddToOpenScene() => ShowReport(SetupScene());


    private static void ShowReport(string report)
    {
        Debug.Log("[Temp SFX] " + report);
        EditorUtility.DisplayDialog("Project D - Temp SFX + BGM", report + "\n\nSave the scene to keep it.", "OK");
    }

    public static string SetupScene() => SetupScene(DeflectLight);

    private static string SetupScene(SfxSpec deflectLight)
    {
        string report = "";
        if (Object.FindAnyObjectByType<AudioManager>() == null)
        {
            if (AssetDatabase.LoadAssetAtPath<GameObject>(CanvasPrefabPath) == null) CanvasInAllSceneTool.CreatePrefab();
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(CanvasPrefabPath);
            if (prefab != null)
            {
                PrefabUtility.InstantiatePrefab(prefab);
                report += "CanvasInAllScene added.\n";
            }
            else report += "CanvasInAllScene prefab missing!\n";
        }
        else report += "AudioManager already in the scene.\n";

        int missing = 0;
        report += SetupPlayer(deflectLight, ref missing) + "\n";
        report += SetupEnemy(ref missing) + "\n";
        report += SetupUI(ref missing) + "\n";
        report += SetupBGM(ref missing);
        if (missing > 0) report += $"\n{missing} clip(s) missing in {PlayerAudioFolder} / {EnemyAudioFolder} / {UIAudioFolder} / {BGMFolder}.";
        return report;
    }

    private static string SetupPlayer(SfxSpec deflectLight, ref int missing)
    {
        PlayerController player = Object.FindAnyObjectByType<PlayerController>();
        if (player == null) return "No PlayerController in the scene: player SFX skipped.";

        Transform root = GetOrCreateChild(player.transform, "PlayerSFX");
        PlayerSFXController controller = root.GetComponent<PlayerSFXController>();
        if (controller == null) controller = root.gameObject.AddComponent<PlayerSFXController>();

        SerializedObject data = new SerializedObject(controller);
        data.FindProperty("playerController").objectReferenceValue = player;
        data.FindProperty("deflectLightSound").objectReferenceValue = GetOrCreateSound(root, PlayerAudioFolder, deflectLight, ref missing);
        data.FindProperty("deflectHeavySound").objectReferenceValue = GetOrCreateSound(root, PlayerAudioFolder, DeflectHeavy, ref missing);
        data.FindProperty("hurtSound").objectReferenceValue = GetOrCreateSound(root, PlayerAudioFolder, Hurt, ref missing);

        SoundFeedback light = GetOrCreateSound(root, PlayerAudioFolder, LightAttack, ref missing);
        SoundFeedback alt = GetOrCreateSound(root, PlayerAudioFolder, LightAttackAlt, ref missing);
        SoundFeedback heavy = GetOrCreateSound(root, PlayerAudioFolder, HeavyAttack, ref missing);
        SoundFeedback rage = GetOrCreateSound(root, PlayerAudioFolder, RageAttack, ref missing);
        data.FindProperty("defaultHitSound").objectReferenceValue = light;
        data.FindProperty("counterHitSound").objectReferenceValue = rage;

        string table = "card hit table kept";
        SerializedProperty entries = data.FindProperty("cardAttackSounds");
        if (entries.arraySize == 0)
        {
            entries.arraySize = CardHits.Length;
            for (int i = 0; i < CardHits.Length; i++)
            {
                SerializedProperty entry = entries.GetArrayElementAtIndex(i);
                entry.FindPropertyRelative("animationState").stringValue = CardHits[i].state;
                SerializedProperty hits = entry.FindPropertyRelative("hitSounds");
                hits.arraySize = CardHits[i].hits.Length;
                for (int h = 0; h < CardHits[i].hits.Length; h++)
                {
                    char key = CardHits[i].hits[h];
                    hits.GetArrayElementAtIndex(h).objectReferenceValue = key == 'A' ? alt : key == 'H' ? heavy : key == 'R' ? rage : light;
                }
            }
            table = "card hit table filled";
        }
        data.ApplyModifiedPropertiesWithoutUndo();

        EditorSceneManager.MarkSceneDirty(player.gameObject.scene);
        return $"Player SFX: deflect / hurt / attacks / counter wired ({table}).";
    }

    private static string SetupEnemy(ref int missing)
    {
        EnemyTurnManager turnManager = Object.FindAnyObjectByType<EnemyTurnManager>();
        if (turnManager == null) return "No EnemyTurnManager in the scene: enemy SFX skipped.";

        Transform root = GetOrCreateChild(turnManager.transform, "EnemySFX");
        EnemySFXController controller = root.GetComponent<EnemySFXController>();
        if (controller == null) controller = root.gameObject.AddComponent<EnemySFXController>();

        SerializedObject data = new SerializedObject(controller);
        data.FindProperty("enemyTurnManager").objectReferenceValue = turnManager;
        data.FindProperty("lightAttackSound").objectReferenceValue = GetOrCreateSound(root, EnemyAudioFolder, EnemyLightAttack, ref missing);
        data.FindProperty("heavyAttackSound").objectReferenceValue = GetOrCreateSound(root, EnemyAudioFolder, EnemyHeavyAttack, ref missing);

        string table = "attack table kept";
        SerializedProperty entries = data.FindProperty("attackSounds");
        if (ReplaceOldL4Sound(root, entries, ref missing)) table += ", L4 changed to the brighter rush";
        if (entries.arraySize == 0)
        {
            int filled = 0;
            foreach (EnemyAttackSpec spec in DarkKnightAttacks)
            {
                AttackDataSO attack = AssetDatabase.LoadAssetAtPath<AttackDataSO>($"{DarkKnightAttackFolder}/{spec.attack}.asset");
                if (attack == null) { missing++; continue; }

                entries.arraySize = filled + 1;
                SerializedProperty entry = entries.GetArrayElementAtIndex(filled++);
                entry.FindPropertyRelative("attack").objectReferenceValue = attack;
                entry.FindPropertyRelative("sound").objectReferenceValue = GetOrCreateSound(root, spec.folder, spec.sound, ref missing);
                entry.FindPropertyRelative("lead").floatValue = spec.lead;
            }
            table = $"attack table filled ({filled} Dark Knight attacks)";
        }
        data.ApplyModifiedPropertiesWithoutUndo();

        EditorSceneManager.MarkSceneDirty(turnManager.gameObject.scene);
        return $"Enemy SFX: light / heavy fallback wired ({table}).";
    }

    // Combat music of the jam game (Combat_(yuki).unity): 3 tracks, baseVolume 0.8, AudioManager plays them in random
    // order without repeating the last one. Its menu track (bgm_menu_space, x1) is for a menu scene.
    private static readonly string[] CombatTracks = { "bgm_combat_fulltrack", "bgm_combat_techno_stargaze", "bgm_combat_too_strong" };
    private const float CombatTrackVolume = 0.8f;

    private static string SetupBGM(ref int missing)
    {
        SceneBGM existing = Object.FindAnyObjectByType<SceneBGM>();
        if (existing != null) return "SceneBGM already in the scene: kept.";

        GameObject go = new GameObject("SceneBGM");
        SceneBGM bgm = go.AddComponent<SceneBGM>();
        SerializedObject data = new SerializedObject(bgm);
        SerializedProperty tracks = data.FindProperty("tracks");
        tracks.arraySize = CombatTracks.Length;
        for (int i = 0; i < CombatTracks.Length; i++)
        {
            AudioClip clip = AssetDatabase.LoadAssetAtPath<AudioClip>($"{BGMFolder}/{CombatTracks[i]}.mp3");
            if (clip == null) missing++;
            SerializedProperty track = tracks.GetArrayElementAtIndex(i);
            track.FindPropertyRelative("trackName").stringValue = CombatTracks[i];
            track.FindPropertyRelative("clip").objectReferenceValue = clip;
            track.FindPropertyRelative("baseVolume").floatValue = CombatTrackVolume;
        }
        data.ApplyModifiedPropertiesWithoutUndo();

        EditorSceneManager.MarkSceneDirty(go.scene);
        return $"SceneBGM added: {CombatTracks.Length} combat tracks x{CombatTrackVolume}.";
    }

    private static string SetupUI(ref int missing)
    {
        PlayerTurnController turn = Object.FindAnyObjectByType<PlayerTurnController>();
        if (turn == null) return "No PlayerTurnController in the scene: UI SFX skipped.";

        Transform root = GetOrCreateChild(turn.transform, "UISFX");
        CombatUISFXController controller = root.GetComponent<CombatUISFXController>();
        if (controller == null) controller = root.gameObject.AddComponent<CombatUISFXController>();

        SerializedObject data = new SerializedObject(controller);
        data.FindProperty("turnController").objectReferenceValue = turn;
        data.FindProperty("cardChainedSound").objectReferenceValue = GetOrCreateSound(root, UIAudioFolder, CardChained, ref missing);
        data.FindProperty("cardUnchainedSound").objectReferenceValue = GetOrCreateSound(root, UIAudioFolder, CardUnchained, ref missing);
        data.FindProperty("compileSound").objectReferenceValue = GetOrCreateSound(root, UIAudioFolder, Compile, ref missing);
        data.FindProperty("executeSound").objectReferenceValue = GetOrCreateSound(root, UIAudioFolder, Execute, ref missing);
        data.ApplyModifiedPropertiesWithoutUndo();

        EditorSceneManager.MarkSceneDirty(turn.gameObject.scene);
        return "UI SFX: card into / out of chain / COMPILE / EXECUTE click wired.";
    }

    // 10/10: the first L4 default (DK_L4_Ram, rage clip) is replaced by DK_L4_Rush. Skipped if the developer already
    // changed that child's clip (then it is theirs).
    private static bool ReplaceOldL4Sound(Transform root, SerializedProperty entries, ref int missing)
    {
        Transform old = root.Find("DK_L4_Ram");
        if (old == null || !old.TryGetComponent(out SoundFeedback oldSound)) return false;
        if (oldSound.AudioFile != null && oldSound.AudioFile.name != "sfx_player_rage_attack") return false;

        EnemyAttackSpec spec = System.Array.Find(DarkKnightAttacks, a => a.attack == "L4_DarkKnight");
        SoundFeedback rush = GetOrCreateSound(root, spec.folder, spec.sound, ref missing);
        for (int i = 0; i < entries.arraySize; i++)
        {
            SerializedProperty entry = entries.GetArrayElementAtIndex(i);
            if (entry.FindPropertyRelative("sound").objectReferenceValue != oldSound) continue;
            entry.FindPropertyRelative("sound").objectReferenceValue = rush;
            entry.FindPropertyRelative("lead").floatValue = spec.lead;
        }
        Object.DestroyImmediate(old.gameObject);
        return true;
    }

    private static Transform GetOrCreateChild(Transform parent, string name)
    {
        Transform child = parent.Find(name);
        if (child != null) return child;
        GameObject go = new GameObject(name);
        go.transform.SetParent(parent, false);
        return go.transform;
    }

    // An existing child with a SoundFeedback is kept as it is (clip / volume / pitch tuned in the Inspector).
    private static SoundFeedback GetOrCreateSound(Transform parent, string folder, SfxSpec spec, ref int missing)
    {
        Transform existing = parent.Find(spec.name);
        if (existing != null && existing.TryGetComponent(out SoundFeedback kept)) return kept;

        GameObject go = existing != null ? existing.gameObject : new GameObject(spec.name);
        go.transform.SetParent(parent, false);
        SoundFeedback sound = go.AddComponent<SoundFeedback>();
        AudioClip clip = AssetDatabase.LoadAssetAtPath<AudioClip>($"{folder}/{spec.clip}");
        if (clip == null) missing++;

        SerializedObject data = new SerializedObject(sound);
        data.FindProperty("audioFile").objectReferenceValue = clip;
        data.FindProperty("volume").floatValue = spec.volume;
        data.FindProperty("minPitch").floatValue = spec.minPitch;
        data.FindProperty("maxPitch").floatValue = spec.maxPitch;
        data.ApplyModifiedPropertiesWithoutUndo();
        return sound;
    }
}
