using System.Globalization;
using UnityEngine;

// One card OR one compile result (Compile 1+2 is its own CardDataSO, made from cards 1 and 2).
// Numbers follow claude/CARD_DESIGN.md. Defense / Buff effects last until the end of the next Enemy turn.
[CreateAssetMenu(fileName = "CardDataSO", menuName = "Cards/Card Data", order = 0)]
public class CardDataSO : ScriptableObject
{
    [Header("Identity")]
    [Tooltip("Stable id, also the art name: ATK_1, ATK_12, DEF_123, BUF_HEAL ...")]
    [SerializeField] private string cardId;
    [SerializeField] private string displayName;
    [SerializeField, TextArea(2, 4)] private string description;
    [SerializeField] private CardType cardType;
    [Tooltip("Base cards: their number (1, 2, 3). Compile results: the numbers they are made of (1, 2 = Compile 1+2).\n" +
             "Buff: 1 Second Wind, 2 Mending, 3 Whetstone, 4 Focus (1+2 / 3+4 compile); empty = never compiles.")]
    [SerializeField] private int[] components = new int[0];
    [SerializeField] private Sprite art;
    [Tooltip("Big value printed on the card face. Empty = generated from the numbers below.")]
    [SerializeField] private string valueLabel;

    [Header("Animation")]
    [Tooltip("Player Animator state played when the chain runs this card (e.g. CardAttack1, Compile12, DefenseCard_1, BuffCard_Heal).")]
    [SerializeField] private string animationState;

    [Header("Attack")]
    [Tooltip("Damage of each hit, in order. Hits land on the AnimEvent_Hit events of the clip.")]
    [SerializeField] private int[] hitDamages = new int[0];
    [Tooltip("Momentum gained for every hit that lands (Blade Whirl).")]
    [SerializeField, Min(0)] private int momentumPerHit;
    [Tooltip("Guard Break (Cross Slash, Heavenfall): the enemy's next combo loses its first attack (combos of 1 attack keep it).")]
    [SerializeField] private bool breaksGuard;

    [Header("Defense (next Enemy turn)")]
    [SerializeField, Range(0f, 0.9f)] private float damageReduction;
    [Tooltip("Deflects build this much more enemy Posture (0.25 = +25%). Replaced the Counter damage bonus (18/10).")]
    [SerializeField, Range(0f, 1f)] private float postureGainBonus;
    [SerializeField, Min(0f)] private float deflectWindowBonus;
    [Tooltip("Immovable: a tap also deflects Heavy attacks (no counter).")]
    [SerializeField] private bool tapDeflectsHeavy;

    [Header("Buff")]
    [SerializeField] private BuffKind buffKind;
    [Tooltip("Heal: HP · Sharpen: damage per hit · Momentum: ★ per deflect · Draw: extra cards\n" +
             "Regen: HP healed now · Empower: damage added to each boosted hit")]
    [SerializeField] private int buffValue;
    [Tooltip("Regen: HP healed at the start of each of the next Regen Turns Player turns.")]
    [SerializeField, Min(0)] private int regenPerTurn;
    [SerializeField, Min(0)] private int regenTurns;
    [Tooltip("Empower: how many of the next hits (after this card in the chain) get Buff Value extra damage.")]
    [SerializeField, Min(0)] private int boostedHits;
    [Tooltip("Empower: each boosted hit also gets this % of its own damage (Focus 60, Fury 30). " +
             "Boosted hit = damage + damage x % + Buff Value.")]
    [SerializeField, Min(0)] private int boostPercent;

    public string CardId => cardId;
    public string DisplayName => displayName;
    public string Description => description;
    public CardType CardType => cardType;
    public int[] Components => components;
    public Sprite Art => art;
    public string AnimationState => animationState;
    public int[] HitDamages => hitDamages;
    public int MomentumPerHit => momentumPerHit;
    public bool BreaksGuard => breaksGuard;
    public float DamageReduction => damageReduction;
    public float PostureGainBonus => postureGainBonus;
    public float DeflectWindowBonus => deflectWindowBonus;
    public bool TapDeflectsHeavy => tapDeflectsHeavy;
    public BuffKind BuffKind => buffKind;
    public int BuffValue => buffValue;
    public int RegenPerTurn => regenPerTurn;
    public int RegenTurns => regenTurns;
    public int BoostedHits => boostedHits;
    public int BoostPercent => boostPercent;
    public int TotalHeal => buffValue + regenPerTurn * regenTurns;   // Heal / Regen

