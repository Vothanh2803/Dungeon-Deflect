using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.TextCore.LowLevel;

// Tools > Project D > 2. Create Card Data + UI Skin
//   - 22 card assets (7 Attack incl. compiles, 7 Defense incl. compiles, 8 Buff incl. 2 compiles) with the numbers of
//     claude/CARD_DESIGN.md
//   - CardDatabase (starter deck 18 cards: every Attack / Defense base card x2, every base Buff x1; hand rules and
//     Momentum prices are NOT touched)
//   - CombatUISkin (sprites found by name in Assets/GameAssets/UI) + pixel TMP font asset
// Safe to run again: existing assets are updated, never duplicated.
public static class CardDataTool
{
    public const string CardFolder = "Assets/ScriptableObject/Cards/Data";
    public const string DatabasePath = "Assets/ScriptableObject/Cards/CardDatabase.asset";
    public const string CardArtFolder = "Assets/GameAssets/Cards";
    public const string UIFolder = "Assets/GameAssets/UI";
    public const string FontFolder = "Assets/GameAssets/UI/Font";
    public const string SkinPath = "Assets/GameAssets/UI/CombatUISkin.asset";
    // 09/12 (developer): every Buff AND Defense card plays this as it is cast (02_Heal_02 with the silence cut).
    // Only Buff / Defense cards are set; the sound of Attack cards is left as it is in the Inspector.
    public const string BuffSoundPath = "Assets/GameAssets/Audio/SFX/Player/sfx_player_buff.wav";
    // 09/12 (developer): TAKE on the upgrade pick after a fight (take_buff_sfx with the silence cut). UI skin.
    public const string UpgradeTakeSoundPath = "Assets/GameAssets/Audio/SFX/UI/sfx_ui_upgrade_take.wav";
    public const string MomentumGainSoundPath = "Assets/GameAssets/Audio/SFX/UI/sfx_ui_momentum_gain.wav";   // 09/12
    public const string UIButtonSoundPath = "Assets/GameAssets/Audio/SFX/UI/sfx_ui_button.wav";                 // 09/12
    public const string CompileStarSoundPath = "Assets/GameAssets/Audio/SFX/UI/sfx_ui_compile_star.wav";        // 09/12
    public const string DiscardSoundPath = "Assets/GameAssets/Audio/SFX/UI/sfx_ui_discard.wav";                 // 09/12
    public const string CompileLinkSoundPath = "Assets/GameAssets/Audio/SFX/UI/sfx_ui_compile_link.wav";        // 09/12
    public const string HeavyBeatSoundPath = "Assets/GameAssets/Audio/SFX/Enemy/sfx_enemy_heavy_beat.wav";      // 09/12
    public const string SwingWhooshPath = "Assets/GameAssets/Audio/SFX/Enemy/sfx_enemy_swing_whoosh.wav";      // 09/12
    private const float BuffSoundVolume = 0.8f;

    private struct CardSpec
    {
        public string id, name, text, anim;
        public CardType type;
        public int[] numbers;
        public int[] hits;
        public int momentumPerHit;
        public bool guardBreak;
        public float reduction, window;   // reduction: no card since 27/10 (Shield instead)
        public int shield;                 // 27/10: Shield (PlayerShield)
        public float posture;   // 18/10: Posture gain bonus (was Counter damage +)
        public bool tapHeavy;
        public BuffKind buff;
        public int buffValue;
        public int regenPerTurn, regenTurns, boostedHits;
        public int boostPercent;
        public int lastingSharpen;
        public int posturePerHit;
        public int deckCount;
    }

    private static CardSpec Attack(string id, string name, int[] numbers, string anim, int[] hits, string text, int deckCount = 0,
                                   int momentumPerHit = 0, bool guardBreak = false)
    {
        return new CardSpec { id = id, name = name, type = CardType.Attack, numbers = numbers, anim = anim, hits = hits, text = text,
                              deckCount = deckCount, momentumPerHit = momentumPerHit, guardBreak = guardBreak };
    }

