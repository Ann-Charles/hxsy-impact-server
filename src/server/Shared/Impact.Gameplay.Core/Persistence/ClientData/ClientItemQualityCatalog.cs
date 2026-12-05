using System.Collections.Concurrent;
using System.Globalization;
using Impact.Server.Domain;

namespace Impact.Server.Persistence.ClientData;

// Current .58 C_ItemCombo loader 0x141213780 / parser 0x141212B20.
// V15 creation is a business reference, not evidence for current record offsets.
public sealed class ClientItemQualityCatalog(ClientResourceCatalog resources)
{
    private readonly Lazy<IReadOnlyList<ComboSource>> source = new(() => Load(resources));
    private readonly ClientParameterCatalog parameters = new(resources);
    private readonly ConcurrentDictionary<(byte Type, ushort Group, byte Level, byte Category), IReadOnlyList<ItemQualityComboCandidate>> pools = new();

    // C_Item and C_ItemMall original column 18 can also spell quality zero as 白色.
    internal static ushort? TemplateQuality(string raw) => string.IsNullOrWhiteSpace(raw) || raw == "白色" ? (ushort)0
        : ushort.TryParse(raw, NumberStyles.None, CultureInfo.InvariantCulture, out var value) ? value : null;

    internal static ushort RequireTemplateQuality(string raw) => TemplateQuality(raw)
        ?? throw new InvalidDataException($"C_Item/C_ItemMall column18: unsupported quality '{raw}'.");

    public IReadOnlyList<ItemQualityComboCandidate> GetCandidates(byte templateType, ushort comboGroup, byte templateMinLevel, byte category)
    {
        if (category > 2) throw new ArgumentOutOfRangeException(nameof(category));
        return pools.GetOrAdd((templateType, comboGroup, templateMinLevel, category), key =>
        {
            var matching = source.Value.Where(row => row.Types.Contains(key.Type)
                && MatchesLevel(row, key.Level) && row.Category <= 2).ToArray();
            if (matching.Any(row => row.LocateLimit != 0))
                throw new InvalidDataException("The current combo pool needs a mapped locale/RD context.");
            if (matching.Length == 0) return Array.Empty<ItemQualityComboCandidate>();
            // V15 0x4C8B58..8A lower_bound compares the first DWORD only. The
            // first group for that type/level is used when requested >= found
            // (0x4C907C), rather than an exact group lookup or wildcard merge.
            var nativeGroup = matching.Min(row => row.Group);
            if (nativeGroup > key.Group) return Array.Empty<ItemQualityComboCandidate>();
            return Array.AsReadOnly(matching.Where(row => row.Group == nativeGroup
                && row.Category == key.Category && row.Weight > 0)
                .Select(row => new ItemQualityComboCandidate(row.ReferenceId, row.UniqueKey, row.Weight)).ToArray());
        });
    }

    public bool TryCreateEquipmentPolicy(string[] itemFields, out NpcShopEquipmentCreationPolicy? policy, out string? reason)
    {
        policy = null;
        reason = null;
        if (itemFields.Length != 69)
        {
            reason = "The exact current item source layout is required for equipment quality creation.";
            return false;
        }
        var quality = RequireTemplateQuality(itemFields[17]); // Current original18 -> definition WORD+416.
        var itemType = UInt(itemFields[8]); // Current original9 -> definition DWORD+376.
        var whiteOrdinary = quality == 0 && itemType is >= 1 and <= 27
            && U16(itemFields[27]) == (itemType <= 6 ? 1 : 0);
        var quality4Weapon = quality == 4 && itemType is >= 7 and <= 27 && U16(itemFields[27]) == 0;
        if (!whiteOrdinary && !quality4Weapon)
        {
            reason = "Only mapped quality0 ordinary weapons/armor and quality4 ordinary weapons are available.";
            return false;
        }
        var flags = ULong(itemFields[10]);
        // Current bit47 excludes the template from 0x1404B4560's price calculation;
        // it is static template data, not an instance binding/expiry flag.
        var mappedFlagFamily = whiteOrdinary ? (1UL << 8) | (1UL << 9) | (1UL << 47)
            : (1UL << 3) | (1UL << 8) | (1UL << 49);
        if ((flags & ~mappedFlagFamily) != 0)
        {
            reason = "Additional static item flag branches require their mapped creation policy.";
            return false;
        }
        // This creation subset has no mapped handlers for the extra source
        // inputs original56..68. Keep their exact zero/empty boundary rather
        // than silently creating a permanent instance from opaque inputs.
        // These are not assigned speculative expiry/binding field names.
        if (Enumerable.Range(55, 13).Any(index => !Zero(itemFields[index])))
        {
            reason = "Nonzero original56..68 creation inputs require their mapped instance policy.";
            return false;
        }
        // Original23 is a static effect reference (also present on quality4
        // weapons); purchasing does not execute it. Original25/26 stay zero.
        if (whiteOrdinary && new[] { 5, 24, 25 }.Any(index => !Zero(itemFields[index])))
        {
            reason = "Nonzero quality0 auxiliary/expiry inputs require their mapped instance policy.";
            return false;
        }
        var level = checked((byte)UInt(itemFields[13])); // Template MinLevel, never character level.
        var hasCombo = (flags & (1UL << 8)) != 0;
        if (hasCombo && source.Value.Any(row => row.Types.Contains(checked((byte)itemType))
            && MatchesLevel(row, level) && row.Category <= 2 && row.LocateLimit != 0))
        {
            reason = "The current combo pool needs a mapped locale/RD context.";
            return false;
        }
        // V15 ordinary family: quality0 draws category0 once/category1 twice;
        // quality4 draws category0 once/category1 three times.
        // Current .58 0x1404B5330 / 0x1404B9170 include current types7..27 in
        // that ordinary family, including additions absent from V15's old enum.
        // V15 static bit8 -> runtime368 bit7 controls combo creation. Quality4
        // alone does not grant combos; current bit49 is a separate menu consumer.
        var generation = ClientEquipmentGenerationCatalog.BuildPolicy(itemFields, this, parameters);
        policy = new(quality, generation.Attack.Minimum, generation.Attack.MaximumInclusive,
            generation.Category0, generation.Category1, generation.ComboRatioMin, generation.ComboRatioMaxExclusive)
        { Category0DrawCount = generation.Category0DrawCount, Category1DrawCount = generation.Category1DrawCount };
        return true;
    }

