namespace Impact.Server.Domain;

public sealed record ScenePlayerSkillCasterResourceSource(CandidateCombatEffectRuntime Runtime,
    IReadOnlyList<uint> EffectIds, string Provenance);

// A bounded keeping cast can carry a resource-only self child alongside its
// hostile hit root. Select actual compiled commands, never a skill ID or a
// tooltip number. Other self children retain their ordinary effect phase.
public static class CandidateSkillCasterResources
{
    internal static bool IsPositiveBloodEnergyWrapper(CandidateCombatEffectProgram child)
        => child is { Gaps.Count: 0, Conditions.Count: 0, ActorConditions.Count: 0, Start.Count: 0, End.Count: 0,
            Forms.Count: 0, Rides.Count: 0, Shields.Count: 0, DeathProtections.Count: 0, HealthFloors.Count: 0, DamageTransfers.Count: 0, LinearBlocks.Count: 0, SkillBlocks.Count: 0, PetModifiers.Count: 0,
            SpellHits.Count: 0, Controls.Count: 0, AttributeOverrides.Count: 0, GeneratedStart.Count: 0,
            BasicAttributes.Count: 0, Movement.Count: 0, SpellGroups.Count: 0, PeriodicHealth.Count: 0,
            EventProgram: null }
            && child.Once is [CandidateEffectBloodEnergyCommand { Delta: > 0, SkipPositiveInBurst: true }]
            && child.PeriodicCommands.All(periodic => periodic == child.Once[0]);

    // Local lifecycle policy for an instantaneous positive grant carried by a
    // short resource-only enchant. Its Once command already settles the raw
    // delta; the compiler's identical periodic copy must not settle it again
    // at the sole final dispatch. Keep ordinary lifetime/Buff publication.
    internal static bool IsShortBloodEnergyWrapper(CandidateCombatEffectProgram child, TimeSpan lifetime)
        => lifetime > TimeSpan.Zero && child.Definition.CandidatePeriodTenths > 0
            && lifetime <= TimeSpan.FromMilliseconds(child.Definition.CandidatePeriodTenths * 100L)
            && IsPositiveBloodEnergyWrapper(child);

    public static IReadOnlyList<CandidateEffectChildCommand> Select(CandidateCombatEffectProgram parent,
        Func<uint, CandidateCombatEffectProgramLookup> programs)
    {
        if (parent.Gaps.Count != 0 || parent.Conditions.Count != 0) return [];
        return Array.AsReadOnly(parent.Once.OfType<CandidateEffectChildCommand>().Where(command =>
        {
            if (!command.AtCaster || command.SwapParticipants || command.RandomChoice || command.ChildIds.Count != 1)
                return false;
            var child = programs(command.ChildIds[0]).Program;
            return child is not null && IsPositiveBloodEnergyWrapper(child)
                // Only a resource-only direct/short self child belongs here;
                // ongoing periodic grants remain in the ordinary effect graph.
                && (child.PeriodicCommands.Count == 0 || command.DurationTenths == -1
                    || command.DurationTenths > 0 && IsShortBloodEnergyWrapper(child,
                        TimeSpan.FromMilliseconds(command.DurationTenths * 100L)));
        }).ToArray());
    }
}

public sealed partial class CandidateCombatEffectRuntime
{
    public CandidateEffectBatchProposal PrepareSpellCasterResources(IEnumerable<uint> roots,
        CombatEffectEntity caster, ushort level, CurrentTargetedSkillDefinition definition, TimeSpan now)
    {
        RequireNoBatchCommit();
        var work = Fork();
        if (!work.Owners.ContainsKey(caster)) return RejectedProposal("spell-caster-resource-owner-unavailable");
        work.SpellSource = definition;
        work.SkillOrigin = CandidateEffectSkillOrigin.From(definition);
        try
        {
            foreach (var id in roots)
            {
                if (!definition.EffectIds.Contains(id)) throw new Gap("spell-caster-resource-root-mismatch");
                var program = programs(id).Program ?? throw new Gap("spell-caster-resource-program-unavailable");
                var commands = CandidateSkillCasterResources.Select(program, programs);
                if (commands.Count == 0) throw new Gap("spell-caster-resource-command-unavailable");
                // This phase settles the resource operation once. The current
                // short wrapper also has a periodic copy of3032; installing its
                // clock would add another unit at final dispatch. Project only
                // this resource-only wrapper to the common direct-effect path,
                // retaining its probability, caster, level switch and raw delta.
                foreach (var command in commands)
                    ExecuteOnce(work, command with { DurationTenths = -1 }, caster, caster, level, now);
            }
            return CreateProposal(work, revision, []);
        }
        catch (Gap error) { return RejectedProposal(error.Message); }
    }
}

public sealed partial class SharedSceneInstance
{
    private bool CommitPlayerSkillCasterResources(ScenePlayerTargetSkillPlan plan)
    {
        if (plan.Profile.CasterResources is not { } source) return true;
        var caster = new CombatEffectEntity(plan.Source.ActorId, plan.Source.Token);
        var before = source.Runtime.ProfessionResource(caster)?.BloodEnergy;
        var proposal = source.Runtime.PrepareSpellCasterResources(source.EffectIds, caster,
            plan.Profile.Definition.FormulaKey, plan.Profile.Definition, elapsed);
        if (!TryCommitCombatEffectState(proposal)) return false;
        Console.WriteLine($"[{DateTimeOffset.Now:O}] skill caster resources committed: actor={plan.Source.ActorId}, "
            + $"skill={plan.Profile.Definition.SkillId}, cast={plan.CastId}, bloodBefore={before}, "
            + $"bloodAfter={source.Runtime.ProfessionResource(caster)?.BloodEnergy}");
        return true;
    }
}
