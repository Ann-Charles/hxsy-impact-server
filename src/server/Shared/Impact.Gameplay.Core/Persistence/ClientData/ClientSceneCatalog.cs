using System.Globalization;
using Impact.Server.Domain;
#if HXSY_SQLITE_COMPATIBILITY
using Microsoft.Data.Sqlite;
#endif

namespace Impact.Server.Persistence.ClientData;

public sealed partial class ClientSceneCatalog
{
    private readonly string databasePath, expectedGameSha256, expectedPackageIndexSha256;
    private readonly ClientDefinitionCache<uint, SceneMapData?> mapDefinitions = new();
    private ClientMapPlayerEffectCatalog? playerMapEffects;
    public ClientSceneCatalog(string databasePath, string expectedGameSha256, string expectedPackageIndexSha256)
        : this(new ClientResourceCatalog(databasePath, expectedGameSha256, expectedPackageIndexSha256))
    {
    }

    public ClientSceneCatalog(ClientResourceCatalog resources)
    {
        databasePath = resources.DatabasePath;
        expectedGameSha256 = resources.GameSha256;
        expectedPackageIndexSha256 = resources.PackageIndexSha256;
        standaloneResources = new(() => resources);
        sharedBiologySources = new(() => new(standaloneResources.Value, expectedGameSha256, expectedPackageIndexSha256));
        sharedCollisions = new(() => new(standaloneResources.Value));
    }
    public IReadOnlyList<SceneMapReference> GetMapReferences()
    {
        if (standaloneResources.Value.Files is { } files)
        {
            var data = new ClientDataCatalog(standaloneResources.Value);
            return files.MapIds.Where(id => id is > 0 and <= ushort.MaxValue).Order()
                .Select(id =>
                {
                    var map = ReadFileMap(data, files, id) ?? throw new InvalidDataException($"Map {id} has no definition.");
                    return new SceneMapReference(id, map.Name, map.SceneKey);
                }).ToArray();
        }
#if HXSY_SQLITE_COMPATIBILITY
        using var connection = ClientDataImporter.Connect(databasePath, SqliteOpenMode.ReadOnly);
        ClientDataImporter.ValidateIdentity(connection, expectedGameSha256, expectedPackageIndexSha256);
        using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT m.client_id,m.display_name,m.scene_key
            FROM maps m JOIN map_scene_links l ON l.map_row_id=m.id AND l.map_client_id=m.client_id
            JOIN source_tables s ON s.id=l.scene_source_id AND s.scene_key=m.scene_key
            WHERE m.client_id BETWEEN 1 AND 65535 ORDER BY m.client_id;
            """;
        using var reader = command.ExecuteReader();
        var maps = new List<SceneMapReference>();
        while (reader.Read()) maps.Add(new(checked((uint)reader.GetInt64(0)), reader.GetString(1), reader.GetString(2)));
        if (maps.Select(m => m.MapClientId).Distinct().Count() != maps.Count)
            throw new InvalidDataException("Canonical map identities are ambiguous.");
        return maps.AsReadOnly();
#else
        throw new InvalidOperationException("The Data directory is required.");
#endif
    }

    public SceneMapData? GetMap(uint mapClientId) => mapDefinitions.Get(mapClientId, LoadMap);

    private SceneMapData? LoadMap(uint mapClientId)
    {
        var resources = standaloneResources.Value;
        if (resources.Files is { } files)
        {
            var fileMap = ReadFileMap(new ClientDataCatalog(resources), files, mapClientId);
            if (fileMap is null) return null;
            var sceneName = fileMap.Value.SceneKey + ".ini";
            var placements = resources.GetSection(sceneName, "biology");
            var biologyIds = placements.Where(row => row.Fields.Length > ClientSceneCoreFieldEvidence.BiologyTemplateIndex)
                .Select(row => row.Fields[ClientSceneCoreFieldEvidence.BiologyTemplateIndex])
                .Select(value => UInt32(value, out var id) ? (uint?)id : null).OfType<uint>().Distinct().ToArray();
            return BuildMap(mapClientId, fileMap.Value, (source, section, biology) =>
            {
                if (!biology) return ToSceneRows(source == sceneName && section == "biology" ? placements : resources.GetSection(source, section));
                if (resources.GetSourceInfo(source) is null) throw new InvalidDataException($"The required definition source is missing: {source}");
                return ToSceneRows(biologyIds.SelectMany(id => resources.GetByClientId(source, id)).OrderBy(row => row.SourceRow));
            });
        }
#if HXSY_SQLITE_COMPATIBILITY
        using var connection = ClientDataImporter.Connect(databasePath, SqliteOpenMode.ReadOnly);
        ClientDataImporter.ValidateIdentity(connection, expectedGameSha256, expectedPackageIndexSha256);
        using (var version = connection.CreateCommand())
        {
            version.CommandText = "PRAGMA user_version;";
            if (Convert.ToInt32(version.ExecuteScalar()) != ClientResourceSchema.Version)
                throw new InvalidDataException("Scene queries require the complete schema-5 client reference.");
        }
        using var transaction = connection.BeginTransaction(deferred: true);
        var map = ReadMap(connection, transaction, mapClientId);
        if (map is null) return null;
        return BuildMap(mapClientId, map.Value, (source, section, biology) =>
            ReadRows(connection, transaction, source, section, biology ? map.Value.SceneKey : null));
#else
        throw new InvalidOperationException("The Data directory is required.");
#endif
    }

    private static IReadOnlyList<RawSceneRow> ToSceneRows(IEnumerable<ClientResourceRow> rows) =>
        rows.Select(row => new RawSceneRow(row.ClientKey, row.ClientId, row.SourceRow, row.Fields, row.RawText)).ToArray();

    private static (string Name, string SceneKey)? ReadFileMap(ClientDataCatalog data, ClientResourceDirectory files, uint id)
    {
        var definition = data.GetMap(id);
        if (definition is null) return null;
        var scene = files.GetSceneForMap(id);
        if (scene is null || definition.RawFields[11] != scene)
            throw new InvalidDataException("The map does not have its matching Data scene resource.");
        return (definition.NameCn ?? definition.NameBase, scene);
    }

    private SceneMapData BuildMap(uint mapClientId, (string Name, string SceneKey) map,
        Func<string, string, bool, IReadOnlyList<RawSceneRow>> read)
    {
        var placements = read(map.SceneKey + ".ini", "biology", false);
        var globals = read(map.SceneKey + ".ini", "globe_data", false);
        int? sceneVersion = globals.Count == 1 && globals[0].Fields.Length >= 4
            && globals[0].Fields[ClientSceneCoreFieldEvidence.GlobeVersionIndex].StartsWith('V')
            && int.TryParse(globals[0].Fields[ClientSceneCoreFieldEvidence.GlobeVersionIndex].AsSpan(1), NumberStyles.None,
                CultureInfo.InvariantCulture, out var parsedSceneVersion) ? parsedSceneVersion : null;
        var patrolRows = read(map.SceneKey + ".ini", "mob_patrol_mode", false);
        var definitions = read("C_Biology.ini", "", true)
            .Where(row => row.ClientId.HasValue).GroupBy(row => row.ClientId!.Value)
            .ToDictionary(group => group.Key, group => group.ToArray());
        var translations = read("T_Biology_cn.ini", "", true)
            .Where(row => row.ClientId.HasValue).GroupBy(row => row.ClientId!.Value)
            .ToDictionary(group => group.Key,
                group => group.Select(row => row.Fields.Length > 1 ? row.Fields[1] : "")
                    .Distinct(StringComparer.Ordinal).ToArray());
        var issues = new List<SceneLoadIssue>();
        var patrols = patrolRows.Select(row => new ScenePatrolDefinition(row.ClientKey,
            row.ClientId, row.SourceRow, Array.AsReadOnly(row.Fields), row.RawText)).ToArray();
        var patrolLookup = patrols.Where(row => row.ClientId.HasValue).GroupBy(row => row.ClientId!.Value)
            .ToDictionary(group => group.Key, group => group.ToArray());
        var definitionCache = new Dictionary<uint, SceneBiologyDefinition>();
        var resources = standaloneResources.Value;
        var definitionReader = new BiologyDefinitionReader(sharedBiologySources.Value);
        var aiIssues = definitionReader.AiIssues;
        var boundsIssues = definitionReader.BoundsIssues;
        var combatIssues = definitionReader.CombatIssues;
        var motionIssues = definitionReader.MotionIssues;
        var result = new List<SceneBiologyPlacement>();

        foreach (var row in placements)
        {
            // .58 scene reader 0x1411FE550: source columns 2/3 identify the
            // C_Biology definition and patrol record. Columns 6/7 carry XY.
            if (row.Fields.Length < 7 || !UInt32(row.Fields[ClientSceneCoreFieldEvidence.BiologyTemplateIndex], out var biologyId) || biologyId == 0)
            {
                issues.Add(Issue(SceneLoadIssueKind.InvalidBiologyId, row, null,
                    "The placement has no nonzero C_Biology client ID."));
                continue;
            }
            if (!Coordinate(row.Fields[ClientSceneCoreFieldEvidence.PositionXIndex], out var x)
                || !Coordinate(row.Fields[ClientSceneCoreFieldEvidence.PositionYIndex], out var y))
            {
                issues.Add(Issue(SceneLoadIssueKind.InvalidPosition, row, biologyId,
                    "The confirmed XY fields are not finite invariant-culture numbers."));
                continue;
            }
            if (!definitions.TryGetValue(biologyId, out var matchingDefinitions))
            {
                issues.Add(Issue(SceneLoadIssueKind.MissingBiologyDefinition, row, biologyId,
                    "No C_Biology definition exists for this client key."));
                continue;
            }
            if (matchingDefinitions.Length != 1 || matchingDefinitions[0].ClientId != biologyId)
            {
                issues.Add(Issue(SceneLoadIssueKind.AmbiguousBiologyDefinition, row, biologyId,
                    "The C_Biology client key does not identify one numeric definition."));
                continue;
            }
            if (!definitionCache.TryGetValue(biologyId, out var definition))
            {
                string? nameCn = null;
                if (translations.TryGetValue(biologyId, out var names))
                {
                    if (names.Length == 1) nameCn = names[0];
                    else issues.Add(Issue(SceneLoadIssueKind.AmbiguousTranslation, row, biologyId,
                        "Conflicting biology translations were omitted; the original name remains available."));
                }
                definition = definitionReader.Read(matchingDefinitions[0], biologyId, nameCn);
                definitionCache.Add(biologyId, definition);
            }

            if (definition.TemplateMaxHp is null)
                issues.Add(Issue(SceneLoadIssueKind.InvalidTemplateMaxHp, row, biologyId,
                    $"C_Biology column 21 is not a positive uint32 ('{definition.RawFields[20]}'); initial HP uses local fallback 1."));
            if (!SceneBiologyDefinition.SupportsTemplateLevel(biologyId))
                issues.Add(Issue(SceneLoadIssueKind.UnsupportedSpecialTemplateLevel, row, biologyId,
                    $"C_Biology {biologyId} skips ordinary column 9 level initialization in .58; special runtime level is unimplemented and uses local fallback 1."));
            else if (definition.TemplateLevel is null)
                issues.Add(Issue(SceneLoadIssueKind.InvalidTemplateLevel, row, biologyId,
                    $"C_Biology column 9 is not a positive byte ('{definition.RawFields[8]}'); initial level uses local fallback 1."));
            if (definition.TemplateAttackRange is null)
                issues.Add(Issue(SceneLoadIssueKind.InvalidTemplateAttackRange, row, biologyId,
                    $"C_Biology.ini client ID {biologyId}, client key '{definition.RawFields[0]}', source row {matchingDefinitions[0].SourceRow}, column 15 ('{definition.RawFields[14]}') is not a finite nonnegative float; exact empty retains native zero. Candidate attack range was omitted."));
            if (definition.TemplateCategory is null)
                issues.Add(Issue(SceneLoadIssueKind.InvalidTemplateCategory, row, biologyId,
                    $"C_Biology.ini client ID {biologyId}, client key '{definition.RawFields[0]}', source row {matchingDefinitions[0].SourceRow}, column 7 ('{definition.RawFields[6]}') is not a strict int32; exact empty retains native zero. The typed category was omitted."));
            if (definition.TemplateFlags is null)
                issues.Add(Issue(SceneLoadIssueKind.InvalidTemplateFlags, row, biologyId,
                    $"C_Biology.ini client ID {biologyId}, client key '{definition.RawFields[0]}', source row {matchingDefinitions[0].SourceRow}, column 12 ('{definition.RawFields[11]}') is not a strict uint64; exact empty retains native zero. Static template flags were omitted."));
            if (aiIssues.TryGetValue(biologyId, out var aiIssue))
                issues.Add(Issue(aiIssue.IssueKind!.Value, row, biologyId, aiIssue.Detail!));
            if (combatIssues.TryGetValue(biologyId, out var combatIssue))
                issues.Add(Issue(SceneLoadIssueKind.InvalidTemplateCombatInputs, row, biologyId, combatIssue));
            if (boundsIssues.TryGetValue(biologyId, out var boundsIssue))
                issues.Add(Issue(SceneLoadIssueKind.UnavailableModelBoundsDefinition, row, biologyId,
                    $"{boundsIssue.IssueKind}: {boundsIssue.Detail} Ordinary AI geometry remains unavailable; fixed placement and independently valid patrol are retained."));
            if (motionIssues.TryGetValue(biologyId, out var motionIssue))
                issues.Add(Issue(SceneLoadIssueKind.UnavailableMotionDefinition, row, biologyId,
                    $"{motionIssue} Ordinary movement, HP and placement are independent of attack timeline eligibility."));

            var patrolKey = row.Fields[ClientSceneCoreFieldEvidence.PatrolModeIndex];
            ScenePatrolDefinition? patrol = null;
            if (!UInt32(patrolKey, out var patrolId) || !patrolLookup.TryGetValue(patrolId, out var matchingPatrols))
                issues.Add(Issue(SceneLoadIssueKind.MissingPatrol, row, biologyId,
                    "No patrol record exists for the referenced client key; the fixed XY placement is retained."));
            else if (matchingPatrols.Length != 1)
                issues.Add(Issue(SceneLoadIssueKind.AmbiguousPatrol, row, biologyId,
                    "The referenced patrol key is ambiguous; the fixed XY placement is retained."));
            else patrol = matchingPatrols[0];

            result.Add(new SceneBiologyPlacement(row.ClientKey, row.ClientId, row.SourceRow,
                biologyId, patrolKey, x, y, definition, patrol, Array.AsReadOnly(row.Fields), row.RawText,
                SceneSpawnDefinition.FromSource(row.Fields, sceneVersion)));
        }
        var events = read(map.SceneKey + ".ini", "event", false)
            .Select(row => new SceneScriptEventSource(row.ClientKey, Array.AsReadOnly(row.Fields))).ToArray();
        var dialogues = new Dictionary<uint, string>();
        foreach (var id in events.SelectMany(e => e.Fields).SelectMany(f => f.Split(':'))
            .Select(f => f.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            .Where(a => a.Length == 7 && a[0] == "Event_MonsterAction")
            .Select(a => uint.TryParse(a[3], out var id) ? id : 0).Where(id => id > 0).Distinct())
        {
            // Current original keys/layouts; text-column interpretation is a V15 candidate.
            if (ClientSceneDialogue.Read(resources, id) is { } text) dialogues.Add(id, text);
        }
        var generatorEvents = new Lazy<ClientQuestSceneEventCatalog>(() => new(resources));
        var collision = sharedCollisions.Value.Get(map.SceneKey);
        var scriptEffects = new CurrentSkillEffectCatalog(resources);
        return new SceneMapData(mapClientId, map.Name, map.SceneKey,
            result.AsReadOnly(), Array.AsReadOnly(patrols), issues.AsReadOnly())
        {
            PlayerEffects = LazyInitializer.EnsureInitialized(ref playerMapEffects,
                () => new ClientMapPlayerEffectCatalog(resources)).Get(mapClientId),
            Collision = collision.Map,
            CollisionIssue = collision.Reason,
            Events = Array.AsReadOnly(events),
            CandidateDialogueTexts = dialogues,
            GeneratorEvents = id => generatorEvents.Value.GetForMap(mapClientId, id).Graph is { } graph
                ? new(graph.MapId, graph.RootEventId, graph.Events, graph.InitialEventStates) : null,
            GeneratorEventDiagnostic = id => generatorEvents.Value.GetForMap(mapClientId, id).Diagnostic,
            ScriptEffects = new(scriptEffects.GetRuntimeKey(SharedSceneInstance.OrdinarySpellRuntimePolicy), scriptEffects.Programs.Get)
        };
    }

    private static CandidateBiologyCombatDefinition? ReadCandidateCombatInputs(RawSceneRow row,
        uint biologyClientId, ClientResourceSourceInfo? source, out string? issue)
    {
        issue = null;
        if (source is null || source.ColumnCount != 71 || row.Fields.Length != 71)
        {
            issue = $"C_Biology.ini client ID {biologyClientId}, client key '{row.ClientKey}', source row {row.SourceRow}, has no verified 71-column source identity; candidate combat inputs were omitted.";
            return null;
        }
        // Native current integer parsing yields zero for exact empty tokens.
        // Strict complete decimal parsing for nonempty values is a local policy;
        // do not silently accept the native numeric-prefix truncation of decimals.
        var intervalOk = EmptyUInt16(row.Fields[16], out var interval);
        var attackOk = EmptyUInt32(row.Fields[17], out var attack);
        var defenceOk = EmptyUInt32(row.Fields[21], out var defence);
        var criticalOk = EmptyUInt32(row.Fields[18], out var critical);
        var recoverOk = EmptyUInt32(row.Fields[19], out var recover);
        // Current column24 is a separate DWORD. V15's following ushort
        // CriticalDamage/Hit candidates align with current columns25/26.
        var criticalDamageOk = EmptyUInt16(row.Fields[24], out var criticalDamage);
        var hitOk = EmptyUInt16(row.Fields[25], out var hit);
        var waveOk = EmptyUInt32(row.Fields[13], out var wave);
        if (!intervalOk || !attackOk || !defenceOk || !criticalOk || !recoverOk
            || !criticalDamageOk || !hitOk || !waveOk)
        {
            var invalid = new List<string>();
            if (!intervalOk) invalid.Add($"column 17 ('{row.Fields[16]}') is not a strict uint16");
            if (!attackOk) invalid.Add($"column 18 ('{row.Fields[17]}') is not a strict uint32");
            if (!defenceOk) invalid.Add($"column 22 ('{row.Fields[21]}') is not a strict uint32");
            if (!criticalOk) invalid.Add($"column 19 ('{row.Fields[18]}') is not a strict uint32");
            if (!recoverOk) invalid.Add($"column 20 ('{row.Fields[19]}') is not a strict uint32");
            if (!criticalDamageOk) invalid.Add($"column 25 ('{row.Fields[24]}') is not a strict uint16");
            if (!hitOk) invalid.Add($"column 26 ('{row.Fields[25]}') is not a strict uint16");
            if (!waveOk) invalid.Add($"column 14 ('{row.Fields[13]}') is not a strict uint32");
            issue = $"{source.Name} {source.Version}, SHA-256 {source.Sha256}, client ID {biologyClientId}, client key '{row.ClientKey}', source row {row.SourceRow}: {string.Join("; ", invalid)}. Exact empty retains native zero; candidate combat inputs were omitted and fixed placement, HP and movement remain independently available.";
            return null;
        }
        return new(biologyClientId, interval, row.Fields[16].Length == 0,
            attack, row.Fields[17].Length == 0, defence, row.Fields[21].Length == 0,
            row.ClientKey, row.SourceRow, source.Name, source.Version, source.Sha256,
            source.ResourceHash, Array.AsReadOnly(row.Fields),
            critical, row.Fields[18].Length == 0, recover, row.Fields[19].Length == 0,
            criticalDamage, row.Fields[24].Length == 0, hit, row.Fields[25].Length == 0,
            wave, row.Fields[13].Length == 0);
    }

    private static bool EmptyUInt16(string value, out ushort result)
    {
        if (value.Length == 0) { result = 0; return true; }
        return ushort.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out result);
    }

    private static bool EmptyUInt32(string value, out uint result)
    {
        if (value.Length == 0) { result = 0; return true; }
        return UInt32(value, out result);
    }

#if HXSY_SQLITE_COMPATIBILITY
    private static (string Name, string SceneKey)? ReadMap(SqliteConnection connection,
        SqliteTransaction transaction, uint clientId)
    {
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
            SELECT m.display_name,m.scene_key,s.scene_key
            FROM maps m LEFT JOIN map_scene_links l ON l.map_row_id=m.id AND l.map_client_id=m.client_id
            LEFT JOIN source_tables s ON s.id=l.scene_source_id WHERE m.client_id=$id;
            """;
        command.Parameters.AddWithValue("$id", (long)clientId);
        using var reader = command.ExecuteReader();
        if (!reader.Read()) return null;
        if (reader.IsDBNull(2) || reader.GetString(1) != reader.GetString(2))
            throw new InvalidDataException("The map does not have its matching archived scene resource.");
        var map = (Name: reader.GetString(0), SceneKey: reader.GetString(2));
        if (reader.Read()) throw new InvalidDataException("The map client ID is ambiguous.");
        return map;
    }

