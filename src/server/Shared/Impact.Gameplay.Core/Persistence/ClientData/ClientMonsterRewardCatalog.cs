using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using Impact.Server.Domain;

namespace Impact.Server.Persistence.ClientData;

// Read current .58 original IDs, never V15 values or the SQLite surrogate id.
public sealed class ClientMonsterRewardCatalog(ClientResourceCatalog resources, Func<uint, ItemDefinition?> items,
    ClientDataCatalog itemSources)
{
    private sealed record Qualification(MonsterRewardDefinition? Definition, string? Reason);
    private readonly ConcurrentDictionary<uint, Lazy<Qualification>> definitions = new();
    private readonly ClientDropRewardCatalog drops = new(resources);
    public MonsterRewardDefinition Get(uint biologyId) => TryGet(biologyId, out var definition, out var reason)
        ? definition : throw new InvalidDataException(reason);

    // A source gap denies this complete reward, not admission to a map containing
    // that source. Cache the complete qualification, including deterministic data
    // gaps; storage/transport failures still propagate and are never cached here.
    public bool TryGet(uint biologyId, [NotNullWhen(true)] out MonsterRewardDefinition? definition,
        out string? reason)
    {
        var entry = definitions.GetOrAdd(biologyId, id => new Lazy<Qualification>(() => Qualify(id)));
        Qualification qualification;
        try { qualification = entry.Value; }
        catch
        {
            ((ICollection<KeyValuePair<uint, Lazy<Qualification>>>)definitions).Remove(new(biologyId, entry));
            throw;
        }
        definition = qualification.Definition; reason = qualification.Reason;
        return definition is not null;
    }
    private Qualification Qualify(uint biologyId)
    {
        try { return new(Read(biologyId), null); }
        catch (Exception error) when (error is InvalidDataException or FormatException or OverflowException)
        { return new(null, $"Monster reward unqualified: biology={biologyId}; {error.Message}"); }
    }
    private readonly ConcurrentDictionary<uint, bool> ordinarySources = new();
    public bool IsOrdinarySource(uint biologyId) => ordinarySources.GetOrAdd(biologyId, id =>
    {
        var source = resources.GetByClientId("C_Biology.ini", id).SingleOrDefault()
            ?? throw new InvalidDataException($"Missing current biology reward source {id}.");
        if (source.Fields.Length != 71 || UInt(source.Fields[0]) != id)
            throw new InvalidDataException($"Malformed current biology reward source {id}.");
        return LocalSceneInteraction.IsOrdinaryMonsterSource(UInt(source.Fields[10]), ULong(source.Fields[11]));
    });

    private MonsterRewardDefinition Read(uint id)
    {
        var biology = resources.GetByClientId("C_Biology.ini", id).SingleOrDefault()
            ?? throw new InvalidDataException($"Missing current biology reward source {id}.");
        if (biology.Fields.Length != 71 || UInt(biology.Fields[0]) != id || UInt(biology.Fields[10]) != 5)
            throw new InvalidDataException($"Biology {id} is not a current ordinary monster source.");
        if (!LocalSceneInteraction.IsOrdinaryMonsterSource(UInt(biology.Fields[10]), ULong(biology.Fields[11])))
            return new(id, 0, [], [])
            { DropSourceDiagnostic = $"C_Biology.ini client_id={id}: special interaction source; ordinary kill XP/drop disabled by current local template-bit13 policy." };
        // Current reader 14120F780: original41 -> DWORD+364. Business meaning
        // mapped against V15 old40 -> data+108 -> MonsterTemplate+24 -> GiveExp.
        var xp = UInt(biology.Fields[40]);
        var rewardSource = drops.GetForMonster(id, out var diagnostic);
        if (rewardSource is null) return new(id, xp, [], []) { DropSourceDiagnostic = diagnostic };
        return new(id, xp, ReadGroup(rewardSource.Normal), ReadGroup(rewardSource.Extra));

        IReadOnlyList<MonsterDropEntry> ReadGroup(IReadOnlyList<ClientDropReward> group)
        {
            var entries = new List<MonsterDropEntry>();
            foreach (var reward in group)
            {
                var itemId = reward.ItemId;
                var quantity = reward.Quantity;
                if (reward.PropertyId != 0)
                    throw new InvalidDataException($"C_DropItem.ini client_id={id},column={reward.SourceColumn}: custom reward property={reward.PropertyId} requires a complete creation consumer.");
                var scaled = reward.Weight;
                if (scaled == 0) continue;
                var item = items(itemId) ?? throw new InvalidDataException($"Drop {id} references missing current item {itemId}.");
                // ClientItemCatalog follows the shared current item store,
                // including C_ItemMall. Use that same precedence for raw fields.
                var fields = resources.GetByClientId("C_ItemMall.ini", itemId).SingleOrDefault()?.Fields
                    ?? itemSources.GetItem(itemId)?.RawFields
                    ?? throw new InvalidDataException($"Missing current item creation source {itemId}.");
                if (fields.Length != 69) throw new InvalidDataException("Current item creation layout differs.");
                var quality = ClientItemQualityCatalog.RequireTemplateQuality(fields[17]);
                // Explicit local neutral template quality. Full randomized drop
                // quality/combos are a separate V15 consumer, not shop creation.
                var prototype = InventoryItemFactory.CreateBase(item) with
                { QualityCode = quality, AttributeQuality = ItemAttributeQuality.Baseline, QualityCombos = default(ItemQualityCombos) };
                entries.Add(new(itemId, checked((int)quantity), scaled, prototype));
            }
            return entries.AsReadOnly();
        }
    }

    private static uint UInt(string value) => value.Length == 0 ? 0
        : uint.Parse(value, NumberStyles.None, CultureInfo.InvariantCulture);
    private static ulong ULong(string value) => value.Length == 0 ? 0
        : ulong.Parse(value, NumberStyles.None, CultureInfo.InvariantCulture);
}
