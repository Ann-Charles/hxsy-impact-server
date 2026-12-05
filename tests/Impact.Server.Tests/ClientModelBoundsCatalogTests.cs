using System.Globalization;
using System.Text;
using Impact.Server.Domain;
using Impact.Server.Persistence.ClientData;
using Microsoft.Data.Sqlite;

internal static class ClientModelBoundsCatalogTests
{
    public static Task Run()
    {
        var directory = Path.Combine("work", "tmp", "tests", "model-bounds-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        VerifyPictureKeysAndOrdinals(directory);
        VerifyAliasesAndInvalidFields(directory);
        VerifySourceFailures(directory);
        return Task.CompletedTask;
    }

    private static void VerifyPictureKeysAndOrdinals(string directory)
    {
        var rows = new[]
        {
            Row("m002010", "0.482075"), Row("n002010", "1.25"), Row("r002010", "9.5"),
            Row("M004010", "99"), Row("m004010", "0"), Row("r0", "2")
        };
        var (catalog, resources, path, dataset) = Publish(directory, "keys", rows);
        var before = ClientDatasetLoader.Hash(File.ReadAllBytes(path));
        var model = catalog.Get(2010).Definition ?? throw new InvalidOperationException("Selected m picture is missing.");
        Require(model is { PictureId: 2010, Kind: ModelBoundsKind.Biology, ClientKey: "m002010", ModelFile: "model.nif" }
            && model.CandidateRadius == 0.482075f && model.NativeValues.SequenceEqual(new float[] { -1, 2, 3, 4, 5, 0.482075f, 7 })
            && model.RawFields.SequenceEqual(rows[0]) && model.SourceRow == 0 && model.SourceTable == "BoundInfo.ini"
            && model.SourceVersion == "ini" && model.SourceSha256 == dataset.Sources.Single().Sha256
            && model.ResourceHash == dataset.Sources.Single().ResourceHash,
            "Model bounds shifted source floats, confused radius with the last field/scale, or lost source identity.");
        Require(resources.GetByClientKey("BoundInfo.ini", "m002010").Single() is { ClientId: null, EntryKey: null }
            && catalog.GetByClientKey("m002010").Definition?.PictureId == 2010
            && catalog.Get(1_002_010).Definition is { Kind: ModelBoundsKind.Biology, ClientKey: "n002010", CandidateRadius: 1.25f }
            && catalog.GetByClientKey("r002010").Definition is { Kind: ModelBoundsKind.Ride, PictureId: 2010, CandidateRadius: 9.5f },
            "Source keys were replaced by SQLite IDs or r was merged into the m/n picture namespace.");
        Require(catalog.GetByClientKey("M004010").IssueKind == ModelBoundsIssueKind.InvalidModelKey
            && catalog.Get(4010).Definition?.CandidateRadius == 0
            && catalog.GetByClientKey("m2010").IssueKind == ModelBoundsIssueKind.MissingDefinition
            && catalog.Get(0).IssueKind == ModelBoundsIssueKind.InvalidModelKey
            && catalog.Get(9).IssueKind == ModelBoundsIssueKind.MissingDefinition
            && catalog.GetByClientKey("r0").Definition is { Kind: ModelBoundsKind.Ride, PictureId: 0 },
            "Native case-sensitive eligibility, explicit zero radius, raw-key spelling or biology nonzero identity changed.");
        Require(new ClientModelBoundsCatalog(resources, model.SourceSha256.ToUpperInvariant()).Get(2010).Definition is not null
            && new ClientModelBoundsCatalog(resources, new string('c', 64)).Get(2010).IssueKind == ModelBoundsIssueKind.SourceHashMismatch,
            "Optional source hash pinning was ignored or treated hexadecimal case as another hash.");
        Expect<InvalidDataException>(() => new ClientModelBoundsCatalog(
            new ClientResourceCatalog(path, dataset.GameSha256, new string('d', 64))));
        Require(before == ClientDatasetLoader.Hash(File.ReadAllBytes(path)), "Bounds lookups modified the reference database.");
    }

    private static void VerifyAliasesAndInvalidFields(string directory)
    {
        var rows = new List<string[]> { Row("m7", "1"), Row("m0007", "2"), Row("n0007", "3"), Row("r7", "4") };
        rows.Add(Row("m8", "1")); rows.Add(Row("m8", "1"));
        string[] badRadius = ["", "-1", "NaN", "Infinity", "1e50", "bad"];
        for (var index = 0; index < badRadius.Length; index++) rows.Add(Row($"m{100 + index}", badRadius[index]));
        var negativeZero = Row("m200", "-0.0"); rows.Add(negativeZero);
        var maximum = Row("m201", float.MaxValue.ToString("R", CultureInfo.InvariantCulture)); rows.Add(maximum);
        var missingColumn = Row("m202", "1")[..8]; rows.Add(missingColumn);
        var invalidOtherFloat = Row("m203", "1"); invalidOtherFloat[2] = "NaN"; rows.Add(invalidOtherFloat);
        var missingFile = Row("m204", "1"); missingFile[1] = ""; rows.Add(missingFile);
        rows.Add(Row("x205", "1")); rows.Add(Row("m-206", "1")); rows.Add(Row("m2147483648", "1"));
        var (catalog, _, path, _) = Publish(directory, "invalid", rows);
        var before = ClientDatasetLoader.Hash(File.ReadAllBytes(path));
        Require(catalog.Get(7).IssueKind == ModelBoundsIssueKind.AmbiguousDefinition
            && catalog.GetByClientKey("m0007").IssueKind == ModelBoundsIssueKind.AmbiguousDefinition
            && catalog.Get(8).IssueKind == ModelBoundsIssueKind.AmbiguousDefinition
            && catalog.Get(1_000_007).Definition?.CandidateRadius == 3
            && catalog.GetByClientKey("r7").Definition?.CandidateRadius == 4,
            "Numeric aliases or duplicate source rows silently chose a radius, or separate registries collided.");
        for (uint index = 0; index < badRadius.Length; index++)
            Require(catalog.Get(100 + index) is { Definition: null, IssueKind: ModelBoundsIssueKind.InvalidCandidateRadius }
                && catalog.Get(100 + index).Detail!.Contains($"column 8 ('{badRadius[index]}')", StringComparison.Ordinal),
                "Malformed radius invented zero/fallback or lost the exact source-column diagnostic.");
        Require(catalog.Get(200).Definition?.CandidateRadius == 0 && catalog.Get(201).Definition?.CandidateRadius == float.MaxValue
            && catalog.Get(202).IssueKind == ModelBoundsIssueKind.InvalidRecord
            && catalog.Get(203).IssueKind == ModelBoundsIssueKind.InvalidRecord
            && catalog.Get(204).IssueKind == ModelBoundsIssueKind.InvalidRecord,
            "Finite nonnegative radius handling or independent native-field/layout validation changed.");
        foreach (var key in new[] { "", "x205", "m-206", "m2147483648", "m+7", " m7", "m7 ", "N0007", "r" })
            Require(catalog.GetByClientKey(key).IssueKind == ModelBoundsIssueKind.InvalidModelKey,
                "Unsupported model prefix, native integer width or exact source-key syntax was normalized into a picture.");
        Require(before == ClientDatasetLoader.Hash(File.ReadAllBytes(path)), "Invalid source diagnostics modified reference data.");
    }

    private static void VerifySourceFailures(string directory)
    {
        var (empty, _, _, _) = Publish(directory, "missing", [Row("m7", "1")], sourceName: "Other.ini");
        Require(empty.Get(7).IssueKind == ModelBoundsIssueKind.MissingSource, "Missing BoundInfo source was not diagnosed.");
        var (layout, _, _, _) = Publish(directory, "layout", [Row("m7", "1")[..8]]);
        Require(layout.Get(7).IssueKind == ModelBoundsIssueKind.UnsupportedLayout, "Unsupported BoundInfo width was accepted.");
        var (_, resources, path, _) = Publish(directory, "identity", [Row("m7", "1")]);
        using (var connection = new SqliteConnection(new SqliteConnectionStringBuilder
        { DataSource = path, Mode = SqliteOpenMode.ReadWrite, Pooling = false }.ToString()))
        {
            connection.Open();
            using var command = connection.CreateCommand();
            command.CommandText = "UPDATE source_tables SET table_sha256=$hash WHERE table_name='BoundInfo.ini';";
            command.Parameters.AddWithValue("$hash", new string('z', 64));
            command.ExecuteNonQuery();
        }
        Require(new ClientModelBoundsCatalog(resources).Get(7).IssueKind == ModelBoundsIssueKind.InvalidSourceIdentity,
            "Invalid source hash metadata was exposed as a usable model radius.");
        Expect<ArgumentException>(() => new ClientModelBoundsCatalog(resources, "bad"));
    }

    private static string[] Row(string key, string radius) => [key, "model.nif", "-1", "2", "3", "4", "5", radius, "7"];

    private static (ClientModelBoundsCatalog Catalog, ClientResourceCatalog Resources, string Path, ClientResourceDataset Dataset)
        Publish(string directory, string name, IReadOnlyList<string[]> rows, string sourceName = "BoundInfo.ini")
    {
        var payload = Encoding.UTF8.GetBytes(string.Join("\r\n", rows.Select(row => string.Join(',', row))) + "\r\n");
        var source = new ClientResourceSource(sourceName, "config", "data/db/" + sourceName,
            "0000000000000003", ClientDatasetLoader.Hash(payload), "utf-8-sig", null, payload,
            ClientResourceDatasetLoader.Parse(sourceName, "config", payload));
        var dataset = new ClientResourceDataset("synthetic-model-bounds-" + name, new string('a', 64),
            new string('b', 64), "{}", [source], []);
        var path = Path.Combine(directory, name + ".db");
        ClientResourceImporter.Publish(path, dataset);
        var resources = new ClientResourceCatalog(path, dataset.GameSha256, dataset.PackageIndexSha256);
        return (new ClientModelBoundsCatalog(resources), resources, path, dataset);
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    private static void Expect<T>(Action action) where T : Exception
    {
        try { action(); }
        catch (T) { return; }
        throw new InvalidOperationException($"Expected {typeof(T).Name}");
    }
}
