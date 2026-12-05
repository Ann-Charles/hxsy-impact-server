using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Impact.Server.Persistence.ClientData;

public sealed record ClientRecord(uint Id, string[] Fields);
public sealed record ClientTable(string Name, string Version, int Columns, string Sha256,
    IReadOnlyList<ClientRecord> Records, string Encoding = "utf-8-sig", string[]? TranslationLayout = null);
public sealed record ClientDataset(string Sample, string GameSha256, string PackageIndexSha256,
    string SourceSummaryJson, IReadOnlyList<ClientTable> Tables);

public static class ClientDatasetLoader
{
    public static readonly IReadOnlyDictionary<string, int> SupportedTables = new Dictionary<string, int>
    {
        ["C_Item.ini"] = 69,
        ["C_Biology.ini"] = 71,
        ["T_Item_cn.ini"] = 3,
        ["T_Biology_cn.ini"] = 2,
        ["C_Mission.ini"] = 30,
        ["T_Mission_cn.ini"] = 4,
        ["C_MissionList.ini"] = 33,
        ["C_Node.ini"] = 89,
        ["T_Node_cn.ini"] = 13,
        ["C_Transport.ini"] = 17,
        ["C_Partner.ini"] = 137,
        ["T_Partner_cn.ini"] = 6,
        ["C_PartnerGrow.ini"] = 61,
        ["C_PartnerTalk.ini"] = 11,
        ["C_PartnerMission.ini"] = 20,
        ["C_PartnerMemories.ini"] = 37,
        ["C_PartnerCombo.ini"] = 12,
        ["C_PartnerSoulInfusion.ini"] = 35,
        ["T_PartnerSoulInfusion_cn.ini"] = 3,
        ["C_EudemonStarAbility.ini"] = 4,
        ["C_EudemonBackground.ini"] = 7,
        ["T_EudemonBackground_cn.ini"] = 3,
        ["C_EudemonCollect.ini"] = 38,
        ["T_EudemonCollect_cn.ini"] = 5,
        ["C_EudemonTalk.ini"] = 7,
        ["C_EudemonRank.ini"] = 11,
        ["T_EudemonRank_cn.ini"] = 2,
        ["C_EudemonBattle.ini"] = 61,
        ["T_EudemonBattle_cn.ini"] = 3,
        ["C_EudemonBattleItem.ini"] = 13,
        ["C_EudemonBattleMap.ini"] = 27,
        ["C_EudemonBattleMission.ini"] = 13,
        ["C_EudemonBattleBiology.ini"] = 37,
        ["C_EudemonBattleSpell.ini"] = 35,
        ["C_EudemonBattleEnchant.ini"] = 58,
        ["T_EudemonBattleMap_cn.ini"] = 2,
        ["T_EudemonBattleMission_cn.ini"] = 3,
        ["T_EudemonBattleBiology_cn.ini"] = 2,
        ["T_EudemonBattleSpell_cn.ini"] = 4,
        ["T_EudemonBattleEnchant_cn.ini"] = 5,
        ["C_Spell.ini"] = 87,
        ["C_Enchant.ini"] = 63
    };

