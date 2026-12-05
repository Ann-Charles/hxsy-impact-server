namespace Impact.Server.Domain;

public static partial class PlayerExtendedCombatMacros
{
    internal const string ElementFloorPrefix = "combat.received-element-floor.";
    internal const string WeaponSkillReceivedPrefix = "combat.received-weapon-skill.";

    private static IEnumerable<PlayerAttributeDefinition> CreateReceivedDefinitions()
    {
        for (var element = 0; element <= 8; element++)
            yield return new(ElementFloorPrefix + element, null, AttributeStage.Limit, AttributeUnit.PercentagePoints,
                new(), true, "Current2105 selector/rate pair; local minimum signed received-element rate, selector8 all damage elements");
        for (var ordinal = 1; ordinal <= 21; ordinal++)
            yield return new(WeaponSkillReceivedPrefix + ordinal, null, AttributeStage.Limit, AttributeUnit.PercentagePoints,
                new(SkillWeaponMask: 1u << (ordinal - 1)), true,
                "Current2172 fixed equal rate pair and 1-based weapon ordinal; local independent received skill multiplier");
    }

    private static void ProjectReceived(uint kind, IReadOnlyList<decimal> p, Action<string, decimal> add)
    {
        if (kind == 2105)
        {
            if (p[0] is < 0 or > 8 || p[1] is < -100 or > 100 || p.Skip(2).Any(v => v != 0))
                throw new InvalidDataException("received-element-floor-selector-domain-unqualified");
            add(ElementFloorPrefix + checked((int)p[0]), p[1]);
            return;
        }
        // The current formal source has an equal pair and no auxiliary axes.
        // A nonconstant range or unexplained controls keep their own gap.
        if (p[0] != p[1] || p[0] is < -100 or > 1000 || p[2] != 0 || p[3] != 0
            || p[4] is < 1 or > 21 || p[5] != 0)
            throw new InvalidDataException("received-weapon-skill-fixed-pair-or-ordinal-unqualified");
        add(WeaponSkillReceivedPrefix + checked((int)p[4]), p[0]);
    }
}
