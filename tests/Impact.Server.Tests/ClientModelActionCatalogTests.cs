using System.Buffers.Binary;
using System.Text;
using Impact.Server.Domain;
using Impact.Server.Persistence.ClientData;

internal static class ClientModelActionCatalogTests
{
    public static Task Run()
    {
        VerifyNativeLayout();
        VerifyInvalidRecords();
        VerifyCatalogIsolationAndCopies();
        VerifyCanonicalActions();
        return Task.CompletedTask;
    }

    private static void VerifyNativeLayout()
    {
        var bytes = Payload();
        var source = Resource("biology/carrier.kfm", bytes);
        var model = ClientKfmActionReader.Read(source, bytes);
        var action = model.FindAction(1020) ?? throw new InvalidOperationException("Static positive action missing.");
        Require(model.Source == source && model.Source.Prefix.ModelKey == "actual"
            && model.RootName == "Scene Root" && model.ParsedByteCount == bytes.Length
            && model.Actions.Select(item => item.ActionId).SequenceEqual([1020, 1120])
            && action.KfPath == @".\animation\DIFFERENT.KF" && action.SequenceId == 7
            && action.SourceByteOffset == 93 && action.SourceByteLength > 20
            && model.FindAction(1120)?.SequenceId == 0 && model.FindAction(7) is null
            && model.FindAction(-1) is null && model.FindAction(0) is null && model.FindAction(1220) is null,
            "Wire action IDs, KF sequence indices, byte provenance or missing-action eligibility were conflated.");
        Require(model.Interpretation.Contains("live playback remains conditional", StringComparison.Ordinal),
            "Static resource qualification claimed successful live playback.");
    }

    private static void VerifyInvalidRecords()
    {
        var payload = Payload();
        Expect<InvalidDataException>(() => ClientKfmActionReader.Read(Resource("biology/a.kfm", payload), payload[..^1]));
        Expect<InvalidDataException>(() => ClientKfmActionReader.Read(Resource("biology/a.kfm", payload), WithByte(payload.ToArray(), 93, 9)));
        foreach (var invalid in new[] { Payload(duplicate: true), Payload(sequence: -1), Payload(path: ""), Payload(path: "model.nif"), Payload(path: "bad\0.kf") })
            Expect<InvalidDataException>(() => ClientKfmActionReader.Read(Resource("biology/a.kfm", invalid), invalid));
        var tail = payload.Concat(new byte[] { 0 }).ToArray();
        Expect<InvalidDataException>(() => ClientKfmActionReader.Read(Resource("biology/a.kfm", tail), tail));
        foreach (var offset in new[] { 89, 97 }) // Count and first signed string length.
        {
            var invalid = payload.ToArray();
            BinaryPrimitives.WriteInt32LittleEndian(invalid.AsSpan(offset, 4), int.MaxValue);
            Expect<InvalidDataException>(() => ClientKfmActionReader.Read(Resource("biology/a.kfm", invalid), invalid));
        }
        for (var length = 59; length < payload.Length; length++)
        {
            var cut = payload[..length];
            Expect<InvalidDataException>(() => ClientKfmActionReader.Read(Resource("biology/a.kfm", cut), cut));
        }
    }

