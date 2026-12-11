using TMPro;
using UnityEngine;

// Pixel UI kit for the combat screen (sprites made by claude/ui_kit.py, 1 art px = artScale canvas units).
// Field names = sprite names in camelCase (btnTorchPressed <-> btn_torch_pressed): the editor tool fills them by name.
[CreateAssetMenu(fileName = "CombatUISkin", menuName = "UI/Combat UI Skin", order = 0)]
public class CombatUISkinSO : ScriptableObject
{
    [Header("Font / scale")]
    public TMP_FontAsset font;
    [Tooltip("Canvas units per art pixel (UI sprites are imported at PPU 25 = 4 units on a 100 PPU canvas).")]
    public int artScale = 4;
    public float fontSmall = 24f;
    public float fontMedium = 32f;
    public float fontLarge = 48f;
    public float fontHuge = 96f;

    [Header("Panels / buttons (9-slice)")]
    public Sprite panelStone;
    public Sprite panelDark;
    public Sprite panelBanner;
    public Sprite btnTorch;
    public Sprite btnTorchPressed;
    public Sprite btnStone;
    public Sprite btnStonePressed;
    public Sprite btnPurple;
    public Sprite btnPurplePressed;
    public Sprite btnDisabled;
    [Tooltip("The icon-blue button (PLAY, START), btn_blue / btn_blue_pressed.")]
    public Sprite btnBlue;
    public Sprite btnBluePressed;
    [Tooltip("The stage select SELECT STAGE banner in the icon's blue (panel_banner_blue).")]
    public Sprite panelBannerBlue;
    [Tooltip("The sword on the blue START button (icon_sword_blue: ice blade, matches the blue frame).")]
    public Sprite iconSwordBlue;

    [Header("Health / Momentum")]
    public Sprite hpbarFrame;
    public Sprite hpFill;
    public Sprite hpTrail;
    public Sprite hpBack;
    public Sprite orbBack;
    public Sprite orbFill;
    public Sprite orbFrame;

    [Header("Enemy Posture")]
    public Sprite postureFrame;
    public Sprite postureFrameFull;
    public Sprite postureFill;
    public Sprite postureFillPulse;
    public Sprite postureFillHot;
    public Sprite postureFillLost;
    public Sprite postureBack;

    [Header("Enemy Shield")]
    public Sprite hpbarFrameGuard;
    public Sprite hpbarFrameGuardFlash;
    public Sprite hpbarGuardRing;
    public Sprite iconEnemyShield;
    public Sprite iconIntentLight;
    public Sprite iconIntentHeavy;    // next combo has a Heavy
    public Sprite tabCompile;
    public Sprite tabCompileGold;     // 3-card compile (gold line + rivets)

    [Header("Cards")]
    public Sprite cardAtk;
    public Sprite cardDef;
    public Sprite cardHeal;
    public Sprite cardSharpen;
    public Sprite cardMomentum;
    public Sprite cardDraw;
    public Sprite cardAtkCompile;
    public Sprite cardDefCompile;
    public Sprite iconCrown;
    public Sprite cardBack;
    public Sprite cardSelect;
    public Sprite cardSelectMomentum;   // the same border in Momentum purple (chain: cards being compiled)

    [Header("Chain")]
    public Sprite slotEmpty;
    public Sprite slotLock10;
    public Sprite slotLock15;
    public Sprite chipAtk;
    public Sprite chipDef;
    public Sprite chipBuff;
    public Sprite chipCompile;
    public Sprite chipEmpty;
    public Sprite chipLock;
    public Sprite dotLit;
    public Sprite dotDim;
    public Sprite reticle;

    [Header("Deflect")]
    public Sprite deflectDisc;
    public Sprite deflectDiscPressed;
    public Sprite deflectDiscDisabled;
    public Sprite deflectIcon;

    [Header("Counter QTE (pixel art: all set -> CounterQTEView drops its vector circles)")]
    public Sprite counterDisc;        // gold rim, flat colours
    public Sprite counterDiscLit;     // window open: bright rim + 1 px glow ring
    public Sprite counterDiscFail;    // red rim
    public Sprite counterDiscHit;     // success: green rim + glow ring
    public Sprite counterGlyph;       // sword in the middle
    public Sprite counterGlyphFail;
    public Sprite counterCrack;
    public Sprite counterBurst0;      // success rays, 3 frames
    public Sprite counterBurst1;
    public Sprite counterBurst2;

