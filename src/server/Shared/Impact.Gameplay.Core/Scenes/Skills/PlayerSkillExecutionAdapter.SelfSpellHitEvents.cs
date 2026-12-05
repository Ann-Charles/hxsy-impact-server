using Impact.Server.Domain;
using Impact.Server.Persistence.ClientData;

namespace Impact.Server.Hosting;

public static partial class PlayerSkillExecutionAdapter
{
    // A pure event source has no ordinary executable phase. It is installed
    // on self with the granted lifetime; its separately qualified event owns
    // future recipients, probability, cooldown and projected execution phases.
    private static bool TryCreateSelfSpellHitEventApplications(CurrentTargetedSkillDefinition definition,
        CombatEffectEntity owner, PlayerBattleAttributeSnapshot? frame, IEnumerable<CandidateEffectSpellHitCommand> active,
        ClientCombatEffectProgramCatalog programs, out CandidateCombatEffectApplication[] applications, out string? reason)
    {
        applications = []; reason = null;
        var hits = active.Concat(frame?.Skills.HitEffects ?? []).Where(hit => hit.SpellGroup == definition.SpellGroup)
            .DistinctBy(hit => (hit.EffectId, hit.DurationTenths)).ToArray();
        var selected = new List<CandidateEffectSpellHitCommand>();
        foreach (var hit in hits)
        {
            var source = programs.GetDefinition(hit.EffectId);
            if (source.Definition is not { } raw)
            { reason = $"self-spell-event-source{hit.EffectId}: {source.Reason ?? "current-definition-unavailable"}"; return false; }
            if (raw.Kind != 1 || raw.PeriodTenths != 0 || raw.EventKind is not (1 or 2 or 3)
                || raw.EventMacroSlots.Count == 0 || raw.Macros.Count == 0
                || raw.Macros.Any(macro => !raw.EventMacroSlots.Contains(macro.SourceSlot))) continue;
            var lookup = programs.Get(hit.EffectId);
            if (lookup.Program is not { Gaps.Count: 0 } program || !IsSelfSpellHitEventProgram(program))
            {
                reason = $"self-spell-event-source{hit.EffectId}: "
                    + (lookup.Reason ?? string.Join(';', lookup.Program?.Gaps ?? ["event-capability-unqualified"]));
                return false;
            }
            selected.Add(hit);
        }
        if (selected.Count == 0) return true;
        if (selected.GroupBy(hit => hit.EffectId).Any(group => group.Count() != 1))
        { reason = "self-spell-event-source-duration-conflict"; return false; }
        if (frame is not { CanCalculateCombat: true })
        { reason = "self-spell-event-source-frame-unqualified"; return false; }
        var level = definition.RegisteredFormulaSelection?.FormulaKey ?? definition.FormulaKey;
        if (level == 0) { reason = "self-spell-event-reference-level-unavailable"; return false; }
        applications = selected.Select(hit => new CandidateCombatEffectApplication(hit.EffectId, owner, owner,
            level, 1, hit.DurationTenths) { SpellSource = definition, SkillOrigin = CandidateEffectSkillOrigin.From(definition) }).ToArray();
        return true;
    }

    internal static bool IsSelfSpellHitEventProgram(CandidateCombatEffectProgram program)
        => program.Definition is { Kind: 1, PeriodTenths: 0 } raw
            && raw.EventMacroSlots.Count > 0 && raw.Macros.Count > 0
            && raw.Macros.All(macro => raw.EventMacroSlots.Contains(macro.SourceSlot))
            && program.EventProgram is { Trigger: 1 or 2 or 3, Program.Gaps.Count: 0 }
            && program.Gaps.Count == 0 && program.Once.Count == 0 && program.End.Count == 0
            && program.Start.Count == 0 && program.BasicAttributes.Count == 0 && program.DamageTransfers.Count == 0 && program.LinearBlocks.Count == 0 && program.SkillBlocks.Count == 0;
}