    public bool IsCompile => components != null && components.Length > 1;
    public bool CanCompile => components != null && components.Length == 1;   // Buff: only the numbered ones
    public int BaseNumber => components != null && components.Length == 1 ? components[0] : 0;

    public int TotalDamage
    {
        get
        {
            int total = 0;
            if (hitDamages != null) foreach (int damage in hitDamages) total += damage;
            return total;
        }
    }

    public string ValueLabel => string.IsNullOrEmpty(valueLabel) ? BuildValueLabel() : valueLabel;

    private string BuildValueLabel()
    {
        switch (cardType)
        {
            case CardType.Attack:
                if (hitDamages == null || hitDamages.Length == 0) return "0";
                bool sameHits = true;
                foreach (int damage in hitDamages) sameHits &= damage == hitDamages[0];
                return hitDamages.Length > 1 && sameHits ? $"{hitDamages[0]}x{hitDamages.Length}" : TotalDamage.ToString();
            case CardType.Defense:
                if (damageReduction > 0f) return $"-{Mathf.RoundToInt(damageReduction * 100f)}%";
                if (postureGainBonus > 0f) return $"+{Mathf.RoundToInt(postureGainBonus * 100f)}%";
                return $"+{FormatSeconds(deflectWindowBonus)}";
            default:
                if (buffKind == BuffKind.Regen)
                    return regenPerTurn == buffValue && regenTurns > 0 ? $"+{buffValue}x{regenTurns + 1}" : $"+{TotalHeal}";
                if (buffKind == BuffKind.Empower) return GetBoostText(boostedHits > 1 && (boostPercent == 0 || buffValue == 0));
                return buffValue > 0 ? $"+{buffValue}" : "";
        }
    }

    // Empower: "+60%", "+10x3", "+30%+5" (withHits: "x3" after a single bonus).
    public string GetBoostText(bool withHits)
    {
        string text = boostPercent > 0 && buffValue > 0 ? $"+{boostPercent}%+{buffValue}"
                    : boostPercent > 0 ? $"+{boostPercent}%" : $"+{buffValue}";
        return withHits && boostedHits > 1 ? $"{text}x{boostedHits}" : text;
    }

    // "0.04s" on every PC (the PC's language would otherwise turn it into "0,04s").
    public static string FormatSeconds(float seconds) => seconds.ToString("0.00", CultureInfo.InvariantCulture) + "s";

#if UNITY_EDITOR
    // Used by the editor tool (Tools > Project D) that creates the card assets.
    public void EditorSetup(string id, string cardName, string text, CardType type, int[] numbers, string animState)
    {
        cardId = id;
        displayName = cardName;
        description = text;
        cardType = type;
        components = numbers ?? new int[0];
        animationState = animState;
    }

    public void EditorSetAttack(int[] hits, int momentumHit, bool guardBreak)
    {
        hitDamages = hits ?? new int[0];
        momentumPerHit = momentumHit;
        breaksGuard = guardBreak;
    }

    public void EditorSetDefense(float reduction, float postureBonus, float windowBonus, bool tapHeavy)
    {
        damageReduction = reduction;
        postureGainBonus = postureBonus;
        deflectWindowBonus = windowBonus;
        tapDeflectsHeavy = tapHeavy;
    }

    public void EditorSetBuff(BuffKind kind, int value, int perTurn = 0, int turns = 0, int hits = 0, int percent = 0)
    {
        boostPercent = percent;
        buffKind = kind;
        buffValue = value;
        regenPerTurn = perTurn;
        regenTurns = turns;
        boostedHits = hits;
    }

    public void EditorSetArt(Sprite sprite, string label)
    {
        art = sprite;
        valueLabel = label;
    }
#endif
}
