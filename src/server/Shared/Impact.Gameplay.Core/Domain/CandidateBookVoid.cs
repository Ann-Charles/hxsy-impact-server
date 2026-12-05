namespace Impact.Server.Domain;

public sealed record CurrentBookVoidDefinition(IReadOnlyList<ushort> GeneratedSkills,
    IReadOnlyList<ushort> ReleaseControls, string Provenance)
{
    public IReadOnlyList<CurrentBookVoidGenerationFamily> GenerationFamilies { get; init; } = [];
    public string GenerationPolicy { get; init; } = "local-equal-logical-family-single-draw";
    public string? HistoricalGenerationPolicy { get; init; }
    // Grouping is descriptive. Repeated records do not establish probability,
    // eligibility, or permission to substitute one requested ID for another.
    public IReadOnlyList<CurrentBookVoidUnresolvedGenerationGroup> UnresolvedGenerationGroups { get; init; } = [];

    public string? UnresolvedGenerationReason(ushort skillId)
    {
        var group = UnresolvedGenerationGroups.SingleOrDefault(value => value.SkillIds.Contains(skillId));
        return group is null ? null
            : $"book-void-generation-policy-unavailable: skill={skillId}, group={group.SkillGroup}, current-condition-and-weight-unverified";
    }
}
public sealed record CurrentBookVoidGenerationFamily(ushort SkillGroup, ushort CanonicalSkill,
    IReadOnlyList<ushort> Aliases, IReadOnlyList<uint> EffectIds);
public sealed record CurrentBookVoidUnresolvedGenerationGroup(ushort SkillGroup,
    IReadOnlyList<ushort> SkillIds, IReadOnlyList<uint> EffectIds);
public sealed record CandidateBookVoidState(int Energy, IReadOnlyList<ushort> Skills, long Revision)
{
    public static CandidateBookVoidState Empty { get; } = new(0, Array.Empty<ushort>(), 0);
}
public sealed record CandidateBookVoidCast(uint Selector, int Gain, ushort SkillId,
    long ExpectedRevision, CurrentBookVoidDefinition Definition);

public sealed partial class CandidateCombatEffectRuntime
{
    // Current TextIndex5812 describes generation at50; current14097A240 has
    // three UI slots. One generation, discarded overflow and FIFO eviction are
    // retained local policies; logical-family sampling is an explicit local
    // current-data candidate, not a recovered official probability table.
    internal const int BookVoidThreshold = 50;
    internal const int BookVoidCapacity = 3;

    internal bool CanCastBookVoid(CombatEffectEntity entity, CandidateBookVoidCast cast)
        => owners.TryGetValue(entity, out var owner) && (owner.ProfessionMask & 64) != 0
            && !IsOwnerReserved(entity) && owner.BookVoid.Revision == cast.ExpectedRevision
            && cast.Definition.GenerationPolicy == "local-equal-logical-family-single-draw"
            && cast.Definition.GenerationFamilies.Count > 0
            && cast.Definition.GeneratedSkills.Count == cast.Definition.GenerationFamilies.Count
            && cast.Definition.GeneratedSkills.All(skill => skill != 0)
            && cast.Definition.GeneratedSkills.Distinct().Count() == cast.Definition.GeneratedSkills.Count
            && cast.Definition.GenerationFamilies.Select(family => family.SkillGroup).Distinct().Count()
                == cast.Definition.GenerationFamilies.Count
            && cast.Definition.GenerationFamilies.All(family => family.SkillGroup != 0 && family.Aliases.Count != 0
                && family.Aliases.All(skill => skill != 0) && family.Aliases.Distinct().Count() == family.Aliases.Count
                && family.CanonicalSkill == family.Aliases.Min()
                && cast.Definition.GeneratedSkills.Contains(family.CanonicalSkill))
            && cast.Definition.GenerationFamilies.SelectMany(family => family.Aliases).Distinct().Count()
                == cast.Definition.GenerationFamilies.Sum(family => family.Aliases.Count)
            && (cast.Selector == 2 && cast.Gain is >= 0 and <= short.MaxValue
                || cast.Selector == 3 && cast.Gain == 0 && owner.BookVoid.Skills.Count > 0
                    && owner.BookVoid.Skills[^1] == cast.SkillId
                    && cast.Definition.GeneratedSkills.Contains(cast.SkillId));

    internal void CommitBookVoidCast(CombatEffectEntity entity, CandidateBookVoidCast cast)
    {
        RequireNoBatchCommit();
        if (!CanCastBookVoid(entity, cast)) throw new InvalidDataException("book-void-cast-resource-stale");
        var owner = owners[entity];
        var state = owner.BookVoid;
        var energy = checked(state.Energy + cast.Gain);
        var skills = state.Skills.ToList();
        if (cast.Selector == 3) skills.RemoveAt(skills.Count - 1);
        else if (energy >= BookVoidThreshold)
        {
            // One generation per admitted OnCast; overflow is discarded, not
            // carried into a second draw. No RNG occurs during qualification.
            var generated = cast.Definition.GeneratedSkills[Draw(cast.Definition.GeneratedSkills.Count)];
            energy = 0;
            if (skills.Count == BookVoidCapacity) skills.RemoveAt(0);
            skills.Add(generated);
        }
        var next = owner.Fork();
        next.BookVoid = new(energy, Array.AsReadOnly(skills.ToArray()), checked(state.Revision + 1));
        PublishOwner(entity, next); revision++;
    }
}
