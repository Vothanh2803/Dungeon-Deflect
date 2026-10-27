// One physical card in the deck (the deck has several copies of the same CardDataSO).
// Plain C# object: created by DeckSystem at the start of the fight, never serialized.
public sealed class CardInstance
{
    // Loop (27/10): its curse, rolled every time the card is drawn and printed on its face (None for other cards).
    public LoopCurse Curse { get; private set; }

    public void RollCurse()
    {
        bool isLoop = Data != null && Data.CardType == CardType.Buff && Data.BuffKind == BuffKind.Loop;
        Curse = isLoop ? (LoopCurse)UnityEngine.Random.Range(1, 4) : LoopCurse.None;
    }

    private static int nextId;

    public int Id { get; }
    public CardDataSO Data { get; }

    public CardInstance(CardDataSO data)
    {
        Id = ++nextId;
        Data = data;
    }

    public override string ToString() => $"{Data.DisplayName}#{Id}";
}

// The price of a Loop (developer 27/10): one of three, random.
public enum LoopCurse { None, LoseHealth, Vulnerable, NoMomentum }

public static class LoopCurses
{
    public const float HealthCost = 0.2f;        // of max HP, right away (Shield doesn't take it, never kills)
    public const float DamageTakenBonus = 0.5f;  // next Enemy turn

    public static string Text(LoopCurse curse)
    {
        switch (curse)
        {
            case LoopCurse.LoseHealth: return "LOSE 20% HP";
            case LoopCurse.Vulnerable: return "+50% DMG TAKEN";
            case LoopCurse.NoMomentum: return "NO MOMENTUM";
            default: return "RANDOM CURSE";
        }
    }

    // On the card (16 pt, a line is at most 128 px): "+50% DMG TAKEN" is 136, it takes 2 lines.
    public static string FaceText(LoopCurse curse) => curse == LoopCurse.Vulnerable ? "+50% DMG\nTAKEN" : Text(curse);
}
