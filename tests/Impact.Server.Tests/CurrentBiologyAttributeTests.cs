using System.Globalization;
using System.Text;
using Impact.Server.Domain;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Protocol;
using Microsoft.Data.Sqlite;

internal static class CurrentBiologyAttributeTests
{
    public static Task Run()
    {
        Selection();
        Catalog();
        OverrideProtocol();
        return Task.CompletedTask;
    }

    private static void Selection()
    {
        var unknown = new CurrentBiologyAttributeInputs(null, null, null, null, null);
        Require(CurrentBiologyAttributeSelection.Resolve(unknown).Gap == "unknown-biology-attribute-override",
            "Unknown live override became a neutral template.");
        Require(CurrentBiologyAttributeSelection.Resolve(unknown with { RuntimeOverride = 4 })
            is { Qualified: true, Code: 4, Source: "runtime-override" },
            "Selected override depended on unused lower template branches.");
        Require(CurrentBiologyAttributeSelection.Resolve(unknown with { RuntimeOverride = 7 })
            is { Qualified: false, Gap: "unsupported-biology-attribute-code" },
            "An unsupported selected override fell through to a template.");
        var template = new CurrentBiologyAttributeInputs(ushort.MaxValue, false, null, true, 6);
        Require(CurrentBiologyAttributeSelection.Resolve(template)
            is { Qualified: true, Code: 6, Source: "biology-template-column27" },
            "The override sentinel or absent alternate template suppressed the actual biology value.");
        Require(!CurrentBiologyAttributeSelection.Resolve(template with { HasAlternateTemplate = null }).Qualified
            && !CurrentBiologyAttributeSelection.Resolve(template with { HasAlternateTemplate = true }).Qualified,
            "An unknown or unmapped alternate template borrowed the ordinary template value.");
        Require(CurrentBiologyAttributeSelection.Resolve(template with
            { HasAlternateTemplate = true, AlternateTemplateCode = 2, HasBiologyTemplate = null, BiologyTemplateCode = null })
            is { Qualified: true, Code: 2, Source: "alternate-template" },
            "A selected alternate template incorrectly required an unused ordinary template.");
        Require(!CurrentBiologyAttributeSelection.Resolve(template with
            { HasAlternateTemplate = true, AlternateTemplateCode = ushort.MaxValue }).Qualified,
            "The runtime sentinel was wrongly applied to a template's native code.");
        Require(!CurrentBiologyAttributeSelection.Resolve(template with { BiologyTemplateCode = null }).Qualified
            && !CurrentBiologyAttributeSelection.Resolve(template with { HasBiologyTemplate = null }).Qualified,
            "Incomplete ordinary template state became zero.");
        Require(CurrentBiologyAttributeSelection.Resolve(template with { HasBiologyTemplate = false, BiologyTemplateCode = null })
            is { Qualified: true, Code: 0, Source: "no-template" },
            "The confirmed no-template native fallback was lost.");
    }

    private static void OverrideProtocol()
    {
        foreach (var code in new ushort[] { 0, 1, 2, 3, 4, 5, 6, ushort.MaxValue })
        {
            var bytes = ActorAttributePackets.SetOverride(0xC1234567, code);
            var reader = new PacketReader(bytes);
            Require(bytes.Length == 8 && reader.U16() == 36517 && reader.U32() == 0xC1234567
                && reader.U16() == code, "Attribute override changed the current six-byte body or WORD sentinel.");
            reader.End();
        }
        var reset = ActorAttributePackets.SetOverride(1, ActorAttributePackets.NoOverride);
        Require(reset.SequenceEqual(new byte[] { 0xA5, 0x8E, 1, 0, 0, 0, 0xFF, 0xFF }),
            "Clearing an override sent physical zero or the unrelated primary message ID.");
        Expect<ArgumentOutOfRangeException>(() => ActorAttributePackets.SetOverride(0, 4));
        Expect<ArgumentOutOfRangeException>(() => ActorAttributePackets.SetOverride(1, 7));
        Expect<ArgumentOutOfRangeException>(() => ActorAttributePackets.SetOverride(1, 65534));
    }

