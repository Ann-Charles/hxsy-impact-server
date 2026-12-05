using System.Globalization;
using System.Text.Json;
using Microsoft.Data.Sqlite;

namespace Impact.Server.Persistence.ClientData;

public sealed record ClientResourceImportReport(string Database, string Sample, int Sources, int DataTables,
    int SceneSources, int MapSceneLinks, long Records, string GameSha256, string PackageIndexSha256, int ModelResources = 0);

public static class ClientResourceImporter
{
    public static int RefreshSpellRootFieldEvidence(string path, string gameSha256, string packageIndexSha256)
    {
        if (gameSha256 != ClientSpellRootFieldEvidence.GameSha256 || packageIndexSha256 != ClientSpellRootFieldEvidence.PackageIndexSha256)
            throw new InvalidDataException("Spell root evidence is bound to the mapped Impact .58 sample.");
        EnsureOffline(path);
        using var connection = ClientDataImporter.Connect(path, SqliteOpenMode.ReadWrite);
        // Microsoft.Data.Sqlite treats zero as unlimited. Bound lock handling, never restart the update.
        connection.DefaultTimeout = 1;
        ClientDataImporter.ValidateIdentity(connection, gameSha256, packageIndexSha256);
        using var command = connection.CreateCommand();
        command.CommandText = "PRAGMA user_version;";
        if (Convert.ToInt32(command.ExecuteScalar()) != ClientResourceSchema.Version)
            throw new InvalidDataException("Spell root evidence requires normalized reference schema5.");
        using var transaction = connection.BeginTransaction(deferred: false);
        command.Transaction = transaction;
        command.CommandText = """
            SELECT s.id,p.payload FROM source_tables s JOIN source_payloads p ON p.source_id=s.id
            WHERE s.table_name='C_Spell.ini' AND s.kind='data' AND s.resource_hash='4de60e7808a82c91'
                AND s.table_version='V.16' AND s.column_count=87 AND s.record_count=18135 AND s.table_sha256=$hash;
            """;
        command.Parameters.AddWithValue("$hash", ClientSpellRootFieldEvidence.SourceSha256);
        long sourceId;
        using (var reader = command.ExecuteReader())
        {
            if (!reader.Read() || ClientDatasetLoader.Hash((byte[])reader[1]) != ClientSpellRootFieldEvidence.SourceSha256)
                throw new InvalidDataException("Mapped spell source identity or archived bytes differ.");
            sourceId = reader.GetInt64(0);
        }
        command.Parameters.Clear();
        command.CommandText = """
            UPDATE field_dictionary SET meaning_status=$status,evidence=$evidence
            WHERE source_id=$source AND source_table='C_Spell.ini' AND section_name=''
                AND source_column=$ordinal AND sql_table='data_spell' AND (sql_column=$column OR sql_column=$semantic);
            """;
        command.Parameters.AddWithValue("$source", sourceId);
        var ordinalParameter = command.Parameters.Add("$ordinal", SqliteType.Integer);
        var columnParameter = command.Parameters.Add("$column", SqliteType.Text);
        var semanticParameter = command.Parameters.Add("$semantic", SqliteType.Text);
        var statusParameter = command.Parameters.Add("$status", SqliteType.Text);
        var evidenceParameter = command.Parameters.Add("$evidence", SqliteType.Text);
        for (var ordinal = ClientSpellRootFieldEvidence.RootEffectIdsIndex; ordinal <= 64; ordinal++)
        {
            var field = ClientSpellRootFieldEvidence.For("C_Spell.ini", ClientSpellRootFieldEvidence.SourceSha256,
                gameSha256, packageIndexSha256, ordinal)!.Value;
            ordinalParameter.Value = ordinal + 1;
            columnParameter.Value = $"field_{ordinal + 1:000}";
            semanticParameter.Value = ClientSemanticFieldNames.Current.SingleOrDefault(f =>
                f.Source == "C_Spell.ini" && f.SourceColumn == ordinal + 1)?.Name ?? columnParameter.Value;
            statusParameter.Value = field.Status;
            evidenceParameter.Value = field.Evidence;
            if (command.ExecuteNonQuery() != 1) throw new InvalidDataException("Spell root field dictionary mapping differs.");
        }
        ClientSemanticFieldNames.RenameConfirmed(connection, transaction, ClientSemanticFieldNames.Current
            .Where(f => f.Source == "C_Spell.ini" && f.SourceColumn is 63 or 65).ToArray());
        transaction.Commit();
        return 3;
    }

    // Coordinate the metadata write window with the project lead and verify consumer state first.
    public static int RefreshLevelFieldEvidence(string path, string gameSha256, string packageIndexSha256) =>
        RefreshLevelFields(path, gameSha256, packageIndexSha256, [3, 4, 5, 6, 7, 8]);

    public static int RefreshLevelExperienceFieldEvidence(string path, string gameSha256, string packageIndexSha256) =>
        RefreshLevelFields(path, gameSha256, packageIndexSha256, [1]);

