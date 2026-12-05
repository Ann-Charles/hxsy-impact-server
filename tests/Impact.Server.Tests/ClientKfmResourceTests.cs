using System.Buffers.Binary;
using System.Text;
using Impact.Server.Persistence.ClientData;
using Microsoft.Data.Sqlite;

internal static class ClientKfmResourceTests
{
    public static Task Run()
    {
        VerifyPrefixBoundaries();
        VerifyImportAndRebuild();
        return Task.CompletedTask;
    }

    private static void VerifyPrefixBoundaries()
    {
        var payload = Payload(@".\model\ACTUAL.NIF");
        var result = ClientKfmPrefixReader.Read(payload);
        Require(result.NifPath == @".\model\ACTUAL.NIF" && result.ModelKey == "actual"
            && result.NifByteOffset == 41 && result.NifByteLength == 18, "Actual NIF path/ASCII basename or original byte positions differ.");
        Require(ClientKfmPrefixReader.NormalizeVirtualPath(@".\Biology\.\Carrier.KFM") == "biology/carrier.kfm",
            "Relative path separators/case did not resolve to the same original resource.");
        foreach (var path in new[] { "", "/biology/carrier.kfm", "../carrier.kfm", "biology/../carrier.kfm", "C:/carrier.kfm", "模型.kfm" })
            Expect<InvalidDataException>(() => ClientKfmPrefixReader.NormalizeVirtualPath(path));
        Expect<InvalidDataException>(() => ClientKfmPrefixReader.Read(payload.AsSpan(0, 40)));
        foreach (var count in new[] { -1, 0, int.MaxValue })
        {
            var altered = payload.ToArray();
            BinaryPrimitives.WriteInt32LittleEndian(altered.AsSpan(37, 4), count);
            Expect<InvalidDataException>(() => ClientKfmPrefixReader.Read(altered));
        }
        var endian = payload.ToArray(); endian[36] = 0;
        Expect<InvalidDataException>(() => ClientKfmPrefixReader.Read(endian));
        var version = payload.ToArray(); version[28] = (byte)'9';
        Expect<InvalidDataException>(() => ClientKfmPrefixReader.Read(version));
        foreach (var name in new[] { "", ".nif", "model.kfm", "model/", "m\0odel.nif", "模型.nif" })
            Expect<InvalidDataException>(() => ClientKfmPrefixReader.Read(Payload(name)));
    }