    private static CardSpec Defense(string id, string name, int[] numbers, int shield, float posture, float window, string text,
                                    int deckCount = 0, bool tapHeavy = false)
    {
        string anim = "DefenseCard_" + string.Concat(numbers);
        return new CardSpec { id = id, name = name, type = CardType.Defense, numbers = numbers, anim = anim, shield = shield,
                              posture = posture, window = window, text = text, deckCount = deckCount, tapHeavy = tapHeavy };
    }

    // numbers: null = never compiles (Battle Rhythm, Plan Ahead); {n} = base Buff that compiles; {a, b} = Buff compile.
    // Base Buffs go in the deck once, compile results never.
    private static CardSpec Buff(string id, string name, BuffKind kind, int value, string anim, string text, int[] numbers = null,
                                 int regenPerTurn = 0, int regenTurns = 0, int boostedHits = 0, int boostPercent = 0,
                                 int lastingSharpen = 0, int posturePerHit = 0)
    {
        numbers = numbers ?? new int[0];
        return new CardSpec { id = id, name = name, type = CardType.Buff, numbers = numbers, anim = anim, buff = kind,
                              buffValue = value, text = text, deckCount = numbers.Length > 1 ? 0 : 1,
                              regenPerTurn = regenPerTurn, regenTurns = regenTurns, boostedHits = boostedHits,
                              boostPercent = boostPercent, lastingSharpen = lastingSharpen, posturePerHit = posturePerHit };
    }

