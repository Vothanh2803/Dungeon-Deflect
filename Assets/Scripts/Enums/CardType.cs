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
    Sharpen,    // CHAIN buff (27/10): Whetstone +% damage / Focus +Posture per hit / Fury both, for the WHOLE chain
    Momentum,   // Battle Rhythm: +Momentum per deflect during the next Enemy turn
    Draw,       // Plan Ahead: draw extra cards at the start of the next Player turn
    Regen,      // Mending / Renewal: heal now + heal at the start of the next Player turns
    Empower,    // (old Focus / Fury before 27/10, no longer used: no effect)
    Recycle,    // Regroup (27/10): the discard pile back into the deck NOW + draw extra cards next Player turn
    Loop        // Loop (27/10): the chain replays every action before it once; a curse rolled when drawn (CardInstance)
}
