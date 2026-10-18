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

    private struct CardSpec
    {
        public string id, name, text, anim;
        public CardType type;
        public int[] numbers;
        public int[] hits;
        public int momentumPerHit;
        public bool guardBreak;
        public float reduction, window;
        public float posture;   // 18/10: Posture gain bonus (was Counter damage +)
        public bool tapHeavy;
        public BuffKind buff;
        public int buffValue;
        public int regenPerTurn, regenTurns, boostedHits;
        public int boostPercent;
        public int deckCount;
    }

    private static CardSpec Attack(string id, string name, int[] numbers, string anim, int[] hits, string text, int deckCount = 0,
                                   int momentumPerHit = 0, bool guardBreak = false)
    {
        return new CardSpec { id = id, name = name, type = CardType.Attack, numbers = numbers, anim = anim, hits = hits, text = text,
                              deckCount = deckCount, momentumPerHit = momentumPerHit, guardBreak = guardBreak };
    }

    private static CardSpec Defense(string id, string name, int[] numbers, float reduction, float posture, float window, string text,
                                    int deckCount = 0, bool tapHeavy = false)
    {
        string anim = "DefenseCard_" + string.Concat(numbers);
        return new CardSpec { id = id, name = name, type = CardType.Defense, numbers = numbers, anim = anim, reduction = reduction,
                              posture = posture, window = window, text = text, deckCount = deckCount, tapHeavy = tapHeavy };
    }

    // numbers: null = never compiles (Battle Rhythm, Plan Ahead); {n} = base Buff that compiles; {a, b} = Buff compile.
    // Base Buffs go in the deck once, compile results never.
    private static CardSpec Buff(string id, string name, BuffKind kind, int value, string anim, string text, int[] numbers = null,
                                 int regenPerTurn = 0, int regenTurns = 0, int boostedHits = 0, int boostPercent = 0)
    {
        numbers = numbers ?? new int[0];
        return new CardSpec { id = id, name = name, type = CardType.Buff, numbers = numbers, anim = anim, buff = kind,
                              buffValue = value, text = text, deckCount = numbers.Length > 1 ? 0 : 1,
                              regenPerTurn = regenPerTurn, regenTurns = regenTurns, boostedHits = boostedHits,
                              boostPercent = boostPercent };
    }

    // In-game text is English. Vietnamese design names: claude/CARD_DESIGN.md.
    private static readonly CardSpec[] Specs =
    {
        Attack("ATK_1", "Quick Slash", new[] { 1 }, "CardAttack1", new[] { 6 }, "Deal 6 damage.", 2),
        Attack("ATK_2", "Twin Slash", new[] { 2 }, "CardAttack2", new[] { 4, 4 }, "Deal 4 damage twice.", 2),
        Attack("ATK_3", "Heavy Cleave", new[] { 3 }, "CardAttack3", new[] { 12 }, "Deal 12 damage.", 2),
        Attack("ATK_12", "Blade Whirl", new[] { 1, 2 }, "Compile12", new[] { 9, 9 },
               "Deal 9 damage twice.\nGain 1 Momentum per hit.", momentumPerHit: 1),
        Attack("ATK_13", "Cross Slash", new[] { 1, 3 }, "Compile13", new[] { 8, 8, 7 },
               "Deal 8 + 8 + 7 damage.\nGuard Break: the enemy's next combo loses its first attack.", guardBreak: true),
        Attack("ATK_23", "Skyward Slash", new[] { 2, 3 }, "Compile23", new[] { 13, 13 }, "Deal 13 damage twice."),
        Attack("ATK_123", "Heavenfall", new[] { 1, 2, 3 }, "Compile123", new[] { 30, 13 },
               "Deal 30 + 13 damage.\nGuard Break.", guardBreak: true),

        // 18/10 (claude/POSTURE_DESIGN.md): the Counter damage bonus became a Posture gain bonus.
        Defense("DEF_1", "Guard Stance", new[] { 1 }, 0.2f, 0f, 0f, "Next enemy turn: take 20% less damage.", 2),
        Defense("DEF_2", "Riposte", new[] { 2 }, 0f, 0.25f, 0f, "Next enemy turn: your deflects build 25% more enemy Posture.", 2),
        Defense("DEF_3", "Calm Mind", new[] { 3 }, 0f, 0f, 0.04f, "Next enemy turn: deflect window +0.04s.\nDeflecting gets easier.", 2),
        Defense("DEF_12", "Thorn Shield", new[] { 1, 2 }, 0.3f, 0.35f, 0f, "Next enemy turn: take 30% less damage, deflects build 35% more Posture."),
        Defense("DEF_13", "Steady Shield", new[] { 1, 3 }, 0.3f, 0f, 0.05f, "Next enemy turn: take 30% less damage, deflect window +0.05s."),
        Defense("DEF_23", "Ready Stance", new[] { 2, 3 }, 0f, 0.35f, 0.05f, "Next enemy turn: deflects build 35% more Posture, deflect window +0.05s."),
        Defense("DEF_123", "Immovable", new[] { 1, 2, 3 }, 0.4f, 0.5f, 0.06f,
                "Next enemy turn: take 40% less damage, deflects build 50% more Posture, deflect window +0.06s.\nA tap also deflects Heavy attacks (no counter).", tapHeavy: true),

        // Buff compiles (10/10): Second Wind 1 + Mending 2 = Renewal, Whetstone 3 + Focus 4 = Fury.
        // Second Wind 12 -> 10 (developer 10/10). Regen ticks at the start of the next Player turns.
        Buff("BUF_HEAL", "Second Wind", BuffKind.Heal, 10, "BuffCard_Heal", "Heal 10 HP.", new[] { 1 }),
        Buff("BUF_REGEN", "Mending", BuffKind.Regen, 5, "BuffCard_Regen",
             "Heal 5 HP now and 5 HP at the start of each of your next 2 turns.", new[] { 2 }, regenPerTurn: 5, regenTurns: 2),
        // Renewal 10 + 4x2 -> 12 + 6x2 = 24 (10/10): close to playing both cards (10 + 15 = 25) for one slot + 4★.
        Buff("BUF_RENEWAL", "Renewal", BuffKind.Regen, 12, "BuffCard_Renewal",
             "Heal 12 HP now and 6 HP at the start of each of your next 2 turns.", new[] { 1, 2 }, regenPerTurn: 6, regenTurns: 2),
        Buff("BUF_SHARPEN", "Whetstone", BuffKind.Sharpen, 3, "BuffCard_Sharpen", "Attacks AFTER this card in the chain deal +3 damage per hit.",
             new[] { 3 }),
        // Focus: % of the next hit (developer 10/10: the bigger the hit, the bigger the boost). 100% was too much;
        // 60% (10/10): placed before Heavy Cleave (12) it gives +7, about Whetstone over 2-3 hits; Heavenfall +18.
        Buff("BUF_FOCUS", "Focus", BuffKind.Empower, 0, "BuffCard_Focus",
             "The next hit AFTER this card in the chain deals +60% damage.", new[] { 4 }, boostedHits: 1, boostPercent: 60),
        // Fury (developer 10/10: % AND flat): each of the next 3 hits = damage + 30% + 5. About +19 (Twin + Quick) to +30
        // (Heavenfall + Quick), avg ~+24 = Whetstone + Focus played apart (~+16..29) for one slot + 4★.
        Buff("BUF_FURY", "Fury", BuffKind.Empower, 5, "BuffCard_Fury",
             "The next 3 hits AFTER this card in the chain deal +30% damage, then +5 more.", new[] { 3, 4 }, boostedHits: 3, boostPercent: 30),
        Buff("BUF_MOMENTUM", "Battle Rhythm", BuffKind.Momentum, 1, "BuffCard_Momentum", "Next enemy turn: +1 Momentum for every successful deflect."),
        // Next turn draws DrawPerTurn + 1 cards (2 + 1; the hand holds at most CardDatabaseSO.MaxHandSize = 8).
        Buff("BUF_DRAW", "Plan Ahead", BuffKind.Draw, 1, "BuffCard_Draw", "Next turn: draw 1 extra card."),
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
            card.EditorSetDefense(spec.reduction, spec.posture, spec.window, spec.tapHeavy);
            card.EditorSetBuff(spec.buff, spec.buffValue, spec.regenPerTurn, spec.regenTurns, spec.boostedHits, spec.boostPercent);

            Sprite art = AssetDatabase.LoadAssetAtPath<Sprite>($"{CardArtFolder}/CARD_ART_{spec.id}.png");
            if (art == null) missingArt++;
            card.EditorSetArt(art, "");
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
