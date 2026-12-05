using System.Collections.Concurrent;
using System.Globalization;
using Impact.Server.Domain;

namespace Impact.Server.Persistence.ClientData;

// Current source selectors11..18/19..26 are matched by their actual spell
// group and paired selector, never by a handwritten base/variant ID list.
public sealed class ClientDragonPuppetCatalog
{
    public const uint ClassMask = 65536;
    private readonly ClientResourceCatalog resources;
    private readonly ClientSpellVariableCatalog variables;
    private readonly ClientCombatEffectCatalog effects;
    private readonly IReadOnlyDictionary<ushort, ClientResourceRow> rows;
    private readonly ConcurrentDictionary<ushort, CandidateDragonPuppetCastDefinition> definitions = new();
    private readonly Lazy<CurrentDragonPuppetMarkers> markers;
    public CurrentDragonPuppetMarkers Markers => markers.Value;
    public CandidateDragonPuppetPolicy Policy
    {
        get
        {
            var gain = new ClientParameterCatalog(resources).GetNumericValue(978);
            if (gain != Math.Truncate(gain) || gain is <= 0 or > 100)
                throw new InvalidDataException("dragon-puppet-current-parameter978-candidate-gain-invalid");
            return new(100, checked((int)gain),
                "Current Impact58 MagicDollWnd140AA40A0 BlueEnergy+3312/PinkEnergy+3313 sum100 display cap; "
                + $"local per-wing candidate from current C_Parameter978 numeric raw/{resources.GetSourceInfo("C_Parameter.ini")?.Sha256}; "
                + "978 resource-conversion meaning is not confirmed and does not establish official balance");
        }
    }

    public ClientDragonPuppetCatalog(ClientResourceCatalog resources)
    {
        if (resources.GameSha256 != ClientSpellRootFieldEvidence.GameSha256
            || resources.PackageIndexSha256 != ClientSpellRootFieldEvidence.PackageIndexSha256
            || resources.GetSourceInfo("C_Spell.ini") is not { Version: "V.16", ColumnCount: 87 } source
            || source.Sha256 != ClientSpellRootFieldEvidence.SourceSha256)
            throw new InvalidDataException("dragon-puppet-current-source-identity-unavailable");
        this.resources = resources; variables = new(resources); effects = new(resources);
        rows = resources.GetAll("C_Spell.ini").Where(row => row.Fields.Length == 87
            && row.Fields[33] == ClassMask.ToString(CultureInfo.InvariantCulture))
            .ToDictionary(row => checked((ushort)(row.ClientId ?? throw new InvalidDataException("dragon-puppet-source-key"))));
        markers = new(ReadMarkers);
    }

    public CandidateDragonPuppetCastDefinition? Find(ushort skill)
    {
        if (!rows.TryGetValue(skill, out var row)) return null;
        var selector = Number(row.Fields[31]);
        if (selector is >= 11 and <= 27) return Get(skill);
        if (selector != 0 || !ushort.TryParse(row.Fields[74], out var group) || group == skill
            || !rows.TryGetValue(group, out var master) || Number(master.Fields[31]) != 27) return null;
        // A current expert alias may omit the original selector/variables. Its
        // exact shared group inherits the resource gate, not an empty bypass.
        return Get(group) with { SkillId = skill };
    }

    public CandidateDragonPuppetCastDefinition Get(ushort skill) => definitions.GetOrAdd(skill, Read);

    public IReadOnlyList<uint> FullEnergyMarkers => Array.AsReadOnly(rows.Values
        .Where(row => Number(row.Fields[31]) == 27).Select(row => Get(checked((ushort)row.ClientId!.Value)).RequiredEffect)
        .Distinct().ToArray());