    private static int RefreshLevelFields(string path, string gameSha256, string packageIndexSha256, int[] ordinals)
    {
        if (gameSha256 != ClientLevelFieldEvidence.GameSha256 || packageIndexSha256 != ClientLevelFieldEvidence.PackageIndexSha256)
            throw new InvalidDataException("Level field evidence is bound to the mapped Impact .58 sample.");
        EnsureOffline(path);
        using var connection = ClientDataImporter.Connect(path, SqliteOpenMode.ReadWrite);
        connection.DefaultTimeout = 1;
        ClientDataImporter.ValidateIdentity(connection, gameSha256, packageIndexSha256);
        using var command = connection.CreateCommand();
        command.CommandText = "PRAGMA user_version;";
        if (Convert.ToInt32(command.ExecuteScalar()) != ClientResourceSchema.Version)
            throw new InvalidDataException("Level evidence requires normalized reference schema5.");
        using var transaction = connection.BeginTransaction(deferred: false);
        command.Transaction = transaction;
        command.CommandText = """
            SELECT s.id,p.payload FROM source_tables s JOIN source_payloads p ON p.source_id=s.id
            WHERE s.table_name='C_Level.ini' AND s.kind='data'
                AND s.resource_hash='9c7b02405e3eb335' AND s.table_version='V.34'
                AND s.column_count=97 AND s.record_count=150 AND s.table_sha256=$hash;
            """;
        command.Parameters.AddWithValue("$hash", ClientLevelFieldEvidence.SourceSha256);
        long sourceId;
        using (var reader = command.ExecuteReader())
        {
            if (!reader.Read() || ClientDatasetLoader.Hash((byte[])reader[1]) != ClientLevelFieldEvidence.SourceSha256)
                throw new InvalidDataException("Mapped level source identity or archived bytes differ.");
            sourceId = reader.GetInt64(0);
        }
        command.Parameters.Clear();
        command.CommandText = """
            UPDATE field_dictionary SET meaning_status='confirmed',evidence=$evidence
            WHERE source_id=$source AND source_table='C_Level.ini' AND section_name=''
                AND source_column=$ordinal AND sql_table='data_level' AND (sql_column=$column OR sql_column=$semantic);
            """;
        command.Parameters.AddWithValue("$source", sourceId);
        var ordinalParameter = command.Parameters.Add("$ordinal", SqliteType.Integer);
        var columnParameter = command.Parameters.Add("$column", SqliteType.Text);
        var semanticParameter = command.Parameters.Add("$semantic", SqliteType.Text);
        var evidenceParameter = command.Parameters.Add("$evidence", SqliteType.Text);
        foreach (var ordinal in ordinals)
        {
            ordinalParameter.Value = ordinal + 1;
            columnParameter.Value = $"field_{ordinal + 1:000}";
            semanticParameter.Value = ClientSemanticFieldNames.Current.SingleOrDefault(f =>
                f.Source == "C_Level.ini" && f.SourceColumn == ordinal + 1)?.Name ?? columnParameter.Value;
            evidenceParameter.Value = ClientLevelFieldEvidence.For("C_Level.ini", ClientLevelFieldEvidence.SourceSha256,
                gameSha256, packageIndexSha256, ordinal)!;
            if (command.ExecuteNonQuery() != 1) throw new InvalidDataException("Level field dictionary mapping differs.");
        }
        ClientSemanticFieldNames.RenameConfirmed(connection, transaction, ClientSemanticFieldNames.Current
            .Where(f => f.Source == "C_Level.ini" && ordinals.Contains(f.SourceColumn - 1)).ToArray());
        transaction.Commit();
        return ordinals.Length;
    }

    // Run only after stopping consumers. Updates evidence metadata, never source rows/bytes.
    public static int RefreshSkillFieldEvidence(string path, string gameSha256, string packageIndexSha256)
    {
        if (gameSha256 != ClientLevelFieldEvidence.GameSha256 || packageIndexSha256 != ClientLevelFieldEvidence.PackageIndexSha256)
            throw new InvalidDataException("Skill evidence names require the mapped Impact .58 sample.");
        EnsureOffline(path);
        using var connection = ClientDataImporter.Connect(path, SqliteOpenMode.ReadWrite);
        ClientDataImporter.ValidateIdentity(connection, gameSha256, packageIndexSha256);
        using var version = connection.CreateCommand();
        version.CommandText = "PRAGMA user_version;";
        if (Convert.ToInt32(version.ExecuteScalar()) != ClientResourceSchema.Version)
            throw new InvalidDataException("Skill evidence requires normalized reference schema5.");
        using var transaction = connection.BeginTransaction();
        var semanticNames = ClientSemanticFieldNames.Current.Where(f => ClientSkillFieldEvidence.For(f.Source, f.SourceColumn - 1) is not null).ToArray();
        ClientSemanticFieldNames.ValidateSources(connection, transaction, semanticNames);
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = "UPDATE field_dictionary SET meaning_status='confirmed', evidence=$evidence WHERE source_table=$source AND section_name='' AND source_column=$ordinal;";
        var count = 0;
        foreach (var source in new[] { "C_Spell.ini", "T_Spell_cn.ini" })
            for (var ordinal = 0; ordinal < 87; ordinal++)
                if (ClientSkillFieldEvidence.For(source, ordinal) is { } evidence)
                {
                    command.Parameters.Clear();
                    command.Parameters.AddWithValue("$source", source);
                    command.Parameters.AddWithValue("$ordinal", ordinal + 1);
                    command.Parameters.AddWithValue("$evidence", "docs/history/implementation/character/player-initial-skills.md; " + evidence);
                    if (command.ExecuteNonQuery() != 1) throw new InvalidDataException("Skill field dictionary identity differs.");
                    count++;
                }
        ClientSemanticFieldNames.RenameConfirmed(connection, transaction, semanticNames);
        transaction.Commit();
        return count;
    }
    private sealed record PriorSource(long Id, string Hash, string ResourceHash);
    private sealed record PriorState(Dictionary<string, PriorSource> Sources,
        Dictionary<(string Table, string Resource, int Row), long> Rows, Dictionary<string, long> Sequences);

