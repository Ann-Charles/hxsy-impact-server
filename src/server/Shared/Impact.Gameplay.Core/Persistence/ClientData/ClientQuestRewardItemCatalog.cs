using System.Collections.Concurrent;
using Impact.Server.Domain;

namespace Impact.Server.Persistence.ClientData;

// Quest reward/acceptance source qualification. Wire durability is a serialization
// choice, not membership in the NPC purchase or ordinary random equipment family.
public sealed class ClientQuestRewardItemCatalog(ClientResourceCatalog resources, Func<uint, ItemDefinition?> resolve)
{
    private readonly ClientEquipmentGenerationCatalog equipment = new(resources);
    private readonly ClientItemQualityCatalog combos = new(resources);
    private readonly ConcurrentDictionary<uint, Qualification> qualified = new();
    private sealed record Qualification(string? Error, EquipmentGenerationDefinition? Generation, bool StaticInstance = false);

    public string? Validate(uint id) => qualified.GetOrAdd(id, Qualify).Error;

    public InventoryItem Create(uint id)
    {
        if (Validate(id) is { } error) throw new InvalidDataException(error);
        var definition = resolve(id) ?? throw new InvalidDataException($"Quest item client_id={id}: definition disappeared.");
        var policy = qualified[id];
        if (policy.Generation is { } generation) return InventoryItemFactory.CreateEquipment(definition, generation);
        var prototype = InventoryItemFactory.CreateBase(definition);
        return policy.StaticInstance ? prototype with
        {
            QualityCode = definition.QualityCode,
            AttributeQuality = default(ItemAttributeQuality),
            QualityCombos = default(ItemQualityCombos)
        } : prototype;
    }

    private Qualification Qualify(uint id)
    {
        try
        {
            var definition = resolve(id) ?? throw new InvalidDataException("Unknown current quest item.");
            // The current native item namespace loads ordinary and mall data.
            // Match ClientItemCatalog's effective source priority for every ID.
            var source = "C_ItemMall.ini";
            var rows = resources.GetByClientId(source, id);
            if (rows.Count == 0) { source = "C_Item.ini"; rows = resources.GetByClientId(source, id); }
            var hash = source == "C_Item.ini" ? "b0e4d02ebec315a7e7be6c46248681aff31b05cdc77fa1225afc70083fe494fa"
                : "10e51760523777816f3f11e9375aea939242b6d38e4bea940927503c910789ba";
            if (resources.GetSourceInfo(source) is not { ColumnCount: 69 } info || info.Sha256 != hash)
                throw new InvalidDataException("Current quest item source layout/hash differs.");
            if (rows.Count != 1 || rows[0].Fields.Length != 69 || rows[0].ClientId != id)
                throw new InvalidDataException("Missing or ambiguous current quest item source.");
            var fields = rows[0].Fields;
            // Expansion bags are fixed-capacity equipment, with no random
            // durability/affix producer. Preserve the normal base instance.
            if (definition.ItemType == 56 && fields[9] == "13"
                && ushort.TryParse(fields[33], out var capacity) && capacity is > 0 and <= 256
                && fields.Skip(34).Take(3).All(Zero)
                && new[] { 24, 25 }.Concat(Enumerable.Range(55, 13)).All(index => Zero(fields[index])))
                return new(null, null, true);
            var ordinary = definition.ItemType is >= 1 and <= 27 or >= 37 and <= 39;
            // Existing stackable consumers qualify their own use/effect inputs.
            // Those template inputs are not equipment-instance creation parameters.
            if (!ordinary && !definition.WireUsesDurability) return new(null, null);
            // Opaque instance inputs are not discarded merely to make a reward grantable.
            if (new[] { 24, 25 }.Concat(Enumerable.Range(55, 13)).Any(index => !Zero(fields[index])))
                throw new InvalidDataException("Nonzero original25/26 or56..68 requires a mapped quest instance policy.");
            if (ordinary)
                return new(null, equipment.GetDefinition(id));
            // Current1404B9170's six-axis conversion excludes costumes31..36 and119.
            // V15 quest clone calls RandPlusParameter, which returns zero for these
            // non-random families, then independently generates combo references.
            if (definition.ItemType is not (>= 31 and <= 36 or 119)
                || definition.QualityCode is not (0 or 2 or 3 or 4 or 5 or 6))
                throw new InvalidDataException($"type={definition.ItemType}, quality={definition.QualityCode}: quest single-instance creation is not mapped.");
            var flags = string.IsNullOrWhiteSpace(fields[10]) ? 0 : ulong.Parse(fields[10]);
            if (definition.QualityCode == 3) return new(null, null, true);
            var enabled = (flags & (1UL << 8)) != 0;
            var group = string.IsNullOrWhiteSpace(fields[31]) ? (ushort)0 : ushort.Parse(fields[31]);
            var count0 = enabled ? (byte)1 : (byte)0;
            var count1 = enabled ? definition.QualityCode switch { 0 => (byte)2, 4 => (byte)3, _ => (byte)0 } : (byte)0;
            var policy = new EquipmentGenerationPolicy(definition.QualityCode, default, default, default, default, default, default,
                count0 == 0 ? [] : combos.GetCandidates(checked((byte)definition.ItemType), group, definition.RequiredLevel, 0),
                count1 == 0 ? [] : combos.GetCandidates(checked((byte)definition.ItemType), group, definition.RequiredLevel, 1),
                count0, count1, definition.QualityCode == 4 ? (byte)110 : (byte)100,
                definition.QualityCode == 0 ? (byte)110 : (byte)120)
            { GenerateAttributeQuality = false };
            return new(null, new(id, definition.ItemType, definition.RequiredLevel, policy, definition.EffectIds));
        }
        catch (Exception error) when (error is InvalidDataException or FormatException or OverflowException)
        {
            return new($"C_Item/C_ItemMall client_id={id}: {error.Message}", null);
        }
    }

    private static bool Zero(string raw) => string.IsNullOrWhiteSpace(raw) || raw == "0";
}
