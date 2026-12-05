namespace Impact.Server.Domain;

public readonly record struct LocalSceneInteraction(uint Type, uint Flags)
{
    // Explicit Impact server candidate, not a confirmed native flag name.
    // Current bit13 templates include archaeology sources, traps and effect
    // controllers. They are removed by their own tool/event flow, not ordinary
    // combat. Keep that flow separate from the offensive-target capability.
    private const ulong CandidateSpecialCombatSourceMask = 1UL << 13;
    public static bool IsOrdinaryMonsterSource(uint type, ulong templateFlags)
        => type == 5 && (templateFlags & CandidateSpecialCombatSourceMask) == 0;

    // S36124 +116 bit0 feeds biology virtual392 (offensive target) and virtual400 (its inverse).
    public bool IsOffensiveTarget => (Flags & 1) != 0;

    // Current interaction category plus the collection flag already used by
    // scene placement qualification. Ordinary monster rewards are independent.
    public static bool IsGatherable(SceneBiologyDefinition definition)
        => FromDefinition(definition).Type == 2
            && definition.TemplateFlags is { } flags && (flags & (1UL << 18)) != 0;

    public static LocalSceneInteraction FromDefinition(SceneBiologyDefinition definition)
    {
        // .58 C_Biology column 11 -> definition+208; all 224 observed spawns match packet+100.
        // CategoryRaw is column 7 and does not represent this interaction type.
        if (definition.TemplateInteractionType is not { } type) return default;

        // Same-version observed baseline: type3 NPCs are not offensive targets; type5 monsters
        // and type2 interactable objects are. This is not aggro AI or a complete faction matrix.
        // Retain unknown source types but leave their offensive-target bit disabled.
        var flags = type switch { 2 or 5 => 0x80000003u, 3 => 0x80000002u, _ => 0u };
        if (type == 5 && definition.TemplateFlags is { } templateFlags
            && !IsOrdinaryMonsterSource(type, templateFlags))
            flags &= ~1u;
        return new(type, flags);
    }
}