    private CurrentDragonPuppetMarkers ReadMarkers()
    {
        var releases = rows.Values.Where(row => Number(row.Fields[31]) == 27)
            .Select(row => (Row: row, Cast: Get(checked((ushort)row.ClientId!.Value)))).ToArray();
        var full = releases.Where(value => !value.Cast.RequiresBalancedEnergy).ToArray();
        var balanced = releases.Where(value => value.Cast.RequiresBalancedEnergy).Select(value => value.Cast.RequiredEffect).Distinct().ToArray();
        if (full.Length != 1 || balanced.Length != 1) throw new InvalidDataException("dragon-puppet-full-marker-family-ambiguous");
        var candidates = new List<(uint Parent, CurrentCombatEffectDefinition Nested, CurrentCombatEffectMacro Macro)>();
        var enhancedCarriers = new HashSet<uint>();
        foreach (var root in full[0].Row.Fields[62].Split(';', StringSplitOptions.RemoveEmptyEntries).Select(Number))
        {
            var parent = effects.Get(root).Definition ?? throw new InvalidDataException("dragon-puppet-release-root-missing");
            foreach (var child in parent.Macros.Where(macro => macro.Kind is 1081 or 1082 or 1084))
            {
                if (child.Command?.Parameters is not { Count: 6 } p || p[1] is <= 0 or > uint.MaxValue) continue;
                var nested = effects.Get(checked((uint)p[1])).Definition;
                if (nested is { Kind: 1, Macros.Count: > 0 } && nested.Macros.All(macro => macro.Kind == 2215))
                    enhancedCarriers.Add(nested.EffectId);
                foreach (var removal in nested?.Macros.Where(macro => macro.Kind == 1823) ?? [])
                    if (removal.Command?.Parameters is { Count: 6 } args
                        && args.Take(3).All(value => value > 0 && value <= uint.MaxValue && value == decimal.Truncate(value))
                        && args.Skip(3).All(value => value == 0) && args[2] == full[0].Cast.RequiredEffect)
                        candidates.Add((root, nested!, removal));
            }
        }
        if (candidates.Count != 1) throw new InvalidDataException("dragon-puppet-release-marker-retirement-vector-unavailable");
        var releaseId = full[0].Row.ClientId!.Value;
        var ratioRows = resources.GetAll("C_Enchant.ini").Where(row => row.Fields.Length == 63
            && row.Fields[9] == "2215" && row.Fields[10] == releaseId.ToString(CultureInfo.InvariantCulture)
            && new[] { 16, 23, 30 }.All(index => string.IsNullOrEmpty(row.Fields[index]) || row.Fields[index] == "0"))
            .Select(row => effects.Get(row.ClientId ?? throw new InvalidDataException("dragon-puppet-ratio-marker-key")).Definition!)
            .Where(definition => definition is { Kind: 1, Macros.Count: 1, EventMacroSlots.Count: 0, PeriodTenths: 0 }
                && definition.Flags == effects.Get(balanced[0]).Definition!.Flags).ToArray();
        if (ratioRows.Length != 3 || ratioRows.All(value => value.EffectId != balanced[0]))
            throw new InvalidDataException("dragon-puppet-ratio-carrier-family-ambiguous");
        var ratioIds = ratioRows.Select(value => value.EffectId).ToHashSet();
        var cooldowns = new HashSet<uint>();
        foreach (var end in candidates[0].Nested.Macros.Where(macro => macro.Kind == 7002))
        {
            var p = end.Command!.Parameters;
            if (p[4] is <= 0 or > uint.MaxValue) continue;
            var conditional = effects.Get(checked((uint)p[4])).Definition;
            foreach (var next in conditional?.Macros.Where(macro => macro.Kind == 7002) ?? [])
            {
                var args = next.Command!.Parameters;
                if (args[4] is <= 0 or > uint.MaxValue) continue;
                var cooldown = effects.Get(checked((uint)args[4])).Definition;
                if (cooldown is { Kind: 1, Macros.Count: 1 } && cooldown.Macros[0] is
                    { Kind: 1823, Command.Parameters: { Count: 6 } removal }
                    && removal.All(value => value >= 0 && value <= uint.MaxValue && value == decimal.Truncate(value))
                    && removal.Count(value => value != 0) == ratioIds.Count
                    && removal.Where(value => value != 0).Select(value => checked((uint)value)).ToHashSet().SetEquals(ratioIds))
                    cooldowns.Add(cooldown.EffectId);
            }
        }
        if (enhancedCarriers.Count != 1 || cooldowns.Count != 1)
            throw new InvalidDataException("dragon-puppet-enhancement-or-cooldown-lifecycle-source-unavailable");
        var ids = candidates[0].Macro.Command!.Parameters.Take(3).Select(value => checked((uint)value)).ToArray();
        if (ids.Distinct().Count() != 3 || ids.Take(2).Any(id => effects.Get(id).Definition is not
                { Kind: 1, Macros.Count: > 0 } definition || definition.Macros.Any(macro => macro.Kind != 7002)))
            throw new InvalidDataException("dragon-puppet-marker-retirement-family-shape");
        uint NamedMode(string word)
        {
            var matching = ratioRows.Where(value => value.EffectId != balanced[0]
                && resources.GetByClientId("T_Enchant_cn.ini", value.EffectId) is [var text]
                && text.Fields.Length >= 2 && text.Fields[1].Contains(word, StringComparison.Ordinal)).ToArray();
            return matching.Length == 1 ? matching[0].EffectId
                : throw new InvalidDataException("dragon-puppet-current-ratio-mode-name-unavailable/" + word);
        }
        // The current ordered removal groups two next-mode markers and full.
        // Ratio carriers are the complete current2215 family aimed at the same
        // unseal spell; current localized names identify their two modes. This
        // remains a local mapping, not a general1823/2215 parameter meaning.
        return new(ids[0], ids[1], ids[2], NamedMode("战锤"), NamedMode("重炮"), balanced[0],
            enhancedCarriers.Single(), cooldowns.Single(),
            $"Current release root{candidates[0].Parent}/1823slot{candidates[0].Macro.SourceSlot}; "
                + "three-marker retirement + complete2215 ratio-carrier family and exact cooldown1823 retirement set; "
                + "current localized mode descriptions; local family ordering");
    }