    public static ClientResourceImportReport Publish(string databasePath, ClientResourceDataset dataset)
    {
        var path = Path.GetFullPath(databasePath);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        EnsureOffline(path);
        var exists = File.Exists(path);
        var fingerprint = exists ? HashFile(path) : null;
        var prior = exists ? ReadPrevious(path, dataset) : new PriorState([], [], []);
        var models = new List<ClientKfmResourceStore.Archive>();
        IReadOnlyList<ClientCollisionArchive> collisionResources = [];
        if (exists)
        {
            using var original = ClientDataImporter.Connect(path, SqliteOpenMode.ReadOnly);
            models = ClientKfmResourceStore.Read(original);
            collisionResources = ClientSceneCollisionResourceStore.Read(original);
        }
        var candidate = path + "." + Guid.NewGuid().ToString("N") + ".building";
        using (new FileStream(candidate, FileMode.CreateNew, FileAccess.Write)) { }
        try
        {
            var layouts = ClientResourceSchema.Layouts(dataset);
            using (var connection = ClientDataImporter.Connect(candidate, SqliteOpenMode.ReadWrite))
            {
                ClientResourceSchema.Execute(connection, null, "PRAGMA journal_mode=DELETE; PRAGMA synchronous=FULL;");
                using var transaction = connection.BeginTransaction();
                ClientResourceSchema.Create(connection, transaction, layouts);
                foreach (var (table, sequence) in prior.Sequences)
                {
                    if (table != "source_tables" && !layouts.ContainsKey(table)) continue;
                    using var reserve = connection.CreateCommand();
                    reserve.Transaction = transaction;
                    reserve.CommandText = "INSERT INTO sqlite_sequence(name,seq) VALUES($name,$seq);";
                    reserve.Parameters.AddWithValue("$name", table);
                    reserve.Parameters.AddWithValue("$seq", sequence);
                    reserve.ExecuteNonQuery();
                }
                using (var metadata = connection.CreateCommand())
                {
                    metadata.Transaction = transaction;
                    metadata.CommandText = "INSERT INTO dataset(singleton,sample,game_sha256,packageindex_sha256,source_summary_json,imported_utc) VALUES(1,$sample,$game,$index,$summary,$utc);";
                    metadata.Parameters.AddWithValue("$sample", dataset.Sample);
                    metadata.Parameters.AddWithValue("$game", dataset.GameSha256);
                    metadata.Parameters.AddWithValue("$index", dataset.PackageIndexSha256);
                    metadata.Parameters.AddWithValue("$summary", dataset.SourceSummaryJson);
                    metadata.Parameters.AddWithValue("$utc", DateTimeOffset.UtcNow.ToString("O"));
                    metadata.ExecuteNonQuery();
                }
                var sourceIds = new Dictionary<string, long>();
                foreach (var source in dataset.Sources)
                {
                    if (ClientDatasetLoader.Hash(source.Payload) != source.Sha256)
                        throw new InvalidDataException("Source payload hash differs.");
                    ValidateParsedSource(source);
                    var id = InsertSource(connection, transaction, source, prior.Sources.GetValueOrDefault(source.Name)?.Id);
                    sourceIds.Add(source.Name, id);
                    foreach (var table in source.Tables)
                        InsertRows(connection, transaction, source, id, table, layouts[table.SqlTable], prior,
                            dataset.GameSha256, dataset.PackageIndexSha256);
                }
                foreach (var link in dataset.MapScenes)
                {
                    var scene = dataset.Sources.SingleOrDefault(source => source.SceneKey == link.SceneKey)
                        ?? throw new InvalidDataException("Associated scene source is missing.");
                    using var insert = connection.CreateCommand();
                    insert.Transaction = transaction;
                    insert.CommandText = "INSERT INTO map_scene_links(map_row_id,map_client_id,scene_source_id) SELECT id,$map,$scene FROM data_node WHERE client_id=$map;";
                    insert.Parameters.AddWithValue("$map", (long)link.MapClientId);
                    insert.Parameters.AddWithValue("$scene", sourceIds[scene.Name]);
                    if (insert.ExecuteNonQuery() != 1) throw new InvalidDataException("Map definition is missing or ambiguous.");
                }
                if (collisionResources.Count != 0)
                {
                    ClientSceneCollisionResourceStore.Create(connection, transaction);
                    foreach (var collision in collisionResources) ClientSceneCollisionResourceStore.Insert(connection, transaction, collision);
                }
                if (models.Count != 0)
                {
                    ClientKfmResourceStore.Copy(connection, transaction, models, prior.Sequences.GetValueOrDefault("model_resources"));
                    using var originalModels = ClientDataImporter.Connect(path, SqliteOpenMode.ReadOnly);
                    ClientModelActionStore.Copy(connection, transaction, originalModels, models);
                }
                if (exists)
                {
                    using var original = ClientDataImporter.Connect(path, SqliteOpenMode.ReadOnly);
                    ClientFortuneBagResourceStore.Copy(connection, transaction, original);
                    ClientCutsceneResourceStore.Copy(connection, transaction, original);
                }
                transaction.Commit();
            }
            var report = Verify(candidate, dataset) with { Database = path };
            EnsureOffline(path);
            if (exists && (!File.Exists(path) || fingerprint != HashFile(path)))
                throw new IOException("Reference database changed during rebuild.");
            if (exists) File.Replace(candidate, path, destinationBackupFileName: null);
            else File.Move(candidate, path, overwrite: false);
            return report;
        }
        finally
        {
            if (File.Exists(candidate)) File.Delete(candidate);
            if (File.Exists(candidate + "-journal")) File.Delete(candidate + "-journal");
        }
    }

