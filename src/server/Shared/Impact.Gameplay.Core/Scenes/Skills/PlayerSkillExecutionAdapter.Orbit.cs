using Impact.Server.Domain;
using Impact.Server.Persistence.ClientData;

namespace Impact.Server.Hosting;

public static partial class PlayerSkillExecutionAdapter
{
    public static bool TryReadOrbitSkillPattern(CurrentTargetedSkillDefinition parent, CurrentTargetedSkillDefinition child,
        Func<uint, CandidateCombatEffectProgramLookup> programs, out CandidateOrbitSkillPattern? pattern, out string? reason)
    {
        pattern = null; reason = null;
        try
        {
            if (parent is not { Kind: 18, TargetMode: 4, AreaShapeMode: 0 } || child.WeaponMask != 0 && parent.WeaponMask != child.WeaponMask
                || child.RootEffects is not { } roots || child.AdditionalRootEffects is not null)
                throw new InvalidDataException($"linked-orbit-parent-or-finite-child-root-unqualified/parentKind{parent.Kind}/target{parent.TargetMode}/shape{parent.AreaShapeMode}"
                    + $"/masks{parent.WeaponMask}:{child.WeaponMask}/duration{child.RootEffects?.CandidateDurationTenths}/additional{child.AdditionalRootEffects?.EffectId}");
            var parentPrograms = parent.EffectIds.Select(id => programs(id).Program).ToArray();
            if (parentPrograms.Length == 0 || parentPrograms.Any(program => program is not { Gaps.Count: 0 }))
                throw new InvalidDataException("linked-orbit-parent-whole-program-unqualified");
            var emitters = parentPrograms.SelectMany(program => program!.Once).OfType<CandidateEffectSummonCommand>().ToArray();
            int lifetimeTenths;
            if (emitters.Length != 0)
            {
                if (emitters is not [{ FixedEmitterProfile: { BirthEffectEmitterOnly: true, Gaps.Count: 0 }, Count: 1, AtCaster: false } emitter]
                    || roots.CandidateDurationTenths <= 0 || emitter.LifetimeTenths != roots.CandidateDurationTenths)
                    throw new InvalidDataException("linked-orbit-complete-fixed-emitter-and-explicit-lifetime-required");
                lifetimeTenths = emitter.LifetimeTenths;
            }
            else
            {
                // A player-owned orbit can have an empty, direct child root
                // and a finite modifier on its real parent. The parent's raw
                // finite window bounds this local geometry candidate; it is
                // not evidence of the official projectile clock, and does not
                // rewrite the child's root duration or create an emitter.
                const ulong generatedChildFlags = (1UL << 37) | 0x20UL;
                if (parent.WeaponMask == 0 || child.WeaponMask != parent.WeaponMask
                    || parent.SpellSha256.Length != 64 || child.SpellSha256 != parent.SpellSha256
                    || parent.RawFields.Count != 87 || child.RawFields.Count != 87
                    || (child.DefinitionFlags & ~generatedChildFlags) != 0
                    || child.RawFields[31] is not ("" or "0") || child.RawFields[52].Length != 0
                    || child.RawFields.Skip(79).Take(5).Any(value => value is not ("" or "0"))
                    || parent.RootEffects is not { CandidateDurationTenths: > 0 and <= short.MaxValue,
                        CandidateProbabilityPercent: 100 } parentRoots
                    || roots.CandidateDurationTenths != 0 || roots.CandidateProbabilityPercent != 100
                    || parent.AdditionalRootEffects is not null || !HasCurrentOrbitLink(parent, child.SkillId)
                    || parentPrograms.Any(program => !IsPureOrbitModifierRoot(program!, requireEmpty: false))
                    || !parentPrograms.Any(program => program!.BasicAttributes.Count != 0 || program.Controls.Count != 0)
                    || child.EffectIds.Count == 0 || child.EffectIds.Any(id => programs(id).Program is not { } program
                        || program.Definition.SourceSha256 != parentPrograms[0]!.Definition.SourceSha256
                        || !IsPureOrbitModifierRoot(program, requireEmpty: true)))
                    throw new InvalidDataException("linked-orbit-finite-player-parent-and-empty-direct-child-unqualified");
                lifetimeTenths = parentRoots.CandidateDurationTenths;
            }
            var path = new HashSet<uint>();
            void Modifier(uint id, int depth)
            {
                if (depth > 16 || !path.Add(id)) throw new InvalidDataException("linked-orbit-modifier-cycle-or-depth");
                try
                {
                    var program = programs(id).Program ?? throw new InvalidDataException("linked-orbit-modifier-source/" + id);
                    if (program.Gaps.Count != 0 || program.EventProgram is not null || program.Conditions.Count != 0
                        || program.ActorConditions.Count != 0 || program.Start.Count != 0 || program.End.Count != 0
                        || program.Forms.Count != 0 || program.Rides.Count != 0 || program.Shields.Count != 0
                        || program.DeathProtections.Count != 0 || program.HealthFloors.Count != 0 || program.DamageTransfers.Count != 0
                        || program.LinearBlocks.Count != 0 || program.SkillBlocks.Count != 0 || program.PetModifiers.Count != 0 || program.Controls.Count != 0
                        || program.AttributeOverrides.Count != 0 || program.GeneratedStart.Count != 0 || program.Movement.Count != 0
                        || program.SpellGroups.Count != 0 || program.SpellHits.Count != 0 || program.PeriodicHealth.Count != 0
                        || program.PeriodicCommands.Count != 0)
                        throw new InvalidDataException("linked-orbit-modifier-whole-graph-unqualified/" + id);
                    foreach (var command in program.Once)
                    {
                        if (command is not CandidateEffectChildCommand childCommand)
                            throw new InvalidDataException("linked-orbit-modifier-world-command-unqualified/" + id);
                        foreach (var childId in childCommand.ChildIds) Modifier(childId, depth + 1);
                    }
                }
                finally { path.Remove(id); }
            }
            foreach (var id in child.EffectIds) Modifier(id, 0);
            pattern = CandidateOrbitSkillDefinition.Read(child, TimeSpan.FromMilliseconds(lifetimeTenths * 100L),
                ClientSpellFieldEvidence.ExecutionProjectileVisualIndex);
            return true;
        }
        catch (Exception error) when (error is InvalidDataException or FormatException or OverflowException)
        { reason = error.Message; return false; }
    }