    private CandidateDragonPuppetCastDefinition Read(ushort skill)
    {
        var data = variables.GetByClientId(skill);
        if (data is not { WeaponClassMask: ClassMask } || !rows.TryGetValue(skill, out var row))
            throw new InvalidDataException($"dragon-puppet-cast-source/{skill}");
        var provenance = $"Current C_Spell/{skill}/selector{data.DefinitionSelectorRaw}/{data.SourceSha256}; "
            + "current paired spell groups, TextIndex6288/9207 and source-owned local resource policy";
        if (data.DefinitionSelectorRaw == 27)
        {
            if (data.Variables.Count != 2 || data.Variables.GetValueOrDefault((ushort)0) is not [> 0 and var marker]
                || data.Variables.GetValueOrDefault((ushort)1) is not [1])
                throw new InvalidDataException($"dragon-puppet-release-vector/{skill}");
            var required = effects.Get(checked((uint)marker)).Definition;
            if (required is not { Kind: 1 } || required.Macros.Any(macro => macro.Kind != 2215)
                || required.EventMacroSlots.Count != 0 || required.PeriodTenths != 0)
                throw new InvalidDataException($"dragon-puppet-release-marker/{skill}/{marker}");
            return new(skill, data.DefinitionSelectorRaw, 0, false, 0, 0, checked((uint)marker),
                required.Macros.Count > 0, provenance) { GrantsEnhancedWindow = row.Fields[32] == "1" };
        }
        if (data.DefinitionSelectorRaw is not (>= 11 and <= 26) || data.Variables.Count != 1
            || data.Variables.GetValueOrDefault((ushort)0) is not [1 or 2])
            throw new InvalidDataException($"dragon-puppet-mode-vector/{skill}");
        var enhanced = data.DefinitionSelectorRaw >= 19;
        var baseSelector = enhanced ? data.DefinitionSelectorRaw - 8 : data.DefinitionSelectorRaw;
        var mode = checked((byte)data.First(0)!.Value);
        if (mode != (baseSelector <= 14 ? 1 : 2)) throw new InvalidDataException($"dragon-puppet-mode-selector/{skill}");
        var baseRows = rows.Values.Where(value => Number(value.Fields[31]) == baseSelector).ToArray();
        var variantRows = rows.Values.Where(value => Number(value.Fields[31]) == baseSelector + 8).ToArray();
        if (baseRows.Length != 1 || variantRows.Length != 1
            || row.Fields[74] != baseRows[0].Fields[74] || variantRows[0].Fields[74] != baseRows[0].Fields[74]
            || variantRows[0].Fields[32] != baseRows[0].Fields[32]
            || variables.GetByClientId(checked((ushort)variantRows[0].ClientId!.Value))?.First(0) != mode)
            throw new InvalidDataException($"dragon-puppet-base-variant-lineage/{skill}");
        return new(skill, data.DefinitionSelectorRaw, mode, enhanced,
            checked((ushort)baseRows[0].ClientId!.Value), checked((ushort)variantRows[0].ClientId!.Value), 0, false, provenance);
    }

    private static uint Number(string raw) => string.IsNullOrEmpty(raw) ? 0 : uint.Parse(raw, CultureInfo.InvariantCulture);
}