    public static ClientResourceImportReport Verify(string databasePath, ClientResourceDataset dataset)
    {
        using var connection = ClientDataImporter.Connect(databasePath, SqliteOpenMode.ReadOnly);
        ClientDataImporter.ValidateIdentity(connection, dataset.GameSha256, dataset.PackageIndexSha256);
        using var command = connection.CreateCommand();
        command.CommandText = "PRAGMA user_version;";
        if (Convert.ToInt32(command.ExecuteScalar()) != ClientResourceSchema.Version)
            throw new InvalidDataException("Full reference schema is required.");
        command.CommandText = "SELECT sample,source_summary_json FROM dataset WHERE singleton=1;";
        using (var metadata = command.ExecuteReader())
            if (!metadata.Read() || metadata.GetString(0) != dataset.Sample || metadata.GetString(1) != dataset.SourceSummaryJson)
                throw new InvalidDataException("Reference provenance differs.");
        command.CommandText = "PRAGMA integrity_check;";
        if ((string?)command.ExecuteScalar() != "ok") throw new InvalidDataException("SQLite integrity check failed.");
        command.CommandText = "PRAGMA foreign_key_check;";
        using (var foreignKeys = command.ExecuteReader())
            if (foreignKeys.Read()) throw new InvalidDataException("Reference foreign keys differ.");
        command.CommandText = "SELECT count(*) FROM source_tables;";
        if (Convert.ToInt32(command.ExecuteScalar()) != dataset.Sources.Count)
            throw new InvalidDataException("Reference source count differs.");
        var layouts = ClientResourceSchema.Layouts(dataset).ToDictionary(p => p.Key,
            p => ClientSemanticFieldNames.ResolveExisting(connection, p.Value));
        command.CommandText = "SELECT count(*) FROM source_layouts;";
        if (Convert.ToInt64(command.ExecuteScalar()) != dataset.Sources.Sum(source => (long)source.Tables.Count))
            throw new InvalidDataException("Unexpected source layouts.");
        command.CommandText = "SELECT count(*) FROM source_extra_fields;";
        var expectedExtra = dataset.Sources.SelectMany(source => source.Tables)
            .Sum(table => table.Records.Sum(row => (long)Math.Max(0, row.Fields.Length - layouts[table.SqlTable].Fields.Length)));
        if (Convert.ToInt64(command.ExecuteScalar()) != expectedExtra)
            throw new InvalidDataException("Overflow field count differs.");
        foreach (var layout in layouts.Values)
        {
            command.CommandText = $"SELECT count(*) FROM {ClientResourceSchema.Quote(layout.Table)};";
            var expectedRows = dataset.Sources.SelectMany(source => source.Tables)
                .Where(table => table.SqlTable == layout.Table).Sum(table => (long)table.Records.Count);
            if (Convert.ToInt64(command.ExecuteScalar()) != expectedRows)
                throw new InvalidDataException("Unexpected reference rows.");
        }
        long count = 0;
        foreach (var source in dataset.Sources)
        {
            command.CommandText = "SELECT s.id,s.resource_hash,s.table_sha256,s.encoding,s.record_count,p.payload FROM source_tables s JOIN source_payloads p ON p.source_id=s.id WHERE s.table_name=$name;";
            command.Parameters.Clear();
            command.Parameters.AddWithValue("$name", source.Name);
            long sourceId;
            using (var reader = command.ExecuteReader())
            {
                if (!reader.Read() || reader.GetString(1) != source.ResourceHash || reader.GetString(2) != source.Sha256 ||
                    reader.GetString(3) != source.Encoding || reader.GetInt64(4) != source.Tables.Sum(table => (long)table.Records.Count) ||
                    !((byte[])reader[5]).AsSpan().SequenceEqual(source.Payload))
                    throw new InvalidDataException($"Source archive differs: {source.Name}");
                sourceId = reader.GetInt64(0);
            }
            foreach (var table in source.Tables)
            {
                var layout = layouts[table.SqlTable];
                VerifyLayout(connection, sourceId, source.Name, table, layout);
                command.CommandText = $"SELECT id,source_row,field_count,entry_key,value_raw,raw_text,client_id,{string.Join(',', layout.Fields.Select(ClientResourceSchema.Quote))} FROM {ClientResourceSchema.Quote(table.SqlTable)} WHERE source_id=$source AND section_name=$section ORDER BY source_row;";
                command.Parameters.Clear();
                command.Parameters.AddWithValue("$source", sourceId);
                command.Parameters.AddWithValue("$section", table.Section);
                using var extra = connection.CreateCommand();
                extra.CommandText = "SELECT source_row,field_ordinal,value FROM source_extra_fields WHERE source_id=$source AND section_name=$section ORDER BY source_row,field_ordinal;";
                extra.Parameters.AddWithValue("$source", sourceId);
                extra.Parameters.AddWithValue("$section", table.Section);
                using var extraReader = extra.ExecuteReader();
                using var reader = command.ExecuteReader();
                var index = 0;
                while (reader.Read())
                {
                    if (index >= table.Records.Count) throw new InvalidDataException("Unexpected extra reference record.");
                    var expected = table.Records[index++];
                    if (reader.GetInt64(0) <= 0 || reader.GetInt32(1) != expected.SourceRow || reader.GetInt32(2) != expected.Fields.Length ||
                        NullableText(reader, 3) != expected.EntryKey || NullableText(reader, 4) != expected.ValueRaw || NullableText(reader, 5) != expected.RawText)
                        throw new InvalidDataException($"Reference row metadata differs: {source.Name}/{table.Section}");
                    var key = expected.Fields[0];
                    var numeric = key.Length is > 0 and <= 10 && uint.TryParse(key, NumberStyles.None, CultureInfo.InvariantCulture, out var id)
                        ? (long?)id : null;
                    if ((reader.IsDBNull(6) ? null : (long?)reader.GetInt64(6)) != numeric)
                        throw new InvalidDataException("Client key was converted incorrectly.");
                    for (var i = 0; i < layout.Fields.Length; i++)
                    {
                        var field = i < expected.Fields.Length ? expected.Fields[i] : null;
                        if (NullableText(reader, i + 7) != field)
                            throw new InvalidDataException($"Reference field differs: {source.Name}/{table.Section}:{expected.SourceRow}/{i + 1}");
                    }
                    for (var i = layout.Fields.Length; i < expected.Fields.Length; i++)
                        if (!extraReader.Read() || extraReader.GetInt32(0) != expected.SourceRow ||
                            extraReader.GetInt32(1) != i + 1 || extraReader.GetString(2) != expected.Fields[i])
                            throw new InvalidDataException("Overflow source field differs.");
                    count++;
                }
                if (index != table.Records.Count) throw new InvalidDataException("Missing reference rows.");
                if (extraReader.Read()) throw new InvalidDataException("Unexpected overflow source fields.");
            }
        }
        command.Parameters.Clear();
        if (dataset.MapScenes.Count != 0)
        {
            command.CommandText = "SELECT l.map_client_id,s.scene_key,n.client_id FROM map_scene_links l JOIN source_tables s ON s.id=l.scene_source_id JOIN data_node n ON n.id=l.map_row_id ORDER BY l.map_client_id;";
            using var reader = command.ExecuteReader();
            var expected = dataset.MapScenes.OrderBy(link => link.MapClientId).ToArray();
            var index = 0;
            while (reader.Read())
            {
                if (index >= expected.Length || reader.GetInt64(0) != expected[index].MapClientId ||
                    reader.GetString(1) != expected[index].SceneKey || reader.GetInt64(2) != expected[index].MapClientId)
                    throw new InvalidDataException("Map/scene relationship differs.");
                index++;
            }
            if (index != expected.Length) throw new InvalidDataException("Missing map/scene links.");
        }
        _ = ClientFortuneBagResourceStore.Read(connection);
        ClientModelActionStore.VerifyIfPresent(connection);
        return new ClientResourceImportReport(Path.GetFullPath(databasePath), dataset.Sample, dataset.Sources.Count,
            layouts.Count, dataset.Sources.Count(source => source.Kind == "scene"), dataset.MapScenes.Count, count,
            dataset.GameSha256, dataset.PackageIndexSha256, ClientKfmResourceStore.Read(connection).Count);
    }

