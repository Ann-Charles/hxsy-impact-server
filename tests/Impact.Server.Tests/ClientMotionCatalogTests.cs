using System.Text;
using Impact.Server.Persistence.ClientData;

internal static class ClientMotionCatalogTests
{
    public static Task Run()
    {
        var directory = Path.Combine("work", "tmp", "tests", "motion-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        VerifyNativeRows(directory);
        VerifyInvalidTimelines(directory);
        VerifyModelAliasesAndSourceIsolation(directory);
        return Task.CompletedTask;
    }

    private static void VerifyNativeRows(string directory)
    {
        var (catalog, resources, path, dataset) = Publish(directory, "valid",
            [Info("DB9", "m002", 1020, 4), Info("DB0", "m002", 1120, 2)],
            [Key("DB0", "m002", 1020, "0", "start"),
                Key("DB9", "m002", 1020, ".445667", "hit_l"),
                Key("DB10", "m002", 1020, ".445667", "hit_r"),
                Key("DB11", "m002", 1020, "1.166668", "end"),
                Key("DB12", "m002", 1120, "0", "start"),
                Key("DB13", "m002", 1120, "1", "end")],
            [Model("DB99", "m002010", @".\Models\M002.KFM"), Model("DB3", "n002010", "other.kfm")]);
        var before = ClientDatasetLoader.Hash(File.ReadAllBytes(path));
        var timeline = catalog.Get("M002", 1020).Definition ?? throw new InvalidOperationException("Current timeline missing.");
        Require(timeline.ModelKey == "m002" && timeline.ActionId == 1020 && timeline.DeclaredKeyCount == 4
            && timeline.InfoClientKey == "DB9" && timeline.AnimationName == "attack01"
            && timeline.Keys.Select(key => key.Name).SequenceEqual(["start", "hit_l", "hit_r", "end"])
            && timeline.Keys.Select(key => key.TimeSeconds).SequenceEqual([0f, .445667f, .445667f, 1.166668f])
            && timeline.Keys[1].SourceRow < timeline.Keys[2].SourceRow
            && timeline.SourceTable == "Motion.ini" && timeline.SourceVersion == "ini" && timeline.FormatVersion == 106
            && timeline.SourceSha256 == dataset.Sources[0].Sha256 && timeline.ResourceHash == dataset.Sources[0].ResourceHash
            && timeline.InfoRawFields[2] == "1020" && timeline.Keys[1].RawFields[3] == ".445667",
            "Motion source ordinals, duplicate key times, original row order or provenance changed.");
        var model = catalog.GetBiology(2010).Definition ?? throw new InvalidOperationException("Selected model missing.");
        Require(model.ModelClientKey == "m002010" && model.ModelFile == @".\Models\M002.KFM"
            && model.ModelKey == "m002" && model.FormatVersion == 104
            && model.SourceSha256 == dataset.Sources[1].Sha256
            && catalog.GetBiology(1_002_010).Definition?.ModelKey == "other"
            && catalog.Get("m002", 1120).Definition is { DeclaredKeyCount: 2 }
            && catalog.Get("m003", 1020).Definition is null && catalog.Get("m002", 1220).Definition is null
            && catalog.Get("m002.kfm", 1020).Definition is null && catalog.Get(" m002", 1020).Definition is null,
            "Picture selection, KFM filename, exact Motion key or missing action handling invented an alias/fallback.");
        Require(resources.GetByClientKey("Motion.ini", "DB9").Count == 2
            && resources.GetSection("Motion.ini", "KEY_INFO").Count == 2
            && resources.GetSection("Motion.ini", "KEY_Table").Count == 6
            && resources.GetSection("Motion.ini", "missing").Count == 0 && catalog.Issues.Count == 0,
            "Shared DB row keys were conflated across sections or the resource query lost the section boundary.");
        Require(before == ClientDatasetLoader.Hash(File.ReadAllBytes(path)), "Motion lookup modified the reference database.");
        Expect<InvalidDataException>(() => new ClientMotionCatalog(new ClientResourceCatalog(path,
            new string('c', 64), dataset.PackageIndexSha256)));
    }

    private static void VerifyInvalidTimelines(string directory)
    {
        var bad = new[] { "", "-1", "NaN", "Infinity", "1e50", "bad" };
        var infos = new List<string>();
        var keys = new List<string>();
        for (var index = 0; index < bad.Length; index++)
        {
            infos.Add(Info($"DB{index}", "m7", 1020 + index, 1));
            keys.Add(Key($"DB{index}", "m7", 1020 + index, bad[index], "hit"));
        }
        infos.Add(Info("DB10", "m7", 1100, 3));
        keys.Add(Key("DB10", "m7", 1100, ".5", "hit"));
        infos.Add(Info("DB11", "m7", 1101, 1)); infos.Add(Info("DB12", "m7", 1101, 1));
        keys.Add(Key("DB11", "m7", 1101, ".5", "hit"));
        infos.Add(Info("DB13", "m7", 1102, 0));
        keys.Add(Key("DB12", "m7", 1103, ".5", "hit"));
        var (catalog, _, _, _) = Publish(directory, "invalid", infos, keys, [Model("DB0", "m7", "m7.kfm")]);
        foreach (var index in Enumerable.Range(0, bad.Length))
            Require(catalog.Get("m7", 1020 + index).Definition is null
                && catalog.Issues.Any(issue => issue.SourceColumn == 4 && issue.RawValue == bad[index]),
                "Invalid key time became zero or lost its exact source-column diagnostic.");
        Require(catalog.Get("m7", 1100).Definition is null && catalog.Get("m7", 1101).Definition is null
            && catalog.Get("m7", 1102).Definition is { DeclaredKeyCount: 0, Keys.Count: 0 }
            && catalog.Get("m7", 1103).Definition is null && catalog.Issues.Any(issue => issue.Detail.Contains("no KEY_INFO", StringComparison.Ordinal)),
            "Declared count, ambiguous timeline or orphan keys were accepted, or an explicit empty timeline gained fake hits.");
    }

    private static void VerifyModelAliasesAndSourceIsolation(string directory)
    {
        var (catalog, _, _, _) = Publish(directory, "models", [Info("DB0", "m7", 1020, 1)],
            [Key("DB0", "m7", 1020, "0", "end")],
            [Model("DB0", "m7", "m7.kfm"),
                Model("DB1", "m0007", "m7.kfm"),
                Model("DB2", "n7", "n7.kfm"),
                Model("DB3", "r7", "ride.kfm"),
                Model("DB4", "m8", "m8.nif")]);
        Require(catalog.GetBiology(7).Definition is null && catalog.GetBiology(1_000_007).Definition?.ModelKey == "n7"
            && catalog.GetBiology(8).Definition is null && catalog.GetBiology(99).Definition is null
            && catalog.Get("m7", 1020).Definition is not null,
            "Picture numeric aliases silently chose a row, ride/NIF data supplied an animation, or a model issue erased independent Motion data.");
        var (wrong, _, _, _) = Publish(directory, "version", [Info("DB0", "m7", 1020, 1)],
            [Key("DB0", "m7", 1020, "0", "end")], [Model("DB0", "m7", "m7.kfm")], motionVersion: 105);
        Require(wrong.Get("m7", 1020).Definition is null && wrong.GetBiology(7).Definition is not null,
            "Unsupported Motion version was accepted or erased an independent selected-model definition.");
    }

    private static string Info(string key, string model, int action, int count) => $"{key}={model},{action},{count},attack01";
    private static string Key(string key, string model, int action, string time, string name)
    {
        var fields = Enumerable.Repeat("", 18).ToArray();
        fields[0] = model; fields[1] = action.ToString(); fields[2] = time; fields[3] = name;
        fields[17] = "attack01";
        return key + "=" + string.Join(',', fields);
    }
    private static string Model(string key, string picture, string file)
    {
        var fields = Enumerable.Repeat("", 26).ToArray(); fields[0] = picture; fields[1] = file;
        return key + "=" + string.Join(',', fields);
    }

    private static (ClientMotionCatalog Catalog, ClientResourceCatalog Resources, string Path, ClientResourceDataset Dataset)
        Publish(string directory, string name, IReadOnlyList<string> infos, IReadOnlyList<string> keys,
            IReadOnlyList<string> models, int motionVersion = 106)
    {
        var motion = $"[INFO]\r\nVersion={motionVersion}\r\n[KEY_INFO]\r\n{string.Join("\r\n", infos)}\r\n[KEY_Table]\r\n{string.Join("\r\n", keys)}\r\n";
        var biology = $"[INFO]\r\nVersion=104\r\n[Table]\r\n{string.Join("\r\n", models)}\r\n";
        var sources = new[] { Source("Motion.ini", motion, 1), Source("BiologyList.ini", biology, 2) };
        var dataset = new ClientResourceDataset("synthetic-motion-" + name, new string('a', 64), new string('b', 64), "{}", sources, []);
        var path = Path.Combine(directory, name + ".db");
        ClientResourceImporter.Publish(path, dataset);
        var resources = new ClientResourceCatalog(path, dataset.GameSha256, dataset.PackageIndexSha256);
        return (new ClientMotionCatalog(resources), resources, path, dataset);
    }
    private static ClientResourceSource Source(string name, string text, int hash)
    {
        var payload = Encoding.UTF8.GetBytes(text);
        return new(name, "config", "data/db/" + name, hash.ToString("x16"), ClientDatasetLoader.Hash(payload),
            "utf-8-sig", null, payload, ClientResourceDatasetLoader.Parse(name, "config", payload));
    }
    private static void Require(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
    private static void Expect<T>(Action action) where T : Exception
    {
        try { action(); } catch (T) { return; }
        throw new InvalidOperationException($"Expected {typeof(T).Name}.");
    }
}
