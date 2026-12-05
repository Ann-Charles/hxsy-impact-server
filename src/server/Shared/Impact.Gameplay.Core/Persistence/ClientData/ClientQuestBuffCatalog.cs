using Impact.Server.Domain;

namespace Impact.Server.Persistence.ClientData;

// Qualification of the existing common effect producer. Merely having a row
// cannot admit an objective whose effect graph has no supported producer.
public sealed class ClientQuestBuffCatalog(ClientResourceCatalog resources)
{
    private readonly CurrentSkillEffectCatalog effects = new(resources);
    public string? Validate(uint effect) => ValidateGraph(effect, new HashSet<uint>(), new HashSet<uint>());

    private string? ValidateGraph(uint effect, HashSet<uint> path, HashSet<uint> visited)
    {
        if (path.Contains(effect)) return $"Buff effect={effect} producer: cyclic child graph is not qualified.";
        if (visited.Contains(effect)) return null;
        if (visited.Count >= 128) return $"Buff effect={effect} producer: effect graph exceeds qualification budget.";
        var lookup = effects.Programs.Get(effect);
        if (lookup.Program is not { } program) return $"Buff effect={effect}: {lookup.Reason}";
        if (program.Gaps.Count != 0) return $"Buff effect={effect} producer: {string.Join(';', program.Gaps)}";
        visited.Add(effect); path.Add(effect);
        foreach (var child in program.Once.OfType<CandidateEffectChildCommand>().SelectMany(c => c.ChildIds).Distinct())
            if (ValidateGraph(child, path, visited) is { } gap) return gap;
        path.Remove(effect);
        return null;
    }
}