    // In-game text is English. Vietnamese design names: claude/CARD_DESIGN.md.
    private static readonly CardSpec[] Specs =
    {
        // 27/10 (developer): single cards a little stronger, compiles a little weaker (Quick 6 -> 7, Twin 4x2 -> 5x2,
        // Heavy 12 -> 14; compile premium over the cards played apart: 1+2 +12%, 1+3 +5% + Guard Break, 2+3 +8%, 1+2+3 +23%).
        // 08/12 (developer): 3 copies of each single attack card in the starter deck (was 2).
        Attack("ATK_1", "Quick Slash", new[] { 1 }, "CardAttack1", new[] { 7 }, "Deal 7 damage.", 3),
        Attack("ATK_2", "Twin Slash", new[] { 2 }, "CardAttack2", new[] { 5, 5 }, "Deal 5 damage twice.", 3),
        Attack("ATK_3", "Heavy Cleave", new[] { 3 }, "CardAttack3", new[] { 14 }, "Deal 14 damage.", 3),
        // 25/10 (developer): attacks never give Momentum -> 9x2 +1★/hit became 10x2 (Quick + Twin apart = 14).
        // 09/12 (developer): singles unchanged, compiles stronger. Premium over the same cards played apart: 2 cards
        // +35%, 3 cards +60% (was +12% / +5% / +8% / +23%): 1+2 17 -> 23, 1+3 21 -> 28, 2+3 24 -> 32, 1+2+3 31 -> 50.
        Attack("ATK_12", "Blade Whirl", new[] { 1, 2 }, "Compile12", new[] { 12, 11 },
               "Deal 12 + 11 damage."),
        Attack("ATK_13", "Cross Slash", new[] { 1, 3 }, "Compile13", new[] { 10, 9, 9 },
               "Deal 10 + 9 + 9 damage.\nGuard Break: pierces the enemy's shield.", guardBreak: true),
        Attack("ATK_23", "Skyward Slash", new[] { 2, 3 }, "Compile23", new[] { 16, 16 }, "Deal 16 damage twice."),
        Attack("ATK_123", "Heavenfall", new[] { 1, 2, 3 }, "Compile123", new[] { 36, 14 },
               "Deal 36 + 14 damage.\nGuard Break: pierces the enemy's shield.", guardBreak: true),

        // 18/10 (claude/POSTURE_DESIGN.md): the Counter damage bonus became a Posture gain bonus.
        // 27/10 (developer): Guard Stance (-20% damage next enemy turn) -> Bulwark: Shield takes the damage before your HP
        // and stays until it is used up (max = your max HP). Every compile with card I gives Shield instead of "% less".
        // Bulwark 6 ~ one Light hit + a bit and is never wasted (Second Wind heals 10 but not over max HP). Compiles beat the
        // cards played apart: 1+2 = 10 + 35% (apart 6 + 25%), 1+3 = 10 + 0.05s, 1+2+3 = 16 + 50% + 0.06s.
        // 27/10 (developer): Shield nerfed with the enemies hitting ~1.8x harder: Bulwark 6 -> 4, 1+2 / 1+3 10 -> 7, 1+2+3 16 -> 11.
        Defense("DEF_1", "Bulwark", new[] { 1 }, 4, 0f, 0f, "Gain 4 Shield.\nShield takes damage before your HP and stays until it breaks.", 2),
        Defense("DEF_2", "Riposte", new[] { 2 }, 0, 0.25f, 0f, "Next enemy turn: your deflects build 25% more enemy Posture.", 2),
        Defense("DEF_3", "Calm Mind", new[] { 3 }, 0, 0f, 0.04f, "Next enemy turn: deflect time +0.04s.\nDeflecting gets easier.", 2),
        Defense("DEF_12", "Thorn Shield", new[] { 1, 2 }, 7, 0.35f, 0f, "Gain 7 Shield.\nNext enemy turn: deflects build 35% more Posture."),
        Defense("DEF_13", "Steady Shield", new[] { 1, 3 }, 7, 0f, 0.05f, "Gain 7 Shield.\nNext enemy turn: deflect time +0.05s."),
        Defense("DEF_23", "Ready Stance", new[] { 2, 3 }, 0, 0.35f, 0.05f, "Next enemy turn: deflects build 35% more Posture, deflect time +0.05s."),
        Defense("DEF_123", "Immovable", new[] { 1, 2, 3 }, 11, 0.5f, 0.06f,
                "Gain 11 Shield.\nNext enemy turn: deflects build 50% more Posture, deflect time +0.06s."),   // 27/10: no tap-Heavy

        // Buff compiles (10/10): Second Wind 1 + Mending 2 = Renewal, Whetstone 3 + Focus 4 = Fury.
        // Second Wind 12 -> 10 (developer 10/10). Regen ticks at the start of the next Player turns.
        Buff("BUF_HEAL", "Second Wind", BuffKind.Heal, 10, "BuffCard_Heal", "Heal 10 HP.", new[] { 1 }),
        Buff("BUF_REGEN", "Mending", BuffKind.Regen, 5, "BuffCard_Regen",
             "Heal 5 HP now and 5 HP at the start of each of your next 2 turns.", new[] { 2 }, regenPerTurn: 5, regenTurns: 2),
        // Renewal 14 + 6x2 = 26 (25/10): a compile still takes both slots, so it must beat the two cards played
        // apart (10 + 15 = 25) to be worth its 4★ (it was 12 + 6x2 = 24).
        Buff("BUF_RENEWAL", "Renewal", BuffKind.Regen, 14, "BuffCard_Renewal",
             "Heal 14 HP now and 6 HP at the start of each of your next 2 turns.", new[] { 1, 2 }, regenPerTurn: 6, regenTurns: 2),
        // 27/10 (developer): the attack buffs remade, they work on the WHOLE chain (wherever they sit; same cards stack at half
        // strength): Whetstone = chain damage %, Focus = Posture per Attack hit, Fury (3+4) = more of both. % adds to the
        // ATTACK upgrade % (never multiplied). Old: Whetstone +3/hit after it, Focus 1 hit +60%+4 (too strong), Fury weaker
        // than the two apart.
        Buff("BUF_SHARPEN", "Whetstone", BuffKind.Sharpen, 20, "BuffCard_Sharpen", "This chain: your Attacks deal +20% damage.",
             new[] { 3 }),
        // +3 per hit: a 4-hit chain = +12 Posture (Riposte on a 3 Light + 1 Heavy combo: ~+12); added after the per-hit cap.
        Buff("BUF_FOCUS", "Focus", BuffKind.Sharpen, 0, "BuffCard_Focus", "This chain: every Attack hit builds +3 enemy Posture.",
             new[] { 4 }, posturePerHit: 3),
        // Fury must beat Whetstone + Focus played apart (+20%, +3): +25%, +4.
        Buff("BUF_FURY", "Fury", BuffKind.Sharpen, 25, "BuffCard_Fury",
             "This chain: your Attacks deal +25% damage and every hit builds +4 enemy Posture.", new[] { 3, 4 }, posturePerHit: 4),
        Buff("BUF_MOMENTUM", "Battle Rhythm", BuffKind.Momentum, 1, "BuffCard_Momentum", "Next enemy turn: +1 Momentum for every successful deflect."),
        // Next turn draws DrawPerTurn + 2 cards (2 + 2; the hand holds at most CardDatabaseSO.MaxHandSize = 8).
        // 27/10 (developer): 1 -> 2 extra cards.
        Buff("BUF_DRAW", "Plan Ahead", BuffKind.Draw, 2, "BuffCard_Draw", "Next turn: draw 2 extra cards."),
        // 27/10 (developer): the discard pile back into the deck now (the cards fly back) + 1 extra card next turn.
        // Weaker draw than Plan Ahead (1 vs 2) for the reshuffle; one copy, never compiles. Plays Plan Ahead's animation.
        Buff("BUF_REGROUP", "Regroup", BuffKind.Recycle, 1, "BuffCard_Draw",
             "Shuffle your discard pile back into your deck.\nNext turn: draw 1 extra card."),
        // 27/10 (developer): replays every card before it in the chain once (in slot 1: nothing). Strong, so a curse,
        // rolled each time it is drawn and printed on the card (LoopCurses). One copy, never compiles.
        Buff("BUF_LOOP", "Loop", BuffKind.Loop, 0, "BuffCard_Momentum",
             "Every card before it in the chain plays again, but you get <color=#C64524>one of these 3 curses:</color>\n"
             + "<indent=2em><color=#C64524>Lose 20% HP.\nTake 50% more damage next enemy turn.\n"
             + "Gain no Momentum next enemy turn.</color></indent>"),
    };