    private static long InsertSource(SqliteConnection connection, SqliteTransaction transaction,
        ClientResourceSource source, long? previousId)
    {
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = "INSERT INTO source_tables(id,table_name,kind,virtual_path,resource_hash,table_version,column_count,record_count,table_sha256,encoding,scene_key) VALUES($id,$name,$kind,$path,$resource,$version,$columns,$count,$hash,$encoding,$scene) RETURNING id;";
        command.Parameters.AddWithValue("$id", previousId is null ? DBNull.Value : previousId.Value);
        command.Parameters.AddWithValue("$name", source.Name);
        command.Parameters.AddWithValue("$kind", source.Kind);
        command.Parameters.AddWithValue("$path", (object?)source.VirtualPath ?? DBNull.Value);
        command.Parameters.AddWithValue("$resource", source.ResourceHash);
        command.Parameters.AddWithValue("$version", source.Tables.Select(table => table.Version).Distinct().Single());
        command.Parameters.AddWithValue("$columns", source.Tables.Max(table => table.Columns));
        command.Parameters.AddWithValue("$count", source.Tables.Sum(table => (long)table.Records.Count));
        command.Parameters.AddWithValue("$hash", source.Sha256);
        command.Parameters.AddWithValue("$encoding", source.Encoding);
        command.Parameters.AddWithValue("$scene", (object?)source.SceneKey ?? DBNull.Value);
        var id = Convert.ToInt64(command.ExecuteScalar());
        command.Parameters.Clear();
        command.CommandText = "INSERT INTO source_payloads(source_id,payload) VALUES($source,$payload);";
        command.Parameters.AddWithValue("$source", id);
        command.Parameters.Add("$payload", SqliteType.Blob).Value = source.Payload;
        command.ExecuteNonQuery();
        return id;
    }

