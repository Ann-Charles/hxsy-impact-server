using System.Collections.Concurrent;
using System.Globalization;
using Impact.Server.Domain;

namespace Impact.Server.Persistence.ClientData;

// Current selector10 is a note producer only for the string family; lance10
// instead carries four marker/duration scalars. Preserve that distinction.
public sealed class ClientResonanceStringCatalog(ClientResourceCatalog resources)
{
    public const uint ClassMask = 32768;
    private readonly ClientSpellVariableCatalog variables = new(RequireCurrent(resources));
    private readonly ConcurrentDictionary<ushort, CandidateResonanceCastDefinition> definitions = new();
    private readonly ConcurrentDictionary<ushort, IReadOnlyList<ushort>> controllers = new();
    public CandidateResonanceCastDefinition Get(ushort id) => definitions.GetOrAdd(id, Read);

    public IReadOnlyList<ushort> ReleaseChoices(ushort controller)
    {
        var data = variables.GetByClientId(controller);
        if (data is not { WeaponClassMask: ClassMask, DefinitionSelectorRaw: 28, Variables.Count: 1 }
            || !data.Variables.TryGetValue(0, out var choices) || choices.Count == 0
            || choices.Any(value => value is <= 0 or > ushort.MaxValue) || choices.Distinct().Count() != choices.Count)
            throw new InvalidDataException($"resonance-controller-shape/{controller}");
        var result = choices.Select(value => checked((ushort)value)).ToArray();
        foreach (var skill in result)
            if (Get(skill) is not { Selector: 27, Notes.Count: 3 })
                throw new InvalidDataException($"resonance-controller-release/{controller}/{skill}");
        return Array.AsReadOnly(result);
    }

    public IReadOnlyList<ushort> ReleaseControllers(ushort skill)
        => controllers.GetOrAdd(skill, id => Array.AsReadOnly(resources.GetAll("C_Spell.ini").Where(row => row.Fields.Length == 87
            && row.Fields[33] == ClassMask.ToString(CultureInfo.InvariantCulture) && row.Fields[31] == "28")
            .Select(row => checked((ushort)(row.ClientId ?? throw new InvalidDataException("resonance-controller-key"))))
            .Where(controller => ReleaseChoices(controller).Contains(id)).ToArray()));

    private CandidateResonanceCastDefinition Read(ushort skill)
    {
        var rows = resources.GetByClientId("C_Spell.ini", skill);
        if (rows.Count != 1 || rows[0].Fields.Length != 87)
            throw new InvalidDataException($"resonance-current-row/{skill}");
        var fields = rows[0].Fields;
        var generated = fields[28] == "6";
        var data = variables.GetByClientId(skill);
        if (data is not { WeaponClassMask: ClassMask, DefinitionSelectorRaw: 10 or 27 }
            || !generated && fields[28] is not ("2" or "18")
            || data.Variables.Any(pair => pair.Value.Count != 1))
            throw new InvalidDataException($"resonance-cast-shape/{skill}");
        if (generated && (data.DefinitionSelectorRaw != 10 || data.TargetModeRaw != 1
            || fields[38] is not ("" or "0") || fields[52].Length != 0 || fields[62].Length != 0
            || fields.Skip(55).Take(7).Concat(fields.Skip(65).Take(3)).Any(value => value is not ("" or "0"))
            || fields[3] is not ("" or "0" or "-1") || fields[34] is not ("" or "0") || fields[35] is not ("" or "0")))
            throw new InvalidDataException($"resonance-generated-sequence-complete-shape/{skill}");
        var count = generated || data.DefinitionSelectorRaw == 27 ? 3 : 1;
        if (data.Variables.Count != count || !Enumerable.Range(0, count).All(key => data.Variables.ContainsKey((ushort)key))
            || data.Variables.Values.Any(value => value[0] is < 1 or > 3))
            throw new InvalidDataException($"resonance-note-vector/{skill}");
        var notes = Enumerable.Range(0, count).Select(key => checked((byte)data.First((ushort)key)!.Value)).ToArray();
        return new(data.DefinitionSelectorRaw, Array.AsReadOnly(notes),
            $"Current C_Spell/{skill}/selector{data.DefinitionSelectorRaw}/{data.SourceSha256}; "
                + (generated ? "kind6 complete three-scalar generated1999 resource terminal; local ordered raw-vector append into shared FIFO; "
                    + "raw tuple=" + string.Join(',', notes) + "; possible conflict with uniform controller releases and random-chord wording retained, never normalized"
                    : "TextIndex6287 and current controller's ordered note requirements; local three-slot FIFO/OnCast candidate"))
            { SourceSkillId = skill, TriggeredSequenceOnly = generated };
    }

    private static ClientResourceCatalog RequireCurrent(ClientResourceCatalog resources)
    {
        if (resources.GameSha256 != ClientSpellRootFieldEvidence.GameSha256
            || resources.PackageIndexSha256 != ClientSpellRootFieldEvidence.PackageIndexSha256
            || resources.GetSourceInfo("C_Spell.ini") is not { Version: "V.16", ColumnCount: 87 } source
            || source.Sha256 != ClientSpellRootFieldEvidence.SourceSha256)
            throw new InvalidDataException("resonance-current-source-identity-unavailable");
        return resources;
    }
}