    [MenuItem("Tools/Project D/Advanced/2. Create Card Data + UI Skin", priority = 102)]
    public static void CreateMenu()
    {
        BuildLog.Begin("2. Create Card Data + UI Skin");
        string report = "";
        try
        {
            report = CreateAll();
        }
        finally
        {
            BuildLog.Add(report);
            BuildLog.End();
        }
        EditorUtility.DisplayDialog("Project D - Card Data + UI Skin", report, "OK");
    }

    public static string CreateAll()
    {
        StringBuilder report = new StringBuilder();
        ArtImportTool.CreateFolders(CardFolder);

        List<CardDataSO> cards = new List<CardDataSO>();
        List<CardDatabaseSO.DeckEntry> deck = new List<CardDatabaseSO.DeckEntry>();
        int missingArt = 0;
        AudioClip buffSound = AssetDatabase.LoadAssetAtPath<AudioClip>(BuffSoundPath);
        if (buffSound == null) report.AppendLine($"Buff sound missing: {BuffSoundPath}");

        foreach (CardSpec spec in Specs)
        {
            string path = $"{CardFolder}/{spec.id}.asset";
            CardDataSO card = AssetDatabase.LoadAssetAtPath<CardDataSO>(path);
            if (card == null)
            {
                card = ScriptableObject.CreateInstance<CardDataSO>();
                AssetDatabase.CreateAsset(card, path);
            }

            card.EditorSetup(spec.id, spec.name, spec.text, spec.type, spec.numbers, spec.anim);
            card.EditorSetAttack(spec.hits ?? new int[0], spec.momentumPerHit, spec.guardBreak);
            card.EditorSetDefense(spec.reduction, spec.posture, spec.window, spec.tapHeavy, spec.shield);
            card.EditorSetBuff(spec.buff, spec.buffValue, spec.regenPerTurn, spec.regenTurns, spec.boostedHits, spec.boostPercent, spec.lastingSharpen,
                           spec.posturePerHit);

            Sprite art = AssetDatabase.LoadAssetAtPath<Sprite>($"{CardArtFolder}/CARD_ART_{spec.id}.png");
            if (art == null) missingArt++;
            card.EditorSetArt(art, "");
            if ((spec.type == CardType.Buff || spec.type == CardType.Defense) && buffSound != null)
                card.EditorSetEffectSound(buffSound, BuffSoundVolume);
            EditorUtility.SetDirty(card);

            cards.Add(card);
            if (spec.deckCount > 0) deck.Add(new CardDatabaseSO.DeckEntry { card = card, count = spec.deckCount });
        }

        CardDatabaseSO database = AssetDatabase.LoadAssetAtPath<CardDatabaseSO>(DatabasePath);
        if (database == null)
        {
            database = ScriptableObject.CreateInstance<CardDatabaseSO>();
            AssetDatabase.CreateAsset(database, DatabasePath);
        }
        database.EditorSetup(cards.ToArray(), deck.ToArray());
        EditorUtility.SetDirty(database);

        report.AppendLine($"Cards: {cards.Count} (starter deck {deck.Sum(entry => entry.count)} cards)");
        if (missingArt > 0) report.AppendLine($"Cards without art: {missingArt} (run 1. Import Art first)");

        CombatUISkinSO skin = CreateSkin(report);
        AssetDatabase.SaveAssets();
        report.AppendLine(skin != null ? "UI skin: OK" : "UI skin: FAILED");
        return report.ToString();
    }