    private static void ValidateParsedSource(ClientResourceSource source)
    {
        if (source.Kind is not ("data" or "config" or "scene")) throw new InvalidDataException("Unknown source kind.");
        var parsed = ClientResourceDatasetLoader.Parse(source.Name, source.Kind, source.Payload,
            source.Encoding, source.Name.StartsWith("T_", StringComparison.Ordinal));
        if (parsed.Count != source.Tables.Count) throw new InvalidDataException("Parsed source layouts differ.");
        for (var i = 0; i < parsed.Count; i++)
        {
            var expected = parsed[i];
            var actual = source.Tables[i];
            if (expected.SqlTable != actual.SqlTable || expected.Section != actual.Section || expected.Version != actual.Version ||
                expected.Columns != actual.Columns || expected.Records.Count != actual.Records.Count ||
                JsonSerializer.Serialize(expected.TranslationLayout) != JsonSerializer.Serialize(actual.TranslationLayout))
                throw new InvalidDataException("Parsed source metadata differs.");
            for (var j = 0; j < expected.Records.Count; j++)
            {
                var left = expected.Records[j];
                var right = actual.Records[j];
                if (left.SourceRow != right.SourceRow || left.EntryKey != right.EntryKey || left.ValueRaw != right.ValueRaw ||
                    left.RawText != right.RawText || !left.Fields.SequenceEqual(right.Fields))
                    throw new InvalidDataException("Parsed records differ from archived source bytes.");
            }
        }
    }

