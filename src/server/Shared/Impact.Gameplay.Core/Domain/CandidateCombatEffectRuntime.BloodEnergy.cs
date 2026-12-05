namespace Impact.Server.Domain;

public sealed record CandidateBloodEnergySpell(int CastGain, IReadOnlyList<CandidateBloodSoulChoice> HitEffects);

public sealed partial class CandidateCombatEffectRuntime
{
    private static Owner BloodOwner(Work work, CombatEffectEntity caster)
        => work.Owners.TryGetValue(caster, out var owner) && (owner.ProfessionMask & 131072) != 0
            ? owner : throw new Gap("blood-energy-profession-owner-unavailable");

    private CandidateEffectMutation? QualifyBloodEnergyProgram(Work work, CandidateCombatEffectProgram program,
        CombatEffectEntity caster, CombatEffectEntity target, Owner owner, bool restoring)
    {
        if (program.Forms.Any(f => f.Form == 8))
        {
            BloodOwner(work, caster);
            if (caster != target) throw new Gap("blood-energy-burst-self-owner-required");
            if (!restoring && HasForm(owner, 8))
            {
                if (program.Gaps.Count != 0) throw new Gap("blood-energy-toggle-program-unqualified: " + string.Join(';', program.Gaps));
                var ids = owner.Forms.Where(p => p.Value == 8).Select(p => p.Key.Instance).Distinct().ToArray();
                var changes = ids.SelectMany(id => owner.Effects.RemoveInstance(id)).ToArray();
                Cleanup(work, target, owner, changes);
                return new(true, false, 0, changes, "blood-energy-form-toggle-off");
            }
            if (owner.BloodEnergy == 0) return new(true, true, 0, [], "blood-energy-form-empty-resource");
        }
        if (!restoring && program.Once.OfType<CandidateEffectBloodSoulCommand>().Any())
        {
            var source = BloodOwner(work, caster);
            if (HasForm(source, 8) || source.BloodEnergy < 2)
                return new(true, true, 0, [], "blood-soul-canexecute-false");
        }
        return null;
    }

    private void ChangeBloodEnergy(Work work, CombatEffectEntity caster, CandidateEffectBloodEnergyCommand command)
    {
        var owner = BloodOwner(work, caster);
        if (command.SkipPositiveInBurst && command.Delta >= 0 && HasForm(owner, 8)) return;
        owner = work.Write(caster);
        owner.BloodEnergy = (int)Math.Clamp((long)owner.BloodEnergy + command.Delta, 0, 10);
        if (owner.BloodEnergy != 0 || command.FirstType == 0 && command.LastType == 0) return;
        // AE29C0 removes by conflict TYPE, not by the numerically similar IDs.
        foreach (var instance in owner.Effects.Snapshot.Where(e => e.Definition.ConflictGroup >= command.FirstType
            && e.Definition.ConflictGroup <= command.LastType).ToArray())
            Cleanup(work, caster, owner, owner.Effects.RemoveInstance(instance.InstanceId));
    }

    private void ConsumeBloodSouls(Work work, CombatEffectEntity caster, CandidateEffectBloodSoulCommand command, TimeSpan now)
    {
        var owner = BloodOwner(work, caster);
        var souls = owner.BloodEnergy / 2;
        var index = souls - command.FirstSoul;
        if (index < 0 || index >= command.Choices.Count) return;
        owner = work.Write(caster);
        var choice = command.Choices[index];
        var lookup = programs(choice.EffectId);
        if (lookup.Program is not { Gaps.Count: 0 })
            throw new Gap($"blood-soul-child-unavailable/{choice.EffectId}: "
                + (lookup.Reason ?? string.Join(';', lookup.Program?.Gaps ?? [])));
        var needsHealthScene = false;
        foreach (var followup in lookup.Program.End.OfType<CandidateEffectTargetChildCommand>())
        {
            var child = programs(followup.ChildId);
            var gaps = followup.DurationTenths == -1 ? child.Program?.DirectGaps ?? child.Program?.Gaps : child.Program?.Gaps;
            if (child.Program is null || gaps is { Count: > 0 })
                throw new Gap($"blood-soul-follow-up-unavailable/{followup.ChildId}: "
                    + (child.Reason ?? string.Join(';', gaps ?? [])));
            needsHealthScene |= child.Program.Once.OfType<CandidateEffectPeriodicHealthAction>().Any(h => h.UsesTargetMaxHp);
        }
        if (needsHealthScene && publishingScene is not SharedSceneInstance)
            throw new Gap("blood-soul-staged-health-scene-owner-unavailable");
        // Literal self, level1, stack1. The chosen current End children supply
        // their own buff durations and 3/6/9/12/15% recovery, not a guessed rate.
        var mutation = Apply(work, choice.EffectId, caster, caster, 1, 1, choice.DurationTenths, now);
        if (!mutation.Accepted && !mutation.Suppressed) throw new Gap(mutation.Reason ?? "blood-soul-child-refused");
        owner.BloodEnergy -= souls * 2;
        owner.BloodSoulConsumptionSequence = checked(owner.BloodSoulConsumptionSequence + 1);
    }

    internal bool CanGainCastBloodEnergy(CombatEffectEntity entity) => owners.TryGetValue(entity, out var owner)
        && (owner.ProfessionMask & 131072) != 0 && !IsOwnerReserved(entity);
    internal void GainCastBloodEnergy(CombatEffectEntity entity, int delta)
    {
        RequireNoBatchCommit();
        if (delta is < 0 or > 10 || !CanGainCastBloodEnergy(entity)) throw new InvalidDataException("blood-energy-cast-owner-unavailable");
        var owner = owners[entity];
        if (HasForm(owner, 8) || delta == 0) return;
        var next = owner.Fork(); next.BloodEnergy = Math.Min(10, owner.BloodEnergy + delta);
        PublishOwner(entity, next); revision++;
    }
}