    public static ClientDataset Load(string exportDirectory, string sampleDirectory)
    {
        var summaryJson = File.ReadAllText(Path.Combine(exportDirectory, "summary.json"));
        using var document = JsonDocument.Parse(summaryJson);
        var root = document.RootElement;
        var format = root.TryGetProperty("format_version", out var formatProperty) ? formatProperty.GetInt32() : 1;
        if (format is not (1 or 2)) throw new InvalidDataException("Unsupported export format.");
        var sample = root.GetProperty("sample").GetString()!;
        if (sample != Path.GetFileName(Path.GetFullPath(sampleDirectory).TrimEnd(Path.DirectorySeparatorChar)))
            throw new InvalidDataException("Export and sample directory identity differ.");
        var gameHash = root.GetProperty("game_sha256").GetString()!;
        var indexHash = root.GetProperty("packageindex_sha256").GetString()!;
        CheckHash(File.ReadAllBytes(Path.Combine(sampleDirectory, "game.bin")), gameHash);
        CheckHash(File.ReadAllBytes(Path.Combine(sampleDirectory, "packageindex")), indexHash);
        var tables = new List<ClientTable>();
        foreach (var source in root.GetProperty("tables").EnumerateArray())
        {
            var virtualPath = source.GetProperty("virtual_path").GetString()!;
            var name = virtualPath.StartsWith("data/db/", StringComparison.Ordinal) ? virtualPath[8..] : "";
            if (!SupportedTables.ContainsKey(name) || tables.Any(table => table.Name == name))
                throw new InvalidDataException($"Unsupported or duplicate source table: {virtualPath}");
            var container = source.GetProperty("container").GetString()!;
            if (!container.StartsWith("nfs/", StringComparison.Ordinal) ||
                container.Split('/').Any(part => part is ".." or "." || part.Contains('\\')))
                throw new InvalidDataException("Invalid container path.");
            CheckHash(File.ReadAllBytes(Path.Combine(sampleDirectory, container)),
                source.GetProperty("container_sha256").GetString()!);
            var data = File.ReadAllBytes(Path.Combine(exportDirectory, name));
            CheckHash(data, source.GetProperty("table_sha256").GetString()!);
            var encoding = format == 2 ? source.GetProperty("encoding").GetString()! : "utf-8-sig";
            var table = Parse(name, data, encoding, format == 2 && name.StartsWith("T_", StringComparison.Ordinal));
            if (format == 2 && JsonSerializer.Serialize(table.TranslationLayout) !=
                JsonSerializer.Serialize(source.GetProperty("translation_layout").Deserialize<string[]>()))
                throw new InvalidDataException($"Translation mapping differs: {name}");
            if (table.Version != source.GetProperty("version").GetString() ||
                table.Columns != source.GetProperty("columns").GetInt32() ||
                table.Records.Count != source.GetProperty("record_count").GetInt32() ||
                data.Length != source.GetProperty("uncompressed_size").GetInt32())
                throw new InvalidDataException($"Source metadata differs: {name}");
            tables.Add(table);
        }
        if (new[] { "C_Item.ini", "C_Biology.ini", "T_Item_cn.ini", "T_Biology_cn.ini" }
            .Any(name => tables.All(table => table.Name != name)))
            throw new InvalidDataException("All four confirmed source tables are required.");
        return new ClientDataset(sample, gameHash, indexHash, summaryJson, tables);
    }

    public static ClientTable Parse(string name, byte[] data, string encoding = "utf-8-sig", bool translation = false)
    {
        if (!SupportedTables.TryGetValue(name, out var expectedColumns))
            throw new InvalidDataException($"Unsupported table: {name}");
        System.Text.Encoding decoder;
        if (encoding == "utf-8-sig") decoder = new UTF8Encoding(false, true);
        else if (encoding == "big5")
        {
            System.Text.Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
            decoder = System.Text.Encoding.GetEncoding(950, EncoderFallback.ExceptionFallback, DecoderFallback.ExceptionFallback);
        }
        else throw new InvalidDataException($"Unsupported table encoding: {encoding}");
        var text = decoder.GetString(data).TrimStart('\uFEFF');
        if (text.StartsWith('|')) text = text[1..];
        var tokens = text.Split('|');
        if (tokens.Length < 3 || !tokens[0].StartsWith("V.", StringComparison.Ordinal) ||
            !int.TryParse(tokens[1], NumberStyles.None, CultureInfo.InvariantCulture, out var columns) ||
            columns != expectedColumns || !string.IsNullOrWhiteSpace(tokens[^1]) ||
            (tokens.Length - 3) % columns != 0)
            throw new InvalidDataException($"Invalid header or incomplete record: {name}");
        var records = new List<ClientRecord>();
        var ids = new HashSet<uint>();
        string[]? layout = null;
        var firstRecord = 2;
        if (translation)
        {
            if (tokens.Length < columns + 3) throw new InvalidDataException("Missing translation mapping.");
            layout = tokens.AsSpan(2, columns).ToArray();
            layout[0] = layout[0].Trim('\r', '\n');
            if (layout[0] != "1" || layout.Any(field => !uint.TryParse(field, NumberStyles.None, CultureInfo.InvariantCulture, out _)))
                throw new InvalidDataException("Invalid translation mapping.");
            firstRecord += columns;
        }
        for (var start = firstRecord; start < tokens.Length - 1; start += columns)
        {
            var fields = tokens.AsSpan(start, columns).ToArray();
            fields[0] = fields[0].Trim('\r', '\n');
            if (!uint.TryParse(fields[0], NumberStyles.None, CultureInfo.InvariantCulture, out var id) ||
                !ids.Add(id))
                throw new InvalidDataException($"Invalid or duplicate client ID in {name}: {fields[0]}");
            records.Add(new ClientRecord(id, fields));
        }
        return new ClientTable(name, tokens[0], columns, Hash(data), records, encoding, layout);
    }

    public static string Hash(byte[] data) => Convert.ToHexString(SHA256.HashData(data)).ToLowerInvariant();

    private static void CheckHash(byte[] data, string expected)
    {
        if (!string.Equals(Hash(data), expected, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Source SHA-256 mismatch; import aborted.");
    }
}
