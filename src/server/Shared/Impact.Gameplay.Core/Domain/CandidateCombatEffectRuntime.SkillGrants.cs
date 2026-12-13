namespace Impact.Server.Domain;

public sealed partial class CandidateCombatEffectRuntime
{
    public IReadOnlyList<ushort> SceneSkillBar(CombatEffectEntity entity)
        => owners.TryGetValue(entity, out var state) ? SceneSkillBar(state) : [];

    private IReadOnlyList<ushort> SceneSkillBar(Owner state)
    {
        ushort[]? bar = null;
        foreach (var instance in state.Effects.Snapshot)
        {
            if (ProgramOf(instance)?.SceneSkillBar is not { Count: > 0 } current) continue;
            if (current.Count != 6 || bar is not null && !bar.SequenceEqual(current))
                throw new Gap("scene-skill-bar-source-conflict");
            bar ??= current.ToArray();
        }
        return bar is null ? [] : Array.AsReadOnly(bar);
    }

    // Instance membership is the grant lifetime. Stacks, duplicate sources,
    // refresh, removal and expiry use the ordinary effect graph, not a timer.
    public IReadOnlyDictionary<ushort, ushort> TemporarySkills(CombatEffectEntity entity)
        => owners.TryGetValue(entity, out var state)
            ? TemporarySkills(state)
            : new Dictionary<ushort, ushort>();

    private static IReadOnlyDictionary<ushort, ushort> TemporarySkills(Owner state)
        => state.TemporarySkillGrants.Values.SelectMany(skills => skills)
            .Concat(state.LimitedSkillUses.Values.Where(value => value.Remaining != 0).Select(value => value.Skill))
            .Distinct().ToDictionary(id => id, _ => (ushort)1);

    public IReadOnlyDictionary<ushort, ushort> TemporarySkillReplacements(CombatEffectEntity entity)
        => owners.TryGetValue(entity, out var state) ? TemporarySkillReplacements(state) : new Dictionary<ushort, ushort>();

    private static IReadOnlyDictionary<ushort, ushort> TemporarySkillReplacements(Owner state)
    {
        var result = new Dictionary<ushort, ushort>();
        foreach (var (from, to) in state.TemporarySkillSwaps.Values.SelectMany(value => value))
        {
            if (result.TryGetValue(from, out var prior) && prior != to)
                throw new Gap("temporary-skill-replacement-source-conflict/" + from);
            result[from] = to;
        }
        try { _ = CandidateTemporarySkillOverlay.Create(new Dictionary<ushort, ushort>(), new Dictionary<ushort, ushort>(), result); }
        catch (InvalidDataException error) { throw new Gap(error.Message); }
        return result;
    }

    public IReadOnlyDictionary<ushort, uint> TemporarySkillUses(CombatEffectEntity entity)
        => owners.TryGetValue(entity, out var state)
            ? state.LimitedSkillUses.Values.Where(v => v.Remaining != 0).GroupBy(v => v.Skill)
                .ToDictionary(g => g.Key, g => checked((uint)g.Sum(v => v.Remaining))) : new Dictionary<ushort, uint>();

    public bool TryQualifyTemporarySkillUse(CombatEffectEntity entity, ushort skill, TimeSpan now,
        out CandidateLimitedSkillSource? source)
    {
        source = null;
        if (!owners.TryGetValue(entity, out var owner)) return false;
        if (owner.Effects.Snapshot.Any(instance => (instance.ExpiresAt is null || instance.ExpiresAt > now)
            && owner.TemporarySkillGrants.GetValueOrDefault(instance.InstanceId)?.Contains(skill) == true)) return true;
        if (owner.Effects.Snapshot.Any(instance => (instance.ExpiresAt is null || instance.ExpiresAt > now)
            && owner.TemporarySkillSwaps.GetValueOrDefault(instance.InstanceId)?.Values.Contains(skill) == true)) return true;
        source = owner.Effects.Snapshot.Where(instance => instance.ExpiresAt is null || instance.ExpiresAt > now)
            .OrderBy(instance => instance.ExpiresAt ?? TimeSpan.MaxValue).ThenBy(instance => instance.AppliedAt)
            .ThenBy(instance => instance.InstanceId).SelectMany(instance => owner.LimitedSkillUses.Where(pair =>
                pair.Key.Instance == instance.InstanceId && pair.Value.Skill == skill && pair.Value.Remaining != 0)
                .OrderBy(pair => pair.Key.Slot).Select(pair => new CandidateLimitedSkillSource(entity, instance.InstanceId, pair.Key.Slot,
                    skill, pair.Value.Remaining, pair.Value.Version)))
            .FirstOrDefault();
        return source is not null;
    }

    public bool ValidateTemporarySkillSource(CandidateLimitedSkillSource source, TimeSpan now)
        => owners.TryGetValue(source.Owner, out var owner)
            && owner.Effects.Snapshot.SingleOrDefault(instance => instance.InstanceId == source.Instance) is { } instance
            && (instance.ExpiresAt is null || instance.ExpiresAt > now)
            && owner.LimitedSkillUses.TryGetValue((source.Instance, source.SourceSlot), out var budget)
            && budget.Skill == source.SkillId && budget.Remaining == source.ExpectedRemaining && budget.Remaining != 0
            && budget.Version == source.BudgetVersion;

    public CandidateEffectBatchProposal PrepareTemporarySkillUse(CombatEffectEntity entity, ushort skill,
        Guid castSource, TimeSpan now)
    {
        RequireNoBatchCommit();
        if (skill == 0 || castSource == Guid.Empty || !owners.TryGetValue(entity, out var current))
            return RejectedProposal("limited-skill-use-source-unqualified");
        var work = Fork(); work.Now = now;
        if (current.SkillUseReceipts.Contains(castSource)) return CreateProposal(work, revision, []);
        if (!TryQualifyTemporarySkillUse(entity, skill, now, out var source) || source is null)
            return CreateProposal(work, revision, []);
        return PrepareTemporarySkillUse(source, castSource, now);
    }

    public CandidateEffectBatchProposal PrepareTemporarySkillUse(CandidateLimitedSkillSource source, Guid castSource, TimeSpan now)
    {
        RequireNoBatchCommit();
        var entity = source.Owner;
        if (castSource == Guid.Empty || !owners.TryGetValue(entity, out var current))
            return RejectedProposal("limited-skill-use-source-unqualified");
        var work = Fork(); work.Now = now;
        if (current.SkillUseReceipts.Contains(castSource)) return CreateProposal(work, revision, []);
        var key = (source.Instance, source.SourceSlot);
        if (!ValidateTemporarySkillSource(source, now))
            return RejectedProposal("limited-skill-use-original-source-expired-or-exhausted");
        var budget = current.LimitedSkillUses[key];
        var owner = work.Write(entity);
        owner.LimitedSkillUses[key] = (source.SkillId, checked((ushort)(budget.Remaining - 1)), checked(++owner.LimitedSkillVersion));
        owner.SkillUseReceipts.Add(castSource); owner.SkillUseReceiptOrder.Enqueue(castSource);
        while (owner.SkillUseReceiptOrder.Count > 512) owner.SkillUseReceipts.Remove(owner.SkillUseReceiptOrder.Dequeue());
        work.SkillSourceChanges.Add(entity);
        return CreateProposal(work, revision, []);
    }
}
