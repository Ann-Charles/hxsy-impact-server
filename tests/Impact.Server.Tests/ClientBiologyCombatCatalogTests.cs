using System.Globalization;
using System.Text;
using Impact.Server.Domain;
using Impact.Server.Persistence.ClientData;

internal static class ClientBiologyCombatCatalogTests
{
    public static Task Run()
    {
        var directory = Path.Combine("work", "tmp", "tests", "biology-combat-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        VerifyInputsAndIsolation(directory);
        VerifyExtendedInputsAndIsolation(directory);
        VerifyWaveInputAndIsolation(directory);
        return Task.CompletedTask;
    }

    private static void VerifyInputsAndIsolation(string directory)
    {
        var cases = new List<(string Interval, string Attack, string Defence, bool Valid)>
        {
            ("35", "11", "146", true),
            ("", "", "", true),
            ("0", "0", "0", true),
            ("65535", "4294967295", "4294967295", true)
        };
        foreach (var value in new[] { "65536", "-1", "1.5", "+1", " 35 ", "bad" })
            cases.Add((value, "11", "146", false));
        foreach (var value in new[] { "4294967296", "-1", "1.5", "+1", " 11 ", "bad" })
            cases.Add(("35", value, "146", false));
        foreach (var value in new[] { "4294967296", "-1", "13612.5", "+1", " 146 ", "bad" })
            cases.Add(("35", "11", value, false));
        var rows = cases.Select((value, index) => Biology(
            index == 0 ? "0009007" : (9007 + index).ToString(CultureInfo.InvariantCulture),
            value.Interval, value.Attack, value.Defence)).ToList();
        rows.Add(Biology("63499", "20", "20", "100"));
        rows.Add(Biology("63500", "20", "20", "100"));
        var dataset = Dataset(rows);
        var path = Path.Combine(directory, "combat-inputs.db");
        ClientResourceImporter.Publish(path, dataset);
        var before = ClientDatasetLoader.Hash(File.ReadAllBytes(path));
        var catalog = new ClientSceneCatalog(path, dataset.GameSha256, dataset.PackageIndexSha256);
        var map = catalog.GetMap(543210) ?? throw new InvalidOperationException("Combat fixture map is missing.");
        var resources = new ClientResourceCatalog(path, dataset.GameSha256, dataset.PackageIndexSha256);
        var source = resources.GetSourceInfo("C_Biology.ini")!;
        Require(map.Biology.Count == rows.Count + 1 && catalog.GetMap(1) is null,
            "Combat input rejection suppressed a fixed placement or exposed an internal map ID.");
        for (var index = 0; index < cases.Count; index++)
        {
            var value = cases[index];
            var placements = map.Biology.Where(row => row.BiologyClientId == 9007 + index).ToArray();
            foreach (var placement in placements)
            {
                var definition = placement.Definition;
                var combat = definition.CandidateCombat;
                Require(definition.TemplateMaxHp == 140 && definition.TemplateLevel == 3
                    && definition.TemplateAttackRange == 3
                    && definition.CandidateAiMovement is { WalkSpeed: 2, RunSpeed: 8 }
                    && definition.RawFields[16] == value.Interval
                    && definition.RawFields[17] == value.Attack && definition.RawFields[21] == value.Defence,
                    "Combat parsing changed independent HP, level, range, movement or raw fields.");
                var issues = map.Issues.Where(issue => issue.ClientKey == placement.ClientKey
                    && issue.Kind == SceneLoadIssueKind.InvalidTemplateCombatInputs).ToArray();
                if (value.Valid)
                {
                    Require(combat is not null && issues.Length == 0 && combat.SupportsOrdinaryTemplate,
                        "Valid stored inputs were rejected or claimed another template support policy.");
                    Require(combat!.AttackIntervalRaw == (value.Interval.Length == 0 ? 0 : ushort.Parse(value.Interval, CultureInfo.InvariantCulture))
                        && combat.AttackBaseRaw == (value.Attack.Length == 0 ? 0 : uint.Parse(value.Attack, CultureInfo.InvariantCulture))
                        && combat.DefenceBaseRaw == (value.Defence.Length == 0 ? 0 : uint.Parse(value.Defence, CultureInfo.InvariantCulture))
                        && combat.AttackIntervalWasEmpty == (value.Interval.Length == 0)
                        && combat.AttackBaseWasEmpty == (value.Attack.Length == 0)
                        && combat.DefenceBaseWasEmpty == (value.Defence.Length == 0),
                        "Current ushort/uint widths, empty zero or explicit zero distinction changed.");
                    Require(combat.BiologyClientId == placement.BiologyClientId
                        && combat.ClientKey == rows[index][0] && combat.SourceRow == index
                        && combat.SourceTable == source.Name && combat.SourceVersion == "V.11"
                        && combat.SourceSha256 == source.Sha256 && combat.ResourceHash == source.ResourceHash
                        && combat.RawFields.SequenceEqual(definition.RawFields)
                        && combat.Interpretation.Contains("V15 business candidates", StringComparison.Ordinal),
                        "Combat inputs lost current source provenance, original client identity or candidate status.");
                }
                else
                    Require(combat is null && issues.Length == 1
                        && issues[0].Detail.Contains($"client key '{rows[index][0]}'", StringComparison.Ordinal)
                        && issues[0].Detail.Contains($"source row {index}", StringComparison.Ordinal)
                        && issues[0].Detail.Contains(source.Sha256, StringComparison.Ordinal),
                        "Invalid inputs silently truncated, fabricated a profile or lost per-placement source diagnostics.");
            }
        }
        var first = map.Biology.First(row => row.BiologyClientId == 9007).Definition.CandidateCombat!;
        Require(first.ClientKey == "0009007" && first.BiologyClientId == 9007
            && first.AttackBaseRaw == 11 && first.DefenceBaseRaw == 146
            && first.RawFields[22] == "999999",
            "Original client key, Attack column18 or Defence column22 shifted to adjacent unknown fields.");
        foreach (var biologyId in new uint[] { 63499, 63500 })
            Require(map.Biology.Single(row => row.BiologyClientId == biologyId).Definition.CandidateCombat
                is { SupportsOrdinaryTemplate: false, AttackIntervalRaw: 20, AttackBaseRaw: 20, DefenceBaseRaw: 100 },
                "A special template lost typed source values or was marked as ordinary combat supported.");
        Require(map.Issues.Count(issue => issue.Kind == SceneLoadIssueKind.InvalidTemplateCombatInputs)
            == cases.Count(value => !value.Valid) + 1,
            "A repeated invalid template did not emit one isolated issue per placement.");
        Expect<InvalidDataException>(() => new ClientSceneCatalog(path, new string('c', 64), dataset.PackageIndexSha256).GetMap(543210));
        Expect<InvalidDataException>(() => new ClientSceneCatalog(path, dataset.GameSha256, new string('c', 64)).GetMap(543210));
        Require(before == ClientDatasetLoader.Hash(File.ReadAllBytes(path)),
            "Combat input lookups or source diagnostics changed the readonly reference.");
    }

    private static void VerifyExtendedInputsAndIsolation(string directory)
    {
        var cases = new List<(int Column, string Raw, bool Valid)>();
        foreach (var column in new[] { 19, 20, 25, 26 })
        {
            var maximum = column is 19 or 20 ? "4294967295" : "65535";
            var overflow = column is 19 or 20 ? "4294967296" : "65536";
            foreach (var value in new[] { "", "0", "17", maximum }) cases.Add((column, value, true));
            foreach (var value in new[] { overflow, "-1", "1.5", "+1", " 17 ", "bad" })
                cases.Add((column, value, false));
        }
        var rows = cases.Select((value, index) =>
        {
            var row = Biology((13000 + index).ToString(CultureInfo.InvariantCulture), "35", "11", "146");
            row[18] = "20"; row[19] = "21"; row[23] = "unmapped-column24";
            row[24] = "50"; row[25] = "100";
            row[value.Column - 1] = value.Raw;
            return row;
        }).ToArray();
        var dataset = Dataset(rows);
        var path = Path.Combine(directory, "extended-combat-inputs.db");
        ClientResourceImporter.Publish(path, dataset);
        var before = ClientDatasetLoader.Hash(File.ReadAllBytes(path));
        var map = new ClientSceneCatalog(path, dataset.GameSha256, dataset.PackageIndexSha256).GetMap(543210)!;
        for (var index = 0; index < cases.Count; index++)
        {
            var value = cases[index];
            var placements = map.Biology.Where(row => row.BiologyClientId == 13000 + index).ToArray();
            foreach (var placement in placements)
            {
                var definition = placement.Definition;
                var combat = definition.CandidateCombat;
                var issues = map.Issues.Where(issue => issue.ClientKey == placement.ClientKey
                    && issue.Kind == SceneLoadIssueKind.InvalidTemplateCombatInputs).ToArray();
                Require(definition.TemplateMaxHp == 140 && definition.TemplateLevel == 3
                    && definition.CandidateAiMovement is { WalkSpeed: 2, RunSpeed: 8 }
                    && definition.RawFields[value.Column - 1] == value.Raw
                    && definition.RawFields[23] == "unmapped-column24",
                    "Extended combat rejection changed independent spawning inputs or unknown column24.");
                if (!value.Valid)
                {
                    Require(combat is null && issues.Length == 1
                        && issues[0].Detail.Contains($"column {value.Column} ('{value.Raw}')", StringComparison.Ordinal)
                        && issues[0].Detail.Contains($"source row {index}", StringComparison.Ordinal),
                        "Extended invalid source was truncated or lost isolated provenance diagnostics.");
                    continue;
                }
                Require(combat is not null && issues.Length == 0,
                    "A valid extended source value or unknown column24 suppressed the combat profile.");
                var expected = value.Raw.Length == 0 ? 0 : uint.Parse(value.Raw, CultureInfo.InvariantCulture);
                Require(combat!.CriticalRaw == (value.Column == 19 ? expected : 20)
                    && combat.RecoverRaw == (value.Column == 20 ? expected : 21)
                    && combat.CriticalDamageRaw == (value.Column == 25 ? expected : 50)
                    && combat.HitRaw == (value.Column == 26 ? expected : 100)
                    && combat.CriticalWasEmpty == (value.Column == 19 && value.Raw.Length == 0)
                    && combat.RecoverWasEmpty == (value.Column == 20 && value.Raw.Length == 0)
                    && combat.CriticalDamageWasEmpty == (value.Column == 25 && value.Raw.Length == 0)
                    && combat.HitWasEmpty == (value.Column == 26 && value.Raw.Length == 0)
                    && combat.AttackIntervalRaw == 35 && combat.AttackBaseRaw == 11 && combat.DefenceBaseRaw == 146
                    && combat.BiologyClientId == placement.BiologyClientId && combat.ClientKey == rows[index][0]
                    && combat.SourceRow == index && combat.RawFields.SequenceEqual(definition.RawFields),
                    "Extended source ordinals, widths, empty flags, identity or existing inputs changed.");
            }
        }
        Require(map.Biology.Count == rows.Length + 1
            && map.Issues.Count(issue => issue.Kind == SceneLoadIssueKind.InvalidTemplateCombatInputs)
                == cases.Count(value => !value.Valid) + 1,
            "Extended invalid inputs suppressed placements or failed repeated-template issue isolation.");
        Require(before == ClientDatasetLoader.Hash(File.ReadAllBytes(path)),
            "Extended source lookups mutated the readonly reference database.");
    }

    private static void VerifyWaveInputAndIsolation(string directory)
    {
        var values = new[] { "", "0", "10", "4294967295", "4294967296", "-1", "1.5", "+1", " 10 ", "bad" };
        var rows = values.Select((value, index) =>
        {
            var fields = Biology((9500 + index).ToString(CultureInfo.InvariantCulture), "35", "11", "146");
            fields[13] = value;
            return fields;
        }).ToArray();
        var dataset = Dataset(rows);
        var path = Path.Combine(directory, "wave-inputs.db");
        ClientResourceImporter.Publish(path, dataset);
        var before = ClientDatasetLoader.Hash(File.ReadAllBytes(path));
        var map = new ClientSceneCatalog(path, dataset.GameSha256, dataset.PackageIndexSha256).GetMap(543210)!;
        for (var index = 0; index < rows.Length; index++)
        {
            foreach (var placement in map.Biology.Where(row => row.BiologyClientId == 9500 + index))
            {
                Require(placement.Definition is { TemplateMaxHp: 140, TemplateLevel: 3, CandidateAiMovement.WalkSpeed: 2 },
                    "Wave parsing changed independent HP, level or movement.");
                var issue = map.Issues.Where(row => row.ClientKey == placement.ClientKey
                    && row.Kind == SceneLoadIssueKind.InvalidTemplateCombatInputs).ToArray();
                if (index < 4)
                {
                    Require(placement.Definition.CandidateCombat is { } combat && issue.Length == 0
                        && combat.WaveRaw == (values[index].Length == 0 ? 0 : uint.Parse(values[index], CultureInfo.InvariantCulture))
                        && combat.WaveWasEmpty == (values[index].Length == 0) && combat.RawFields[13] == values[index],
                        "Wave width, empty/explicit zero distinction or original source field changed.");
                }
                else Require(placement.Definition.CandidateCombat is null && issue.Length == 1
                    && issue[0].Detail.Contains("column 14", StringComparison.Ordinal),
                    "Invalid wave was replaced with zero or failed to isolate its source placement.");
            }
        }
        Require(before == ClientDatasetLoader.Hash(File.ReadAllBytes(path)), "Wave lookup mutated its readonly source.");
    }

    private static string[] Biology(string key, string interval, string attack, string defence)
    {
        var fields = Fields(71, key);
        fields[1] = "M025020"; fields[5] = "Synthetic"; fields[6] = "1"; fields[8] = "3";
        fields[10] = "5"; fields[11] = "0"; fields[14] = "3";
        fields[16] = interval; fields[17] = attack; fields[18] = "999997"; fields[19] = "999998";
        fields[20] = "140"; fields[21] = defence; fields[22] = "999999"; fields[27] = "7";
        return fields;
    }

    private static ClientResourceDataset Dataset(IReadOnlyList<string[]> rows)
    {
        var node = Fields(89, "543210"); node[11] = "S002";
        var ai = Fields(48, "7");
        ai[1] = "80"; ai[2] = "8"; ai[3] = "2"; ai[4] = "0"; ai[5] = "12";
        ai[6] = "8"; ai[8] = "0"; ai[9] = "0";
        var scene = "[globe_data],\r\nS002.fsm,896,896,V8,S002.smp,\r\n[biology],\r\n"
            + string.Join("\r\n", rows.Select((row, index) => SpawnRow(index + 3001, row[0])))
            + "\r\n" + SpawnRow(4000, rows[4][0]) + "\r\n[mob_patrol_mode],\r\n1,0,0,\r\n";
        return new("synthetic-biology-combat", new string('a', 64), new string('b', 64), "{}",
            [Source("C_Biology.ini", "V.11|71|\r\n" + string.Join('|', rows.SelectMany(row => row)) + "|", 1),
                Source("T_Biology_cn.ini", "V.1|2|1|6|9007|Synthetic|", 2),
                Source("C_Node.ini", "V.1|89|\r\n" + string.Join('|', node) + "|", 3),
                Source("S002.ini", scene, 4, "scene"),
                Source("C_Ai.ini", "V.3|48|\r\n" + string.Join('|', ai) + "|", 5),
                Source("BoundInfo.ini", "m025020,model.nif,-1,2,3,4,5,1,7\r\n", 6, "config")],
            [new(543210, "S002")]);
    }

    private static string[] Fields(int count, string key)
    {
        var result = Enumerable.Repeat("", count).ToArray(); result[0] = key; return result;
    }

    private static string SpawnRow(int key, string biologyKey) =>
        $"{key},{biologyKey},1,0,1,100,100,0,0,1,0,0,0,1,1,,1,,1,0,";

    private static ClientResourceSource Source(string name, string text, int resource, string kind = "data")
    {
        var payload = Encoding.UTF8.GetBytes(text);
        return new(name, kind, "data/db/" + name, resource.ToString("x16", CultureInfo.InvariantCulture),
            ClientDatasetLoader.Hash(payload), "utf-8-sig", kind == "scene" ? "S002" : null,
            payload, ClientResourceDatasetLoader.Parse(name, kind, payload,
                "utf-8-sig", name.StartsWith("T_", StringComparison.Ordinal)));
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
