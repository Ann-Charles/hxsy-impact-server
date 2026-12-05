namespace Impact.Server.Domain;

public static class PlayerSkillMacroTiming
{
    // Impact 14053BA86 checks Spell+368 bit27 before both group21 and
    // speed/effect/group10 corrections. This is a capability, not a skill ID.
    public static bool HasFixedCooldown(ulong flags) => (flags & 0x8000000UL) != 0;

    public static int InitialCooldown(int basis, ushort group, PlayerBattleAttributeSnapshot attributes, ulong flags = 0)
        => HasFixedCooldown(flags) ? basis : Math.Max(0, checked(basis + (int)(attributes.Channels.GetValueOrDefault("skill.initial-cooldown.0")?.Value ?? 0)
            + (int)(attributes.Channels.GetValueOrDefault($"skill.initial-cooldown.{group}")?.Value ?? 0)));

    public static CandidateSpellRootDurationModifiers Duration(CandidateSpellRootDurationModifiers basis,
        ushort group, PlayerBattleAttributeSnapshot attributes, int destinyPoints = 0)
        => basis with { Multiplier = destinyPoints == 0 ? basis.Multiplier : destinyPoints
                * Math.Max(0, 1 + (attributes.Channels.GetValueOrDefault("skill.star-release-duration-rate")?.Value ?? 0) / 100) };
}
