namespace Impact.Server.Domain;

public enum BuffAttributeProducer { Combat, ItemRecovery, Fury }

// A complete producer snapshot, not a delta. The watermark survives source
// removal; an old add can never resurrect a removed source in this incarnation.
public sealed class BuffAttributeContributionBridge(CombatEffectEntity owner, PlayerAttributeFactory factory)
{
    private readonly object gate = new();
    private readonly Dictionary<BuffAttributeProducer, long> versions = new();
    private readonly Dictionary<BuffAttributeProducer, PlayerAttributeSourceUpdate[]> accepted = new();
    private bool committing;
    private bool retired;

    public AttributeSource Source(BuffAttributeProducer producer, string instance)
    {
        if (!Enum.IsDefined(producer) || string.IsNullOrWhiteSpace(instance))
            throw new InvalidDataException("Invalid Buff contribution source.");
        return new(AttributeSourceKind.Buff, Prefix(producer) + instance);
    }

    private string Prefix(BuffAttributeProducer producer) => $"buff/{owner.Incarnation:N}/{producer}/";

    internal bool QualifiesCombatAttributeSource(CombatEffectEntity identity, CandidateCombatEffectInstance instance,
        PlayerBattleAttributeSnapshot frame, TimeSpan now)
    {
        lock (gate)
        {
            if (retired || identity != owner || frame.ActorId != owner.ActorId || factory.ActorId != owner.ActorId)
                return false;
            var source = Source(BuffAttributeProducer.Combat, instance.InstanceId.ToString("N"));
            if (!factory.OwnsSourceRows(source, instance.Definition.EffectId)) return false;
            // ReadSnapshot selects a precompiled timeline and does not sweep
            // the row ledger. An expired formal instance need not remain an
            // effective modifier while another owner's clock is processed.
            // Its exact installed source must still exist until real Cleanup.
            return instance.ExpiresAt is { } deadline && deadline <= now
                || frame.Totals.Any(total => total.Sources.Any(row => row.Source == source
                    && row.EffectId == instance.Definition.EffectId));
        }
    }

    internal PlayerBattleAttributeSnapshot PreviewSnapshot(BuffAttributeProducer producer,
        IReadOnlyList<PlayerAttributeSourceUpdate> desired, DateTimeOffset now, PlayerAttributeBuildPlan? compiledPlan = null)
    {
        var missing = factory.ReadSources(AttributeSourceKind.Buff)
            .Where(s => s.Instance.StartsWith(Prefix(producer), StringComparison.Ordinal)
                && !desired.Any(u => u.Source == s)).Select(PlayerAttributeSourceUpdate.Remove);
        return compiledPlan is null ? factory.PreviewBatch(desired.Concat(missing), now)
            : compiledPlan.Preview(factory, now, desired.Concat(missing));
    }

    public PlayerAttributeBatchResult ApplySnapshot(CombatEffectEntity identity, BuffAttributeProducer producer,
        long version, IEnumerable<PlayerAttributeSourceUpdate> updates)
        => ApplySnapshot(identity, producer, version, updates, () => { });

    internal PlayerAttributeBatchResult ApplySnapshot(CombatEffectEntity identity, BuffAttributeProducer producer,
        long version, IEnumerable<PlayerAttributeSourceUpdate> updates, Action commit,
        PlayerAttributeBuildPlan? compiledPlan = null)
    {
        ArgumentNullException.ThrowIfNull(updates);
        if (identity != owner || owner.ActorId != factory.ActorId || owner.Incarnation == Guid.Empty
            || !Enum.IsDefined(producer) || version < 0)
            throw new InvalidDataException("Buff attribute owner/generation/version mismatch.");
        // Detach the notification before the validation/commit boundary.
        var desired = updates.Select(u => u with
        {
            Contributions = Array.AsReadOnly(u.Contributions.ToArray()),
            Diagnostics = Array.AsReadOnly((u.Diagnostics ?? []).Select(d => d with
            { RawParameters = d.RawParameters is null ? null : Array.AsReadOnly(d.RawParameters.ToArray()) }).ToArray())
        }).ToArray();
        if (desired.Any(u => u.Source.Kind != AttributeSourceKind.Buff
            || !u.Source.Instance.StartsWith(Prefix(producer), StringComparison.Ordinal))
            || desired.Select(u => u.Source).Distinct().Count() != desired.Length)
            throw new InvalidDataException("Buff snapshot contains an alien or duplicate source.");
        lock (gate)
        {
            if (retired) throw new InvalidDataException("Buff contribution owner has retired.");
            if (committing) throw new InvalidOperationException("A Buff contribution commit cannot reenter its producer.");
            if (versions.TryGetValue(producer, out var previous)
                && (version < previous || version == previous && !Same(desired, accepted[producer])))
                throw new InvalidDataException("Stale or conflicting Buff contribution snapshot.");
            var missing = factory.ReadSources(AttributeSourceKind.Buff)
                .Where(s => s.Instance.StartsWith(Prefix(producer), StringComparison.Ordinal)
                    && !desired.Any(u => u.Source == s)).Select(PlayerAttributeSourceUpdate.Remove);
            // Always reconcile the actual sink, including a replay at the same
            // version. A cached list of sent sources cannot find orphan rows.
            committing = true;
            try
            {
                var result = compiledPlan is null ? factory.ApplyBatch(desired.Concat(missing), commit)
                    : compiledPlan.PublishWithOwner(factory, commit, desired.Concat(missing));
                versions[producer] = version;
                accepted[producer] = desired;
                return result;
            }
            finally { committing = false; }
        }
    }

