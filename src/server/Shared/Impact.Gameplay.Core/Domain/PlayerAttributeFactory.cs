using System.Collections.ObjectModel;

namespace Impact.Server.Domain;

public enum AttributeStage { Pending, BaseFlat, BasePercentage, OutgoingDamage, IncomingDamage, Hit, Critical, Healing, Reward, Limit }
public enum AttributeUnit { Unknown, Flat, PercentagePoints, Scalar }
public enum AttributeMerge { Add, Maximum, Latest, Minimum }
public enum AttributeSourceKind { Baseline, Equipment, Buff, Passive, Progression }
// Formula ownership is independent of the display name and the selector.
public enum CombatAttributeRole
{
    None, SkillSelfRate, AgainstTargetRate, ReceivedSkillRate, SkillCriticalRate,
    SkillCriticalDamage, AttributeOverride, FuryReceivedMask3, FuryReceivedMask8, PhysicalDamageRate, SkillDamageRate,
    CriticalChance, CriticalDamage, ReceivedCriticalChance, ReceivedCriticalDamage,
    ReceivedDamageRate, ReceivedPeriodicDamageRate, WeaponDamageRate, WeaponCriticalChance, WeaponCriticalDamage,
    ReceivedSpellGroupRate, ReceivedDotDamageRate, SkillAspectDamageRate, ReceivedSkillAspectRate
}

// Selectors describe different facts. TargetAttribute is deliberately not a
// Biology attack element; consumers must supply a separately qualified value.
public sealed record AttributeCondition(int? SkillElement = null, int? TargetAttribute = null,
    int? WeaponType = null, int? TargetWeaponType = null, string? TargetCategory = null,
    string? WeaponSlot = null, string? AttackerCategory = null, uint? SkillWeaponMask = null, ushort? SkillGroup = null, byte? SkillAspect = null)
{
    public CombatElementSet? SkillElements { get; init; }
    public CombatElementSet? TargetAttributes { get; init; }
    public bool HasRequiredFacts(AttributeCondition context) =>
        (!SkillElement.HasValue || context.SkillElement.HasValue || context.SkillElements.HasValue)
        && (!TargetAttribute.HasValue || context.TargetAttribute.HasValue || context.TargetAttributes.HasValue)
        && (!WeaponType.HasValue || context.WeaponType.HasValue)
        && (!TargetWeaponType.HasValue || context.TargetWeaponType.HasValue)
        && (TargetCategory is null || context.TargetCategory is not null)
        && (WeaponSlot is null || context.WeaponSlot is not null)
        && (AttackerCategory is null || context.AttackerCategory is not null)
        && (!SkillWeaponMask.HasValue || context.SkillWeaponMask.HasValue)
        && (!SkillGroup.HasValue || context.SkillGroup.HasValue)
        && (!SkillAspect.HasValue || context.SkillAspect.HasValue);

    public bool Matches(AttributeCondition context) =>
        (!SkillElement.HasValue || (context.SkillElements?.Contains(SkillElement.Value) ?? SkillElement == context.SkillElement))
        && (!TargetAttribute.HasValue || (context.TargetAttributes?.Contains(TargetAttribute.Value) ?? TargetAttribute == context.TargetAttribute))
        && (!WeaponType.HasValue || WeaponType == context.WeaponType)
        && (!TargetWeaponType.HasValue || TargetWeaponType == context.TargetWeaponType)
        && (TargetCategory is null || TargetCategory == context.TargetCategory)
        && (WeaponSlot is null || WeaponSlot == context.WeaponSlot)
        && (AttackerCategory is null || AttackerCategory == context.AttackerCategory)
        && (!SkillWeaponMask.HasValue || (SkillWeaponMask.Value & context.SkillWeaponMask.GetValueOrDefault()) != 0)
        && (!SkillGroup.HasValue || SkillGroup == context.SkillGroup)
        && (!SkillAspect.HasValue || SkillAspect == context.SkillAspect);
}

public sealed record PlayerAttributeDefinition(string Id, string? Name, AttributeStage Stage,
    AttributeUnit Unit, AttributeCondition Condition, bool ConsumerQualified, string Evidence,
    int? NativeKey = null, uint? TextId = null, bool ConditionsQualified = true,
    CombatAttributeRole CombatRole = CombatAttributeRole.None);
