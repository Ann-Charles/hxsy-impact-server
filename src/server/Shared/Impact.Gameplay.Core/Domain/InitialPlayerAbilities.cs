namespace Impact.Server.Domain;

public readonly record struct InitialPlayerAbility(ushort SkillId, byte RawValue);

public static class InitialPlayerAbilities
{
    public const ushort GroundJumpSkillId = 62005;
    public const ushort AirJumpSkillId = 62006;

    // Own official stream 2477 S4480 confirms both jump IDs with RawValue 1.
    // Jump-only fallback for synthetic/no-catalog sessions. ClientSkillCatalog adds observed
    // profession/common registrations; flight motion and animation have independent handlers.
    // .58 S4480 stores RawValue as a u16 in the player's skill-value map; its meaning is unconfirmed.
    public static IReadOnlyList<InitialPlayerAbility> LocalBaseline { get; } =
        Array.AsReadOnly(new[]
        {
            new InitialPlayerAbility(GroundJumpSkillId, 1),
            new InitialPlayerAbility(AirJumpSkillId, 1)
        });
}