    private static void VerifyImportAndRebuild()
    {
        var directory = Path.Combine("work", "tmp", "tests", "kfm-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, "reference.db");
        var keyFields = Enumerable.Repeat("", 18).ToArray();
        keyFields[0] = "actual"; keyFields[1] = "1020"; keyFields[2] = "0"; keyFields[3] = "end";
        var motion = "[INFO]\r\nVersion=106\r\n[KEY_INFO]\r\nDB0=actual,1020,1,attack01\r\n[KEY_Table]\r\nDB0="
            + string.Join(',', keyFields) + "\r\n";
        var modelFields = Enumerable.Repeat("", 26).ToArray(); modelFields[0] = "m7"; modelFields[1] = "carrier.kfm";
        var biology = "[INFO]\r\nVersion=104\r\n[Table]\r\nDB0=" + string.Join(',', modelFields) + "\r\n";
        var dataset = new ClientResourceDataset("synthetic-model", new string('a', 64), new string('b', 64), "{}",
            [Source("Motion.ini", motion, 1), Source("BiologyList.ini", biology, 2)], []);
        ClientResourceImporter.Publish(path, dataset);
        var resources = new ClientResourceCatalog(path, dataset.GameSha256, dataset.PackageIndexSha256);
        Require(resources.GetModelResources().Count == 0 && resources.GetModelResource("biology/carrier.kfm") is null
            && new ClientMotionCatalog(resources).GetBiology(7).Definition is { ModelKey: "carrier", StaticModelLinkConfirmed: false },
            "Unarchived KFM was represented as a confirmed resolved NIF mapping.");
        var input = Input("biology/carrier.kfm", Payload(@".\model\ACTUAL.NIF"), 1);
        var imported = ClientKfmResourceImporter.Publish(path, dataset.GameSha256, dataset.PackageIndexSha256, [input]);
        var known = resources.GetModelResource(@".\BIOLOGY\Carrier.KFM") ?? throw new InvalidOperationException("Archived source absent.");
        var model = new ClientMotionCatalog(resources).GetBiology(7).Definition!;
        Require(imported is { Existing: 0, Added: 1, Total: 1 } && known.Id > 0 && known.Sha256 == input.Sha256
            && model is { ModelKey: "actual", StaticModelLinkConfirmed: true } && model.ModelResource == known
            && new ClientMotionCatalog(resources).Get("actual", 1020).Definition is not null
            && new ClientMotionCatalog(resources).Get("carrier", 1020).Definition is null
            && model.Interpretation.Contains("dynamic family remain unqualified", StringComparison.Ordinal),
            "KFM filename replaced actual NIF basename, source identity disappeared or static evidence enabled live animation.");
        var hash = Hash(path);
        Require(ClientKfmResourceImporter.Publish(path, dataset.GameSha256, dataset.PackageIndexSha256, [input]).Added == 0
            && Hash(path) == hash, "Repeated import changed the canonical database.");
        Expect<InvalidDataException>(() => ClientKfmResourceImporter.Publish(path, new string('c', 64), dataset.PackageIndexSha256, [input]));
        Expect<InvalidDataException>(() => ClientKfmResourceImporter.Publish(path, dataset.GameSha256, dataset.PackageIndexSha256,
            [Input(input.VirtualPath, Payload(@".\model\changed.nif"), 1)]));
        Expect<InvalidDataException>(() => ClientKfmResourceImporter.Publish(path, dataset.GameSha256, dataset.PackageIndexSha256,
            [input with { ContainerOffset = 999 }]));
        Expect<InvalidDataException>(() => ClientKfmResourceImporter.Publish(path, dataset.GameSha256, dataset.PackageIndexSha256,
            [input with { ResourceHash = "0000000000000001" }]));
        Expect<InvalidDataException>(() => ClientKfmResourceImporter.Publish(path, dataset.GameSha256, dataset.PackageIndexSha256,
            [input, input]));
        Expect<InvalidDataException>(() => ClientKfmResourceImporter.Publish(path, dataset.GameSha256, dataset.PackageIndexSha256,
            [Input("biology/bad.kfm", [1, 2, 3], 2)]));
        Require(Hash(path) == hash, "Rejected model publication modified the existing database.");
        File.WriteAllText(path + "-wal", "active");
        Expect<IOException>(() => ClientKfmResourceImporter.Publish(path, dataset.GameSha256, dataset.PackageIndexSha256, [input]));
        File.Delete(path + "-wal");
        Require(Hash(path) == hash, "Active SQLite sidecar modified the database before rejection.");
        using (var connection = Open(path))
        {
            using var command = connection.CreateCommand();
            command.CommandText = "UPDATE sqlite_sequence SET seq=100 WHERE name='model_resources';";
            command.ExecuteNonQuery();
        }
        var rebuilt = ClientResourceImporter.Publish(path, dataset);
        Require(rebuilt.ModelResources == 1 && resources.GetModelResource(input.VirtualPath) == known,
            "Full reference rebuild dropped the model extension, source ID or original provenance.");
        var second = Input("biology/second.kfm", Payload(@".\model\Other.nif"), 2);
        var expanded = ClientKfmResourceImporter.Append(path, dataset.GameSha256, dataset.PackageIndexSha256, [input, second]);
        Require(expanded is { Existing: 1, Added: 1, Total: 2 }
            && resources.GetModelResource(second.VirtualPath)?.Id == 101
            && resources.GetModelResource(input.VirtualPath) == known
            && ClientResourceImporter.Verify(path, dataset).ModelResources == 2,
            "Incremental models reused a reserved ID, changed existing source or failed full reference verification.");
        Require(ClientKfmResourceImporter.Append(path, dataset.GameSha256, dataset.PackageIndexSha256, [second])
            is { Existing: 2, Added: 0, Total: 2 }, "An idempotent append duplicated a source.");
        Expect<InvalidDataException>(() => ClientKfmResourceImporter.Append(path, dataset.GameSha256, dataset.PackageIndexSha256,
            [Input(input.VirtualPath, Payload("changed.nif"), 3)]));
        Require(resources.GetModelResource(input.VirtualPath) == known && resources.GetModelResources().Count == 2,
            "Rejected additive import changed existing source identity.");
        hash = Hash(path);
        _ = resources.GetModelResources(); _ = new ClientMotionCatalog(resources);
        Require(Hash(path) == hash, "Read-only model lookup changed the database.");
        using (var connection = Open(path))
        {
            using var command = connection.CreateCommand();
            command.CommandText = "UPDATE model_resources SET model_key='carrier' WHERE virtual_path='biology/carrier.kfm';";
            command.ExecuteNonQuery();
        }
        Expect<InvalidDataException>(() => resources.GetModelResources());
        Expect<InvalidDataException>(() => ClientResourceImporter.Publish(path, dataset));
    }

    private static byte[] Payload(string path)
    {
        var header = Encoding.ASCII.GetBytes(";Gamebryo KFM File Version 2.2.0.0b\n");
        var name = Encoding.UTF8.GetBytes(path);
        var result = new byte[header.Length + 5 + name.Length];
        header.CopyTo(result, 0); result[header.Length] = 1;
        BinaryPrimitives.WriteInt32LittleEndian(result.AsSpan(header.Length + 1, 4), name.Length);
        name.CopyTo(result, header.Length + 5);
        return result;
    }

    private static ClientKfmResourceInput Input(string path, byte[] payload, int key)
    {
        ulong hash = 0;
        foreach (var value in Encoding.ASCII.GetBytes(path[8..] + "biology")) hash = unchecked(hash * 16777619 ^ value);
        return new(path, hash.ToString("x16"), ClientDatasetLoader.Hash(payload), "synthetic/nfs/container",
            new string('c', 64), 64, 12, payload.Length, "00000000", key.ToString("x8"), payload);
    }
    private static ClientResourceSource Source(string name, string text, int key)
    {
        var payload = Encoding.UTF8.GetBytes(text);
        return new(name, "config", "data/db/" + name, key.ToString("x16"), ClientDatasetLoader.Hash(payload),
            "utf-8-sig", null, payload, ClientResourceDatasetLoader.Parse(name, "config", payload));
    }
    private static SqliteConnection Open(string path)
    {
        var connection = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = path, Pooling = false }.ToString());
        connection.Open(); return connection;
    }
    private static string Hash(string path) => ClientDatasetLoader.Hash(File.ReadAllBytes(path));
    private static void Require(bool value, string detail) { if (!value) throw new InvalidOperationException(detail); }
    private static void Expect<T>(Action action) where T : Exception
    {
        try { action(); } catch (T) { return; }
        throw new InvalidOperationException($"Expected {typeof(T).Name}.");
    }
}