    private static void InsertRows(SqliteConnection connection, SqliteTransaction transaction,
        ClientResourceSource source, long sourceId, ClientResourceTable table, ClientResourceLayout layout, PriorState prior,
        string gameSha256, string packageIndexSha256)
    {
        using var metadata = connection.CreateCommand();
        metadata.Transaction = transaction;
        metadata.CommandText = "INSERT INTO source_layouts(source_id,section_name,sql_table,table_version,column_count,record_count,translation_layout_json) VALUES($source,$section,$table,$version,$columns,$count,$translation);";
        metadata.Parameters.AddWithValue("$source", sourceId);
        metadata.Parameters.AddWithValue("$section", table.Section);
        metadata.Parameters.AddWithValue("$table", table.SqlTable);
        metadata.Parameters.AddWithValue("$version", table.Version);
        metadata.Parameters.AddWithValue("$columns", table.Columns);
        metadata.Parameters.AddWithValue("$count", table.Records.Count);
        metadata.Parameters.AddWithValue("$translation", table.TranslationLayout is null ? DBNull.Value : JsonSerializer.Serialize(table.TranslationLayout));
        metadata.ExecuteNonQuery();
        metadata.Parameters.Clear();
        metadata.CommandText = "INSERT INTO field_dictionary(source_id,source_table,section_name,source_column,sql_table,sql_column,meaning_status,evidence) VALUES($source,$name,$section,$ordinal,$table,$column,$status,$evidence);";
        metadata.Parameters.AddWithValue("$source", sourceId);
        metadata.Parameters.AddWithValue("$name", source.Name);
        metadata.Parameters.AddWithValue("$section", table.Section);
        metadata.Parameters.AddWithValue("$table", table.SqlTable);
        var ordinal = metadata.Parameters.Add("$ordinal", SqliteType.Integer);
        var column = metadata.Parameters.Add("$column", SqliteType.Text);
        var status = metadata.Parameters.Add("$status", SqliteType.Text);
        var evidence = metadata.Parameters.Add("$evidence", SqliteType.Text);
        for (var i = 0; i < table.Columns; i++)
        {
            ordinal.Value = i + 1;
            metadata.Parameters["$table"].Value = i < layout.Fields.Length ? table.SqlTable : "source_extra_fields";
            column.Value = i < layout.Fields.Length ? layout.Fields[i] : "value";
            var known = ClientDatasetLoader.SupportedTables.ContainsKey(source.Name)
                ? ClientRelationalSchema.Get(source.Name) : null;
            status.Value = i == 0 ? "source_key" : known?.KnownFields.ContainsKey(i) == true ? "confirmed" : "unverified";
            evidence.Value = known?.KnownFields.ContainsKey(i) == true ? known.Evidence : "Original source ordinal; source payload archived; meaning unverified";
            if ((ClientAiRuntimeFieldEvidence.For(source.Name, source.Sha256, gameSha256, packageIndexSha256, i)
                ?? ClientAiRuntimeFieldEvidence.ForScene(gameSha256, packageIndexSha256, table.SqlTable, table.Columns, i)) is { } runtimeReference
                && (string)status.Value == "unverified") evidence.Value = runtimeReference;
            if ((table.SqlTable == "scene_globe_data" ? i == 4 : true) && ClientSceneCollisionFieldEvidence.Applies(gameSha256, packageIndexSha256, table.SqlTable, table.Columns))
            {
                status.Value = "confirmed";
                evidence.Value = table.SqlTable == "scene_globe_data" ? ClientSceneCollisionFieldEvidence.Evidence : ClientSceneCollisionFieldEvidence.DynamicEvidence;
            }
            if (ClientSkillFieldEvidence.For(source.Name, i) is { } skillEvidence)
            {
                status.Value = "confirmed";
                evidence.Value = "docs/history/implementation/character/player-initial-skills.md; " + skillEvidence;
            }
            if (ClientNewbieBenefitFieldEvidence.For(source.Name, source.Sha256, gameSha256, packageIndexSha256, i) is { } benefitEvidence)
            {
                status.Value = "confirmed";
                evidence.Value = benefitEvidence;
            }
            if (ClientEidolonGrowthFieldEvidence.For(source.Name, source.Sha256, gameSha256, packageIndexSha256, i) is { } eidolonGrowthEvidence)
            {
                status.Value = "confirmed";
                evidence.Value = eidolonGrowthEvidence;
            }
            if (ClientEidolonComboFieldEvidence.For(source.Name, source.Sha256, gameSha256, packageIndexSha256, i) is { } eidolonComboEvidence)
            {
                status.Value = "confirmed";
                evidence.Value = eidolonComboEvidence;
            }
            if (ClientLevelFieldEvidence.For(source.Name, source.Sha256, gameSha256, packageIndexSha256, i) is { } levelEvidence)
            {
                status.Value = "confirmed";
                evidence.Value = levelEvidence;
            }
            if (ClientSpellFieldEvidence.For(source.Name, source.Sha256, gameSha256, packageIndexSha256, i) is { } spellRootEvidence)
            {
                status.Value = spellRootEvidence.Status;
                evidence.Value = spellRootEvidence.Evidence;
            }
            if (ClientItemFieldEvidence.For(source.Name, source.Sha256, gameSha256, packageIndexSha256, i) is { } itemEvidence)
            {
                status.Value = "confirmed";
                evidence.Value = itemEvidence;
            }
            if (ClientBiologyFieldEvidence.For(source.Name, source.Sha256, gameSha256, packageIndexSha256, i) is { } biologyEvidence)
            {
                status.Value = "confirmed";
                evidence.Value = biologyEvidence;
            }
            if (ClientNodeFieldEvidence.For(source.Name, source.Sha256, gameSha256, packageIndexSha256, i) is { } nodeEvidence)
            {
                status.Value = "confirmed";
                evidence.Value = nodeEvidence;
            }
            if ((ClientAiFieldEvidence.For(source.Name, source.Sha256, gameSha256, packageIndexSha256, i)
                ?? ClientSceneCoreFieldEvidence.For(gameSha256, packageIndexSha256, table.SqlTable, table.Section, table.Columns, i)) is { } sceneAiEvidence)
            {
                status.Value = "confirmed";
                evidence.Value = sceneAiEvidence;
            }
            if (ClientAdventureRoadFieldEvidence.For(source.Name, source.Sha256, gameSha256, packageIndexSha256, i) is { } roadEvidence)
            {
                status.Value = "confirmed";
                evidence.Value = roadEvidence;
            }
            if (ClientWeaponExpertFieldEvidence.For(source.Name, source.Sha256, gameSha256, packageIndexSha256, i) is { } expertEvidence)
            {
                status.Value = "confirmed";
                evidence.Value = expertEvidence;
            }
            if (ClientTreasureIndexFieldEvidence.For(source.Name, source.Sha256, gameSha256, packageIndexSha256, i) is { } treasureEvidence)
            {
                status.Value = "confirmed";
                evidence.Value = treasureEvidence;
            }
            if (ClientEquipmentLevelCatalog.Evidence(source.Name, source.Sha256, gameSha256, packageIndexSha256, i) is { } budgetEvidence)
            {
                status.Value = "confirmed";
                evidence.Value = budgetEvidence;
            }
            if (ClientEquipmentSetCatalog.Evidence(source.Name, source.Sha256, gameSha256, packageIndexSha256, i) is { } setEvidence)
            {
                status.Value = "confirmed";
                evidence.Value = setEvidence;
            }
            if (ClientMissionFieldEvidence.For(source.Name, source.Sha256, gameSha256, packageIndexSha256, i) is { } missionEvidence)
            {
                status.Value = missionEvidence.Status;
                evidence.Value = missionEvidence.Evidence;
            }
            if (ClientQuestRelatedFieldEvidence.For(source.Name, source.Sha256, gameSha256, packageIndexSha256, i) is { } questRelatedEvidence)
            {
                status.Value = questRelatedEvidence.Status;
                evidence.Value = questRelatedEvidence.Evidence;
            }
            metadata.ExecuteNonQuery();
        }
        using var insert = connection.CreateCommand();
        insert.Transaction = transaction;
        insert.CommandText = $"INSERT INTO {ClientResourceSchema.Quote(table.SqlTable)}(id,source_id,source_row,section_name,resource_scene_key,field_count,entry_key,value_raw,raw_text,{string.Join(',', layout.Fields.Select(ClientResourceSchema.Quote))}) VALUES($id,$source,$row,$section,$scene,$count,$entry,$value,$raw,{string.Join(',', Enumerable.Range(0, layout.Fields.Length).Select(i => "$f" + i))});";
        var id = insert.Parameters.Add("$id", SqliteType.Integer);
        insert.Parameters.AddWithValue("$source", sourceId);
        var row = insert.Parameters.Add("$row", SqliteType.Integer);
        insert.Parameters.AddWithValue("$section", table.Section);
        insert.Parameters.AddWithValue("$scene", (object?)source.SceneKey ?? DBNull.Value);
        var count = insert.Parameters.Add("$count", SqliteType.Integer);
        var entry = insert.Parameters.Add("$entry", SqliteType.Text);
        var value = insert.Parameters.Add("$value", SqliteType.Text);
        var raw = insert.Parameters.Add("$raw", SqliteType.Text);
        var fields = Enumerable.Range(0, layout.Fields.Length).Select(i => insert.Parameters.Add("$f" + i, SqliteType.Text)).ToArray();
        insert.Prepare();
        using var extra = connection.CreateCommand();
        extra.Transaction = transaction;
        extra.CommandText = "INSERT INTO source_extra_fields(source_id,section_name,source_row,field_ordinal,value) VALUES($source,$section,$row,$ordinal,$value);";
        extra.Parameters.AddWithValue("$source", sourceId);
        extra.Parameters.AddWithValue("$section", table.Section);
        var extraRow = extra.Parameters.Add("$row", SqliteType.Integer);
        var extraOrdinal = extra.Parameters.Add("$ordinal", SqliteType.Integer);
        var extraValue = extra.Parameters.Add("$value", SqliteType.Text);
        extra.Prepare();
        foreach (var record in table.Records)
        {
            if (record.Fields.Length == 0 || record.Fields.Length > table.Columns)
                throw new InvalidDataException("Record width differs from source layout.");
            id.Value = prior.Rows.TryGetValue((table.SqlTable, source.ResourceHash, record.SourceRow), out var previousId) ? previousId : DBNull.Value;
            row.Value = record.SourceRow;
            count.Value = record.Fields.Length;
            entry.Value = (object?)record.EntryKey ?? DBNull.Value;
            value.Value = (object?)record.ValueRaw ?? DBNull.Value;
            raw.Value = (object?)record.RawText ?? DBNull.Value;
            for (var i = 0; i < fields.Length; i++) fields[i].Value = i < record.Fields.Length ? record.Fields[i] : DBNull.Value;
            insert.ExecuteNonQuery();
            extraRow.Value = record.SourceRow;
            for (var i = layout.Fields.Length; i < record.Fields.Length; i++)
            {
                extraOrdinal.Value = i + 1;
                extraValue.Value = record.Fields[i];
                extra.ExecuteNonQuery();
            }
        }
    }

