using System.Collections.Concurrent;
using Impact.Server.Domain;

namespace Impact.Server.Persistence.ClientData;

// Current selector30/31/32 vectors are data. Signed balancing, saturation and
// the cast cut below are explicit local policies supported by current text.
public sealed class ClientDragonStaffCatalog
{
    private readonly ClientSpellVariableCatalog variables;
    private readonly ConcurrentDictionary<ushort, CandidateDragonStaffDefinition> definitions = new();
    public uint ClassMask { get; }
    public int Capacity { get; }
    private readonly int tiers;
    private readonly string provenance;

    public ClientDragonStaffCatalog(ClientResourceCatalog resources, ClientSpellVariableCatalog variables)
    {
        this.variables = variables;
        ClassMask = new ClientSkillCatalog(resources).Classes.Single(value => value.Name == "升龙棍").ClassMask;
        var source = resources.GetSourceInfo("C_Spell.ini")
            ?? throw new InvalidDataException("dragon-staff-current-spell-source-missing");
        if (source.Sha256 != ClientSpellRootFieldEvidence.SourceSha256 || source.ColumnCount != 87)
            throw new InvalidDataException("dragon-staff-current-spell-source-mismatch");
        var bursts = resources.GetAll("C_Spell.ini").Where(row => row.ClientId is > 0 and <= ushort.MaxValue
            && row.Fields.Length == 87 && row.Fields[33] == ClassMask.ToString(System.Globalization.CultureInfo.InvariantCulture))
            .Select(row => variables.GetByClientId((ushort)row.ClientId!.Value))
            .Where(value => value?.DefinitionSelectorRaw == 31).OfType<ClientSpellVariableData>().ToArray();
        if (bursts.Length == 0 || bursts.Any(value => value.Variables.Count != 3
            || value.Variables.Keys.Any(key => key > 2) || value.Variables[0].Count != value.Variables[1].Count
            || value.Variables[0].Count != value.Variables[2].Count || value.Variables[0].Count == 0))
            throw new InvalidDataException("dragon-staff-balance-vector-shape-unqualified");
        var balance = bursts[0].Variables[1];
        if (balance.Any(value => value == 0 || value == int.MinValue)
            || balance.Distinct().Count() != balance.Count || !balance.Any(value => value > 0) || !balance.Any(value => value < 0)
            || bursts.Any(value => !value.Variables[1].SequenceEqual(balance)))
            throw new InvalidDataException("dragon-staff-balance-delta-family-unqualified");
        Capacity = balance.Select(Math.Abs).Max(); tiers = balance.Count;
        provenance = "Current Impact selector30/31/32 vectors and T_Spell_cn dragon-power/balancing descriptions; "
            + "local signed saturation +/-largest balancing magnitude, largest affordable matching balance tier; "
            + "resource change and selected self root share the existing incarnation-bound effect proposal; C_Spell SHA256=" + source.Sha256;
    }

    public CandidateDragonStaffDefinition Get(ushort skill) => definitions.GetOrAdd(skill, Read);

    private CandidateDragonStaffDefinition Read(ushort skill)
    {
        var data = variables.GetByClientId(skill) ?? throw new InvalidDataException("dragon-staff-current-skill-missing/" + skill);
        if (data.WeaponClassMask != ClassMask || data.DefinitionSelectorRaw is not (30 or 31 or 32))
            throw new InvalidDataException("dragon-staff-current-selector-or-profession-unqualified/" + skill);
        if (data.DefinitionSelectorRaw == 31)
        {
            if (data.Variables.Count != 3 || data.Variables.Keys.Any(key => key > 2)
                || Enumerable.Range(0, 3).Any(key => data.Variables[(ushort)key].Count != tiers))
                throw new InvalidDataException("dragon-staff-balance-vector-unqualified/" + skill);
            var choices = Enumerable.Range(0, tiers).Select(index =>
            {
                var effect = data.Variables[0][index]; var delta = data.Variables[1][index]; var duration = data.Variables[2][index];
                if (effect <= 0 || delta == 0 || Math.Abs((long)delta) > Capacity || duration <= 0)
                    throw new InvalidDataException("dragon-staff-balance-choice-unqualified/" + skill + "/" + index);
                return new CandidateDragonStaffBalance((uint)effect, delta, duration);
            }).ToArray();
            return new(data.DefinitionSelectorRaw, ClassMask, 0, 0, 0, [], choices, Capacity, provenance);
        }
        var gain = data.First(1) ?? 0;
        if (Math.Abs((long)gain) > Capacity || data.Variables.TryGetValue(1, out var values) && values.Count != 1)
            throw new InvalidDataException("dragon-staff-cast-delta-unqualified/" + skill);
        if (data.DefinitionSelectorRaw == 30)
        {
            var variants = data.Variables.GetValueOrDefault((ushort)0) ?? [];
            if (data.Variables.Keys.Any(key => key > 1) || variants.Count > tiers
                || variants.Any(value => value is < 0 or > ushort.MaxValue))
                throw new InvalidDataException("dragon-staff-variant-vector-unqualified/" + skill);
            return new(data.DefinitionSelectorRaw, ClassMask, gain, 0, 0,
                variants.Where(value => value != 0).Select(value => (ushort)value).ToArray(), [], Capacity, provenance);
        }
        if (data.Variables.Count != 3 || data.Variables.Keys.Any(key => key > 2)
            || data.Variables.Values.Any(value => value.Count != 1) || data.First(0) is not > 0
            || data.First(2) is not (> 0 and <= ushort.MaxValue))
            throw new InvalidDataException("dragon-staff-hidden-variant-controls-unqualified/" + skill);
        var basis = checked((ushort)data.First(2)!.Value);
        var parent = variables.GetByClientId(basis);
        if (parent?.DefinitionSelectorRaw != 30 || parent.WeaponClassMask != ClassMask
            || parent.Variables.GetValueOrDefault((ushort)0)?.Contains(skill) != true)
            throw new InvalidDataException("dragon-staff-hidden-variant-original-base-unqualified/" + skill);
        return new(data.DefinitionSelectorRaw, ClassMask, gain, checked((uint)data.First(0)!.Value), basis,
            [], [], Capacity, provenance);
    }
}
