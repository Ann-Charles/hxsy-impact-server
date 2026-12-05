using System.Globalization;
using Impact.Server.Domain;

namespace Impact.Server.Persistence.ClientData;

// Choices are effect definitions, not same-number spells or pet template IDs.
public sealed class ClientSummonSelectionCatalog(ClientResourceCatalog resources)
{
    private readonly ClientDefinitionCache<uint, IReadOnlyList<uint>> choices = new();
    private readonly ClientDefinitionCache<uint, CandidateSummonSelectionFamily?> families = new();
    public IReadOnlyList<uint> Choices(uint group) => choices.Get(group, ReadChoices);
    public CandidateSummonSelectionFamily? Family(uint mask) => families.Get(mask, ReadFamily);

    // A7016 range proves an available template modification, not a mandatory
    // selection before every summon in that range. Require distinct choices
    // only for the same complete repeated group used by the selection family.
    public int RequiredSelectionCount(CurrentCombatEffectDefinition definition, uint group)
    {
        if (!TryReadRepeatedGroup(definition, out var repeatedGroup, out var capacity))
        {
            var repeated = definition.Macros.Count(m => m.Kind == 2077
                && m.Command?.Parameters is { Count: 6 } p && p[1] == group);
            if (repeated >= 2 && Choices(group).Count != 0)
                throw new InvalidDataException($"summon-selection/group{group}: repeated-current-family-unqualified");
            return 0;
        }
        if (repeatedGroup != group) return 0;
        var count = Choices(group).Count;
        if (count == 0) return 0;
        if (count < capacity)
            throw new InvalidDataException($"summon-selection/group{group}: incomplete-current-choice-family");
        return capacity;
    }

    private static bool TryReadRepeatedGroup(CurrentCombatEffectDefinition definition, out uint group, out int capacity)
    {
        group = 0; capacity = 0;
        var macros = definition.Macros.Where(m => m.Kind == 2077).ToArray();
        if (macros.Length is < 2 or > 6 || macros.Any(m => m.Command?.Parameters is not { Count: 6 })) return false;
        var value = macros[0].Command!.Parameters[1];
        if (value is < 1 or > ushort.MaxValue || value != decimal.Truncate(value)
            || macros.Any(m => m.Command!.Parameters[1] != value || m.Command.Parameters[5] != 4)) return false;
        group = checked((uint)value); capacity = macros.Length;
        return true;
    }

    private IReadOnlyList<uint> ReadChoices(uint group)
    {
        var effects = new ClientCombatEffectCatalog(resources);
        return resources.GetByNumericSourceColumn("C_Enchant.ini", 10, 7016)
            .Where(r => r.ClientId is not null).Select(r => effects.Get(r.ClientId!.Value).Definition)
            .Where(d => d is { Kind: 1, Macros.Count: > 0 } && d.Macros.All(m => m.Kind == 7016
                && m.Command?.Parameters is { Count: 6 } p && p.Skip(3).All(v => v == 0))
                && d.Macros.Any(m => m.Command!.Parameters is var p && p[0] <= group && p[1] >= group && p[2] > 0))
            .Select(d => d!.EffectId).Distinct().Order().ToArray();
    }

    private CandidateSummonSelectionFamily? ReadFamily(uint mask)
    {
        var effects = new ClientCombatEffectCatalog(resources);
        var found = new List<CandidateSummonSelectionFamily>();
        foreach (var spell in resources.GetByNumericSourceColumn("C_Spell.ini", 34, mask).Where(r => r.Fields.Length == 87))
        {
            if (spell.Fields[28] is not ("2" or "18")) continue;
            foreach (var key in spell.Fields[62].Split(';', StringSplitOptions.RemoveEmptyEntries))
            {
                if (!uint.TryParse(key, NumberStyles.None, CultureInfo.InvariantCulture, out var id)) continue;
                var definition = effects.Get(id).Definition;
                if (definition is null || !TryReadRepeatedGroup(definition, out var group, out var capacity)) continue;
                var ids = Choices(group);
                if (ids.Count >= capacity) found.Add(new(mask, group, capacity, ids));
            }
        }
        if (found.Count == 0) return null;
        if (found.Any(f => f.TemplateGroup != found[0].TemplateGroup || f.Capacity != found[0].Capacity))
            throw new InvalidDataException($"summon-selection/class{mask}: ambiguous-current-family");
        return found[0];
    }
}
