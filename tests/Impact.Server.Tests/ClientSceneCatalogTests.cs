using System.Text;
using Impact.Server.Domain;
using Impact.Server.Persistence.ClientData;

internal static class ClientSceneCatalogTests
{
    public static Task Run()
    {
        var directory = Path.Combine("work", "tmp", "tests", "scene-catalog-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, "reference.db");
        var item = Fields(69, "10067");
        item[7] = "合成物品";
        var biology = Fields(71, "0009007");
        biology[5] = "原始生物名";
        biology[6] = "1";
        biology[8] = "3";
        biology[20] = "140";
        biology[27] = "0007";
        var node = Fields(89, "543210");
        node[1] = "合成地圖";
        node[11] = "S002";
        var patrol = Enumerable.Range(0, 300).Select(index => "opaque-" + index).ToArray();
        patrol[0] = "0007";
        patrol[1] = "1.25";
        patrol[2] = "-2.5";
        patrol[257] = "";
        var source = "[biology],\r\n" +
            "3001,9007,7,unknown4,unknown5,1.25,-2.5,\r\n" +
            "3002,9007,-1,unknown4,unknown5,3,4,\r\n" +
            "3003,9008,7,unknown4,unknown5,5,6,\r\n" +
            "3004,9007,7,unknown4,unknown5,NaN,6,\r\n" +
            "3005,0,-1,unknown4,unknown5,5,6,\r\n" +
            "[mob_patrol_mode],\r\n" + string.Join(',', patrol) + ",\r\n";
        var sources = new[]
        {
            Source("C_Item.ini", Pipe(item), 1),
            Source("T_Item_cn.ini", "V.1|3|1|8|9|10067|合成物品|描述|", 2),
            Source("C_Biology.ini", Pipe(biology), 3),
            Source("T_Biology_cn.ini", "V.1|2|1|6|9007|中文生物|9008|只有文本沒有定義|", 4),
            Source("C_Node.ini", Pipe(node), 5),
            Source("S002.ini", source, 6, "scene")
        };
        var dataset = new ClientResourceDataset("synthetic-scene", new string('a', 64), new string('b', 64),
            "{}", sources, [new ClientMapSceneLink(543210, "S002")]);
        ClientResourceImporter.Publish(path, dataset);
        var before = ClientDatasetLoader.Hash(File.ReadAllBytes(path));
        var catalog = new ClientSceneCatalog(path, dataset.GameSha256, dataset.PackageIndexSha256);
        var map = catalog.GetMap(543210) ?? throw new InvalidOperationException("Known map is missing.");
        Require(map.MapClientId == 543210 && map.SceneKey == "S002" && map.Name == "合成地圖",
            "Map lookup used the database row identity instead of the client ID.");
        Require(catalog.GetMap(1) is null && catalog.GetMap(987654) is null,
            "An internal or unknown map ID was exposed as a client map.");
        Require(map.Biology.Count == 2, "Missing definitions or invalid positions produced usable placements.");
        var placement = map.Biology.Single(row => row.ClientId == 3001);
        Require(placement.ClientKey == "3001" && placement.BiologyClientId == 9007 &&
            placement.X == 1.25f && placement.Y == -2.5f && placement.Definition.ClientId == 9007 &&
            placement.Definition.NameCn == "中文生物" && placement.Definition.CategoryRaw == "1",
            "Confirmed client IDs, XY, translation or unclassified category changed.");
        Require(placement.Definition.TemplateMaxHp == 140 && placement.Definition.RawFields[20] == "140",
            "The typed template HP did not retain its original column 21 source.");
        Require(placement.Definition.TemplateLevel == 3 && placement.Definition.RawFields[8] == "3",
            "The typed ordinary template level did not use original column 9 and numeric client identity.");
        Require(placement.Definition.TemplateAiClientId == 7 && placement.Definition.CandidateAiMovement is null
            && map.Issues.Count(issue => issue.Kind == SceneLoadIssueKind.MissingAiMovementSource) == 2,
            "A missing C_Ai fixture did not preserve its original AI key and explicit policy fallback diagnostics.");
        Require(placement.Definition.RawFields[0] == "0009007" && placement.RawFields[3] == "unknown4" &&
            placement.RawFields[4] == "unknown5", "Original keys or unknown fields were normalized or discarded.");
        var longPatrol = placement.Patrol ?? throw new InvalidOperationException("Numeric patrol association is missing.");
        Require(longPatrol.ClientKey == "0007" && longPatrol.ClientId == 7 && longPatrol.RawFields.Count == 300 &&
            longPatrol.RawFields[257] == "" && longPatrol.RawFields[299] == "opaque-299" &&
            longPatrol.RawText!.EndsWith(",", StringComparison.Ordinal),
            "Long patrol fields, empty values or exact source text were lost.");
        Require(map.Biology.Single(row => row.ClientId == 3002).Patrol is null &&
            map.Issues.Any(issue => issue.Kind == SceneLoadIssueKind.MissingPatrol && issue.ClientKey == "3002"),
            "The -1 patrol reference was fabricated or discarded with its valid fixed placement.");
        Require(map.Issues.Count(issue => issue.Kind == SceneLoadIssueKind.MissingBiologyDefinition) == 1 &&
            map.Issues.Any(issue => issue.BiologyClientId == 9008) &&
            map.Issues.Count(issue => issue.Kind == SceneLoadIssueKind.InvalidPosition) == 1 &&
            map.Issues.Count(issue => issue.Kind == SceneLoadIssueKind.InvalidBiologyId) == 1,
            "Skipped placements were not explained, or a text-only biology became a definition.");
        Expect<InvalidDataException>(() => new ClientSceneCatalog(path, new string('c', 64), dataset.PackageIndexSha256).GetMap(543210));
        Expect<InvalidDataException>(() => new ClientSceneCatalog(path, dataset.GameSha256, new string('c', 64)).GetMap(543210));
        Require(before == ClientDatasetLoader.Hash(File.ReadAllBytes(path)), "Read-only scene queries changed the reference database.");
        VerifyTemplateHpBoundaries(directory);
        VerifyTemplateLevelBoundaries(directory);
        VerifyAiMovementBoundaries(directory);
        VerifyUnsupportedAiMovementLayouts(directory);
        VerifyPositionAndKindScopedGeometry(directory);
        VerifyGatewayEventSlots();
        ScenePlacementPolicyTests.Run();
        return Task.CompletedTask;
    }

    private static void VerifyPositionAndKindScopedGeometry(string directory)
    {
        var node = Fields(89, "2"); node[11] = "S002";
        const string scene = "[position],\r\n1,10,20,3,2,2,0,51,label,\r\n02,30,40,0,0,0,0,52,a,\r\n2,31,41,0,0,0,0,52,b,\r\n"
            + "[event_area],\r\n1,10,20,0,5,5,GATEWAY,0,g,\r\n1,40,50,0,5,5,NORMAL,0,n,\r\n"
            + "[gateway_area],\r\n1,0001,99,0,0,0,-1,99,label,1,0,0,0,\r\n[normal_area],\r\n1,7,1,\r\n";
        var dataset = new ClientResourceDataset("synthetic-geometry", new string('a', 64), new string('b', 64), "{}",
            [Source("C_Node.ini", Pipe(node), 1), Source("S002.ini", scene, 2, "scene")], [new(2, "S002")]);
        var path = Path.Combine(directory, "position-geometry.db"); ClientResourceImporter.Publish(path, dataset);
        var resources = new ClientResourceCatalog(path, dataset.GameSha256, dataset.PackageIndexSha256);
        var points = new ClientScenePositionCatalog(resources).Get("S002");
        Require(points.Positions is [{ Id: 1, Height: 3, KindCode: 51 }]
            && points.ForKind(51).Count == 1 && points.ForKind(52).Count == 0 && points.Diagnostics.Count == 1,
            "Position kind/text ordinals shifted or numeric-equivalent duplicate IDs were admitted.");
        var entry = new ClientSceneEntryCatalog(resources).Resolve(2, "S002");
        Require(entry.NodeId == 1 && entry.PositionKindCode == 51, "Entry bypassed the shared typed position catalog.");
        var gates = new ClientSceneGatewayCatalog(resources).Get(2);
        Require(gates.Diagnostics.Count == 0 && gates.Gateways.Single().Center == new ScenePoint(10, 20)
            && new ClientSceneTransportCatalog(resources).Get(2, 7).Destination!.Position == new ScenePoint(40, 50),
            "A NORMAL/GATEWAY ID collision or zero-padded reference crossed its native kind-specific map.");
    }

    private static void VerifyGatewayEventSlots()
    {
        foreach (var count in new[] { 6, 9, 13 })
        {
            var fields = Fields(count, "1"); fields[2] = "00042";
            if (count > 6) { fields[3] = "2"; fields[4] = "43"; fields[5] = "0"; }
            Require(ClientSceneGatewayEventSlots.TryRead(fields, out var slots)
                && slots[0] == new SceneGatewayEventSlot(0, count == 6 ? 0u : 2u, 42)
                && (count == 6 || slots[1] == new SceneGatewayEventSlot(1, 0, 43)),
                "Gateway event ID/kind ordinals shifted across source layouts.");
            if (count == 6) continue;
            fields[2] = "2147483648";
            Require(ClientSceneGatewayEventSlots.TryRead(fields, out slots)
                && slots is [{ SourceSlot: 1, Kind: 0, EventId: 43 }],
                "A native signed-nonpositive event ID was retained in the typed list.");
        }
        Require(!ClientSceneGatewayEventSlots.TryRead(Fields(8, "1"), out _),
            "Unknown gateway layout was interpreted as a typed event list.");
    }

    private static void VerifyTemplateHpBoundaries(string directory)
    {
        string[] rawHp = ["", "0", "-1", "1.5", "4294967296", "4799233439", "+1", " 140 ", "140", "4294967295"];
        var definitions = rawHp.Select((value, index) =>
        {
            var fields = Fields(71, (9000 + index).ToString());
            fields[1] = "M025020"; fields[8] = "1"; fields[10] = "5"; fields[20] = value;
            return fields;
        }).ToArray();
        var node = Fields(89, "2"); node[11] = "S002";
        var source = "[globe_data],\r\nS002.fsm,896,896,V8,S002.smp,\r\n[biology],\r\n"
            + string.Join("\r\n", definitions.Select((fields, index) => SpawnRow(index + 1, fields[0])))
            + "\r\n[mob_patrol_mode],\r\n1,0,0,\r\n";
        var dataset = new ClientResourceDataset("synthetic-template-hp", new string('a', 64), new string('b', 64),
            "{}", [Source("C_Biology.ini", "V.1|71|\r\n" + string.Join('|', definitions.SelectMany(fields => fields)) + "|", 1),
                Source("T_Biology_cn.ini", "V.1|2|1|6|9000|Synthetic|", 2),
                Source("C_Node.ini", Pipe(node), 3),
                Source("S002.ini", source, 4, "scene")],
            [new ClientMapSceneLink(2, "S002")]);
        var path = Path.Combine(directory, "hp-boundaries.db");
        ClientResourceImporter.Publish(path, dataset);
        var before = ClientDatasetLoader.Hash(File.ReadAllBytes(path));
        var map = new ClientSceneCatalog(path, dataset.GameSha256, dataset.PackageIndexSha256).GetMap(2)
            ?? throw new InvalidOperationException("HP fixture map is missing.");
        Require(map.Biology.Count == rawHp.Length && map.Issues.Count(issue => issue.Kind == SceneLoadIssueKind.InvalidTemplateMaxHp) == 8,
            "Invalid HP removed a valid placement or lost per-placement fallback diagnostics.");
        foreach (var placement in map.Biology)
        {
            var index = checked((int)placement.BiologyClientId - 9000);
            uint? expected = index switch { 8 => 140u, 9 => uint.MaxValue, _ => null };
            Require(placement.Definition.TemplateMaxHp == expected && placement.Definition.RawFields[20] == rawHp[index],
                "Template HP parsing normalized an invalid value, accepted signed/decimal syntax or lost the raw source.");
        }
        var scene = Impact.Server.Hosting.ZoneSceneRuntime.CreateSharedScene(map);
        Require(scene.World.TemplateHpFallbackPlacementCount == 8,
            "The compiled scene did not report all HP fallbacks.");
        foreach (var actor in scene.World.Snapshot().Actors)
        {
            var expected = actor.BiologyId switch { 9008 => 140u, 9009 => uint.MaxValue, _ => 1u };
            Require(actor.IsAlive && actor.Level == 1 && actor.CurrentHp == expected && actor.MaxHp == expected,
                "An invalid template created zero HP, invented a level or overwrote a valid template.");
        }
        Require(before == ClientDatasetLoader.Hash(File.ReadAllBytes(path)), "HP parsing or compilation changed archived source data.");
    }

    private static void VerifyTemplateLevelBoundaries(string directory)
    {
        string[] rawLevel = ["", "0", "-1", "1.5", "256", "99999", "+3", " 3 ", "3", "255"];
        var definitions = rawLevel.Select((value, index) =>
        {
            var fields = Fields(71, (9000 + index).ToString());
            fields[1] = "M025020"; fields[8] = value; fields[10] = "5"; fields[20] = "140";
            return fields;
        }).ToList();
        foreach (var key in new[] { "63499", "63500" })
        {
            var fields = Fields(71, key);
            fields[1] = "M025020"; fields[8] = "20"; fields[10] = "5"; fields[20] = "1000000";
            definitions.Add(fields);
        }
        var node = Fields(89, "2"); node[11] = "S002";
        var source = "[globe_data],\r\nS002.fsm,896,896,V8,S002.smp,\r\n[biology],\r\n"
            + string.Join("\r\n", definitions.Select((fields, index) => SpawnRow(index + 1, fields[0])))
            + "\r\n[mob_patrol_mode],\r\n1,0,0,\r\n";
        var dataset = new ClientResourceDataset("synthetic-template-level", new string('a', 64), new string('b', 64),
            "{}", [Source("C_Biology.ini", "V.1|71|\r\n" + string.Join('|', definitions.SelectMany(fields => fields)) + "|", 1),
                Source("T_Biology_cn.ini", "V.1|2|1|6|9000|Synthetic|", 2),
                Source("C_Node.ini", Pipe(node), 3),
                Source("S002.ini", source, 4, "scene")],
            [new ClientMapSceneLink(2, "S002")]);
        var path = Path.Combine(directory, "level-boundaries.db");
        ClientResourceImporter.Publish(path, dataset);
        var before = ClientDatasetLoader.Hash(File.ReadAllBytes(path));
        var map = new ClientSceneCatalog(path, dataset.GameSha256, dataset.PackageIndexSha256).GetMap(2)
            ?? throw new InvalidOperationException("Level fixture map is missing.");
        Require(map.Biology.Count == 12
            && map.Issues.Count(issue => issue.Kind == SceneLoadIssueKind.InvalidTemplateLevel) == 8
            && map.Issues.Count(issue => issue.Kind == SceneLoadIssueKind.UnsupportedSpecialTemplateLevel) == 2
            && map.Issues.All(issue => issue.Kind != SceneLoadIssueKind.InvalidTemplateMaxHp),
            "Level rejection lost placement diagnostics, changed valid HP or misclassified special templates.");
        foreach (var placement in map.Biology)
        {
            var original = definitions.Single(fields => uint.Parse(fields[0]) == placement.BiologyClientId);
            byte? expected = placement.BiologyClientId switch { 9008 => 3, 9009 => 255, _ => null };
            Require(placement.Definition.TemplateLevel == expected && placement.Definition.RawFields[8] == original[8],
                "Level parsing accepted signed/overflow/decimal text, lost raw data or initialized a special template.");
        }
        var scene = Impact.Server.Hosting.ZoneSceneRuntime.CreateSharedScene(map);
        Require(scene.World.TemplateLevelFallbackPlacementCount == 10 && scene.World.TemplateHpFallbackPlacementCount == 0,
            "The compiled scene lost level fallback counts or changed valid HP.");
        foreach (var actor in scene.World.Snapshot().Actors)
        {
            var expectedLevel = actor.BiologyId switch { 9008 => 3, 9009 => 255, _ => 1 };
            var expectedHp = actor.BiologyId is 63499 or 63500 ? 1000000u : 140u;
            Require(actor.Level == expectedLevel && actor.CurrentHp == expectedHp && actor.MaxHp == expectedHp && actor.IsAlive,
                "Invalid levels produced zero/special-template levels or changed the independent HP baseline.");
        }
        Require(before == ClientDatasetLoader.Hash(File.ReadAllBytes(path)), "Level parsing or scene compilation changed canonical source data.");
    }

    private static string[] Fields(int count, string key)
    {
        var fields = Enumerable.Repeat("", count).ToArray();
        fields[0] = key;
        return fields;
    }

    private static void VerifyAiMovementBoundaries(string directory)
    {
        var valid = Fields(48, "0007"); valid[3] = "2.5"; valid[6] = "8";
        valid[1] = "80"; valid[4] = "0"; valid[8] = "0"; valid[9] = "0";
        var duplicateA = Fields(48, "8"); duplicateA[3] = "2"; duplicateA[6] = "8";
        var duplicateB = Fields(48, "0008"); duplicateB[3] = "3"; duplicateB[6] = "9";
        var aiRows = new List<string[]> { valid, duplicateA, duplicateB };
        var cases = new List<(string AiReference, SceneLoadIssueKind? Issue)>
        {
            ("0007", null), ("8", SceneLoadIssueKind.AmbiguousAiMovementDefinition),
            ("999", SceneLoadIssueKind.MissingAiMovementDefinition),
            ("", SceneLoadIssueKind.InvalidTemplateAiClientId), ("0", SceneLoadIssueKind.InvalidTemplateAiClientId),
            ("-1", SceneLoadIssueKind.InvalidTemplateAiClientId), ("4294967296", SceneLoadIssueKind.InvalidTemplateAiClientId)
        };
        (string Walk, string Run)[] invalidSpeeds = [("", "8"),
            ("0", "8"),
            ("-2", "8"),
            ("NaN", "8"),
            ("Infinity", "8"),
            ("1e50", "8"),
            ("2", ""),
            ("2", "0"),
            ("2", "-8"),
            ("2", "NaN"),
            ("2", "Infinity"),
            ("2", "1e50"),
            ("3.4028235E38", "8"),
            ("2", "3.4028235E38")];
        foreach (var (walk, run) in invalidSpeeds)
        {
            var key = (100 + aiRows.Count).ToString();
            var fields = Fields(48, key); fields[3] = walk; fields[6] = run;
            aiRows.Add(fields); cases.Add((key, SceneLoadIssueKind.InvalidAiMovementSpeed));
        }
        var definitions = cases.Select((value, index) =>
        {
            var fields = Fields(71, (9000 + index).ToString());
            fields[1] = "M025020"; fields[8] = "1"; fields[10] = "5"; fields[20] = "140";
            fields[14] = "200"; fields[27] = value.AiReference;
            return fields;
        }).ToArray();
        var node = Fields(89, "2"); node[11] = "S002";
        var scene = "[globe_data],\r\nS002.fsm,896,896,V8,S002.smp,\r\n[biology],\r\n"
            + string.Join("\r\n", definitions.Select((fields, index) => SpawnRow(index + 1, fields[0])))
            + "\r\n[mob_patrol_mode],\r\n1,0,0,\r\n";
        var aiSource = Source("C_Ai.ini", "V.3|48|\r\n" + string.Join('|', aiRows.SelectMany(fields => fields)) + "|", 5);
        var dataset = new ClientResourceDataset("synthetic-ai-movement", new string('a', 64), new string('b', 64),
            "{}", [Source("C_Biology.ini", "V.1|71|\r\n" + string.Join('|', definitions.SelectMany(fields => fields)) + "|", 1),
                Source("T_Biology_cn.ini", "V.1|2|1|6|9000|Synthetic|", 2),
                Source("C_Node.ini", Pipe(node), 3),
                Source("S002.ini", scene, 4, "scene"),
                aiSource,
                Source("BoundInfo.ini", "m025020,model.nif,-1,2,3,4,5,1,7\r\n", 6, "config")],
            [new ClientMapSceneLink(2, "S002")]);
        var path = Path.Combine(directory, "ai-movement-boundaries.db");
        ClientResourceImporter.Publish(path, dataset);
        var before = ClientDatasetLoader.Hash(File.ReadAllBytes(path));
        var map = new ClientSceneCatalog(path, dataset.GameSha256, dataset.PackageIndexSha256).GetMap(2)
            ?? throw new InvalidOperationException("AI movement fixture map is missing.");
        Require(map.Biology.Count == cases.Count, "Missing or invalid AI data discarded otherwise valid placements.");
        for (var i = 0; i < cases.Count; i++)
        {
            var placement = map.Biology.Single(row => row.BiologyClientId == 9000 + i);
            var issues = map.Issues.Where(issue => issue.ClientKey == placement.ClientKey).ToArray();
            if (cases[i].Issue is { } expected)
            {
                Require(placement.Definition.CandidateAiMovement is null && issues.Any(issue => issue.Kind == expected),
                    "An invalid/ambiguous AI key or speed invented movement parameters or lost its per-placement issue.");
                if (expected == SceneLoadIssueKind.InvalidAiMovementSpeed)
                    Require(issues.Any(issue => issue.Detail.Contains("column 4", StringComparison.Ordinal)
                        && issue.Detail.Contains("column 7", StringComparison.Ordinal)),
                        "Candidate speed rejection lost its source-column provenance.");
            }
            else
            {
                var movement = placement.Definition.CandidateAiMovement
                    ?? throw new InvalidOperationException("A valid original AI key has no candidate movement definition.");
                Require(placement.Definition.TemplateAiClientId == 7 && movement.AiClientId == 7
                    && movement.ClientKey == "0007" && movement.WalkSpeed == 2.5f && movement.RunSpeed == 8
                    && movement.RawFields.Count == 48 && movement.RawFields[3] == "2.5" && movement.RawFields[6] == "8"
                    && movement.SourceTable == "C_Ai.ini" && movement.SourceVersion == "V.3"
                    && movement.SourceSha256 == aiSource.Sha256
                    && movement.Interpretation.Contains("candidate", StringComparison.Ordinal),
                    "Candidate movement used row IDs, Biology column 15 or lost the current source and V15 candidate boundary.");
                Require(issues is [{ Kind: SceneLoadIssueKind.UnavailableMotionDefinition }]
                    && placement.Definition.MotionModel is null && placement.Definition.CandidateCombat is not null,
                    "Valid AI data created movement fallbacks, or missing independent model-motion data erased combat inputs.");
            }
        }
        Require(before == ClientDatasetLoader.Hash(File.ReadAllBytes(path)), "AI movement queries changed the canonical reference.");
    }

    private static void VerifyUnsupportedAiMovementLayouts(string directory)
    {
        foreach (var (version, count) in new[] { ("V.3", 47), ("V.4", 48) })
        {
            var biology = Fields(71, "9007");
            biology[1] = "M025020"; biology[8] = "1"; biology[10] = "5"; biology[20] = "140"; biology[27] = "7";
            var ai = Fields(count, "7"); ai[3] = "2"; ai[6] = "8";
            var node = Fields(89, "2"); node[11] = "S002";
            var scene = "[globe_data],\r\nS002.fsm,896,896,V8,S002.smp,\r\n[biology],\r\n"
                + SpawnRow(1, "9007") + "\r\n[mob_patrol_mode],\r\n1,0,0,\r\n";
            var dataset = new ClientResourceDataset("unsupported-ai-layout", new string('a', 64), new string('b', 64),
                "{}", [Source("C_Biology.ini", Pipe(biology), 1),
                    Source("T_Biology_cn.ini", "V.1|2|1|6|9007|Synthetic|", 2),
                    Source("C_Node.ini", Pipe(node), 3),
                    Source("S002.ini", scene, 4, "scene"),
                    Source("C_Ai.ini", version + "|" + count + "|\r\n" + string.Join('|', ai) + "|", 5)],
                [new ClientMapSceneLink(2, "S002")]);
            var path = Path.Combine(directory, $"unsupported-ai-{version}-{count}.db");
            ClientResourceImporter.Publish(path, dataset);
            var before = ClientDatasetLoader.Hash(File.ReadAllBytes(path));
            var map = new ClientSceneCatalog(path, dataset.GameSha256, dataset.PackageIndexSha256).GetMap(2)!;
            Require(map.Biology.Count == 1 && map.Biology[0].Definition.TemplateAiClientId == 7
                && map.Biology[0].Definition.CandidateAiMovement is null
                && map.Issues.Any(issue => issue.Kind == SceneLoadIssueKind.UnsupportedAiMovementLayout),
                "An unsupported AI version/width was silently interpreted or blocked the fixed placement.");
            Require(before == ClientDatasetLoader.Hash(File.ReadAllBytes(path)), "Unsupported-layout rejection changed source data.");
        }
    }

    private static string Pipe(string[] fields) => "V.1|" + fields.Length + "|\r\n" + string.Join('|', fields) + "|";

    private static string SpawnRow(int placementId, string biologyId)
    {
        var fields = Enumerable.Repeat("0", 30).ToArray();
        fields[0] = placementId.ToString(); fields[1] = biologyId; fields[2] = "1";
        fields[3] = "1"; fields[5] = "1"; fields[6] = "1"; fields[13] = "1";
        fields[14] = "M001"; fields[15] = ""; fields[27] = "";
        return string.Join(',', fields) + ",";
    }

    private static ClientResourceSource Source(string name, string text, int hash, string kind = "data")
    {
        var payload = Encoding.UTF8.GetBytes(text);
        return new ClientResourceSource(name, kind, (kind == "scene" ? "data/scene/" : "data/db/") + name,
            hash.ToString("x16"), ClientDatasetLoader.Hash(payload), "utf-8-sig",
            kind == "scene" ? Path.GetFileNameWithoutExtension(name) : null, payload,
            ClientResourceDatasetLoader.Parse(name, kind, payload, translation: name.StartsWith("T_", StringComparison.Ordinal)));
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
