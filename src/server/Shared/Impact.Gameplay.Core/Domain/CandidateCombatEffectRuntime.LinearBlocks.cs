namespace Impact.Server.Domain;

public sealed record CandidateLinearBlockState(CandidateCombatEffectInstance Instance,
    CandidateEffectLinearBlockCommand Command);

public sealed partial class CandidateCombatEffectRuntime
{
    internal string? LinearBlockSourceFailure(CombatEffectEntity target)
    {
        if (!owners.TryGetValue(target, out var owner)) return "linear-block-runtime-owner-unavailable";
        foreach (var external in owner.External.Stacks.Where(pair => pair.Value > 0))
            if (owner.External.Program(external.Key, programs)?.LinearBlocks.Count > 0)
                return $"linear-block-external-instance-owner-unavailable/{external.Key}";
        return null;
    }

    internal IReadOnlyList<CandidateLinearBlockState> LinearBlockSnapshot(CombatEffectEntity target, TimeSpan now)
        => owners.TryGetValue(target, out var owner)
            ? owner.Effects.Snapshot.Where(instance => owner.LinearBlockInstances.Contains(instance.InstanceId)
                && instance.Stack > 0 && (instance.ExpiresAt is null || instance.ExpiresAt > now))
                .SelectMany(instance => (instance.Definition.RuntimeProgram ?? programs(instance.Definition.EffectId).Program)
                    ?.LinearBlocks.Select(command => new CandidateLinearBlockState(instance, command)) ?? [])
                .OrderBy(value => value.Instance.AppliedAt).ThenBy(value => value.Instance.InstanceId)
                .ThenBy(value => value.Command.SourceSlot).ToArray() : [];
}