    private static void VerifyLayout(SqliteConnection connection, long sourceId, string source,
        ClientResourceTable table, ClientResourceLayout layout)
    {
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT sql_table,table_version,column_count,record_count,translation_layout_json FROM source_layouts WHERE source_id=$source AND section_name=$section;";
        command.Parameters.AddWithValue("$source", sourceId);
        command.Parameters.AddWithValue("$section", table.Section);
        using (var reader = command.ExecuteReader())
        {
            var translation = table.TranslationLayout is null ? null : JsonSerializer.Serialize(table.TranslationLayout);
            if (!reader.Read() || reader.GetString(0) != table.SqlTable || reader.GetString(1) != table.Version ||
                reader.GetInt32(2) != table.Columns || reader.GetInt32(3) != table.Records.Count || NullableText(reader, 4) != translation)
                throw new InvalidDataException($"Source layout differs: {source}/{table.Section}");
        }
        command.CommandText = "SELECT source_column,sql_table,sql_column FROM field_dictionary WHERE source_id=$source AND section_name=$section ORDER BY source_column;";
        using var dictionary = command.ExecuteReader();
        var index = 0;
        while (dictionary.Read())
        {
            var overflow = index >= layout.Fields.Length;
            if (index >= table.Columns || dictionary.GetInt32(0) != index + 1 ||
                dictionary.GetString(1) != (overflow ? "source_extra_fields" : table.SqlTable) ||
                dictionary.GetString(2) != (overflow ? "value" : layout.Fields[index]))
                throw new InvalidDataException("Field dictionary differs.");
            index++;
        }
        if (index != table.Columns) throw new InvalidDataException("Missing field dictionary entries.");
    }

    private static PriorState ReadPrevious(string path, ClientResourceDataset dataset)
    {
        var result = new PriorState([], [], []);
        using var connection = ClientDataImporter.Connect(path, SqliteOpenMode.ReadOnly);
        ClientDataImporter.ValidateIdentity(connection, dataset.GameSha256, dataset.PackageIndexSha256);
        using var command = connection.CreateCommand();
        command.CommandText = "PRAGMA user_version;";
        var modern = Convert.ToInt32(command.ExecuteScalar()) == ClientResourceSchema.Version;
        command.CommandText = modern
            ? "SELECT id,table_name,table_sha256,resource_hash FROM source_tables;"
            : "SELECT 0,table_name,table_sha256,'' FROM source_tables;";
        using (var sources = command.ExecuteReader())
        {
            while (sources.Read())
            {
                var name = sources.GetString(1);
                var selected = dataset.Sources.SingleOrDefault(source => source.Name == name);
                if (selected is null || selected.Sha256 != sources.GetString(2) || (modern && selected.ResourceHash != sources.GetString(3)))
                    throw new InvalidDataException("Rebuild must retain every existing source with identical bytes and identity.");
                if (modern) result.Sources.Add(name, new PriorSource(sources.GetInt64(0), sources.GetString(2), sources.GetString(3)));
            }
        }
        if (!modern) return result;
        command.CommandText = "SELECT name,seq FROM sqlite_sequence;";
        using (var sequences = command.ExecuteReader())
            while (sequences.Read()) result.Sequences.Add(sequences.GetString(0), sequences.GetInt64(1));
        command.CommandText = "SELECT DISTINCT sql_table FROM source_layouts;";
        var tables = new List<string>();
        using (var reader = command.ExecuteReader())
            while (reader.Read()) tables.Add(reader.GetString(0));
        foreach (var table in tables)
        {
            command.CommandText = $"SELECT r.id,s.resource_hash,r.source_row FROM {ClientResourceSchema.Quote(table)} r JOIN source_tables s ON s.id=r.source_id;";
            using var reader = command.ExecuteReader();
            while (reader.Read()) result.Rows.Add((table, reader.GetString(1), reader.GetInt32(2)), reader.GetInt64(0));
        }
        return result;
    }

    internal static void EnsureOffline(string path)
    {
        foreach (var suffix in new[] { "-wal", "-shm", "-journal" })
            if (File.Exists(path + suffix)) throw new IOException("Stop database consumers and checkpoint SQLite before publishing.");
        ClientDataImporter.ClearReadOnlyPool(path);
    }

    internal static string HashFile(string path)
    {
        using var stream = File.OpenRead(path);
        return Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(stream)).ToLowerInvariant();
    }

    private static string? NullableText(SqliteDataReader reader, int index) => reader.IsDBNull(index) ? null : reader.GetString(index);
}