    private static bool Same(PlayerAttributeSourceUpdate[] left, PlayerAttributeSourceUpdate[] right)
        => left.Length == right.Length && left.Zip(right).All(p => p.First.Source == p.Second.Source
            && p.First.Contributions.SequenceEqual(p.Second.Contributions)
            && (p.First.Diagnostics ?? []).Count == (p.Second.Diagnostics ?? []).Count
            && (p.First.Diagnostics ?? []).Zip(p.Second.Diagnostics ?? []).All(d =>
                d.First with { RawParameters = null } == d.Second with { RawParameters = null }
                && (d.First.RawParameters ?? []).SequenceEqual(d.Second.RawParameters ?? [])));

    public PlayerAttributeBatchResult Reconcile()
    {
        lock (gate)
        {
            if (retired) throw new InvalidDataException("Buff contribution owner has retired.");
            if (committing) throw new InvalidOperationException("A Buff contribution commit cannot reconcile reentrantly.");
            var desired = accepted.Values.SelectMany(s => s).ToArray();
            var missing = factory.ReadSources(AttributeSourceKind.Buff)
                .Where(s => !desired.Any(u => u.Source == s)).Select(PlayerAttributeSourceUpdate.Remove);
            return factory.ApplyBatch(desired.Concat(missing));
        }
    }

    public void Retire()
    {
        lock (gate)
        {
            if (retired) return;
            if (committing) throw new InvalidOperationException("A Buff contribution commit cannot retire reentrantly.");
            factory.ApplyBatch(factory.ReadSources(AttributeSourceKind.Buff).Select(PlayerAttributeSourceUpdate.Remove));
            retired = true;
        }
    }

    internal BuffAttributeContributionBridge TransferTo(PlayerAttributeFactory next)
    {
        lock (gate)
        {
            if (retired || committing) throw new InvalidOperationException("Buff contribution owner cannot transfer now.");
            var replacement = new BuffAttributeContributionBridge(owner, next);
            var states = accepted.ToDictionary(p => p.Key, p => p.Value.Select(u => u with
            {
                Contributions = Array.AsReadOnly(u.Contributions.Select(row => next.Create(row.Source, row.SourceSlot,
                    row.Definition.Id, row.Value, row.Rule, row.ExpiresAt, row.EffectId) with
                    { EvaluationOrder = row.EvaluationOrder, MacroKind = row.MacroKind,
                        NativePanelEquipmentOmission = row.NativePanelEquipmentOmission }).ToArray())
            }).ToArray());
            var desired = states.Values.SelectMany(s => s).ToArray();
            var missing = next.ReadSources(AttributeSourceKind.Buff).Where(s => !desired.Any(u => u.Source == s))
                .Select(PlayerAttributeSourceUpdate.Remove);
            next.ApplyBatch(desired.Concat(missing), () =>
            {
                if (!ReferenceEquals(factory, next))
                    factory.ApplyBatch(factory.ReadSources(AttributeSourceKind.Buff).Select(PlayerAttributeSourceUpdate.Remove));
            });
            foreach (var pair in versions) replacement.versions.Add(pair.Key, pair.Value);
            foreach (var pair in states) replacement.accepted.Add(pair.Key, pair.Value);
            retired = true;
            return replacement;
        }
    }
}

// These channels reuse the already qualified runtime command ledger. Never
// reparse a macro or multiply a definition by Stack: Reset/Start can suppress
// commands, and the applied ledger is the authoritative contribution.
public static class BuffAttributeProjection
{
    public static AttributeRule Add { get; } = new(AttributeMerge.Add,
        "Existing qualified V15 candidate Start contribution ledger; current Impact command mapping");
    public static AttributeRule Latest { get; } = new(AttributeMerge.Latest,
        "Existing qualified attribute override command sequence");

    public static string ElementId(CandidateEffectElementField field, byte element) => CombatModifierAttributeChannels.ElementId(field, element);
    public static IReadOnlyList<PlayerAttributeDefinition> Definitions { get; } = Array.AsReadOnly(
        new[]
        {
            new PlayerAttributeDefinition("buff.attribute-override", null, AttributeStage.Limit, AttributeUnit.Flat,
                new(), true, "Existing qualified runtime target attribute override; Latest command wins",
                CombatRole: CombatAttributeRole.AttributeOverride),
            new PlayerAttributeDefinition("buff.fury.received-mask3", null, AttributeStage.IncomingDamage,
                AttributeUnit.PercentagePoints, new(), true, "Existing Fury2034 mask3/channel0 candidate consumer",
                CombatRole: CombatAttributeRole.FuryReceivedMask3),
            new PlayerAttributeDefinition("buff.fury.received-mask8", null, AttributeStage.IncomingDamage,
                AttributeUnit.PercentagePoints, new(), true, "Existing Fury2034 independent mask8/channel3 mapping",
                CombatRole: CombatAttributeRole.FuryReceivedMask8)
        });
}

public sealed record CombatBuffAttributeState(CandidateCombatEffectInstance Instance,
    IReadOnlyList<CombatBuffElementContribution> Elements, CombatBuffAttributeOverride? Override)
{
    public IReadOnlyList<CurrentCombatEffectMacro> BasicAttributes { get; init; } = [];
    public IReadOnlyList<int>? LevelAttributeBasis { get; init; }
    public int? AttributeDamageRateLimit { get; init; }
    public int? AttributeAgainstTargetRateLimit { get; init; }
    public IReadOnlyList<CombatBuffSpellGroupContribution> SpellGroups { get; init; } = [];
}
public sealed record CombatBuffSpellGroupContribution(int Slot, ushort Group, int Value);
public sealed record CombatBuffElementContribution(int Slot, CandidateEffectElementField Field, byte Element, long Value);
public sealed record CombatBuffAttributeOverride(int Slot, ushort Code, long Sequence);
