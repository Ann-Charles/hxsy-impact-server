using Impact.Server.Domain;

namespace Impact.Server.Persistence.ClientData;

// Reuses the existing qualified child-effect semantics for permanent self-only equipment/passive ownership.
// Other selectors, probabilities, durations and cycles remain explicit macro gaps.
public sealed class ClientOwnedPermanentEffectCatalog(ClientCombatEffectCatalog effects)
{
    public IReadOnlyList<CurrentCombatEffectDefinition> Expand(IEnumerable<uint> roots)
    {
        var result = new Dictionary<uint, CurrentCombatEffectDefinition>();
        var path = new HashSet<uint>();
        void Visit(uint id)
        {
            if (!path.Add(id)) throw new InvalidDataException($"owned-permanent-effect/{id}: cycle");
            if (path.Count > 16) throw new InvalidDataException("owned-permanent-effect-depth-exceeded");
            if (result.ContainsKey(id)) { path.Remove(id); return; }
            var effect = effects.Get(id).Definition ?? throw new InvalidDataException($"owned-permanent-effect/{id}: current-source-missing");
            var children = effect.Macros.Where(m => effect.PeriodTenths == 0 && !effect.EventMacroSlots.Contains(m.SourceSlot)
                && m.Kind == 7004 && m.Command?.Parameters is { Count: 6 } p && p[0] == 100 && p[1] == 1 && p[2] == 1
                && p[3] == 0 && p[4] is > 0 and <= uint.MaxValue && p[4] == decimal.Truncate(p[4]) && p[5] == -2).ToArray();
            foreach (var child in children) Visit(checked((uint)child.Command!.Parameters[4]));
            result[id] = effect with { Macros = effect.Macros.Except(children).ToArray() };
            path.Remove(id);
        }
        foreach (var root in roots.Where(id => id != 0).Distinct()) Visit(root);
        return result.Values.ToArray();
    }
}
