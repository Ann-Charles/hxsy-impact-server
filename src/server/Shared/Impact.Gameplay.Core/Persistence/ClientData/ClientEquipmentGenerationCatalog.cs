using System.Collections.Concurrent;
using System.Globalization;
using Impact.Server.Domain;

namespace Impact.Server.Persistence.ClientData;

// Ordinary generation capability only; this does not qualify any business source
// for binding/expiry, an NPC purchase, a drop, a box or a crafting transaction.
public sealed class ClientEquipmentGenerationCatalog(ClientResourceCatalog resources)
{
    private readonly ClientItemQualityCatalog combos = new(resources);
    private readonly ClientParameterCatalog parameters = new(resources);
    private readonly ConcurrentDictionary<uint, EquipmentGenerationDefinition> definitions = new();

    public EquipmentGenerationDefinition GetDefinition(uint templateId) => definitions.GetOrAdd(templateId, id =>
    {
        var source = "C_ItemMall.ini";
        var rows = resources.GetByClientId(source, id);
        if (rows.Count == 0) { source = "C_Item.ini"; rows = resources.GetByClientId(source, id); }
        var hash = source == "C_Item.ini" ? "b0e4d02ebec315a7e7be6c46248681aff31b05cdc77fa1225afc70083fe494fa"
            : "10e51760523777816f3f11e9375aea939242b6d38e4bea940927503c910789ba";
        var info = resources.GetSourceInfo(source);
        if (info is not { ColumnCount: 69 } || info.Sha256 != hash)
            throw new InvalidDataException($"{source}: equipment generation source differs from the mapped current layout/hash.");
        if (rows.Count != 1 || rows[0].Fields.Length != 69 || rows[0].ClientId != id || UInt(rows[0].Fields[0]) != id)
            throw new InvalidDataException($"{source} client_id={id}: missing, ambiguous or invalid equipment template.");
        var fields = rows[0].Fields;
        try
        {
            var policy = BuildPolicy(fields, combos, parameters);
            var effects = fields[22].Split(';', StringSplitOptions.RemoveEmptyEntries).Select(UInt).Where(value => value != 0).ToArray();
            return new(id, checked((int)UInt(fields[8])), checked((byte)UInt(fields[13])), policy, Array.AsReadOnly(effects));
        }
        catch (Exception error) when (error is InvalidDataException or FormatException or OverflowException)
        {
            throw new InvalidDataException($"{source} client_id={id}: {error.Message}", error);
        }
    });

    internal static EquipmentGenerationPolicy BuildPolicy(string[] fields, ClientItemQualityCatalog combos, ClientParameterCatalog parameters)
    {
        if (fields.Length != 69) throw new InvalidDataException("Equipment generation requires the current 69-column layout.");
        var type = UInt(fields[8]);
        var quality = ClientItemQualityCatalog.RequireTemplateQuality(fields[17]);
        if (type is not (>= 1 and <= 27 or >= 37 and <= 39))
            throw new InvalidDataException($"item_type_raw={type}: ordinary equipment generation is not mapped for this family.");
        if (quality == 3) throw new InvalidDataException("quality_code_raw=3: orange equipment requires the separate crafting generation rule.");
        if (quality is not (0 or 2 or 4 or 5 or 6))
            throw new InvalidDataException($"quality_code_raw={quality}: ordinary generation rule is not mapped.");
        var lower = quality == 4 ? (byte)110 : (byte)100;
        var upper = quality == 0 ? (byte)110 : (byte)120;
        var general = new EquipmentQualityRange(lower, quality == 6 ? Limit(988) : upper);
        var attack = quality == 6 && type is >= 7 and <= 27 ? new EquipmentQualityRange(lower, Limit(985)) : general;
        var defence = quality == 6 && type is >= 1 and <= 5 ? new EquipmentQualityRange(lower, Limit(986)) : general;
        var enabled = (ULong(fields[10]) & (1UL << 8)) != 0;
        // V15 trophy type39 quality2/6 succeeds with zero draw counts.
        var count0 = enabled && !(type == 39 && quality is 2 or 6) ? (byte)1 : (byte)0;
        var count1 = enabled ? quality switch { 0 => (byte)2, 4 => (byte)3, _ => (byte)0 } : (byte)0;
        var group = checked((ushort)UInt(fields[31]));
        var level = checked((byte)UInt(fields[13]));
        return new(quality, attack, general, general, general, defence, general,
            count0 == 0 ? Array.Empty<ItemQualityComboCandidate>() : combos.GetCandidates(checked((byte)type), group, level, 0),
            count1 == 0 ? Array.Empty<ItemQualityComboCandidate>() : combos.GetCandidates(checked((byte)type), group, level, 1),
            count0, count1, quality == 4 ? (byte)110 : (byte)100, quality == 0 ? (byte)110 : (byte)120);

        byte Limit(uint key)
        {
            // Current consumer1404B5330 truncates the parameter double to int.
            var value = Math.Truncate(parameters.GetNumericValue(key));
            if (value < lower || value > byte.MaxValue)
                throw new InvalidDataException($"C_Parameter.ini client_key={key}: equipment upper bound is outside [{lower},255].");
            return checked((byte)value);
        }
    }

    private static uint UInt(string raw) => string.IsNullOrWhiteSpace(raw) ? 0 : uint.Parse(raw, NumberStyles.None, CultureInfo.InvariantCulture);
    private static ulong ULong(string raw) => string.IsNullOrWhiteSpace(raw) ? 0 : ulong.Parse(raw, NumberStyles.None, CultureInfo.InvariantCulture);
}