    private static IReadOnlyList<RawSceneRow> ReadRows(SqliteConnection connection,
        SqliteTransaction transaction, string source, string section, string? referencedByScene = null)
    {
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
            SELECT s.id,l.sql_table,l.column_count FROM source_tables s
            JOIN source_layouts l ON l.source_id=s.id WHERE s.table_name=$source AND l.section_name=$section;
            """;
        command.Parameters.AddWithValue("$source", source);
        command.Parameters.AddWithValue("$section", section);
        long sourceId;
        string table;
        int columnCount;
        using (var reader = command.ExecuteReader())
        {
            if (!reader.Read())
            {
                if (referencedByScene is not null)
                    throw new InvalidDataException($"The required definition source is missing: {source}");
                return [];
            }
            sourceId = reader.GetInt64(0);
            table = reader.GetString(1);
            columnCount = reader.GetInt32(2);
            if (reader.Read()) throw new InvalidDataException("The source section layout is ambiguous.");
        }
        command.CommandText = """
            SELECT source_column,sql_column FROM field_dictionary
            WHERE source_id=$id AND section_name=$section AND sql_table=$table ORDER BY source_column;
            """;
        command.Parameters.Clear();
        command.Parameters.AddWithValue("$id", sourceId);
        command.Parameters.AddWithValue("$section", section);
        command.Parameters.AddWithValue("$table", table);
        var columns = new List<string>();
        using (var reader = command.ExecuteReader())
            while (reader.Read())
            {
                if (reader.GetInt32(0) != columns.Count + 1)
                    throw new InvalidDataException("The source field mapping is not contiguous.");
                columns.Add(ClientResourceSchema.Quote(reader.GetString(1)));
            }
        if (columns.Count != Math.Min(columnCount, ClientResourceSchema.DirectFieldLimit))
            throw new InvalidDataException("The source field mapping has a different column count.");
        var projection = columns.Count == 0 ? "" : "," + string.Join(',', columns);
        command.CommandText = $"SELECT client_key,client_id,source_row,field_count,raw_text{projection} " +
            $"FROM {ClientResourceSchema.Quote(table)} WHERE source_id=$id AND section_name=$section" +
            (referencedByScene is null ? "" : $" AND client_id IN (SELECT CAST({ClientSceneCoreFieldEvidence.BiologyTemplateColumn(connection, transaction)} AS INTEGER) FROM scene_biology WHERE resource_scene_key=$scene AND section_name='biology')") +
            " ORDER BY source_row;";
        if (referencedByScene is not null) command.Parameters.AddWithValue("$scene", referencedByScene);
        var rows = new List<RawSceneRow>();
        using (var reader = command.ExecuteReader())
            while (reader.Read())
            {
                var count = reader.GetInt32(3);
                if (count < 1) throw new InvalidDataException("The source record has no client key field.");
                var fields = new string[count];
                for (var i = 0; i < Math.Min(count, columns.Count); i++)
                {
                    if (reader.IsDBNull(i + 5)) throw new InvalidDataException("A present source field is SQL NULL.");
                    fields[i] = reader.GetString(i + 5);
                }
                var key = reader.GetString(0);
                if (fields[0] != key) throw new InvalidDataException("The source key and first field differ.");
                rows.Add(new RawSceneRow(key, reader.IsDBNull(1) ? null : checked((uint)reader.GetInt64(1)),
                    reader.GetInt32(2), fields, reader.IsDBNull(4) ? null : reader.GetString(4)));
            }
        foreach (var row in rows.Where(row => row.Fields.Length > columns.Count))
        {
            command.CommandText = """
                SELECT field_ordinal,value FROM source_extra_fields
                WHERE source_id=$id AND section_name=$section AND source_row=$row ORDER BY field_ordinal;
                """;
            command.Parameters.Clear();
            command.Parameters.AddWithValue("$id", sourceId);
            command.Parameters.AddWithValue("$section", section);
            command.Parameters.AddWithValue("$row", row.SourceRow);
            using var reader = command.ExecuteReader();
            var ordinal = columns.Count;
            while (reader.Read())
            {
                if (ordinal >= row.Fields.Length || reader.GetInt32(0) != ordinal + 1)
                    throw new InvalidDataException("The overflow source field sequence differs.");
                row.Fields[ordinal++] = reader.GetString(1);
            }
            if (ordinal != row.Fields.Length) throw new InvalidDataException("The overflow source fields are incomplete.");
        }
        return rows;
    }

#endif
    private static SceneLoadIssue Issue(SceneLoadIssueKind kind, RawSceneRow row, uint? biologyId,
        string detail) => new(kind, "biology", row.ClientKey, row.SourceRow, biologyId, detail);

    private static bool UInt32(string value, out uint result) =>
        uint.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out result);

    private static bool Coordinate(string value, out float result) =>
        float.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out result) && float.IsFinite(result);

    private static bool NonnegativeFloat(string value, out float result)
    {
        if (value.Length == 0) { result = 0; return true; }
        return Coordinate(value, out result) && result >= 0;
    }

    private static bool Int32(string value, out int result)
    {
        if (value.Length == 0) { result = 0; return true; }
        return int.TryParse(value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out result);
    }

    private static bool UInt64(string value, out ulong result)
    {
        if (value.Length == 0) { result = 0; return true; }
        return ulong.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out result);
    }

    private sealed record RawSceneRow(string ClientKey, uint? ClientId, int SourceRow,
        string[] Fields, string? RawText);
}
