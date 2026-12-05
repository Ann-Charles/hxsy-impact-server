namespace Impact.Server.Domain;

public sealed record CurrentDualPistolBullet(uint LoadedEffectId, uint HitEffectId,
    string IconRaw, uint ConsumptionChildId, int ConsumptionDurationTenths, int ConsumptionSlot);
public sealed record CurrentDualPistolMagazineDefinition(ushort Capacity, int FillPeriodTenths,
    IReadOnlyList<CurrentDualPistolBullet> Bullets, string Provenance);
public sealed record CandidateDualPistolMagazineState(CurrentDualPistolMagazineDefinition? Definition,
    IReadOnlyList<uint> Loaded, TimeSpan NextFillAt, long Revision)
{
    public static CandidateDualPistolMagazineState Empty { get; } = new(null, [], TimeSpan.Zero, 0);
    public float FillElapsedSeconds(TimeSpan now) => Definition is null || Loaded.Count == Definition.Capacity ? 0
        : (float)Math.Clamp((now - NextFillAt).TotalSeconds + Definition.FillPeriodTenths * 0.1,
            0, Definition.FillPeriodTenths * 0.1);
}
public sealed record CandidateDualPistolCast(CandidateDualPistolMagazineState Expected,
    CurrentDualPistolBullet? Bullet, ushort Level, Guid ScopeId)
{
    public bool IsHitPhase(int slice, IReadOnlyList<bool>? effectKeys)
        => Bullet is not null && (effectKeys is null ? slice == 0
            : slice >= 0 && slice < effectKeys.Count && effectKeys[slice] && !effectKeys.Take(slice).Any(value => value));
}

public sealed partial class CandidateCombatEffectRuntime
{
    public void ConfigureDualPistolMagazine(CombatEffectEntity entity,
        CurrentDualPistolMagazineDefinition definition, TimeSpan now)
    {
        RequireNoBatchCommit();
        if (!owners.TryGetValue(entity, out var owner) || (owner.ProfessionMask & 16) == 0
            || definition.Capacity != 4 || definition.FillPeriodTenths <= 0 || definition.Bullets.Count != 6
            || definition.Bullets.Select(bullet => bullet.LoadedEffectId).Distinct().Count() != 6
            || definition.Bullets.Any(bullet => bullet.LoadedEffectId == 0 || bullet.HitEffectId == 0
                || bullet.ConsumptionChildId == 0 || bullet.ConsumptionDurationTenths <= 0)
            || string.IsNullOrWhiteSpace(definition.Provenance))
            throw new InvalidDataException("dual-pistol-magazine-definition-or-owner-unavailable");
        if (owner.DualPistol.Definition is not null)
        {
            if (owner.DualPistol.Definition != definition) throw new InvalidDataException("dual-pistol-magazine-definition-changed");
            return;
        }
        var next = owner.Fork();
        next.DualPistol = new(definition, [], now + TimeSpan.FromMilliseconds(definition.FillPeriodTenths * 100L), 1);
        PublishOwner(entity, next); revision++;
    }

    internal bool CanCastDualPistol(CombatEffectEntity entity, CandidateDualPistolCast cast)
        => owners.TryGetValue(entity, out var owner) && !IsOwnerReserved(entity)
            && owner.DualPistol == cast.Expected && cast.Expected.Definition is not null
            && cast.Level > 0 && cast.ScopeId != Guid.Empty && owner.TransientEffectScopes.Count == 0
            && (cast.Bullet is null ? cast.Expected.Loaded.Count == 0
                : cast.Expected.Loaded.Count > 0 && cast.Expected.Loaded[0] == cast.Bullet.LoadedEffectId
                    && cast.Expected.Definition.Bullets.Contains(cast.Bullet));