public sealed record AttributeSource(AttributeSourceKind Kind, string Instance);
public sealed record AttributeRule(AttributeMerge Merge, string Evidence, double? Minimum = null, double? Maximum = null);
public sealed record PlayerAttributeContribution(AttributeSource Source, int SourceSlot,
    PlayerAttributeDefinition Definition, double Value, AttributeRule Rule, DateTimeOffset? ExpiresAt, uint ActorId, uint EffectId)
{
    // Producer-qualified slot/node ordering for float32 addition. Source identity
    // remains stable across swaps; Latest still follows accepted publication order.
    public int? EvaluationOrder { get; init; }
    // Native EquipmentWnd sums ordinary equipped slots, excluding the dedicated
    // gem container. This flat source still participates in the server core.
    public bool NativePanelEquipmentOmission { get; init; }
    public uint? MacroKind { get; init; }
}
public sealed record PlayerAttributeTotal(PlayerAttributeDefinition Definition, double Value,
    AttributeRule Rule, IReadOnlyList<PlayerAttributeContribution> Sources);

// Per-actor ledger, independent of persistence and transport. It aggregates a
// channel, never multiplies different damage stages into a universal bonus.
// The lifecycle owner supplies stack/conflict decisions and an evidenced rule.
public sealed class PlayerAttributeFactory : IPlayerAttributeContributionSink
{
    private readonly object gate = new();
    private readonly Dictionary<string, PlayerAttributeDefinition> dynamicDefinitions = new(StringComparer.Ordinal);
    private readonly Dictionary<AttributeSource, PlayerAttributeContribution[]> sources = new();
    private readonly Dictionary<AttributeSource, long> sourceOrder = new();
    private long sequence;
    private long revision;
    private bool ownerCommitInProgress;
    private readonly Guid generation = Guid.NewGuid();
    private PlayerBattleAttributeSnapshot[] timeline;
    private Func<IReadOnlyList<PlayerAttributeTotal>, PlayerCombatAttributeCore>? coreCompiler;
    private readonly Dictionary<AttributeSource, PlayerAttributeDiagnostic[]> sourceDiagnostics = new();
    private readonly IReadOnlyDictionary<string, PlayerAttributeDefinition> definitions;

    public PlayerAttributeFactory(uint actorId, IEnumerable<PlayerAttributeDefinition> definitions)
    {
        if (actorId == 0) throw new ArgumentOutOfRangeException(nameof(actorId));
        ActorId = actorId;
        var rows = definitions.ToArray();
        if (rows.Any(d => d is null || string.IsNullOrWhiteSpace(d.Id) || d.Condition is null
            || string.IsNullOrWhiteSpace(d.Evidence) || !Enum.IsDefined(d.Stage) || !Enum.IsDefined(d.Unit)
            || !Enum.IsDefined(d.CombatRole) || d.Condition.SkillWeaponMask == 0))
            throw new InvalidDataException("Invalid attribute registry definition.");
        this.definitions = new ReadOnlyDictionary<string, PlayerAttributeDefinition>(rows.ToDictionary(d => d.Id, StringComparer.Ordinal));
        timeline = Compile([], [], null);
        revision = timeline[^1].Revision;
    }

    public uint ActorId { get; }

    public PlayerAttributeContribution Create(AttributeSource source, int sourceSlot, string attributeId,
        double value, AttributeRule rule, DateTimeOffset? expiresAt = null, uint effectId = 0)
    {
        var definition = ResolveDefinition(attributeId)
            ?? throw new InvalidDataException($"Unknown attribute: {attributeId}");
        // Keep integer flat inputs exact. Native float/percentage channels
        // explicitly retain their float32 input and additive evaluation order.
        if (definition.Unit is AttributeUnit.PercentagePoints or AttributeUnit.Scalar || definition.NativeKey.HasValue) value = (float)value;
        var result = new PlayerAttributeContribution(source, sourceSlot, definition, value, rule, expiresAt, ActorId, effectId);
        Validate(result);
        return result;
    }

