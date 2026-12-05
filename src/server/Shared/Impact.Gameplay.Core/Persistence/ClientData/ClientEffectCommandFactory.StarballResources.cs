using Impact.Server.Domain;

namespace Impact.Server.Persistence.ClientData;

public sealed partial class ClientEffectCommandFactory
{
    private void DecodeStarballResource(CurrentCombatEffectDefinition definition, CurrentCombatEffectMacro macro, Emission output)
    {
        var paired = CandidateStarballResourceCapabilities.IsFiniteOwnerTerminalDefinition(definition);
        if (macro.Kind == 3036)
        {
            if (paired)
                output.Once.Add(new CandidateEffectDestinyGainCommand(macro.SourceSlot,
                    Integer(macro.Command!.Parameters[0]), definition.CandidatePeriodTenths));
            else
            {
                if (definition.Kind != 1 || definition.PeriodTenths is 0 or > (uint)short.MaxValue
                    || definition.Macros.Any(command => command.Kind == 3037))
                    throw new FormatException("destiny-periodic-or-finite-terminal-source-unqualified");
                // Existing main-weapon periodic growth retains its attribute
                // source/clock. A terminal never enters that persistent channel.
                DecodeExtendedAttribute(definition, macro, output);
            }
            return;
        }
        var p = macro.Command!.Parameters;
        if (p.Any(value => value != 0)) throw new FormatException("starball-selector-reset-extra-controls-unqualified");
        var standalone = definition.RawFields.Count == 63 && definition.SourceSha256.Length == 64
            && definition.Kind == 1 && definition.Flags == 0 && definition.PeriodTenths == 0
            && definition.ConflictGroup == 0 && definition.Priority == 0 && definition.RawMaximumStack <= 1
            && definition.EventMacroSlots.Count == 0 && definition.Macros.Count == 1;
        if (!paired && !standalone) throw new FormatException("starball-selector-reset-context-unqualified");
        // Current paired terminal text names selection; the separate pure reset
        // names release. Both resolve complete current selector families, never
        // a sampled skill ID. The target distinction remains a local candidate.
        output.Once.Add(new CandidateEffectCooldownResetCommand(macro.SourceSlot,
            definitions.ReadStarballCooldownResetSkills(selection: paired))
        {
            RequiredProfessionMask = CandidateStarballResourceCapabilities.ClassMask,
            ClearDestinyReleaseGate = standalone
        });
    }
}