    // ---------- UI skin ----------

    public static CombatUISkinSO CreateSkin(StringBuilder report)
    {
        CombatUISkinSO skin = AssetDatabase.LoadAssetAtPath<CombatUISkinSO>(SkinPath);
        if (skin == null)
        {
            ArtImportTool.CreateFolders(UIFolder);
            skin = ScriptableObject.CreateInstance<CombatUISkinSO>();
            AssetDatabase.CreateAsset(skin, SkinPath);
        }

        Dictionary<string, Sprite> sprites = new Dictionary<string, Sprite>();
        string[] spriteGuids = AssetDatabase.IsValidFolder(UIFolder) ? AssetDatabase.FindAssets("t:Texture2D", new[] { UIFolder }) : new string[0];
        foreach (string guid in spriteGuids)
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            foreach (Sprite sprite in AssetDatabase.LoadAllAssetsAtPath(path).OfType<Sprite>())
                if (!sprites.ContainsKey(sprite.name)) sprites[sprite.name] = sprite;
        }

        List<string> missing = new List<string>();
        foreach (FieldInfo field in typeof(CombatUISkinSO).GetFields(BindingFlags.Public | BindingFlags.Instance))
        {
            if (field.FieldType != typeof(Sprite)) continue;
            string spriteName = ToSnakeCase(field.Name);
            if (sprites.TryGetValue(spriteName, out Sprite sprite)) field.SetValue(skin, sprite);
            else missing.Add(spriteName);
        }

        try
        {
            skin.font = CreateOrLoadFont(report);
        }
        catch (System.Exception exception)
        {
            Debug.LogException(exception);
            report.AppendLine($"Font asset failed ({exception.Message}): using the TMP default font.");
            skin.font = TMP_Settings.defaultFontAsset;
        }
        skin.upgradeTakeSound = AssetDatabase.LoadAssetAtPath<AudioClip>(UpgradeTakeSoundPath);
        if (skin.upgradeTakeSound == null) report.AppendLine($"Upgrade TAKE sound missing: {UpgradeTakeSoundPath}");
        skin.momentumGainSound = AssetDatabase.LoadAssetAtPath<AudioClip>(MomentumGainSoundPath);
        if (skin.momentumGainSound == null) report.AppendLine($"Momentum gain sound missing: {MomentumGainSoundPath}");
        skin.uiButtonSound = AssetDatabase.LoadAssetAtPath<AudioClip>(UIButtonSoundPath);
        if (skin.uiButtonSound == null) report.AppendLine($"UI button sound missing: {UIButtonSoundPath}");
        skin.compileStarSound = AssetDatabase.LoadAssetAtPath<AudioClip>(CompileStarSoundPath);
        if (skin.compileStarSound == null) report.AppendLine($"Compile star sound missing: {CompileStarSoundPath}");
        skin.discardSound = AssetDatabase.LoadAssetAtPath<AudioClip>(DiscardSoundPath);
        if (skin.discardSound == null) report.AppendLine($"Discard sound missing: {DiscardSoundPath}");
        skin.compileLinkSound = AssetDatabase.LoadAssetAtPath<AudioClip>(CompileLinkSoundPath);
        if (skin.compileLinkSound == null) report.AppendLine($"Compile link sound missing: {CompileLinkSoundPath}");
        skin.heavyBeatSound = AssetDatabase.LoadAssetAtPath<AudioClip>(HeavyBeatSoundPath);
        if (skin.heavyBeatSound == null) report.AppendLine($"Heavy beat sound missing: {HeavyBeatSoundPath}");
        skin.enemySwingWhoosh = AssetDatabase.LoadAssetAtPath<AudioClip>(SwingWhooshPath);
        if (skin.enemySwingWhoosh == null) report.AppendLine($"Enemy swing whoosh missing: {SwingWhooshPath}");
        EditorUtility.SetDirty(skin);

