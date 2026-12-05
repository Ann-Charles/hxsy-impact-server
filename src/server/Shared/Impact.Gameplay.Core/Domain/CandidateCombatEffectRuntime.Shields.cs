namespace Impact.Server.Domain;

public sealed record CandidateEffectTimesShieldState(Guid InstanceId, uint EffectId,
    CandidateEffectTimesShieldCommand Command, int RemainingHits, TimeSpan CreatedAt);
internal sealed record CandidateShieldDamagePreparation(uint Damage, CandidateEffectBatchProposal Proposal);

public sealed partial class CandidateCombatEffectRuntime
{
    public IReadOnlyList<CandidateEffectTimesShieldState> ShieldSnapshot(CombatEffectEntity owner)
        => owners.TryGetValue(owner, out var state) ? Array.AsReadOnly(state.Shields.Values.ToArray()) : [];

    public uint PreviewShieldDamage(CombatEffectEntity target, uint damage)
        => owners.TryGetValue(target, out var owner) && SelectShield(owner) is { } shield
            ? ShieldDamage(shield, damage) : damage;

    private static CandidateEffectTimesShieldState? SelectShield(Owner owner)
        => owner.Shields.Values.Where(s => s.RemainingHits > 0 && s.Command.AbsorbPercent > 0)
            .OrderByDescending(s => s.Command.AbsorbPercent).ThenBy(s => s.CreatedAt).ThenBy(s => s.RemainingHits)
            .ThenBy(s => owner.Effects.Snapshot.First(i => i.InstanceId == s.InstanceId).Caster.ActorId)
            .ThenBy(s => s.EffectId).ThenBy(s => s.Command.SourceSlot).FirstOrDefault();

    private static uint ShieldDamage(CandidateEffectTimesShieldState shield, uint damage)
        => checked((uint)((ulong)damage * (100u - shield.Command.AbsorbPercent) / 100u));

    private void RegisterShields(Owner owner, CandidateCombatEffectInstance instance, CandidateCombatEffectProgram program)
    {
        foreach (var command in program.Shields)
        {
            foreach (var child in new[] { (command.BreakEffectId, command.BreakDurationTenths),
                (command.ExpireEffectId, command.ExpireDurationTenths) }.Where(c => c.Item1 != 0))
            {
                var lookup = programs(child.Item1);
                var gaps = child.Item2 == -1 ? lookup.Program?.DirectGaps ?? lookup.Program?.Gaps : lookup.Program?.Gaps;
                if (lookup.Program is null || gaps is { Count: > 0 })
                    throw new Gap($"times-shield-follow-up-unavailable/{child.Item1}: "
                        + (lookup.Reason ?? string.Join(';', gaps ?? [])));
            }
            // Native Execute inserts only when this source/effect is absent.
            // Reset/stack changes retain consumed hits and original creation time.
            owner.Shields.TryAdd((instance.InstanceId, command.SourceSlot), new(instance.InstanceId,
                instance.Definition.EffectId, command, command.Hits,
                TimeSpan.FromSeconds(Math.Floor(instance.AppliedAt.TotalSeconds))));
        }
    }

    private uint AbsorbShieldDamage(Work work, CombatEffectEntity target, uint damage)
    {
        if (!work.Owners.TryGetValue(target, out var owner)) throw new Gap("times-shield-target-owner-unavailable");
        foreach (var external in owner.External.Stacks.Where(p => p.Value != 0))
            if (owner.External.Program(external.Key, programs) is { Shields.Count: > 0 })
                throw new Gap($"times-shield-external-counter-owner-unavailable/{external.Key}");
        // GetHurt A3D535/A3D7DE: one strongest percentage; older timer second,
        // then fewer remaining hits, then native source/effect iteration order.
        var shield = SelectShield(owner);
        if (shield is null || damage == 0) return damage;
        owner = work.Write(target);
        // A3DA24 performs integer truncation of damage*(100-percent)/100.
        var remainingDamage = ShieldDamage(shield, damage);
        owner.Shields[(shield.InstanceId, shield.Command.SourceSlot)] = shield with { RemainingHits = shield.RemainingHits - 1 };
        if (shield.RemainingHits == 1)
        {
            work.ShieldTransitionsStart ??= work.Changes.Count;
            Cleanup(work, target, owner, owner.Effects.RemoveInstance(shield.InstanceId));
        }
        return remainingDamage;
    }

    private void FinishShields(Work work, CombatEffectEntity target, Owner owner, CandidateCombatEffectInstance instance)
    {
        var removed = owner.Shields.Where(p => p.Key.Instance == instance.InstanceId).ToArray();
        foreach (var shield in removed) owner.Shields.Remove(shield.Key);
        foreach (var (_, shield) in removed)
        {
            // B3A970: permanent RestTime=-2 never enters either timed branch.
            if (instance.ExpiresAt is not { } deadline) continue;
            bool restPositive = deadline - work.Now >= TimeSpan.FromMilliseconds(100);
            uint child = 0; int duration = 0;
            if (shield.RemainingHits <= 0 || shield.Command.ExpireEffectId == 0)
            {
                if (restPositive) { child = shield.Command.BreakEffectId; duration = shield.Command.BreakDurationTenths; }
            }
            else if (!restPositive)
            { child = shield.Command.ExpireEffectId; duration = shield.Command.ExpireDurationTenths; }
            if (child == 0) continue;
            // Rollback constructs both participants as the shield bearer;
            // literal level1 and stack1, preserving public condition admission.
            var mutation = ApplyRoot(work, new(child, target, target, 1, 1, duration) { PersistSelfEffect = true }, work.Now);
            if (!mutation.Accepted && !mutation.Suppressed)
                work.DeferredChildDiagnostics.Add($"times-shield-follow-up/{instance.Definition.EffectId}/{child}: {mutation.Reason}");
        }
    }

    private Work ForkPrepared(Work source)
    {
        var copy = new Work(source.Owners.ToDictionary(), source.Originals,
            source.BaseKnownStates, source.BaseControlStates)
            { Now = source.Now, Operations = source.Operations, PersistSelfEffect = source.PersistSelfEffect,
                SpellSource = source.SpellSource, SkillOrigin = source.SkillOrigin, AttackContext = source.AttackContext,
                ShieldTransitionsStart = source.ShieldTransitionsStart };
        // A descendant proposal cannot share the parent's mutable detached
        // owners: either branch may stamp persistent revisions during commit.
        foreach (var entity in source.WrittenOwners)
            if (source.Owners.TryGetValue(entity, out var owner)) copy.PutOwned(entity, owner.Fork());
        copy.Changes.AddRange(source.Changes); copy.ControlChanges.AddRange(source.ControlChanges);
        copy.WorldActions.AddRange(source.WorldActions); copy.DeferredChildDiagnostics.AddRange(source.DeferredChildDiagnostics);
        copy.ExternalStateOwners.UnionWith(source.ExternalStateOwners);
        foreach (var p in source.AttackHealth) copy.AttackHealth[p.Key] = p.Value;
        foreach (var p in source.PreparedHealth) copy.PreparedHealth[p.Key] = p.Value;
        copy.HealthCuts.AddRange(source.HealthCuts); copy.TransferredHealth.AddRange(source.TransferredHealth);
        return copy;
    }
}