    // Validate the entire replacement before changing state. A repeated source
    // refresh replaces its old rows; another instance remains independent.
    public void ReplaceSource(AttributeSource source, IEnumerable<PlayerAttributeContribution> contributions,
        IEnumerable<PlayerAttributeDiagnostic>? diagnostics = null)
        => ApplyBatch([new(source, contributions.ToArray(), diagnostics?.ToArray())]);

    // Every source is replaced as a whole. Preflight the final batch, not each
    // intermediate state, then compile and publish exactly once. Replayed
    // identical states neither bump revisions nor change Latest precedence.
    public PlayerAttributeBatchResult ApplyBatch(IEnumerable<PlayerAttributeSourceUpdate> updates)
        => ApplyBatch(updates, () => { });

    // Prepare every future frame before the owner's commit. The callback must
    // validate its transaction before committing and cannot reenter this factory.
    // A failed callback publishes neither sources nor a new attribute revision.
    internal PlayerAttributeBatchResult ApplyBatch(IEnumerable<PlayerAttributeSourceUpdate> updates, Action commit)
        => ApplyBatchCore(updates, commit, null);

    internal PlayerAttributeBatchResult ApplyCompiledBatch(IEnumerable<PlayerAttributeSourceUpdate> updates,
        Func<IReadOnlyList<PlayerAttributeTotal>, PlayerCombatAttributeCore> compiler)
        => ApplyBatchCore(updates, () => { }, compiler);

    internal PlayerAttributeBatchResult ApplyCompiledBatch(IEnumerable<PlayerAttributeSourceUpdate> updates,
        Func<IReadOnlyList<PlayerAttributeTotal>, PlayerCombatAttributeCore> compiler, Action commit)
        => ApplyBatchCore(updates, commit, compiler);

    private PlayerAttributeBatchResult ApplyBatchCore(IEnumerable<PlayerAttributeSourceUpdate> updates, Action commit,
        Func<IReadOnlyList<PlayerAttributeTotal>, PlayerCombatAttributeCore>? compiler)
    {
        ArgumentNullException.ThrowIfNull(updates);
        ArgumentNullException.ThrowIfNull(commit);
        var batch = updates.Select(DetachAndValidate).ToArray();
        if (batch.Select(u => u.Source).Distinct().Count() != batch.Length)
            throw new InvalidDataException("A batch must contain exactly one final state per source.");
        lock (gate)
        {
            if (ownerCommitInProgress) throw new InvalidOperationException("Attribute publication cannot reenter its owner commit.");
            var changed = batch.Where(u => !SameSourceState(u)).ToArray();
            if (changed.Length == 0)
            {
                // A new compiler must also qualify every future expiry frame
                // before the owner accepts its assets, even for identical rows.
                var unchangedPrepared = compiler is null ? null
                    : Compile(OrderedRows(), sourceDiagnostics.Values.SelectMany(s => s).ToArray(), compiler);
                CommitOwner(commit);
                if (compiler is not null) coreCompiler = compiler;
                if (unchangedPrepared is not null && (unchangedPrepared.Length != timeline.Length
                    || unchangedPrepared.Where((frame, index) => frame.Core != timeline[index].Core).Any()))
                    Publish(unchangedPrepared);
                return new(ActorId, generation, timeline[0].Revision, 0);
            }
            var nextSources = new Dictionary<AttributeSource, PlayerAttributeContribution[]>(sources);
            var nextOrder = new Dictionary<AttributeSource, long>(sourceOrder);
            var nextDiagnostics = new Dictionary<AttributeSource, PlayerAttributeDiagnostic[]>(sourceDiagnostics);
            long nextSequence = sequence;
            foreach (var update in changed)
            {
                nextSources.Remove(update.Source); nextOrder.Remove(update.Source); nextDiagnostics.Remove(update.Source);
                nextSequence = checked(nextSequence + 1);
                if (update.Contributions.Count != 0)
                {
                    nextSources.Add(update.Source, update.Contributions.ToArray());
                    nextOrder.Add(update.Source, nextSequence);
                }
                if (update.Diagnostics!.Count != 0) nextDiagnostics.Add(update.Source, update.Diagnostics.ToArray());
            }
            var prepared = Compile(nextSources.OrderBy(s => nextOrder[s.Key]).SelectMany(s => s.Value).ToArray(),
                nextDiagnostics.Values.SelectMany(s => s).ToArray(), compiler ?? coreCompiler);
            CommitOwner(commit);
            if (compiler is not null) coreCompiler = compiler;
            sources.Clear(); sourceOrder.Clear(); sourceDiagnostics.Clear();
            foreach (var pair in nextSources) sources.Add(pair.Key, pair.Value);
            foreach (var pair in nextOrder) sourceOrder.Add(pair.Key, pair.Value);
            foreach (var pair in nextDiagnostics) sourceDiagnostics.Add(pair.Key, pair.Value);
            sequence = nextSequence;
            Publish(prepared);
            return new(ActorId, generation, prepared[0].Revision, changed.Length);
        }
    }

