using System.Collections.Concurrent;
using System.Globalization;
using Impact.Server.Domain;

namespace Impact.Server.Persistence.ClientData;

// Current original64 -> DWORD+560 (141210540), original9 -> BYTE+212.
// Group/level selection is the V15 C25D60/C24910 candidate. Field64 stays
// numbered until its current semantic consumer is confirmed, not just its layout.
public sealed class ClientOwnedSummonCatalog
{
    private readonly ClientResourceCatalog resources;
    private readonly ClientSceneCatalog biology;
    private readonly ClientDefinitionCache<uint, IReadOnlyList<(ushort Level, uint Id)>> index = new();
    private readonly ConcurrentDictionary<uint, SceneBiologyDefinition> cache = new();
    public ClientOwnedSummonCatalog(ClientResourceCatalog resources)
    {
        this.resources = resources;
        biology = new(resources);
    }
    private IReadOnlyList<(ushort Level, uint Id)> ReadIndex(uint requestedGroup)
    {
        if (resources.GetSourceInfo("C_Biology.ini") is not
            {
                ColumnCount: 71,
                Sha256: "d5d5fe2cc98a0b562a7f3f3ae504b03cb8decfccddaffbf037024c36fefd759e"
            })
            throw new InvalidDataException("owned-summon-current-biology-source-mismatch");
        var rows = resources.GetByNumericSourceColumn("C_Biology.ini", 64, requestedGroup).Where(r => r.Fields.Length == 71 && r.ClientId.HasValue
                && uint.TryParse(r.Fields[63], out var group) && group == requestedGroup
                && ushort.TryParse(r.Fields[8], out var level) && level != 0)
            .Select(r => (Group: uint.Parse(r.Fields[63], CultureInfo.InvariantCulture),
                Level: ushort.Parse(r.Fields[8], CultureInfo.InvariantCulture), Id: r.ClientId!.Value)).ToArray();
        return Array.AsReadOnly(rows.Select(r => (r.Level, r.Id)).OrderBy(r => r.Level).ToArray());
    }
    public SceneBiologyDefinition Resolve(uint group, ushort level, ushort replacement = 0)
    {
        uint id;
        if (replacement != 0) id = replacement;
        else
        {
            var rows = index.Get(group, ReadIndex);
            if (group == 0 || level == 0 || rows.Count == 0)
                throw new InvalidDataException($"owned-summon/group{group}/level{level}: current-index-missing");
            if (rows.GroupBy(r => r.Level).Any(g => g.Count() != 1))
                throw new InvalidDataException($"owned-summon/group{group}: current-level-identity-ambiguous");
            var selected = rows.LastOrDefault(r => r.Level <= level);
            if (selected.Id == 0) throw new InvalidDataException($"owned-summon/group{group}/level{level}: current-level-row-missing");
            id = selected.Id;
        }
        return cache.GetOrAdd(id, key =>
        {
            var d = biology.GetBiologyDefinition(key);
            if (d.TemplateLevel is null or 0 || d.TemplateMaxHp is null or 0 || d.CandidateCombat is null
                || LocalSceneInteraction.FromDefinition(d).Type != 4 || LocalSceneAppearance.PictureId(d) is null)
                throw new InvalidDataException($"owned-summon/template{key}: current-pet-template-unqualified");
            return d;
        });
    }
}
