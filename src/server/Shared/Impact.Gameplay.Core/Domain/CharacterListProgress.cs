namespace Impact.Server.Domain;

// Read-only World selection projection; listing must not initialize Zone progress.
public sealed record CharacterListProgress(ushort Level, uint SecondaryClassMask)
{
    public static CharacterListProgress Initial { get; } = new(1, 0);
}