    private void CommitOwner(Action commit)
    {
        ownerCommitInProgress = true;
        try { commit(); }
        finally { ownerCommitInProgress = false; }
    }

    public IReadOnlyList<AttributeSource> ReadSources(AttributeSourceKind kind)
    {
        lock (gate) return Array.AsReadOnly(sources.Keys.Concat(sourceDiagnostics.Keys)
            .Where(source => source.Kind == kind).Distinct().ToArray());
    }

    // A time-selected frame may already exclude an expired source while its
    // lifecycle owner still owns the installed rows until Cleanup commits.
    // Diagnostics alone are never proof that an attribute source was installed.
    internal bool OwnsSourceRows(AttributeSource source, uint effectId)
    {
        lock (gate) return sources.TryGetValue(source, out var rows)
            && rows.Any(row => row.Source == source && row.ActorId == ActorId && row.EffectId == effectId)
            && (!sourceDiagnostics.TryGetValue(source, out var diagnostics) || diagnostics.Length == 0);
    }

    private PlayerAttributeSourceUpdate DetachAndValidate(PlayerAttributeSourceUpdate update)
    {
        ArgumentNullException.ThrowIfNull(update);
        ArgumentNullException.ThrowIfNull(update.Source);
        var source = update.Source;
        if (!Enum.IsDefined(source.Kind) || string.IsNullOrWhiteSpace(source.Instance))
            throw new InvalidDataException("Invalid attribute source identity.");
        var rows = update.Contributions.ToArray();
        foreach (var row in rows)
        {
            Validate(row);
            if (row.Source != source) throw new InvalidDataException("Attribute source mismatch.");
        }
        if (rows.Select(r => (r.EffectId, r.SourceSlot, r.Definition.Id)).Distinct().Count() != rows.Length)
            throw new InvalidDataException("Duplicate attribute contribution identity.");
        var gaps = (update.Diagnostics ?? []).Select(d => d with
        { RawParameters = d.RawParameters is null ? null : Array.AsReadOnly(d.RawParameters.ToArray()) }).ToArray();
        if (gaps.Any(d => d.Source != source || string.IsNullOrWhiteSpace(d.Code) || string.IsNullOrWhiteSpace(d.Reason)))
            throw new InvalidDataException("Invalid attribute source diagnostic.");
        return new(source, Array.AsReadOnly(rows), Array.AsReadOnly(gaps));
    }

    private bool SameSourceState(PlayerAttributeSourceUpdate update) =>
        (sources.GetValueOrDefault(update.Source) ?? []).SequenceEqual(update.Contributions)
        && SameDiagnostics(sourceDiagnostics.GetValueOrDefault(update.Source) ?? [], update.Diagnostics!);

    private static bool SameDiagnostics(IReadOnlyList<PlayerAttributeDiagnostic> left, IReadOnlyList<PlayerAttributeDiagnostic> right)
        => left.Count == right.Count && left.Zip(right).All(pair =>
            pair.First with { RawParameters = null } == pair.Second with { RawParameters = null }
            && (pair.First.RawParameters ?? []).SequenceEqual(pair.Second.RawParameters ?? []));

    public bool RemoveSource(AttributeSource source)
        => ApplyBatch([PlayerAttributeSourceUpdate.Remove(source)]).Published;

