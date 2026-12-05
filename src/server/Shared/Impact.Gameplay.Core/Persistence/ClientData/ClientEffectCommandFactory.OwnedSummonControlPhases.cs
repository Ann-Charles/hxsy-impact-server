using Impact.Server.Domain;

namespace Impact.Server.Persistence.ClientData;

public sealed partial class ClientEffectCommandFactory
{
    private CandidateCombatEffectProgram QualifyOwnedSummonControlPhases(CandidateCombatEffectProgram program)
    {
        if (program.Gaps.Count != 0) return program;
        var constructions = new List<CandidateOwnedSummonConstruction>();
        var ownedIds = new HashSet<uint>();
        foreach (var trigger in program.Once.OfType<CandidateEffectTriggeredSpellCommand>())
        {
            var spell = trigger.Resolve(1);
            var ids = spell.EffectIds.Where(id => definitions.Get(id).Definition?.Macros.Any(m => m.Kind == 2077) == true).ToArray();
            if (ids.Length == 0) continue;
            constructions.Add(new(trigger, Array.AsReadOnly(spell.EffectIds.ToArray())));
            ownedIds.UnionWith(ids);
        }
        if (constructions.Count == 0) return program;
        var cleanup = program.Once.OfType<CandidateEffectChildCommand>().Where(child => child.ChildIds.Any(id =>
            definitions.Get(id).Definition?.Macros.Any(m => m.Kind == 1823 && m.Command is { } command
                && command.Parameters.Any(value => value == decimal.Truncate(value)
                    && value >= -uint.MaxValue && value <= uint.MaxValue && ownedIds.Contains((uint)Math.Abs(value)))) == true)).ToArray();
        // A cleanup that already precedes every construction needs no phase
        // projection. Inner owned roots can therefore retain their normal Once.
        var ordered = program.Once.ToList();
        if (cleanup.Length == 0 || !cleanup.Any(child => constructions.Any(construction =>
            ordered.IndexOf(child) > ordered.IndexOf(construction.Command)))) return program;
        try
        {
            if (program.Definition.Kind != 1 || program.EventProgram is not null
                || program.Definition.EventMacroSlots.Count != 0
                || program.Definition.Macros.Any(m => m.Kind is not (1999 or 1084))
                || program.Once.OfType<CandidateEffectTriggeredSpellCommand>().Count() != constructions.Count)
                throw new FormatException("controller-complete-once-shape-unqualified");
            foreach (var construction in constructions)
            {
                var trigger = construction.Command;
                var spell = trigger.Resolve(1);
                if (!spell.IsEffectOnlySelf || spell.RawFields.Count != 87 || spell.AdditionalRootEffects is not null
                    || spell.RootEffects is not { CandidateDurationTenths: > 0, CandidateProbabilityPercent: 100 }
                    || trigger.LinkedEffectSpell is not null || spell.GroundField is not null || spell.PairedChargeEffects is not null
                    || spell.EffectIds.Count != spell.EffectIds.Distinct().Count())
                    throw new FormatException($"construction-self-finite-root-unqualified/skill{trigger.Skill}");
                foreach (var id in spell.EffectIds)
                {
                    var definition = definitions.Get(id).Definition
                        ?? throw new FormatException($"construction-root-unavailable/{id}");
                    // Compile the complete child without recursively projecting
                    // another controller. Its ordinary diagnostics still apply.
                    var child = Compile(definition, qualifyOwnedSummonControl: false);
                    var summons = child.Once.OfType<CandidateEffectSummonCommand>().ToArray();
                    if (child.Gaps.Count != 0 || child.EventProgram is not null || summons.Length == 0
                        || summons.Any(s => !s.IsOwned || s.IndependentLifetime || s.TemplateGroup == 0
                            || s.SourceEffectId != id || !definition.Macros.Any(m => m.SourceSlot == s.SourceSlot && m.Kind == 2077)))
                        throw new FormatException($"construction-owned-root-unqualified/{id}");
                }
            }
            foreach (var child in cleanup)
            {
                if (!child.AtCaster || child.SwapParticipants || child.RandomChoice || child.Probability != 100
                    || child.ChildIds.Count != 1 || child.SaveSelfEffect != true
                    || !program.Definition.Macros.Any(m => m.SourceSlot == child.SourceSlot && m.Kind == 1084))
                    throw new FormatException($"cleanup-controls-unqualified/slot{child.SourceSlot}");
                var id = child.ChildIds[0];
                var definition = definitions.Get(id).Definition
                    ?? throw new FormatException($"cleanup-root-unavailable/{id}");
                var pure = Compile(definition, qualifyOwnedSummonControl: false);
                // Current pure removal wrappers carry raw0 or raw0x1000.
                // No flag meaning is inferred and other raw shapes stay closed.
                if (definition.Kind != 1 || definition.Flags is not (0 or 0x1000) || definition.PeriodTenths != 0
                    || definition.ConflictGroup != 0 || definition.Priority != 0 || definition.RawMaximumStack > 1
                    || definition.EventMacroSlots.Count != 0 || definition.Macros.Count == 0
                    || definition.Macros.Any(m => m.Kind != 1823) || pure.Gaps.Count != 0
                    || pure.Once.Count == 0 || pure.Once.Any(command => command is not CandidateEffectRemoveCommand))
                    throw new FormatException($"cleanup-pure-removal-root-unqualified/{id}");
            }
            return program with { OwnedSummonControlPhases = new(program.Once,
                Array.AsReadOnly(cleanup), constructions.AsReadOnly(),
                "Current complete self1999 finite2077 roots and100% caster pure1823 cleanup; local clear-before-construct policy") };
        }
        catch (Exception error) when (error is FormatException or OverflowException or InvalidDataException)
        {
            var gap = "owned-summon-control-phase/" + error.Message;
            return program with { Gaps = Array.AsReadOnly(program.Gaps.Append(gap).ToArray()),
                DirectGaps = Array.AsReadOnly((program.DirectGaps ?? program.Gaps).Append(gap).ToArray()) };
        }
    }
}
