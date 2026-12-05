using System.Globalization;
using System.Text;
using Impact.Server.Domain;
using Impact.Server.Persistence.ClientData;

internal static class ClientAiRuntimeCatalogTests
{
    public static Task Run()
    {
        var directory = Path.Combine("work", "tmp", "tests", "ai-runtime-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        VerifyRuntimeFields(directory);
        VerifyAttackRange(directory);
        VerifyFlagsAndCategory(directory);
        return Task.CompletedTask;
    }

    private static void VerifyRuntimeFields(string directory)
    {
        var rows = new List<string[]>();
        var valid = Ai("0007");
        valid[1] = "80"; valid[2] = "8.5"; valid[5] = "12.25";
        valid[8] = "9"; valid[9] = "10";
        rows.Add(valid);
        var byteMaximum = Ai("8");
        byteMaximum[1] = "255"; byteMaximum[4] = "255"; byteMaximum[7] = "75";
        rows.Add(byteMaximum);
        rows.Add(Ai("9"));
        foreach (var column in new[] { 1, 4, 8, 9 })
            foreach (var text in new[] { "", "256", "4294967295" })
            {
                var row = Ai((100 + rows.Count).ToString(CultureInfo.InvariantCulture));
                row[column] = text; rows.Add(row);
            }
        var validCount = rows.Count;
        foreach (var column in new[] { 1, 4, 8, 9 })
            foreach (var text in new[] { "-1", "4294967296", "1.5", "+1", " 1 ", "bad" })
            {
                var row = Ai((100 + rows.Count).ToString(CultureInfo.InvariantCulture));
                row[column] = text;
                rows.Add(row);
            }
        foreach (var column in new[] { 2, 5, 7 })
            foreach (var text in new[] { "-1", "NaN", "Infinity", "1e50", "bad" })
            {
                var row = Ai((100 + rows.Count).ToString(CultureInfo.InvariantCulture));
                row[column] = text;
                rows.Add(row);
            }
        var definitions = rows.Select((row, index) => Biology((9000 + index).ToString(CultureInfo.InvariantCulture), row[0])).ToArray();
        var dataset = Dataset("runtime", definitions, rows);
        var path = Path.Combine(directory, "runtime.db");
        ClientResourceImporter.Publish(path, dataset);
        var before = ClientDatasetLoader.Hash(File.ReadAllBytes(path));
        var map = Load(path, dataset);
        Require(map.Biology.Count == rows.Count, "An invalid runtime profile discarded a valid placement.");
        for (var index = 0; index < rows.Count; index++)
        {
            var placement = map.Biology.Single(row => row.BiologyClientId == 9000 + index);
            var movement = placement.Definition.CandidateAiMovement
                ?? throw new InvalidOperationException("Invalid AI runtime data removed independently valid movement speeds.");
            Require(movement.WalkSpeed == 2.5f && movement.RunSpeed == 8
                && movement.RawFields.SequenceEqual(rows[index]),
                "Runtime interpretation modified valid movement or its raw source.");
            var issues = map.Issues.Where(issue => issue.ClientKey == placement.ClientKey).ToArray();
            if (index >= validCount)
                Require(movement.Runtime is null && issues.Any(issue => issue.Kind == SceneLoadIssueKind.InvalidAiRuntimeDefinition)
                    && issues.All(issue => issue.Kind != SceneLoadIssueKind.InvalidAiMovementSpeed),
                    "Bad prefix values invented a runtime profile or misclassified valid speed data.");
            else
                Require(movement.Runtime is not null
                    && issues is [{ Kind: SceneLoadIssueKind.UnavailableMotionDefinition }]
                    && placement.Definition.MotionModel is null && placement.Definition.TemplateMaxHp == 140,
                    "A valid current typed runtime prefix produced movement fallbacks, or missing model-motion data altered independent HP.");
        }
        var first = map.Biology.Single(row => row.BiologyClientId == 9000).Definition.CandidateAiMovement!.Runtime!;
        Require(first.AiClientId == 7 && first.RoamChance == 80 && first.RoamRange == 8.5f
            && first.ScanChance == 0 && first.SearchRadius == 12.25f && first.GuardRadius == 0
            && first.GuardWasEmpty && !first.RoamRangeWasEmpty && !first.SearchRadiusWasEmpty
            && first.Field9 == 9 && first.Field10 == 10,
            "Current native prefix types, independent source ordinals or empty guard semantics were shifted.");
        var maximum = map.Biology.Single(row => row.BiologyClientId == 9001).Definition.CandidateAiMovement!.Runtime!;
        Require(maximum.RoamChance == 255 && maximum.ScanChance == 255 && maximum.GuardRadius == 75
            && !maximum.GuardWasEmpty, "Current bytes were narrowed to old signed or percentage types.");
        var empty = map.Biology.Single(row => row.BiologyClientId == 9002).Definition.CandidateAiMovement!.Runtime!;
        Require(empty.RoamRange == 0 && empty.SearchRadius == 0 && empty.GuardRadius == 0
            && empty.RoamRangeWasEmpty && empty.SearchRadiusWasEmpty && empty.GuardWasEmpty,
            "Current empty float parsing lost native zero or its original missing text.");
        for (var i = 3; i < validCount; i++)
        {
            var runtime = map.Biology.Single(row => row.BiologyClientId == 9000 + i).Definition.CandidateAiMovement!.Runtime!;
            var column = new[] { 1, 4, 8, 9 }[(i - 3) / 3];
            var value = column switch { 1 => runtime.RoamChance, 4 => runtime.ScanChance, 8 => runtime.Field9, _ => runtime.Field10 };
            Require(value == ((i - 3) % 3 == 2 ? 255 : 0), "Native BYTE empty/uint32 narrowing changed.");
        }
        Require(before == ClientDatasetLoader.Hash(File.ReadAllBytes(path)), "Runtime profile reads modified the reference database.");
    }

    private static void VerifyAttackRange(string directory)
    {
        string[] values = ["", "0", "1.5", "3.4028235E38", "-1", "NaN", "Infinity", "1e50", "bad"];
        var definitions = values.Select((value, index) =>
        {
            var fields = Biology((9000 + index).ToString(CultureInfo.InvariantCulture), "7");
            fields[14] = value;
            return fields;
        }).ToArray();
        var dataset = Dataset("range", definitions, [Ai("7")]);
        var path = Path.Combine(directory, "range.db");
        ClientResourceImporter.Publish(path, dataset);
        var before = ClientDatasetLoader.Hash(File.ReadAllBytes(path));
        var map = Load(path, dataset);
        Require(map.Biology.Count == values.Length, "Invalid attack range suppressed valid fixed placements.");
        for (var index = 0; index < values.Length; index++)
        {
            var placement = map.Biology.Single(row => row.BiologyClientId == 9000 + index);
            var definition = placement.Definition;
            Require(definition.RawFields[14] == values[index]
                && definition.CandidateAiMovement is { WalkSpeed: 2.5f, RunSpeed: 8 },
                "Attack range replaced independent movement speeds or changed raw source text.");
            if (index >= 4)
                Require(definition.TemplateAttackRange is null
                    && map.Issues.Any(issue => issue.ClientKey == placement.ClientKey && issue.Kind == SceneLoadIssueKind.InvalidTemplateAttackRange),
                    "Invalid nonempty current range was interpreted as native empty zero.");
            else
                Require(definition.TemplateAttackRange == (index switch { 2 => 1.5f, 3 => float.MaxValue, _ => 0 })
                    && definition.TemplateAttackRangeWasEmpty == (index == 0)
                    && map.Issues.Where(issue => issue.ClientKey == placement.ClientKey).ToArray()
                        is [{ Kind: SceneLoadIssueKind.UnavailableMotionDefinition }],
                    "Valid attack range did not retain its float/empty distinction or gained unrelated movement diagnostics.");
        }
        Require(before == ClientDatasetLoader.Hash(File.ReadAllBytes(path)), "Attack-range queries modified reference data.");
    }

    private static SceneMapData Load(string path, ClientResourceDataset dataset) =>
        new ClientSceneCatalog(path, dataset.GameSha256, dataset.PackageIndexSha256).GetMap(2)
        ?? throw new InvalidOperationException("Runtime fixture map is missing.");

    private static void VerifyFlagsAndCategory(string directory)
    {
        string[] categories = ["", "0", "4", "11", "-1", "-2147483648", "2147483647", "2147483648", "1.5", "bad"];
        string[] flags = ["",
            "0",
            "512",
            "34359738368",
            "549755813888",
            "1125899906842624",
            "18446744073709551615",
            "18446744073709551616",
            "-1",
            "1.5",
            "0x200"];
        var definitions = categories.Select((value, index) =>
        {
            var fields = Biology((9000 + index).ToString(CultureInfo.InvariantCulture), "7");
            fields[6] = value; fields[11] = "0"; return fields;
        }).Concat(flags.Select((value, index) =>
        {
            var fields = Biology((9100 + index).ToString(CultureInfo.InvariantCulture), "7");
            fields[6] = "4"; fields[11] = value; return fields;
        })).ToArray();
        var dataset = Dataset("typed-flags", definitions, [Ai("7")]);
        var path = Path.Combine(directory, "typed-flags.db");
        ClientResourceImporter.Publish(path, dataset);
        var before = ClientDatasetLoader.Hash(File.ReadAllBytes(path));
        var map = Load(path, dataset);
        Require(map.Biology.Count == definitions.Length, "A malformed category or flags suppressed a fixed placement.");
        for (var index = 0; index < categories.Length; index++)
        {
            var placement = map.Biology.Single(row => row.BiologyClientId == 9000 + index);
            int? expected = index < 7 ? categories[index].Length == 0 ? 0
                : int.Parse(categories[index], CultureInfo.InvariantCulture) : null;
            Require(placement.Definition.TemplateCategory == expected
                && placement.Definition.TemplateCategoryWasEmpty == (index == 0)
                && placement.Definition.CategoryRaw == categories[index]
                && placement.Definition.TemplateFlags == 0,
                "Category lost its signed current int32 width, raw source or independent flags.");
            Require(map.Issues.Any(issue => issue.ClientKey == placement.ClientKey
                && issue.Kind == SceneLoadIssueKind.InvalidTemplateCategory) == (expected is null),
                "Invalid current category did not retain its isolated source diagnostic.");
        }
        for (var index = 0; index < flags.Length; index++)
        {
            var placement = map.Biology.Single(row => row.BiologyClientId == 9100 + index);
            ulong? expected = index < 7 ? flags[index].Length == 0 ? 0
                : ulong.Parse(flags[index], CultureInfo.InvariantCulture) : null;
            Require(placement.Definition.TemplateFlags == expected
                && placement.Definition.TemplateFlagsWasEmpty == (index == 0)
                && placement.Definition.RawFields[11] == flags[index]
                && placement.Definition.TemplateCategory == 4,
                "Current unsigned 64-bit flags were narrowed, renamed or mixed with category.");
            Require(map.Issues.Any(issue => issue.ClientKey == placement.ClientKey
                && issue.Kind == SceneLoadIssueKind.InvalidTemplateFlags) == (expected is null),
                "Invalid unsigned source flags did not retain their own placement diagnostic.");
        }
        Require(before == ClientDatasetLoader.Hash(File.ReadAllBytes(path)), "Typed flags/category queries modified source data.");
    }

    private static ClientResourceDataset Dataset(string name, IReadOnlyList<string[]> biology, IReadOnlyList<string[]> ai)
    {
        var node = Fields(89, "2"); node[11] = "S002";
        var scene = "[globe_data],\r\nS002.fsm,896,896,V8,S002.smp,\r\n[biology],\r\n"
            + string.Join("\r\n", biology.Select((row, index) => SpawnRow(index + 1, row[0])))
            + "\r\n[mob_patrol_mode],\r\n1,0,0,\r\n";
        return new("synthetic-ai-" + name, new string('a', 64), new string('b', 64), "{}",
            [Source("C_Biology.ini", "V.1|71|\r\n" + string.Join('|', biology.SelectMany(row => row)) + "|", 1),
                Source("T_Biology_cn.ini", "V.1|2|1|6|9000|Synthetic|", 2),
                Source("C_Node.ini", "V.1|89|\r\n" + string.Join('|', node) + "|", 3),
                Source("S002.ini", scene, 4, "scene"),
                Source("C_Ai.ini", "V.3|48|\r\n" + string.Join('|', ai.SelectMany(row => row)) + "|", 5),
                Source("BoundInfo.ini", "m025020,model.nif,-1,2,3,4,5,1,7\r\n", 6, "config")],
            [new(2, "S002")]);
    }

    private static string[] Ai(string key)
    {
        var fields = Fields(48, key);
        fields[1] = "0"; fields[3] = "2.5"; fields[4] = "0";
        fields[6] = "8"; fields[8] = "0"; fields[9] = "0";
        return fields;
    }

    private static string[] Biology(string key, string aiKey)
    {
        var fields = Fields(71, key);
        fields[1] = "M025020"; fields[8] = "1"; fields[10] = "5";
        fields[20] = "140"; fields[27] = aiKey;
        return fields;
    }

    private static string[] Fields(int count, string key)
    {
        var fields = Enumerable.Repeat("", count).ToArray(); fields[0] = key; return fields;
    }

    private static string SpawnRow(int key, string biology)
    {
        var fields = Enumerable.Repeat("", 30).ToArray();
        fields[0] = key.ToString(CultureInfo.InvariantCulture); fields[1] = biology; fields[2] = "1";
        fields[3] = "1"; fields[5] = "10"; fields[6] = "10"; fields[13] = "1";
        return string.Join(',', fields) + ",";
    }

    private static ClientResourceSource Source(string name, string text, int hash, string kind = "data")
    {
        var bytes = Encoding.UTF8.GetBytes(text);
        return new(name, kind, (kind == "scene" ? "data/scene/" : "data/db/") + name,
            hash.ToString("x16", CultureInfo.InvariantCulture), ClientDatasetLoader.Hash(bytes), "utf-8-sig",
            kind == "scene" ? Path.GetFileNameWithoutExtension(name) : null, bytes,
            ClientResourceDatasetLoader.Parse(name, kind, bytes, translation: name.StartsWith("T_", StringComparison.Ordinal)));
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
