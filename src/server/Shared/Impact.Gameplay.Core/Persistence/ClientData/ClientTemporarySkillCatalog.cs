using Impact.Server.Domain;

namespace Impact.Server.Persistence.ClientData;

public sealed class ClientTemporarySkillCatalog(ClientResourceCatalog resources)
{
    private readonly CurrentSkillEffectCatalog effects = new(resources);
    public IReadOnlyDictionary<ushort, ushort> Project(SceneKnownEnchantState state,
        IReadOnlyDictionary<ushort, ushort>? permanent = null)
    {
        if (!state.IsComplete) throw new InvalidDataException("Temporary skill sources require complete Map effects.");
        if (state.RuntimeTemporarySkillsComplete)
            return Overlay(state.RuntimeTemporarySkills, state.RuntimeTemporarySkillReplacements);
        var skills = new Dictionary<ushort, ushort>();
        var replacements = new Dictionary<ushort, ushort>();
        foreach (var effect in state.Stacks.Where(p => p.Value != 0))
        {
            foreach (var program in state.Programs(effect.Key, effects.Programs.Get))
            {
                if (program is null) throw new InvalidDataException($"effect-state-key={effect.Key}: temporary skill source is unavailable.");
                if (!program.Definition.Macros.Any(m => m.Kind is 2301 or 2304 or 2006)) continue;
                if (program is not { Gaps.Count: 0 }) throw new InvalidDataException($"effect={effect.Key}: temporary skill graph is incomplete.");
                if (program.LimitedSkillGrants.Count != 0)
                    throw new InvalidDataException($"effect={effect.Key}: exact runtime limited-skill budget is unavailable.");
                foreach (var id in program.GrantedSkills) skills[id] = 1;
                foreach (var (from, to) in program.SwappedSkills)
                {
                    if (replacements.TryGetValue(from, out var previous) && previous != to)
                        throw new InvalidDataException("temporary-skill-replacement-source-conflict/" + from);
                    replacements[from] = to;
                }
            }
        }
        return Overlay(skills, replacements);

        IReadOnlyDictionary<ushort, ushort> Overlay(IReadOnlyDictionary<ushort, ushort> grants,
            IReadOnlyDictionary<ushort, ushort> swaps)
        {
            if (permanent is null)
            {
                if (swaps.Count != 0) throw new InvalidDataException("Temporary replacement requires its authoritative permanent learned snapshot.");
                return grants.ToDictionary();
            }
            return CandidateTemporarySkillOverlay.Create(permanent, grants, swaps);
        }
    }
}