    private static void Catalog()
    {
        var directory = Path.Combine("work", "tmp", "tests", "biology-attribute-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        var values = new[] { "", "0", "1", "2", "3", "4", "5", "6", "65535", "65536", "-1", "+1", " 1 ", "bad" };
        var rows = values.Select((value, index) => Row((7000 + index).ToString(CultureInfo.InvariantCulture), value)).ToList();
        rows.Add(Row("0008000", "2")); rows.Add(Row("8000", "6"));
        var dataset = Dataset(rows, "V.11");
        var path = Path.Combine(directory, "attributes.db");
        ClientResourceImporter.Publish(path, dataset);
        var before = ClientDatasetLoader.Hash(File.ReadAllBytes(path));
        var resources = new ClientResourceCatalog(path, dataset.GameSha256, dataset.PackageIndexSha256);
        var catalog = new ClientBiologyAttributeCatalog(resources);
        var source = resources.GetSourceInfo("C_Biology.ini")!;
        var all = catalog.ReadAll();
        Require(all.Count == rows.Count, "Coverage discarded ambiguous or malformed source rows.");
        for (var index = 0; index < values.Length; index++)
        {
            var result = catalog.Get((uint)(7000 + index));
            Require(result == all[index], "Single lookup and canonical batch qualification differ.");
            if (index >= 9)
            {
                Require(result is { Definition: null, Gap: "invalid-biology-attribute-input" },
                    "Malformed or overflowing native WORD input became a combat element.");
                continue;
            }
            var definition = result.Definition!;
            Require(definition.NativeCode == (values[index].Length == 0 ? 0 : ushort.Parse(values[index], CultureInfo.InvariantCulture))
                && definition.WasEmpty == (index == 0) && definition.BiologyClientId == 7000 + index
                && definition.ClientKey == rows[index][0] && definition.SourceRow == index
                && definition.SourceVersion == "V.11" && definition.SourceSha256 == source.Sha256
                && definition.ResourceHash == source.ResourceHash,
                "Column27 shifted to an adjacent field or lost original identity and source evidence.");
        }
        Require(catalog.Get(8000) is { Definition: null, Gap: "missing-or-ambiguous-biology-attribute" }
            && all[^1].Definition is null && all[^2].Definition is null && catalog.Get(1).Definition is null,
            "Duplicate client IDs or an internal row ID selected an arbitrary template.");
        Require(!CurrentBiologyAttributeSelection.Resolve(new(ushort.MaxValue, false, null, true,
            catalog.Get(7008).Definition!.NativeCode)).Qualified,
            "Readable WORD65535 was confused with a supported 0..6 combat code.");
        Expect<InvalidDataException>(() => new ClientBiologyAttributeCatalog(
            new(path, new string('c', 64), dataset.PackageIndexSha256)));
        Expect<InvalidDataException>(() => new ClientBiologyAttributeCatalog(
            new(path, dataset.GameSha256, new string('c', 64))));
        var wrongPath = Path.Combine(directory, "wrong-version.db");
        ClientResourceImporter.Publish(wrongPath, Dataset(rows, "V.12"));
        Expect<InvalidDataException>(() => new ClientBiologyAttributeCatalog(
            new(wrongPath, dataset.GameSha256, dataset.PackageIndexSha256)));
        SqliteConnection.ClearAllPools();
        Require(before == ClientDatasetLoader.Hash(File.ReadAllBytes(path)), "Attribute reads changed the canonical database.");
    }

    private static string[] Row(string key, string attribute)
    {
        var fields = Enumerable.Repeat("", 71).ToArray();
        fields[0] = key; fields[25] = "111"; fields[26] = attribute; fields[27] = "222";
        return fields;
    }

    private static ClientResourceDataset Dataset(IReadOnlyList<string[]> rows, string version)
    {
        var payload = Encoding.UTF8.GetBytes(version + "|71|\r\n" + string.Join('|', rows.SelectMany(row => row)) + "|");
        var source = new ClientResourceSource("C_Biology.ini", "data", "data/db/C_Biology.ini", new string('1', 16),
            ClientDatasetLoader.Hash(payload), "utf-8-sig", null, payload,
            ClientResourceDatasetLoader.Parse("C_Biology.ini", "data", payload, "utf-8-sig", false));
        return new("synthetic-biology-attribute", new string('a', 64), new string('b', 64), "{}", [source], []);
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    private static void Expect<T>(Action action) where T : Exception
    {
        try { action(); }
        catch (T) { return; }
        throw new InvalidOperationException($"Expected {typeof(T).Name}.");
    }
}
