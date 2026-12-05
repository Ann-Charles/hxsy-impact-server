using System.Collections.Concurrent;
using System.Globalization;
using Impact.Server.Domain;

namespace Impact.Server.Persistence.ClientData;

public sealed record TreasureIndexExchangeDefinition(uint EntryId, uint ItemId, ushort OutputQuantity,
    ushort CurrencyKey, uint UnitCost, uint MaterialItemId, ushort MaterialQuantity,
    ushort CapabilityThreshold, uint ContextMask);

// Current Impact resource IDs/fields. Instance generation is an explicit candidate
// using the shared equipment capability, not evidence of the official server's binding policy.
public sealed class ClientTreasureIndexCatalog(ClientResourceCatalog resources, Func<uint, ItemDefinition?> items)
{
    private readonly ConcurrentDictionary<uint, TreasureIndexExchangeDefinition> definitions = new();
    private readonly ClientEquipmentGenerationCatalog equipment = new(resources);

    public TreasureIndexExchangeDefinition Get(uint id) => definitions.GetOrAdd(id, Load);

    private TreasureIndexExchangeDefinition Load(uint id)
    {
        if (resources.GetSourceInfo("C_TreasureIndex.ini") is not { ColumnCount: 22 } info
            || info.Sha256 != ClientTreasureIndexFieldEvidence.SourceSha256
            || resources.GameSha256 != ClientLevelFieldEvidence.GameSha256
            || resources.PackageIndexSha256 != ClientLevelFieldEvidence.PackageIndexSha256)
            throw new InvalidDataException("treasure-index-source-identity-mismatch");
        var rows = resources.GetByClientId("C_TreasureIndex.ini", id);
        if (rows.Count != 1 || rows[0].Fields.Length != 22 || rows[0].ClientId != id)
            throw new InvalidDataException($"C_TreasureIndex.ini client_id={id}: missing or ambiguous row");
        var f = rows[0].Fields;
        if (UInt(f[17]) != 1) throw new InvalidDataException($"treasure-index={id}: exchange-disabled");
        var quantity = checked((ushort)UInt(f[18]));
        var golden = UInt(f[20]); var normal = UInt(f[13]);
        var key = golden != 0 ? (ushort)18 : normal != 0 ? (ushort)11 : (ushort)102;
        var cost = golden != 0 ? golden : normal != 0 ? normal : UInt(f[21]);
        if (quantity == 0 || quantity > short.MaxValue || cost == 0 || key == 102)
            throw new InvalidDataException($"treasure-index={id}: zero output/cost or experience-exchange-unmapped");
        var material = UInt(f[14]); var needed = checked((ushort)UInt(f[16]));
        if ((material == 0) != (needed == 0))
            throw new InvalidDataException($"treasure-index={id}: inconsistent material requirement");
        return new(id, UInt(f[7]), quantity, key, cost, material, needed,
            checked((ushort)UInt(f[12])), UInt(f[19]));
    }

    public InventoryItem Create(uint itemId, long character)
    {
        var item = items(itemId) ?? throw new InvalidDataException($"treasure-index item={itemId}: missing definition");
        var source = "C_ItemMall.ini";
        var rows = resources.GetByClientId(source, itemId);
        if (rows.Count == 0) { source = "C_Item.ini"; rows = resources.GetByClientId(source, itemId); }
        var expected = source == "C_Item.ini" ? "b0e4d02ebec315a7e7be6c46248681aff31b05cdc77fa1225afc70083fe494fa"
            : "10e51760523777816f3f11e9375aea939242b6d38e4bea940927503c910789ba";
        if (resources.GetSourceInfo(source) is not { ColumnCount: 69 } info || info.Sha256 != expected
            || rows.Count != 1 || rows[0].Fields.Length != 69)
            throw new InvalidDataException($"treasure-index item={itemId}: source/layout mismatch");
        var f = rows[0].Fields;
        if (new[] { 24, 25 }.Any(i => UInt(f[i]) != 0))
            throw new InvalidDataException($"treasure-index item={itemId}: expiry policy unmapped");
        if (item.ItemType is >= 1 and <= 27 or >= 37 and <= 39)
        {
            if (Enumerable.Range(55, 13).Any(i => !string.IsNullOrWhiteSpace(f[i]) && f[i] != "0"))
                throw new InvalidDataException($"treasure-index item={itemId}: custom instance policy unmapped");
            return InventoryItemFactory.CreateEquipment(item, equipment.GetDefinition(itemId), character);
        }
        // Template effects are retained; exchange does not execute use effects.
        if (item.ItemType > 0 && !item.WireUsesDurability)
            return InventoryItemFactory.CreateBase(item, character);
        throw new InvalidDataException($"treasure-index item={itemId}: instance family unmapped");
    }

    private static uint UInt(string value) => string.IsNullOrWhiteSpace(value) ? 0
        : uint.Parse(value, NumberStyles.None, CultureInfo.InvariantCulture);
}