    [Header("Deflect sparks (player, 64x64 at PPU 100, 12 fps)")]
    public Sprite fxDeflectSpark0;
    public Sprite fxDeflectSpark1;
    public Sprite fxDeflectSpark2;
    public Sprite fxDeflectSpark3;
    public Sprite fxDeflectSpark4;

    [Header("Stage progress")]
    public Sprite nodeDone;
    public Sprite nodeCurrent;
    public Sprite nodeFuture;
    public Sprite nodeLine;

    [Header("Icons (12x12)")]
    public Sprite iconSword;
    public Sprite iconSwordGold;
    public Sprite iconSwordDim;
    public Sprite iconShield;
    public Sprite iconHeart;
    public Sprite iconFlame;
    public Sprite iconStar;
    public Sprite iconCard;
    public Sprite iconEye;
    public Sprite iconCounter;
    public Sprite iconSkull;
    public Sprite iconSkullRed;
    public Sprite iconSkullDim;
    public Sprite iconSkullCrown;
    public Sprite iconLock;
    public Sprite iconLink;
    public Sprite iconLinkOpen;   // compile link not pressed yet: the two links apart (iconLink = linked)
    public Sprite iconPlus;
    public Sprite iconPause;
    public Sprite iconHelmetLit;
    public Sprite iconHelmetDim;
    public Sprite iconSwap;
    public Sprite iconCheck;
    public Sprite iconHourglass;
    public Sprite iconChevronUp;
    public Sprite iconChevronDown;
    public Sprite iconClose;
    public Sprite iconQuestion;

    [Header("Sounds (set by tool 2)")]
    [Tooltip("UpgradePickView: TAKE of one of the 3 upgrades after a fight (sfx_ui_upgrade_take).")]
    public AudioClip upgradeTakeSound;
    [Range(0f, 1f)] public float upgradeTakeVolume = 0.8f;
    [Tooltip("MomentumOrbView: each Momentum star landing in the flask (sfx_ui_momentum_gain), higher for each next one.")]
    public AudioClip momentumGainSound;
    [Range(0f, 1f)] public float momentumGainVolume = 0.6f;
    [Tooltip("MomentumGainFxView: each Momentum star that lands on a COMPILE link (sfx_ui_compile_star), higher for each next one.")]
    public AudioClip compileStarSound;
    [Range(0f, 1f)] public float compileStarVolume = 0.6f;
    [Tooltip("MomentumGainFxView: the last star of a spend has landed and the COMPILE link bounces (sfx_ui_compile_link).")]
    public AudioClip compileLinkSound;
    [Range(0f, 1f)] public float compileLinkVolume = 0.7f;
    [Tooltip("HeavyMarkView: one low thump each time the heavy blood mark appears / blinks on (sfx_enemy_heavy_beat).")]
    public AudioClip heavyBeatSound;
    [Range(0f, 1f)] public float heavyBeatVolume = 0.8f;
    [Tooltip("EnemySFXController: a short air swish once per enemy swing, just before the hit (sfx_enemy_swing_whoosh).")]
    public AudioClip enemySwingWhoosh;
    [Range(0f, 1f)] public float enemySwingWhooshVolume = 0.7f;
    [Tooltip("DiscardDropTarget: a card thrown away on the discard pile (sfx_ui_discard).")]
    public AudioClip discardSound;
    [Range(0f, 1f)] public float discardVolume = 0.8f;
    [Tooltip("Button press in the fight's menus: pause menu, upgrade cards (sfx_ui_button, like the main menu).")]
    public AudioClip uiButtonSound;

    [Header("Colors (ART_BIBLE §4)")]
    public Color shadow = Hex(0x131313);
    public Color stoneDark = Hex(0x2a2f4e);
    public Color stone = Hex(0x424c6e);
    public Color stoneLight = Hex(0x657392);
    public Color text = Hex(0xc7cfdd);
    public Color textDim = Hex(0x657392);
    public Color danger = Hex(0xc64524);
    public Color dangerLight = Hex(0xff7a52);
    public Color torch = Hex(0xffa214);
    public Color torchLight = Hex(0xffc825);
    public Color defense = Hex(0x0098dc);
    public Color defenseLight = Hex(0x5fd3ff);
    public Color momentum = Hex(0x7a3fc0);
    public Color momentumLight = Hex(0xb783ff);
    public Color heal = Hex(0x8ee05f);

