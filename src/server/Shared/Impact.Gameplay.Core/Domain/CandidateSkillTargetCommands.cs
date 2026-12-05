namespace Impact.Server.Domain;

// A complete current root capability, not a missing-animation fallback.
public static class CandidateSkillTargetCommands
{
    public static bool TrySelect(CurrentTargetedSkillDefinition definition,
        Func<uint, CandidateCombatEffectProgramLookup> programs, out IReadOnlyList<CandidateEffectPetAttackCommand> commands)
    {
        commands = [];
        if (definition.Kind != 2 || definition.AnimationSelector != 0 || definition.TargetMode != 4
            || definition.AreaShapeMode != 0 || definition.EffectIds.Count == 0 || definition.AdditionalRootEffects is not null
            || definition.RawFields.Count != 87 || definition.RawFields[3].Length != 0
            || definition.Damage.AttackOffset != 0 || definition.Damage.Damage != 0
            || definition.RootEffects is not { ProbabilityByte: 100, DurationBits: 0 }) return false;
        var selected = new List<CandidateEffectPetAttackCommand>();
        foreach (var id in definition.EffectIds)
        {
            if (programs(id).Program is not { Gaps.Count: 0, Conditions.Count: 0, ActorConditions.Count: 0,
                Start.Count: 0, End.Count: 0, Forms.Count: 0, Rides.Count: 0, Shields.Count: 0, DeathProtections.Count: 0,
                HealthFloors.Count: 0, DamageTransfers.Count: 0, LinearBlocks.Count: 0, SkillBlocks.Count: 0, PetModifiers.Count: 0, SpellHits.Count: 0, Controls.Count: 0,
                AttributeOverrides.Count: 0, GeneratedStart.Count: 0, BasicAttributes.Count: 0,
                Movement.Count: 0, SpellGroups.Count: 0, PeriodicHealth.Count: 0, PeriodicCommands.Count: 0,
                EventProgram: null } program || program.Definition.PeriodTenths != 0 || program.Once.Count == 0
                || program.Once.Any(command => command is not CandidateEffectPetAttackCommand)) return false;
            selected.AddRange(program.Once.OfType<CandidateEffectPetAttackCommand>());
        }
        commands = selected.AsReadOnly();
        return commands.Count > 0;
    }
}

public sealed record ScenePlayerTargetCommandSource(CandidateCombatEffectRuntime Runtime,
    IReadOnlyList<CandidateEffectPetAttackCommand> Commands,
    Func<CombatEffectEntity, TimeSpan, CandidateEffectBatchProposal> Prepare, string Provenance);

public sealed partial class SharedSceneInstance
{
    private Entry[] PlayerCommandSummons(CombatEffectEntity caster, CandidateEffectPetAttackCommand command)
        => actors.Values.Where(entry => entry.Actor.IsAlive && entry.Summon is { } summon
            && summon.Owner == new ScenePlayerLease(caster.ActorId, caster.Incarnation) && OwnedSummonSourceAlive(summon)
            && OwnedSummonSlot(summon.BirthType) == OwnedSummonSlot(command.BirthType)).ToArray();

    private bool CanExecutePlayerTargetCommands(ScenePlayerLease source, ScenePlayerTargetCommandSource commands)
        => commands.Runtime.CanPublishToScene(this) && commands.Commands.Count > 0
            && commands.Commands.All(command => PlayerCommandSummons(new(source.ActorId, source.Token), command).Length > 0);
}