    private static IReadOnlyList<ComboSource> Load(ClientResourceCatalog resources)
    {
        var rows = resources.GetAll("C_ItemCombo.ini");
        if (rows.Count == 0) throw new InvalidDataException("The canonical current C_ItemCombo source is missing.");
        var result = new List<ComboSource>(rows.Count);
        var ids = new HashSet<uint>();
        // The native shared holder iterates its client-ID tree before preparing
        // cumulative weighted pools. Keep every source candidate in that order;
        // duplicate UniqueKey is resolved only after a candidate is drawn.
        foreach (var row in rows.OrderBy(row => row.ClientId))
        {
            if (row.Fields.Length != 26 || row.ClientId is not { } id || id == 0
                || id != UInt(row.Fields[0]) || !ids.Add(id))
                throw new InvalidDataException("Ambiguous or malformed current combo reference ID.");
            var fields = row.Fields;
            result.Add(new(id, ParseTypes(fields[3]), checked((byte)UInt(fields[4])),
                checked((byte)UInt(fields[5])), checked((byte)UInt(fields[6])), U16(fields[7]), Int(fields[8]),
                UInt(fields[22]), U16(fields[23])));
        }
        return result.AsReadOnly();
    }

    // .58 0x141213850 appends a uint16 token when '#' is encountered, removes
    // repeated item-type tokens, and ignores an unfinished trailing token.
    private static IReadOnlySet<ushort> ParseTypes(string value)
    {
        var groups = new HashSet<ushort>();
        var start = 0;
        for (var index = 0; index < value.Length; index++)
        {
            if (value[index] != '#') continue;
            groups.Add(U16(value[start..index]));
            start = index + 1;
        }
        return groups;
    }

    private sealed record ComboSource(uint ReferenceId, IReadOnlySet<ushort> Types, byte Category,
        byte MinLevel, byte MaxLevel, ushort UniqueKey, int Weight, uint LocateLimit, ushort Group);

    // V15 0x8A9ADE also inserts every supported category/type into a level0
    // node, independently of the row's normal MinLevel/MaxLevel interval.
    private static bool MatchesLevel(ComboSource row, byte level) => level == 0
        || row.MinLevel <= level && level <= row.MaxLevel;

    private static uint UInt(string raw) => string.IsNullOrWhiteSpace(raw) ? 0
        : uint.Parse(raw, NumberStyles.None, CultureInfo.InvariantCulture);
    private static ushort U16(string raw) => checked((ushort)UInt(raw));
    private static int Int(string raw) => string.IsNullOrWhiteSpace(raw) ? 0
        : int.Parse(raw, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture);
    private static ulong ULong(string raw) => string.IsNullOrWhiteSpace(raw) ? 0
        : ulong.Parse(raw, NumberStyles.None, CultureInfo.InvariantCulture);
    private static bool Zero(string raw) => string.IsNullOrWhiteSpace(raw) || raw.Trim() == "0";
}