    private static bool HasCurrentOrbitLink(CurrentTargetedSkillDefinition parent, ushort child)
    {
        var parts = parent.RawFields[52].Split('$');
        return parts.Length == 3 && ushort.TryParse(parts[0], out var id) && id == child
            && ushort.TryParse(parts[1], out var count) && count > 0 && parts[2] == "0";
    }

    private static bool IsPureOrbitModifierRoot(CandidateCombatEffectProgram program, bool requireEmpty)
        => program.Gaps.Count == 0 && program.Definition is { Kind: 2, Flags: 0, PeriodTenths: 0,
                EventKind: 0, EventProbability: 0, RawFields.Count: 63, EventMacroSlots.Count: 0 }
            && program.Definition.SourceSha256.Length == 64 && !program.Definition.IsEventProjection
            && program.EventProgram is null && program.PassiveSourceLifecycle is null
            && program.OwnedSummonControlPhases is null && program.Conditions.Count == 0 && program.ActorConditions.Count == 0
            && program.Start.Count == 0 && program.Once.Count == 0 && program.End.Count == 0
            && program.PeriodicCommands.Count == 0 && program.PeriodicHealth.Count == 0
            && program.Forms.Count == 0 && program.Rides.Count == 0 && program.Shields.Count == 0
            && program.DeathProtections.Count == 0 && program.HealthFloors.Count == 0 && program.DamageTransfers.Count == 0
            && program.LinearBlocks.Count == 0 && program.SkillBlocks.Count == 0 && program.SpellHits.Count == 0
            && program.PetModifiers.Count == 0 && program.AttributeOverrides.Count == 0 && program.GeneratedStart.Count == 0
            && program.Movement.Count == 0 && program.SpellGroups.Count == 0 && program.GrantedSkills.Count == 0
            && program.SwappedSkills.Count == 0 && program.LimitedSkillGrants.Count == 0
            && (!requireEmpty || program.Definition.Macros.Count == 0
                && program.BasicAttributes.Count == 0 && program.Controls.Count == 0);
}