        if (missing.Count > 0)
        {
            report.AppendLine($"UI sprites not found ({missing.Count}): {string.Join(", ", missing)}");
            Debug.LogWarning($"[Card Data] UI sprites not found: {string.Join(", ", missing)}");
        }
        return skin;
    }

    // btnTorchPressed -> btn_torch_pressed, slotLock10 -> slot_lock10
    public static string ToSnakeCase(string name)
    {
        StringBuilder builder = new StringBuilder();
        foreach (char c in name)
        {
            if (char.IsUpper(c))
            {
                builder.Append('_');
                builder.Append(char.ToLowerInvariant(c));
            }
            else builder.Append(c);
        }
        return builder.ToString();
    }

    // ---------- Font ----------

    private const string FontCharacters =
        " !\"#$%&'()*+,-./0123456789:;<=>?@ABCDEFGHIJKLMNOPQRSTUVWXYZ[\\]^_`abcdefghijklmnopqrstuvwxyz{|}~·×";

    public static TMP_FontAsset CreateOrLoadFont(StringBuilder report)
    {
        string fontPath = null;
        if (AssetDatabase.IsValidFolder(FontFolder))
        {
            foreach (string guid in AssetDatabase.FindAssets("t:Font", new[] { FontFolder }))
            {
                fontPath = AssetDatabase.GUIDToAssetPath(guid);
                break;
            }
        }

        if (fontPath == null)
        {
            report.AppendLine("No .ttf in Assets/GameAssets/UI/Font: using the TMP default font.");
            return TMP_Settings.defaultFontAsset;
        }

        Font font = AssetDatabase.LoadAssetAtPath<Font>(fontPath);
        string assetPath = $"{FontFolder}/{Path.GetFileNameWithoutExtension(fontPath)} Pixel.asset";
        TMP_FontAsset fontAsset = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(assetPath);
        if (fontAsset != null) return fontAsset;

        // Pixel font: hinted raster glyphs + point filtering (no SDF blur).
        fontAsset = TMP_FontAsset.CreateFontAsset(font, 8, 1, GlyphRenderMode.RASTER_HINTED, 256, 256, AtlasPopulationMode.Dynamic, false);
        if (fontAsset == null)
        {
            report.AppendLine($"Could not create a font asset from {fontPath}: using the TMP default font.");
            return TMP_Settings.defaultFontAsset;
        }

        fontAsset.name = Path.GetFileNameWithoutExtension(assetPath);
        AssetDatabase.CreateAsset(fontAsset, assetPath);

        Texture2D atlas = fontAsset.atlasTexture;
        if (atlas != null)
        {
            atlas.name = $"{fontAsset.name} Atlas";
            atlas.filterMode = FilterMode.Point;
            AssetDatabase.AddObjectToAsset(atlas, fontAsset);
        }
        if (fontAsset.material != null)
        {
            fontAsset.material.name = $"{fontAsset.name} Material";
            AssetDatabase.AddObjectToAsset(fontAsset.material, fontAsset);
        }

        fontAsset.TryAddCharacters(FontCharacters, out string missing);
        if (fontAsset.atlasTexture != null) fontAsset.atlasTexture.filterMode = FilterMode.Point;
        if (TMP_Settings.defaultFontAsset != null)
            fontAsset.fallbackFontAssetTable = new List<TMP_FontAsset> { TMP_Settings.defaultFontAsset };

        EditorUtility.SetDirty(fontAsset);
        AssetDatabase.SaveAssets();
        if (!string.IsNullOrEmpty(missing)) report.AppendLine($"Font has no glyph for: {missing} (fallback font used)");
        report.AppendLine($"Font asset: {assetPath}");
        return fontAsset;
    }
}