    internal CandidateEffectBatchProposal PrepareDualPistolCast(IEnumerable<CandidateCombatEffectApplication> applications,
        TimeSpan now, CombatEffectEntity caster, CandidateDualPistolCast cast, CurrentTargetedSkillDefinition spell)
        => PrepareBatchCore(applications, now, work =>
        {
            if (!work.Owners.TryGetValue(caster, out var owner) || owner.DualPistol != cast.Expected
                || cast.Expected.Definition is not { } definition || owner.TransientEffectScopes.Count != 0)
                throw new Gap("dual-pistol-magazine-state-stale");
            if (cast.Bullet is not { } bullet)
            {
                if (cast.Expected.Loaded.Count != 0) throw new Gap("dual-pistol-empty-cast-mismatch");
                return; // Empty magazines do not forbid an otherwise ordinary learned cast.
            }
            if (cast.Level == 0 || cast.ScopeId == Guid.Empty || !definition.Bullets.Contains(bullet)
                || cast.Expected.Loaded.Count == 0 || cast.Expected.Loaded[0] != bullet.LoadedEffectId)
                throw new Gap("dual-pistol-consumption-source-unavailable");
            work.SpellSource = spell; work.SkillOrigin = CandidateEffectSkillOrigin.From(spell);
            var source = programs(bullet.LoadedEffectId).Program ?? throw new Gap("dual-pistol-carrier-program-unavailable");
            if (source.Gaps.Count != 0 || source.Definition.Kind != 1
                || source.Once.Count(command => command.SourceSlot == bullet.ConsumptionSlot) != 1
                || source.Once.Single(command => command.SourceSlot == bullet.ConsumptionSlot)
                    is not CandidateEffectChildCommand consume
                || consume.ChildIds.Count != 1 || consume.ChildIds[0] != bullet.ConsumptionChildId
                || consume.DurationTenths != bullet.ConsumptionDurationTenths)
                throw new Gap("dual-pistol-consumption-program-shape-unavailable");
            // The same current carrier owns its attributes and2302 visual, but
            // its7011 consumption event must never run at clocked loading time.
            var scoped = source with { Once = source.Once.Where(command => command.SourceSlot != bullet.ConsumptionSlot).ToArray() };
            scoped = scoped with { Definition = scoped.Definition with { RuntimeProgram = scoped } };
            var firstChange = work.Changes.Count;
            var applied = Apply(work, bullet.LoadedEffectId, caster, caster, cast.Level, 1, -2, now, programOverride: scoped);
            if (!applied.Accepted || applied.Suppressed) throw new Gap(applied.Reason ?? "dual-pistol-carrier-refused");
            var scopedChanges = work.Changes.Skip(firstChange).ToArray();
            if (scopedChanges.Any(change => change.Owner != caster
                || change.Change.Kind != CandidateEffectChangeKind.Added))
                throw new Gap("transient-cast-effect-existing-instance-overlap");
            var instances = scopedChanges.Select(change => change.Change.Before.InstanceId).Distinct().ToArray();
            if (instances.Length == 0) throw new Gap("transient-cast-effect-source-instance-missing");
            owner = work.Write(caster);
            owner.TransientEffectScopes.Add(cast.ScopeId, Array.AsReadOnly(instances));
            // This command executes separately from the cast scope. Its timed
            // stacks, five-hit trigger and cooldown retain their actual graph.
            ExecuteOnce(work, consume, caster, caster, cast.Level, now);
            owner = work.Write(caster);
            var resume = cast.Expected.Loaded.Count == definition.Capacity;
            owner.DualPistol = new(definition, Array.AsReadOnly(cast.Expected.Loaded.Skip(1).ToArray()),
                resume ? now + TimeSpan.FromMilliseconds(definition.FillPeriodTenths * 100L) : cast.Expected.NextFillAt,
                checked(cast.Expected.Revision + 1));
        });

    private void AdvanceDualPistolMagazine(Owner owner, TimeSpan now)
    {
        var previous = owner.DualPistol;
        if (previous.Definition is not { } definition || previous.Loaded.Count >= definition.Capacity || previous.NextFillAt > now) return;
        var period = TimeSpan.FromMilliseconds(definition.FillPeriodTenths * 100L);
        var due = (now - previous.NextFillAt).Ticks / period.Ticks + 1;
        var loaded = previous.Loaded.ToList();
        var count = Math.Min(definition.Capacity - loaded.Count, due);
        for (var index = 0; index < count; index++)
            loaded.Add(definition.Bullets[Draw(definition.Bullets.Count)].LoadedEffectId);
        owner.DualPistol = new(definition, Array.AsReadOnly(loaded.ToArray()),
            previous.NextFillAt + TimeSpan.FromTicks(checked(due * period.Ticks)), checked(previous.Revision + 1));
    }

    // Public cast scopes own exact new incarnation-bound instances, including
    // permanent Once children. Clearing one scope cannot remove later same-ID
    // grants or the separate timed consumption graph.
    public CandidateEffectBatchProposal PrepareTransientEffectScopeRemoval(CombatEffectEntity target, Guid scope, TimeSpan now)
    {
        RequireNoBatchCommit();
        var work = Fork();
        // Removing an exact scope does not advance unrelated owners, but its
        // End graph must be born at this cleanup/retry cut, not the last cast
        // or due effect clock retained by Fork.
        work.Now = now;
        if (!work.Owners.TryGetValue(target, out var owner)) return RejectedProposal("transient-effect-scope-owner-unavailable");
        try
        {
            owner = work.Write(target);
            if (owner.TransientEffectScopes.Remove(scope, out var instances))
                foreach (var instance in instances) Cleanup(work, target, owner, owner.Effects.RemoveInstance(instance));
            return CreateProposal(work, revision, []);
        }
        catch (Gap error) { return RejectedProposal(error.Message); }
    }
}