    public int Expire(DateTimeOffset now)
    {
        lock (gate)
        {
            if (ownerCommitInProgress) throw new InvalidOperationException("Attribute expiry cannot reenter its owner commit.");
            var active = OrderedRows().Where(r => !r.ExpiresAt.HasValue || r.ExpiresAt > now).ToArray();
            var gaps = sourceDiagnostics.Values.SelectMany(s => s).Where(d => !d.ExpiresAt.HasValue || d.ExpiresAt > now).ToArray();
            if (active.Length == sources.Values.Sum(s => s.Length)
                && gaps.Length == sourceDiagnostics.Values.Sum(s => s.Length)) return 0;
            var prepared = Compile(active, gaps, coreCompiler);
            int removed = 0;
            foreach (var source in sources.Keys.ToArray())
            {
                var retained = sources[source].Where(r => !r.ExpiresAt.HasValue || r.ExpiresAt > now).ToArray();
                removed += sources[source].Length - retained.Length;
                if (retained.Length == 0) { sources.Remove(source); sourceOrder.Remove(source); }
                else sources[source] = retained;
            }
            foreach (var source in sourceDiagnostics.Keys.ToArray())
            {
                var retained = sourceDiagnostics[source].Where(d => !d.ExpiresAt.HasValue || d.ExpiresAt > now).ToArray();
                if (retained.Length == 0) sourceDiagnostics.Remove(source);
                else sourceDiagnostics[source] = retained;
            }
            Publish(prepared);
            return removed;
        }
    }

    public IReadOnlyList<PlayerAttributeTotal> Snapshot(DateTimeOffset now, AttributeCondition? context = null)
    {
        var snapshot = ReadSnapshot(now);
        return context is null ? snapshot.Totals : Array.AsReadOnly(snapshot.Totals.Where(t =>
            t.Definition.ConditionsQualified && t.Definition.Condition.Matches(context)).ToArray());
    }

    // The owner supplies its qualified calculator once. It is called only when
    // publishing changes, including all future expiration boundaries. It must
    // be pure and use the supplied totals, not wall clock or mutable state.
    public void CompileCombatCore(Func<IReadOnlyList<PlayerAttributeTotal>, PlayerCombatAttributeCore> compiler)
    {
        ArgumentNullException.ThrowIfNull(compiler);
        lock (gate)
        {
            if (ownerCommitInProgress) throw new InvalidOperationException("Core compilation cannot reenter its owner commit.");
            var prepared = Compile(OrderedRows(), sourceDiagnostics.Values.SelectMany(s => s).ToArray(), compiler);
            coreCompiler = compiler;
            Publish(prepared);
        }
    }

    // O(log deadlines), lock free: only chooses an already compiled immutable
    // result. Expire() is ledger cleanup, not a prerequisite for correct reads.
    public PlayerBattleAttributeSnapshot ReadSnapshot(DateTimeOffset now)
    {
        var frames = Volatile.Read(ref timeline);
        int low = 0, high = frames.Length - 1;
        while (low < high)
        {
            int middle = low + (high - low + 1) / 2;
            if (frames[middle].ValidFrom <= now) low = middle;
            else high = middle - 1;
        }
        return frames[low];
    }

    private PlayerAttributeContribution[] OrderedRows() => sources.OrderBy(s => sourceOrder[s.Key]).SelectMany(s => s.Value).ToArray();

    // Producer-side detached projection for an ordered combat transaction.
    // It uses this factory's registry, source precedence and core compiler,
    // but publishes no source, version or live timeline.
    internal PlayerBattleAttributeSnapshot PreviewBatch(IEnumerable<PlayerAttributeSourceUpdate> updates, DateTimeOffset now)
        => PreviewBatchCore(updates, now, null);

    internal PlayerBattleAttributeSnapshot PreviewCompiledBatch(IEnumerable<PlayerAttributeSourceUpdate> updates, DateTimeOffset now,
        Func<IReadOnlyList<PlayerAttributeTotal>, PlayerCombatAttributeCore> compiler)
        => PreviewBatchCore(updates, now, compiler);

