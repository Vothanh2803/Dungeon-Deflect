// One physical card in the deck (the deck has several copies of the same CardDataSO).
// Plain C# object: created by DeckSystem at the start of the fight, never serialized.
public sealed class CardInstance
{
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
