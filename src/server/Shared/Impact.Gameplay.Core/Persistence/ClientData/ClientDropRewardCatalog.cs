using System.Globalization;

namespace Impact.Server.Persistence.ClientData;

public sealed record ClientDropReward(int SourceColumn, uint ItemId, uint PropertyId,
    ushort Quantity, long Weight);
public sealed record ClientDropRewardDefinition(uint Id, IReadOnlyList<ClientDropReward> Normal,
    IReadOnlyList<ClientDropReward> Extra);

// Current getter1411DA2E0 / loader14123BC20 / reader14123B4D0.
// The reference token is itemId$propertyId. Its following column is skipped by
// the reader, not a property column. Weight uses the client's million scale.
public sealed class ClientDropRewardCatalog(ClientResourceCatalog resources)
{
    public const string SourceHash = "05ccab0205168a1f4a51626d3ca197191c85f1821390ee1fc9b3ba2fb8ade3ba";
    public static bool IsItemContainerType(uint type) => type is 62 or 104;

    // C_DropItem has no source-kind discriminator. Equal numeric keys are not
    // sufficient to bind an item-owned pool to a biology. Use the effective
    // current item source, with the same Mall -> Item precedence as item use.
    public ClientDropRewardDefinition? GetForMonster(uint biologyId, out string? diagnostic)
    {
        diagnostic = null;
        var drop = GetSource(biologyId);
        if (drop is null) return null;
        var source = "C_ItemMall.ini";
        var rows = resources.GetByClientId(source, biologyId);
        if (rows.Count == 0) { source = "C_Item.ini"; rows = resources.GetByClientId(source, biologyId); }
        if (rows.Count == 0) return Read(drop.Fields, biologyId);
        if (resources.GetSourceInfo(source) is not { ColumnCount: 69 } info
            || ClientItemFieldEvidence.For(source, info.Sha256, resources.GameSha256,
                resources.PackageIndexSha256, 8) is null
            || rows.Count != 1 || rows[0].Fields.Length != 69 || rows[0].ClientId != biologyId)
            throw new InvalidDataException($"{source} client_id={biologyId}: cannot qualify drop-pool ownership.");
        var type = UInt(rows[0].Fields[8]);
        if (!IsItemContainerType(type)) return Read(drop.Fields, biologyId);
        diagnostic = $"C_DropItem.ini client_id={biologyId}: excluded item-container pool; owner={source}, item={biologyId}, type={type}; no independent monster binding.";
        return null;
    }

    public ClientDropRewardDefinition? Get(uint id) => GetSource(id) is { } row ? Read(row.Fields, id) : null;

    private ClientResourceRow? GetSource(uint id)
    {
        var info = resources.GetSourceInfo("C_DropItem.ini");
        if (info is not { ColumnCount: 149 } || info.Sha256 != SourceHash)
            throw new InvalidDataException("C_DropItem.ini: current source layout/hash differs.");
        var rows = resources.GetByClientId("C_DropItem.ini", id);
        if (rows.Count == 0) return null;
        if (rows.Count != 1 || rows[0].Fields.Length != 149 || rows[0].ClientId != id)
            throw new InvalidDataException($"C_DropItem.ini client_id={id}: ambiguous or malformed row.");
        return rows[0];
    }

    internal static ClientDropRewardDefinition Read(string[] fields, uint id)
    {
        if (fields.Length != 149 || UInt(fields[0]) != id)
            throw new InvalidDataException($"C_DropItem.ini client_id={id}: invalid layout/key.");
        return new(id, Group(9, 30), Group(129, 5));
        IReadOnlyList<ClientDropReward> Group(int first, int count)
        {
            var entries = new List<ClientDropReward>();
            for (var i = 0; i < count; i++)
            {
                var offset = first + i * 4;
                if (fields[offset].Length == 0 || fields[offset] == "0") continue;
                try
                {
                    var reference = fields[offset].Split('$');
                    if (reference.Length is < 1 or > 2) throw new FormatException("Malformed reward reference.");
                    var item = UInt(reference[0]);
                    var property = reference.Length == 2 ? UInt(reference[1]) : 0;
                    var quantity = UInt(fields[offset + 2]);
                    var raw = fields[offset + 3].Length == 0 ? "0" : fields[offset + 3];
                    if (item == 0 || quantity is 0 or > ushort.MaxValue
                        || !double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out var weight)
                        || !double.IsFinite(weight) || weight < 0 || weight * 1_000_000d + .5 > int.MaxValue)
                        throw new FormatException("Invalid reward ID, quantity or weight.");
                    entries.Add(new(offset + 1, item, property, checked((ushort)quantity), (long)(weight * 1_000_000d + .5)));
                }
                catch (Exception error) when (error is FormatException or OverflowException)
                { throw new InvalidDataException($"C_DropItem.ini client_id={id},column={offset + 1}: {error.Message}", error); }
            }
            return entries.AsReadOnly();
        }
    }
    private static uint UInt(string value) => value.Length == 0 ? 0 : uint.Parse(value, NumberStyles.None, CultureInfo.InvariantCulture);
}
