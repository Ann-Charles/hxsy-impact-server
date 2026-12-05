using System.Globalization;
using Impact.Server.Domain;

namespace Impact.Server.Persistence.ClientData;

public sealed partial class ClientEffectCommandFactory
{
    private void DecodeRetireEmitter(CurrentCombatEffectDefinition definition, CurrentCombatEffectMacro macro, Emission output)
    {
        if (definition.Kind != 1 || macro.Command!.Parameters.Any(value => value != 0))
            throw new FormatException("finite-emitter-self-retirement-parameters-unqualified");
        output.Once.Add(new CandidateEffectRetireEmitterCommand(macro.SourceSlot));
    }

    private SceneMonsterSkillProfile QualifyFixedEmitter(SceneBiologyDefinition biology, int lifetime)
    {
        var profile = definitions.ReadFixedEmitterProfile(biology, lifetime,
            new(predicates.GetRuntimeKey(SharedSceneInstance.OrdinarySpellRuntimePolicy), predicates.Programs.Get));
        var path = new HashSet<uint>(); var operations = 0;
        void Visit(uint id, int depth, bool atEmitter, bool hostileArea, int duration)
        {
            if (depth > 16 || !path.Add(id) || ++operations > 64)
                throw new InvalidDataException("fixed-emitter-birth-graph-cycle-or-budget");
            try
            {
                var source = definitions.Get(id).Definition ?? throw new InvalidDataException($"fixed-emitter-birth-source/{id}");
                var program = Compile(source);
                if (program.Gaps.Count != 0 || source.Kind is not (1 or 2) || program.EventProgram is not null
                    || program.Start.Count != 0 || program.End.Count != 0 || program.BasicAttributes.Count != 0
                    || program.Controls.Count != 0 || program.Forms.Count != 0 || program.Rides.Count != 0
                    || program.Shields.Count != 0 || program.DeathProtections.Count != 0 || program.HealthFloors.Count != 0
                    || program.DamageTransfers.Count != 0 || program.LinearBlocks.Count != 0 || program.SkillBlocks.Count != 0 || program.PetModifiers.Count != 0
                    || program.AttributeOverrides.Count != 0 || program.GeneratedStart.Count != 0 || program.Movement.Count != 0
                    || program.SpellGroups.Count != 0 || program.SpellHits.Count != 0
                    || program.GrantedSkills.Count != 0 || program.SwappedSkills.Count != 0 || program.LimitedSkillGrants.Count != 0
                    || program.ActorConditions.Count != 0 || program.Conditions.Count != 0)
                    throw new InvalidDataException($"fixed-emitter-birth-graph-unqualified/{id}:" + string.Join(';', program.Gaps));
                // Current finite props also carry an explicit self-death clock.
                // Only their own exact -100% max-HP terminal is independent of
                // an offensive cache/formula; no hostile or arbitrary HP graph
                // is qualified by being reachable from a fixed summon.
                if (program.PeriodicHealth.Any(command => !atEmitter || !command.UsesTargetMaxHp
                    || command.MinimumRate != -100 || command.MaximumRate != -100
                    || command.MinimumAttackRate != 0 || command.MaximumAttackRate != 0
                    || command.CasterRecoveryRate is not null))
                    throw new InvalidDataException($"fixed-emitter-birth-health-unqualified/{id}");
                foreach (var command in program.Once.Concat(program.PeriodicCommands))
                    switch (command)
                    {
                        case CandidateEffectTargetChildCommand child when child.TargetMode is 1 or 4 or 6 or 13:
                            Visit(child.ChildId, depth + 1,
                                child.TargetMode is 6 or 13 || child.TargetMode == 1 && atEmitter,
                                child.TargetMode == 4 && child.Friendship == 0 && child.Radius > 0
                                    || child.TargetMode == 1 && hostileArea,
                                child.DurationTenths); break;
                        case CandidateEffectDisplacementCommand { Distance: 0, Action: 102, Speed: 100, MoveCaster: false, Offset: 0 }:
                            break;
                        case CandidateEffectRetireEmitterCommand when atEmitter:
                            break;
                        // The existing scene taunt owns the actual target's
                        // effect instance and the emitter's exact incarnation.
                        // It cannot outlive this finite source graph.
                        case CandidateEffectTauntCommand when !atEmitter && hostileArea && duration > 0 && duration <= lifetime:
                            break;
                        // A self-child may stop a current birth ancestor's
                        // periodic work. It does not acquire a general dispel
                        // capability against other actors or unrelated roots.
                        case CandidateEffectRemoveCommand remove when (atEmitter || remove.AtCaster)
                            && remove.EffectIds.Count > 0 && remove.EffectIds.All(path.Contains):
                            break;
                        default: throw new InvalidDataException($"fixed-emitter-birth-command-unqualified/{id}/slot{command.SourceSlot}");
                    }
            }
            finally { path.Remove(id); }
        }
        foreach (var root in profile.CandidateBirthEffects) Visit(root, 0, true, false, -2);
        return profile with { Gaps = [], BirthEffectEmitterOnly = true };
    }
}
