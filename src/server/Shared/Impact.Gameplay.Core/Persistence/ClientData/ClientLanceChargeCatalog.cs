using System.Collections.Concurrent;
using Impact.Server.Domain;

namespace Impact.Server.Persistence.ClientData;

// Current C_Spell selectors10/27/28 describe the two marker effects, their
// duration/counts and every release choice. The runtime always reads this
// catalog, never a second skill-ID or marker-ID list.
public sealed class ClientLanceChargeCatalog(ClientResourceCatalog resources)
{
    private readonly ClientSpellVariableCatalog variables = new(resources);
    private readonly ClientCombatEffectCatalog effects = new(resources);
    private readonly ConcurrentDictionary<ushort, CandidateLanceCastDefinition> definitions = new();

    public CandidateLanceCastDefinition Get(ushort skillId) => definitions.GetOrAdd(skillId, Read);

    public IReadOnlyList<ushort> ReleaseChoices(ushort controller)
    {
        var data = variables.GetByClientId(controller);
        if (data is not { DefinitionSelectorRaw: 28, WeaponClassMask: 16384 }
            || data.Variables.Count != 3 || !data.Variables.TryGetValue(0, out var markers) || markers.Count != 2
            || !data.Variables.TryGetValue(1, out var capacity) || capacity.Count != 1 || capacity[0] <= 0
            || !data.Variables.TryGetValue(2, out var choices) || choices.Count != capacity[0] + 1
            || choices.Any(id => id is <= 0 or > ushort.MaxValue) || choices.Distinct().Count() != choices.Count)
            throw new InvalidDataException($"lance-release-controller-shape/{controller}");
        var result = choices.Select(id => checked((ushort)id)).ToArray();
        for (var index = 0; index < result.Length; index++)
        {
            var choice = Get(result[index]);
            if (choice.Selector != 27 || choice.Markers.FirstEffect != markers[0] || choice.Markers.SecondEffect != markers[1]
                || choice.Markers.Capacity != capacity[0] || choice.FirstRequired != capacity[0] - index
                || choice.SecondRequired != index)
                throw new InvalidDataException($"lance-release-controller-choice/{controller}/{result[index]}");
        }
        return Array.AsReadOnly(result);
    }

    private CandidateLanceCastDefinition Read(ushort skill)
    {
        var data = variables.GetByClientId(skill);
        if (data is not { DefinitionSelectorRaw: 10 or 27, WeaponClassMask: 16384 }
            || data.Variables.Count != 4 || data.Variables.Any(pair => pair.Value.Count != 1)
            || !Enumerable.Range(0, 4).All(key => data.Variables.ContainsKey((ushort)key)))
            throw new InvalidDataException($"lance-cast-variable-shape/{skill}");
        var first = checked((uint)data.First(0)!.Value); var second = checked((uint)data.First(2)!.Value);
        var a = effects.Get(first).Definition; var b = effects.Get(second).Definition;
        if (first == 0 || second == 0 || first == second || a is not { Kind: 1, Macros.Count: 0, MaximumStack: > 0 }
            || b is not { Kind: 1, Macros.Count: 0 } || a.MaximumStack != b.MaximumStack)
            throw new InvalidDataException($"lance-marker-source-shape/{skill}");
        var x = data.First(1)!.Value; var y = data.First(3)!.Value;
        if (x < 0 || y < 0 || data.DefinitionSelectorRaw == 10 && ((x > 0) == (y > 0) || Math.Max(x, y) > short.MaxValue)
            || data.DefinitionSelectorRaw == 27 && x + y != a.MaximumStack)
            throw new InvalidDataException($"lance-marker-duration-or-count/{skill}");
        return new(data.DefinitionSelectorRaw,
            new(first, data.DefinitionSelectorRaw == 10 ? x : 0, second, data.DefinitionSelectorRaw == 10 ? y : 0, a.MaximumStack),
            data.DefinitionSelectorRaw == 27 ? checked((ushort)x) : (ushort)0,
            data.DefinitionSelectorRaw == 27 ? checked((ushort)y) : (ushort)0,
            $"Current C_Spell/{skill}/selector{data.DefinitionSelectorRaw}/source={data.SourceSha256}; "
                + "current release description and explicit local cast-admission resource phase");
    }
}
