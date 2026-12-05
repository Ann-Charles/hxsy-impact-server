namespace Impact.Server.Domain;

// A runtime-issued invocation receipt, not a substitute effect instance or a
// public actor-id credential. The private issuer is never exposed or copied;
// a caller cannot construct a valid receipt from wire values or a catalog row.
internal sealed class CandidateOwnedSummonBirthSource(object issuer, CandidateCombatEffectRuntime runtime,
    CombatEffectEntity caster, CombatEffectEntity target, CandidateCombatEffectProgram program,
    CandidateEffectSummonCommand originalCommand, CandidateEffectSummonCommand publishedCommand,
    Guid? parentInstance, TimeSpan invokedAt)
{
    private readonly object issuerToken = issuer;
    internal bool IssuedBy(object candidate) => ReferenceEquals(issuerToken, candidate);
    internal Guid Invocation { get; } = Guid.NewGuid();
    internal CandidateCombatEffectRuntime Runtime { get; } = runtime;
    internal CombatEffectEntity Caster { get; } = caster;
    internal CombatEffectEntity Target { get; } = target;
    internal CandidateCombatEffectProgram Program { get; } = program;
    internal CandidateEffectSummonCommand OriginalCommand { get; } = originalCommand;
    internal CandidateEffectSummonCommand PublishedCommand { get; } = publishedCommand;
    internal Guid? ParentInstance { get; } = parentInstance;
    internal TimeSpan InvokedAt { get; } = invokedAt;
}

public sealed partial class CandidateCombatEffectRuntime
{
    private readonly object ownedSummonBirthIssuer = new();

    private CandidateOwnedSummonBirthSource IssueOwnedSummonBirthSource(Work work,
        CandidateEffectSummonCommand original, CandidateEffectSummonCommand published,
        CombatEffectEntity caster, CombatEffectEntity target, CandidateCombatEffectInstance? parent, TimeSpan now)
    {
        var source = parent is null ? work.DirectOnceProgram : ProgramOf(parent);
        if (source is null || !OwnedBirthSourceProgramMatches(source, original)
            || !original.IsOwned || published.OwnerRuntime != this || published.SourceEffectId != source.Definition.EffectId
            || published.OwnedOwner != (original.OwnedAtTarget ? target : caster)
            || published.LifetimeOwner != target || published.Count != original.Count
            || published.IndependentLifetime != original.IndependentLifetime
            || published.IndependentLifetime && (published.SourceInstanceId is not null || published.LifetimeTenths <= 0)
            || !published.IndependentLifetime && (parent is null || published.SourceInstanceId != parent.InstanceId))
            throw new Gap("owned-summon-exact-birth-invocation-unavailable");
        return new(ownedSummonBirthIssuer, this, caster, target, source, original, published, parent?.InstanceId, now);
    }

    private static bool OwnedBirthSourceProgramMatches(CandidateCombatEffectProgram source,
        CandidateEffectSummonCommand command)
    {
        var definition = source.Definition;
        return definition.EffectId == command.SourceEffectId && definition.SourceSha256.Length == 64
            && definition.RawFields.Count == 63 && command.SourceSlot is >= 1 and <= 4
            && definition.Macros.Count(macro => macro.SourceSlot == command.SourceSlot && macro.Command is not null) == 1
            && source.Once.Concat(source.PeriodicCommands).Concat(source.End).Any(value => ReferenceEquals(value, command));
    }

    internal bool ValidateOwnedSummonBirthSource(CandidateOwnedSummonBirthSource source,
        CandidateEffectSummonCommand command, CombatEffectEntity caster, CombatEffectEntity target)
        => source.IssuedBy(ownedSummonBirthIssuer) && source.Runtime == this
            && source.Invocation != Guid.Empty && source.Caster == caster && source.Target == target
            && ReferenceEquals(command.BirthSource, source)
            && (command with { BirthSource = null }) == source.PublishedCommand
            && OwnedBirthSourceProgramMatches(source.Program, source.OriginalCommand)
            && programs(command.SourceEffectId).Program is { } current
            && current.Definition.SourceSha256 == source.Program.Definition.SourceSha256
            && current.Definition.RawFields.SequenceEqual(source.Program.Definition.RawFields);
}