    private PlayerBattleAttributeSnapshot PreviewBatchCore(IEnumerable<PlayerAttributeSourceUpdate> updates, DateTimeOffset now,
        Func<IReadOnlyList<PlayerAttributeTotal>, PlayerCombatAttributeCore>? compiler)
    {
        var batch = updates.Select(DetachAndValidate).ToArray();
        if (batch.Select(u => u.Source).Distinct().Count() != batch.Length)
            throw new InvalidDataException("Duplicate preview source identity.");
        lock (gate)
        {
            if (compiler is null && batch.All(SameSourceState)) return ReadSnapshot(now);
            var nextSources = new Dictionary<AttributeSource, PlayerAttributeContribution[]>(sources);
            var nextOrder = new Dictionary<AttributeSource, long>(sourceOrder);
            var nextDiagnostics = new Dictionary<AttributeSource, PlayerAttributeDiagnostic[]>(sourceDiagnostics);
            var nextSequence = sequence;
            foreach (var update in batch.Where(u => !SameSourceState(u)))
            {
                nextSources.Remove(update.Source); nextOrder.Remove(update.Source); nextDiagnostics.Remove(update.Source);
                nextSequence = checked(nextSequence + 1);
                if (update.Contributions.Count != 0)
                {
                    nextSources.Add(update.Source, update.Contributions.ToArray());
                    nextOrder.Add(update.Source, nextSequence);
                }
                if (update.Diagnostics!.Count != 0) nextDiagnostics.Add(update.Source, update.Diagnostics.ToArray());
            }
            return Compile(nextSources.OrderBy(s => nextOrder[s.Key]).SelectMany(s => s.Value).ToArray(),
                nextDiagnostics.Values.SelectMany(s => s).ToArray(), compiler ?? coreCompiler).Last(frame => frame.ValidFrom <= now);
        }
    }

    private PlayerBattleAttributeSnapshot[] Compile(PlayerAttributeContribution[] rows, PlayerAttributeDiagnostic[] gaps,
        Func<IReadOnlyList<PlayerAttributeTotal>, PlayerCombatAttributeCore>? compiler)
    {
        // Validate every future state before publishing: removal of a negative
        // contribution must not reveal a previously hidden integer overflow.
        foreach (var group in rows.GroupBy(r => r.Definition.Id))
            if (group.Select(r => r.Rule).Distinct().Count() != 1)
                throw new InvalidDataException($"Conflicting aggregation rules: {group.Key}");
        var boundaries = rows.Select(r => r.ExpiresAt).Concat(gaps.Select(d => d.ExpiresAt))
            .Where(t => t.HasValue).Select(t => t!.Value).Append(DateTimeOffset.MinValue).Distinct().Order().ToArray();
        var frames = new PlayerBattleAttributeSnapshot[boundaries.Length];
        for (int i = 0; i < boundaries.Length; i++)
        {
            var at = boundaries[i];
            var activeRows = rows.Where(r => !r.ExpiresAt.HasValue || r.ExpiresAt > at).ToArray();
            IReadOnlyList<PlayerAttributeTotal> totals = Array.AsReadOnly(activeRows
                .GroupBy(r => r.Definition.Id).Select(g =>
                {
                    var active = g.ToArray();
                    if (active[0].Rule.Merge == AttributeMerge.Add && active.Any(r => r.EvaluationOrder.HasValue))
                        active = active.OrderBy(r => r.Source.Kind switch
                        { AttributeSourceKind.Equipment => 0, AttributeSourceKind.Passive => 1, AttributeSourceKind.Buff => 2, _ => -1 })
                            .ThenBy(r => r.EvaluationOrder ?? int.MaxValue).ToArray();
                    return new PlayerAttributeTotal(active[0].Definition, Aggregate(active), active[0].Rule, Array.AsReadOnly(active));
                }).ToArray());
            totals = CombatElementBonusTransfers.Apply(totals, activeRows, Aggregate, ResolveDefinition);
            var core = compiler?.Invoke(totals);
            if (compiler is not null && core is null) throw new InvalidDataException("Combat core compiler returned no result.");
            frames[i] = new(ActorId, checked(revision + i + 1), at,
                i + 1 < boundaries.Length ? boundaries[i + 1] : null,
                new ReadOnlyDictionary<string, PlayerAttributeDefinition>(definitions.Concat(dynamicDefinitions)
                    .ToDictionary(p => p.Key, p => p.Value, StringComparer.Ordinal)), totals, core,
                gaps.Where(d => !d.ExpiresAt.HasValue || d.ExpiresAt > at), generation);
        }
        return frames;
    }

