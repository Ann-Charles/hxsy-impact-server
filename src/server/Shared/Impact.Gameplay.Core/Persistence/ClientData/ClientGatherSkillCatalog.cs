using System.Globalization;
using Impact.Server.Domain;

namespace Impact.Server.Persistence.ClientData;

// Current built-in collection producer 1404E8DE0; qualify its resource control
// family rather than granting an unlearned combat skill or a template ID exception.
public sealed class ClientGatherSkillCatalog
{
    private readonly IReadOnlyDictionary<ushort, SceneGatherSkill> definitions;
    public IReadOnlyCollection<SceneGatherSkill> Definitions => definitions.Values.ToArray();
    public ClientGatherSkillCatalog(ClientResourceCatalog resources)
    {
        if (resources.GameSha256 != ClientSpellRootFieldEvidence.GameSha256
            || resources.PackageIndexSha256 != ClientSpellRootFieldEvidence.PackageIndexSha256
            || resources.GetSourceInfo("C_Spell.ini") is not { ColumnCount: 87, Sha256: ClientSpellRootFieldEvidence.SourceSha256 })
            throw new InvalidDataException("Gathering requires the mapped current spell source.");
        var result = new Dictionary<ushort, SceneGatherSkill>();
        foreach (var row in resources.GetAll("C_Spell.ini"))
        {
            var f = row.Fields;
            bool Zero(int i) => f[i].Length == 0 || f[i] == "0";
            if (f.Length != 87 || f[28] != "2" || !Zero(33) || f[23] != "2" || f[29] != "2"
                || f[32] != "4" || f[58] != "1" || !Zero(3) || !Zero(30)
                || new[] { 54, 55, 56, 57, 59, 60, 61, 62, 63, 64, 65, 66, 67 }.Any(i => !Zero(i))) continue;
            if (row.ClientId is not > 0 or > ushort.MaxValue
                || !uint.TryParse(f[ClientSpellFieldEvidence.PreparationActionIndex], out var action) || action == 0
                || !CurrentSpellWarningBaseTime.TryReadTenths(f[36], out var preparation) || preparation is <= 0 or > 36000
                || !float.TryParse(f[39], NumberStyles.Float, CultureInfo.InvariantCulture, out var range)
                || !float.IsFinite(range) || range <= 0)
                throw new InvalidDataException($"C_Spell.ini/{row.ClientKey}: malformed gathering controls.");
            result.Add((ushort)row.ClientId.Value, new((ushort)row.ClientId.Value, checked((uint)preparation), range));
        }
        definitions = result;
    }
    public SceneGatherSkill? Get(ushort id) => definitions.GetValueOrDefault(id);
}