    private static void VerifyCatalogIsolationAndCopies()
    {
        var directory = Path.Combine("work", "tmp", "tests", "model-actions-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, "reference.db");
        var text = Encoding.UTF8.GetBytes("[INFO]\nVersion=104\n[Table]\n");
        var source = new ClientResourceSource("BiologyList.ini", "config", "data/db/BiologyList.ini", "0000000000000001",
            ClientDatasetLoader.Hash(text), "utf-8-sig", null, text, ClientResourceDatasetLoader.Parse("BiologyList.ini", "config", text));
        var dataset = new ClientResourceDataset("synthetic-model-action", new string('a', 64), new string('b', 64), "{}", [source], []);
        ClientResourceImporter.Publish(path, dataset);
        var resources = new ClientResourceCatalog(path, dataset.GameSha256, dataset.PackageIndexSha256);
        Require(new ClientModelActionCatalog(resources).Get("biology/carrier.kfm").IssueKind == ModelActionIssueKind.MissingResource,
            "Absent canonical extension fabricated actions.");
        var valid = Payload();
        var invalid = Payload(duplicate: true);
        ClientKfmResourceImporter.Publish(path, dataset.GameSha256, dataset.PackageIndexSha256,
            [Input("biology/carrier.kfm", valid), Input("biology/ambiguous.kfm", invalid)]);
        var hash = ClientDatasetLoader.Hash(File.ReadAllBytes(path));
        var originals = resources.GetModelResourcePayloads();
        var copy = originals.Single(item => item.Resource.VirtualPath == "biology/carrier.kfm").CopyPayload();
        copy[93] = 0;
        Require(originals.Single(item => item.Resource.VirtualPath == "biology/carrier.kfm").CopyPayload().AsSpan().SequenceEqual(valid),
            "One consumer mutated another consumer's canonical payload snapshot.");
        var catalog = new ClientModelActionCatalog(resources);
        Require(catalog.Get(@".\BIOLOGY\Carrier.KFM").Definition?.FindAction(1020)?.SequenceId == 7
            && catalog.Get("biology/ambiguous.kfm") is { Definition: null, IssueKind: ModelActionIssueKind.InvalidPayload }
            && catalog.Get("biology/missing.kfm").IssueKind == ModelActionIssueKind.MissingResource
            && catalog.Issues is [{ VirtualPath: "biology/ambiguous.kfm" }]
            && ClientDatasetLoader.Hash(File.ReadAllBytes(path)) == hash,
            "Invalid model payload leaked actions, erased an independent model or changed the canonical database.");
        Expect<InvalidDataException>(() => new ClientModelActionCatalog(new ClientResourceCatalog(path, new string('c', 64), dataset.PackageIndexSha256)));
    }

    private static void VerifyCanonicalActions()
    {
        var path = Path.Combine("work", "runtime", "sqlite", "impact_client_18_0_1_58.db");
        if (!File.Exists(path)) return;
        var before = ClientDatasetLoader.Hash(File.ReadAllBytes(path));
        var resources = new ClientResourceCatalog(path,
            "21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2",
            "0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388");
        var catalog = new ClientModelActionCatalog(resources);
        var sources = resources.GetModelResources();
        Require(sources.Count == 12 && catalog.Issues.Count == 0, "Current archived KFM coverage or complete parse differs.");
        foreach (var source in sources)
        {
            var model = catalog.Get(source.VirtualPath).Definition ?? throw new InvalidOperationException("Canonical KFM action definition missing.");
            Require(model.Source == source && model.ParsedByteCount == source.UncompressedSize,
                "Canonical action reader lost identity or accepted a partial parse.");
            if (source.Prefix.ModelKey == "n419")
                Require(model.Actions.Select(action => action.ActionId).SequenceEqual([1, 2, 201]) && model.FindAction(1020) is null,
                    "NPC-only model received a fabricated ordinary attack.");
            else if (source.VirtualPath.StartsWith("char/", StringComparison.Ordinal))
                Require(model.FindAction(1020) is not null,
                    "Current player body lacks its verified ordinary action registry.");
            else
                Require(model.FindAction(1020) is not null && model.FindAction(1120) is not null
                    && model.FindAction(1220) is null && model.FindAction(1320) is null,
                    "Current ordinary model action coverage or alternate-family absence differs.");
        }
        var scene = new ClientSceneCatalog(path,
            "21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2",
            "0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388").GetMap(2)
            ?? throw new InvalidOperationException("Current S002 scene missing.");
        var monsters = scene.Biology.Where(placement => ScenePlacementPolicy.Evaluate(placement).SpawnEligible
            && LocalSceneInteraction.FromDefinition(placement.Definition).Type == 5).ToArray();
        Require(monsters.Length == 53 && monsters.All(placement => placement.Definition.ModelActions is { } registry
                && registry.Source == placement.Definition.MotionModel?.ModelResource)
            && monsters.Count(placement => placement.Definition.ModelActions!.FindAction(1020) is not null) == 47
            && monsters.Count(placement => placement.Definition.ModelActions!.FindAction(1120) is not null) == 47,
            "Current selected-picture to canonical KFM identity or static positive action coverage changed.");
        Require(ClientDatasetLoader.Hash(File.ReadAllBytes(path)) == before, "Canonical KFM action lookup modified its source.");
    }

    private static byte[] Payload(bool duplicate = false, int sequence = 7, string path = @".\animation\DIFFERENT.KF")
    {
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream, Encoding.ASCII, leaveOpen: true);
        writer.Write(Encoding.ASCII.GetBytes(";Gamebryo KFM File Version 2.2.0.0b\n")); writer.Write((byte)1);
        Text(writer, @".\model\ACTUAL.NIF"); Text(writer, "Scene Root");
        writer.Write(1); writer.Write(0); writer.Write(.1f); writer.Write(.1f); writer.Write(2);
        writer.Write(1020); Text(writer, path); writer.Write(sequence); writer.Write(3);
        writer.Write(1120); writer.Write(4);
        writer.Write(1); writer.Write(5);
        writer.Write(2); writer.Write(3); writer.Write(.25f); writer.Write(1);
        Text(writer, "end"); Text(writer, "start"); writer.Write(1); writer.Write(.1f); writer.Write(.2f);
        writer.Write(duplicate ? 1020 : 1120); Text(writer, @".\animation\SECOND.kf"); writer.Write(0); writer.Write(0);
        writer.Write(1); writer.Write(8); Text(writer, "opaque group"); writer.Write(1);
        for (var i = 0; i < 6; i++) writer.Write(i);
        writer.Flush(); return stream.ToArray();
    }

    private static void Text(BinaryWriter writer, string value)
    {
        var bytes = Encoding.ASCII.GetBytes(value); writer.Write(bytes.Length); writer.Write(bytes);
    }
    private static ClientKfmResource Resource(string path, byte[] bytes) => new(1, path,
        ClientKfmPrefixReader.BiologyResourceHash(path), ClientDatasetLoader.Hash(bytes), "synthetic/container", new string('c', 64),
        0, 1, bytes.Length, "00000000", "00000000", ClientKfmPrefixReader.Read(bytes));
    private static ClientKfmResourceInput Input(string path, byte[] bytes) => new(path,
        ClientKfmPrefixReader.BiologyResourceHash(path), ClientDatasetLoader.Hash(bytes), "synthetic/container", new string('c', 64),
        0, 1, bytes.Length, "00000000", "00000000", bytes);
    private static byte[] WithByte(byte[] bytes, int offset, byte value) { bytes[offset] = value; return bytes; }
    private static void Require(bool value, string detail) { if (!value) throw new InvalidOperationException(detail); }
    private static void Expect<T>(Action action) where T : Exception
    {
        try { action(); } catch (T) { return; }
        throw new InvalidOperationException($"Expected {typeof(T).Name}.");
    }
}
