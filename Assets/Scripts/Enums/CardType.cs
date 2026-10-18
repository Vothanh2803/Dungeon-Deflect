public enum CardType
{
    Attack,
    Defense,
    Buff
}

// What a Buff card does. Heal + Mending and Whetstone + Focus compile (numbers 1+2 and 3+4, CardDataSO.components);
// Battle Rhythm and Plan Ahead never compile. New values go at the end (assets store the number).
public enum BuffKind
{
    None,
    Heal,       // Second Wind: heal now
    Sharpen,    // Whetstone: +damage per hit for Attack actions AFTER it in this chain
    Momentum,   // Battle Rhythm: +Momentum per deflect during the next Enemy turn
    Draw,       // Plan Ahead: draw extra cards at the start of the next Player turn
    Regen,      // Mending / Renewal: heal now + heal at the start of the next Player turns
    Empower     // Focus / Fury: +damage on the next hit(s) AFTER it in this chain
}