    [Header("Button text (softer than torchLight / text, on the flat button frames)")]
    [Tooltip("Text on torch buttons (PLAY, START, ADD TO CHAIN...) and on the title banners.")]
    public Color buttonTextTorch = Hex(0xd9a84e);
    [Tooltip("Text on stone / purple buttons (SETTINGS, BACK...).")]
    public Color buttonText = Hex(0xaab3c5);
    [Tooltip("Text on the icon-blue buttons (PLAY, START).")]
    public Color buttonTextBlue = Hex(0xc9f4ff);

    public static Color Hex(int rgb) => new Color(((rgb >> 16) & 255) / 255f, ((rgb >> 8) & 255) / 255f, (rgb & 255) / 255f, 1f);

    // A button label colour asked as torchLight / text gets the softer button colour (alpha kept); other colours stay.
    public Color SoftenButtonText(Color color)
    {
        Color target = Near(color, torchLight) ? buttonTextTorch : Near(color, text) ? buttonText : color;
        target.a = color.a;
        return target;
    }

    private static bool Near(Color a, Color b) => Mathf.Abs(a.r - b.r) + Mathf.Abs(a.g - b.g) + Mathf.Abs(a.b - b.b) < 0.02f;

    // Frame for a card face.
    public Sprite GetCardFrame(CardDataSO card)
    {
        if (card == null) return cardBack;
        switch (card.CardType)
        {
            case CardType.Attack: return card.IsCompile && cardAtkCompile != null ? cardAtkCompile : cardAtk;
            case CardType.Defense: return card.IsCompile && cardDefCompile != null ? cardDefCompile : cardDef;
        }
        switch (card.BuffKind)
        {
            case BuffKind.Heal:
            case BuffKind.Regen: return cardHeal;
            case BuffKind.Sharpen:
            case BuffKind.Empower: return cardSharpen;
            case BuffKind.Momentum:
            case BuffKind.Loop: return cardMomentum;
            default: return cardDraw;
        }
    }

    public static bool IsCompile3(CardDataSO card) =>
        card != null && card.IsCompile && card.Components != null && card.Components.Length >= 3;

    // Small chip in the compact chain bar.
    public Sprite GetChip(CardDataSO card)
    {
        if (card == null) return chipEmpty;
        if (card.IsCompile) return chipCompile;
        if (card.CardType == CardType.Attack) return chipAtk;
        return card.CardType == CardType.Defense ? chipDef : chipBuff;
    }

    public Sprite GetTypeIcon(CardDataSO card)
    {
        if (card == null) return iconQuestion;
        if (card.CardType == CardType.Attack) return card.IsCompile ? iconSwordGold : iconSword;
        if (card.CardType == CardType.Defense) return iconShield;
        switch (card.BuffKind)
        {
            case BuffKind.Heal:
            case BuffKind.Regen: return iconHeart;
            case BuffKind.Sharpen:
            case BuffKind.Empower: return iconFlame;
            case BuffKind.Momentum: return iconStar;
            case BuffKind.Loop: return iconLink;
            default: return iconCard;
        }
    }

    public Color GetTypeColor(CardDataSO card)
    {
        if (card == null) return text;
        if (card.CardType == CardType.Attack) return dangerLight;
        if (card.CardType == CardType.Defense) return defenseLight;
        switch (card.BuffKind)
        {
            case BuffKind.Heal:
            case BuffKind.Regen: return heal;
            case BuffKind.Sharpen:
            case BuffKind.Empower: return torch;
            case BuffKind.Momentum:
            case BuffKind.Loop: return momentumLight;
            default: return text;
        }
    }

    public static string GetTypeName(CardDataSO card)
    {
        if (card == null) return "";
        string type = card.CardType == CardType.Attack ? "ATTACK" : card.CardType == CardType.Defense ? "DEFENSE" : "BUFF";
        return card.IsCompile ? $"{type} · COMPILE" : type;
    }
}
