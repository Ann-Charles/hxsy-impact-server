namespace Impact.Server.Runtime;

// The decoder supplies business dependencies, not message priorities. The
// scheduler compares these with every preceding unfinished operation.
public sealed record CharacterCommandAccess(CommandDomain Reads, CommandDomain Writes,
    CommandDomain Qualifications = CommandDomain.None, bool SceneOwned = false)
{
    public static CharacterCommandAccess Legacy { get; } = new(CommandDomain.All, CommandDomain.All);
    public static CharacterCommandAccess AssetOnly { get; } = new(CommandDomain.Assets,
        CommandDomain.Assets | CommandDomain.LegacySession);
    public static CharacterCommandAccess AccountPurchase { get; } = new(
        CommandDomain.PermanentAttributes | CommandDomain.Lifecycle,
        CommandDomain.AccountWallet | CommandDomain.Delivery | CommandDomain.LegacySession);
    public static CharacterCommandAccess AssetAndProfile { get; } = new(
        CommandDomain.Assets | CommandDomain.PermanentAttributes,
        CommandDomain.Assets | CommandDomain.PermanentAttributes | CommandDomain.RuntimeHealth | CommandDomain.LegacySession);
    public static CharacterCommandAccess Movement { get; } = new(CommandDomain.Lifecycle,
        CommandDomain.SceneState | CommandDomain.Movement, SceneOwned: true);
    public static CharacterCommandAccess Combat(bool requiresAssets) => new(
        CommandDomain.PermanentAttributes | CommandDomain.Lifecycle | (requiresAssets ? CommandDomain.Assets : 0),
        CommandDomain.SceneState | CommandDomain.RuntimeHealth | CommandDomain.Movement
            | (requiresAssets ? CommandDomain.Assets : 0),
        CommandDomain.PermanentAttributes, SceneOwned: true);
}