    private void Publish(PlayerBattleAttributeSnapshot[] prepared)
    {
        revision = prepared[^1].Revision;
        Volatile.Write(ref timeline, prepared);
    }

    private static double Aggregate(PlayerAttributeContribution[] rows)
    {
        var definition = rows[0].Definition;
        var rule = rows[0].Rule;
        bool nativeFloat = definition.Unit is AttributeUnit.PercentagePoints or AttributeUnit.Scalar || definition.NativeKey.HasValue;
        double value = rule.Merge switch
        {
            AttributeMerge.Add when nativeFloat => rows.Aggregate(0f, (sum, row) => sum + (float)row.Value),
            AttributeMerge.Add => rows.Aggregate(0d, (sum, row) => sum + row.Value),
            AttributeMerge.Maximum => rows.Max(row => row.Value),
            AttributeMerge.Minimum => rows.Min(row => row.Value),
            AttributeMerge.Latest => rows[^1].Value,
            _ => throw new InvalidDataException("Unknown attribute aggregation rule.")
        };
        if (!double.IsFinite(value)) throw new InvalidDataException($"Nonfinite attribute total: {definition.Id}");
        if (rule.Minimum.HasValue) value = Math.Max(value, rule.Minimum.Value);
        if (rule.Maximum.HasValue) value = Math.Min(value, rule.Maximum.Value);
        if (nativeFloat) value = (float)value;
        if (definition.Unit == AttributeUnit.Flat && value is < int.MinValue or > int.MaxValue)
            throw new InvalidDataException($"Signed32 attribute total overflow: {definition.Id}");
        return value;
    }

    private PlayerAttributeDefinition? ResolveDefinition(string id)
    {
        lock (gate)
        {
            if (definitions.TryGetValue(id, out var definition)) return definition;
            if (dynamicDefinitions.TryGetValue(id, out definition)) return definition;
            definition = PlayerPassiveAttributeChannels.DynamicDefinition(id) ?? CombatModifierAttributeChannels.DynamicDefinition(id);
            if (definition is not null) dynamicDefinitions.Add(id, definition);
            return definition;
        }
    }

    private void Validate(PlayerAttributeContribution row)
    {
        if (row.ActorId != ActorId || row.Source is null || !Enum.IsDefined(row.Source.Kind) || string.IsNullOrWhiteSpace(row.Source.Instance)
            || row.SourceSlot < 0 || row.EvaluationOrder < 0 || !double.IsFinite(row.Value) || row.Definition is null
            || ResolveDefinition(row.Definition.Id) != row.Definition
            || row.Rule is null || !Enum.IsDefined(row.Rule.Merge) || string.IsNullOrWhiteSpace(row.Rule.Evidence)
            || row.Rule.Minimum is { } min && !double.IsFinite(min)
            || row.Rule.Maximum is { } max && !double.IsFinite(max)
            || row.Rule.Minimum.HasValue && row.Rule.Maximum.HasValue && row.Rule.Minimum > row.Rule.Maximum)
            throw new InvalidDataException("Invalid attribute contribution or unregistered definition.");
        if (row.Definition.Unit == AttributeUnit.Flat
            && (row.Value != Math.Truncate(row.Value) || row.Value is < int.MinValue or > int.MaxValue
                || row.Rule.Minimum is { } flatMin && (flatMin != Math.Truncate(flatMin) || flatMin is < int.MinValue or > int.MaxValue)
                || row.Rule.Maximum is { } flatMax && (flatMax != Math.Truncate(flatMax) || flatMax is < int.MinValue or > int.MaxValue)))
            throw new InvalidDataException("Current six-axis flat contributions require exact signed32 inputs.");
        if ((row.Definition.NativeKey.HasValue || row.Definition.Unit is AttributeUnit.PercentagePoints or AttributeUnit.Scalar)
            && (!float.IsFinite((float)row.Value) || row.Value != (double)(float)row.Value
                || row.Rule.Minimum is { } floatMin && !float.IsFinite((float)floatMin)
                || row.Rule.Maximum is { } floatMax && !float.IsFinite((float)floatMax)))
            throw new InvalidDataException("Native attribute contribution must retain float32 input precision.");
    }
}
