using Impact.Server.Domain;

namespace Impact.Server.Hosting;

public static partial class PlayerSkillExecutionAdapter
{
    // Original66..68 may carry a short positive owner-resource grant followed
    // by non-swapping owner children. Check the entire graph. The view below
    // classifies only; execution retains every original slot, condition,
    // periodic operation, duration and child on the ordinary owner runtime.
    private static bool IsShortOwnerResourceGraph(PlayerTargetSkillServices services,
        CandidateCombatEffectProgram program, int durationTenths)
    {
        if (durationTenths <= 0 || !CandidateShortOwnerResourceCapabilities.IsShortFiniteCarrier(program,
                TimeSpan.FromMilliseconds(durationTenths * 100L))
            || program.PassiveSourceLifecycle is not null || program.OwnedSummonControlPhases is not null
            || program.GrantedSkills.Count != 0 || program.SwappedSkills.Count != 0
            || program.LimitedSkillGrants.Count != 0) return false;
        var resources = program.Once.Where(CandidateShortOwnerResourceCapabilities.IsPositiveOwnerResource).ToArray();
        if (resources.Length == 0 || !program.PeriodicCommands.SequenceEqual(resources)) return false;
        // These remaining commands must all be ordinary owner children; the
        // recursive shared qualifier preserves all condition subjects and
        // rejects unsupported descendants even when a condition is false now.
        var ownerView = program with
        {
            Definition = program.Definition with { PeriodTenths = 0 },
            Once = Array.AsReadOnly(program.Once.Where(command => !resources.Contains(command)).ToArray()),
            PeriodicCommands = []
        };
        return IsOwnerSelfModifierGraph(services, ownerView, new HashSet<uint>())
            && HasCompleteOwnerResourceMetadata(services, ownerView, new HashSet<uint>());
    }

    private static bool HasCompleteOwnerResourceMetadata(PlayerTargetSkillServices services,
        CandidateCombatEffectProgram program, HashSet<uint> path)
    {
        if (path.Count >= 32 || !path.Add(program.Definition.EffectId) || program.Definition.Kind != 1
            || program.Definition.IsEventProjection || program.PassiveSourceLifecycle is not null
            || program.OwnedSummonControlPhases is not null || program.GrantedSkills.Count != 0
            || program.SwappedSkills.Count != 0 || program.LimitedSkillGrants.Count != 0
            || program.SpellHits.Count != 0 || program.BasicAttributes
                .Where(macro => macro.Kind is 2115 or 2162 or 2163)
                .Any(macro => !CombatElementBonusTransfers.IsCompleteSpecialAttribute(macro))) return false;
        foreach (var child in program.Once.OfType<CandidateEffectChildCommand>())
            foreach (var id in child.ChildIds)
                if (services.Effects.Programs.Get(id).Program is not { } nested
                    || !HasCompleteOwnerResourceMetadata(services, nested, path)) return false;
        path.Remove(program.Definition.EffectId);
        return true;
    }
}
