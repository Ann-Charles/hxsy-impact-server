#if HXSY_SQLITE_COMPATIBILITY
using Microsoft.Data.Sqlite;
#endif

namespace Impact.Server.Persistence.ClientData;

public sealed record ClientResourceRow(long Id, string ClientKey, uint? ClientId, int SourceRow,
    string[] Fields, string? EntryKey, string? ValueRaw, string? RawText);

public sealed record ClientResourceSourceInfo(string Name, string Version, int ColumnCount,
    string Sha256, string ResourceHash);

public sealed record ClientModelActionEntry(ClientKfmResource Source, ModelActionLookup Lookup);

// A detached copy of the hash-checked canonical bytes. Callers cannot mutate
// another consumer's payload or the catalog's retained source.
public sealed class ClientModelResourcePayload
{
    private readonly byte[] payload;
    public ClientKfmResource Resource { get; }

    internal ClientModelResourcePayload(ClientKfmResource resource, byte[] payload)
    {
        Resource = resource;
        this.payload = payload.ToArray();
    }

    public byte[] CopyPayload() => payload.ToArray();
}

public sealed class ClientResourceCatalog(string databasePath, string expectedGameSha256, string expectedPackageIndexSha256)
{
    internal string DatabasePath => databasePath;
    public string GameSha256 => expectedGameSha256;
    public string PackageIndexSha256 => expectedPackageIndexSha256;
    internal ClientResourceDirectory? Files { get; }
#if !HXSY_SQLITE_COMPATIBILITY
        = new(databasePath, expectedGameSha256, expectedPackageIndexSha256);
#endif

#if HXSY_SQLITE_COMPATIBILITY
    private ClientResourceCatalog(string path, string game, string index, ClientResourceDirectory files)
        : this(path, game, index) => Files = files;

    public static ClientResourceCatalog OpenDirectory(string path, string game, string index) =>
        new(path, game, index, new ClientResourceDirectory(path, game, index));

#else
    public static ClientResourceCatalog OpenDirectory(string path, string game, string index) => new(path, game, index);

#endif
    public IReadOnlyDictionary<string, ClientPackageResource> GetPackageResources()
    {
        if (Files is { } files) return files.GetPackageResources();
#if HXSY_SQLITE_COMPATIBILITY
        using var connection = Open();
        return ClientPackageResourceIndex.Read(connection, expectedPackageIndexSha256);
#else
        throw new InvalidOperationException("The Data directory is required.");
#endif
    }

    public ClientCollisionArchive? GetSceneCollisionResource(string originalName)
    {
        if (Files is { } files) return files.GetCollision(originalName);
#if HXSY_SQLITE_COMPATIBILITY
        using var connection = Open();
        return ClientSceneCollisionResourceStore.Read(connection, originalName).SingleOrDefault();
#else
        throw new InvalidOperationException("The Data directory is required.");
#endif
    }

    public IReadOnlyList<ClientModelActionEntry> GetModelActions()
    {
        if (Files is { } files) return files.GetModels().Select(model => new ClientModelActionEntry(model.Resource, ClientModelActionStore.Parse(model))).ToArray();
#if HXSY_SQLITE_COMPATIBILITY
        using var connection = Open();
        var archives = ClientKfmResourceStore.Read(connection);
        var actions = ClientModelActionStore.Read(connection, archives);
        return Array.AsReadOnly(archives.Select(item => new ClientModelActionEntry(item.Resource,
            actions[item.Resource.VirtualPath])).ToArray());
#else
        throw new InvalidOperationException("The Data directory is required.");
#endif
    }

    public IReadOnlyList<ClientModelResourcePayload> GetModelResourcePayloads()
    {
        if (Files is { } files) return files.GetModels().Select(model => new ClientModelResourcePayload(model.Resource, model.Payload)).ToArray();
#if HXSY_SQLITE_COMPATIBILITY
        using var connection = Open();
        return Array.AsReadOnly(ClientKfmResourceStore.Read(connection)
            .Select(item => new ClientModelResourcePayload(item.Resource, item.Payload)).ToArray());
#else
        throw new InvalidOperationException("The Data directory is required.");
#endif
    }

    public IReadOnlyList<ClientKfmResource> GetModelResources()
    {
        if (Files is { } files) return files.GetModels().Select(model => model.Resource).ToArray();
#if HXSY_SQLITE_COMPATIBILITY
        using var connection = Open();
        return ClientKfmResourceStore.Read(connection).Select(item => item.Resource).ToArray();
#else
        throw new InvalidOperationException("The Data directory is required.");
#endif
    }

    public ClientKfmResource? GetModelResource(string virtualPath)
    {
        if (Files is { } files) return files.GetModels(ClientKfmPrefixReader.NormalizeVirtualPath(virtualPath)).SingleOrDefault()?.Resource;
#if HXSY_SQLITE_COMPATIBILITY
        using var connection = Open();
        return ClientKfmResourceStore.Read(connection, virtualPath: ClientKfmPrefixReader.NormalizeVirtualPath(virtualPath))
            .SingleOrDefault()?.Resource;
#else
        throw new InvalidOperationException("The Data directory is required.");
#endif
    }

    public ClientModelActionEntry? GetModelAction(string virtualPath)
    {
        if (Files is { } files)
        {
            var model = files.GetModels(ClientKfmPrefixReader.NormalizeVirtualPath(virtualPath)).SingleOrDefault();
            return model is null ? null : new(model.Resource, ClientModelActionStore.Parse(model));
        }
#if HXSY_SQLITE_COMPATIBILITY
        using var connection = Open();
        var archives = ClientKfmResourceStore.Read(connection,
            virtualPath: ClientKfmPrefixReader.NormalizeVirtualPath(virtualPath));
        if (archives.Count == 0) return null;
        var archive = archives.Single();
        var actions = ClientModelActionStore.Read(connection, archives, modelResourceId: archive.Resource.Id);
        return new(archive.Resource, actions[archive.Resource.VirtualPath]);
#else
        throw new InvalidOperationException("The Data directory is required.");
#endif
    }

    public ClientResourceSourceInfo? GetSourceInfo(string source)
    {
        if (Files is { } files) return files.GetSourceInfo(source);
#if HXSY_SQLITE_COMPATIBILITY
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT table_name,table_version,column_count,table_sha256,resource_hash
            FROM source_tables WHERE table_name=$source;
            """;
        command.Parameters.AddWithValue("$source", source);
        using var reader = command.ExecuteReader();
        if (!reader.Read()) return null;
        return new(reader.GetString(0), reader.GetString(1), reader.GetInt32(2),
            reader.GetString(3), reader.GetString(4));
#else
        throw new InvalidOperationException("The Data directory is required.");
#endif
    }

    public IReadOnlyList<string> GetSourcesForSection(string section)
    {
        if (Files is { } files) return files.GetSourcesForSection(section);
#if HXSY_SQLITE_COMPATIBILITY
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT s.table_name FROM source_tables s JOIN source_layouts l ON l.source_id=s.id WHERE l.section_name=$section AND l.record_count>0 ORDER BY s.table_name;";
        command.Parameters.AddWithValue("$section", section);
        using var reader = command.ExecuteReader();
        var result = new List<string>();
        while (reader.Read()) result.Add(reader.GetString(0));
        return result.AsReadOnly();
#else
        throw new InvalidOperationException("The Data directory is required.");
#endif
    }

    public IReadOnlyList<ClientResourceRow> GetAll(string source) => Read(source, null, null, null);

    public IReadOnlyList<ClientResourceRow> GetSection(string source, string section) =>
        Read(source, section, null, null);

    public IReadOnlyList<ClientResourceRow> GetByClientId(string source, uint clientId) =>
        Read(source, null, "client_id", (long)clientId);

    public IReadOnlyList<ClientResourceRow> GetByClientKey(string source, string clientKey) =>
        Read(source, null, "client_key", clientKey);

    // Original ordinals resolve through the canonical field dictionary; this
    // lookup does not assert a semantic name for an unverified source field.
    public IReadOnlyList<ClientResourceRow> GetByNumericSourceColumn(string source, int ordinal, uint value) =>
        Read(source, null, null, (long)value, ordinal);

    public IReadOnlyList<ClientResourceRow> GetBySourceColumn(string source, string section, int ordinal, string value) =>
        Read(source, section, null, value, ordinal, numericField: false);

    public IReadOnlyList<ClientResourceRow> GetByPrefixedNumericSourceColumn(string source, string section,
        int ordinal, char prefix, uint value) => Read(source, section, null, (long)value, ordinal, prefix: prefix);

    public IReadOnlyList<ClientResourceRow> GetSceneSection(string sceneKey, string section) =>
        Read(sceneKey + ".ini", section, null, null);

    public string? GetSceneForMap(uint mapClientId)
    {
        if (Files is { } files) return files.GetSceneForMap(mapClientId);
#if HXSY_SQLITE_COMPATIBILITY
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT s.scene_key FROM map_scene_links l JOIN source_tables s ON s.id=l.scene_source_id WHERE l.map_client_id=$id;";
        command.Parameters.AddWithValue("$id", (long)mapClientId);
        return command.ExecuteScalar() as string;
#else
        throw new InvalidOperationException("The Data directory is required.");
#endif
    }

    // Current biology column2 identity is already mapped by ClientSceneCatalog.
    public IReadOnlyList<uint> GetMapsContainingBiology(uint biologyId)
    {
        if (Files is { } files) return files.GetMapsContainingBiology(biologyId);
#if HXSY_SQLITE_COMPATIBILITY
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = $"""
            SELECT DISTINCT l.map_client_id FROM map_scene_links l
            JOIN scene_biology b ON b.source_id=l.scene_source_id
            WHERE b.{ClientSceneCoreFieldEvidence.BiologyTemplateColumn(connection)}=$id ORDER BY l.map_client_id;
            """;
        command.Parameters.AddWithValue("$id", biologyId.ToString(System.Globalization.CultureInfo.InvariantCulture));
        using var reader = command.ExecuteReader();
        var result = new List<uint>();
        while (reader.Read()) result.Add(checked((uint)reader.GetInt64(0)));
        return result.AsReadOnly();
#else
        throw new InvalidOperationException("The Data directory is required.");
#endif
    }

    private IReadOnlyList<ClientResourceRow> Read(string source, string? section, string? keyColumn, object? key,
        int? numericSourceColumn = null, bool numericField = true, char? prefix = null)
    {
        if (Files is { } files) return files.Read(source, section, keyColumn, key, numericSourceColumn, numericField, prefix);
#if HXSY_SQLITE_COMPATIBILITY
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT s.id,l.sql_table,l.section_name FROM source_tables s JOIN source_layouts l ON l.source_id=s.id WHERE s.table_name=$source" +
            (section is null ? "" : " AND l.section_name=$section");
        command.Parameters.AddWithValue("$source", source);
        if (section is not null) command.Parameters.AddWithValue("$section", section);
        long sourceId;
        string table;
        string mappingSection;
        using (var layout = command.ExecuteReader())
        {
            if (!layout.Read()) return [];
            sourceId = layout.GetInt64(0);
            table = layout.GetString(1);
            mappingSection = layout.GetString(2);
            while (layout.Read())
                if (layout.GetString(1) != table) throw new InvalidOperationException("Select a section when querying a scene resource.");
        }
        command.CommandText = "SELECT sql_column FROM field_dictionary WHERE source_id=$id AND section_name=$section AND sql_table=$table ORDER BY source_column;";
        command.Parameters.Clear();
        command.Parameters.AddWithValue("$id", sourceId);
        command.Parameters.AddWithValue("$section", mappingSection);
        command.Parameters.AddWithValue("$table", table);
        var fields = new List<string>();
        using (var mapping = command.ExecuteReader())
            while (mapping.Read()) fields.Add(ClientResourceSchema.Quote(mapping.GetString(0)));
        if (numericSourceColumn is { } mappedOrdinal)
        {
            if (mappedOrdinal < 1 || mappedOrdinal > fields.Count)
                throw new InvalidDataException($"resource/{source}/column{mappedOrdinal}: current-field-mapping-unavailable");
            var field = fields[mappedOrdinal - 1];
            keyColumn = prefix is not null ? $"CAST(SUBSTR({field},2) AS INTEGER)"
                : numericField ? $"CAST({field} AS INTEGER)" : field;
            if (prefix is not null) command.Parameters.AddWithValue("$prefix", prefix.Value.ToString());
        }
        command.CommandText = $"SELECT id,client_key,client_id,source_row,field_count,entry_key,value_raw,raw_text,{string.Join(',', fields)} FROM {ClientResourceSchema.Quote(table)} WHERE source_id=$id" +
            (section is null ? "" : " AND section_name=$section") +
            (keyColumn is null ? "" : $" AND {keyColumn}=$key") +
            (prefix is null ? "" : $" AND SUBSTR({fields[numericSourceColumn!.Value - 1]},1,1)=$prefix") +
            // A bare source_row lets SQLite prefer the (source_id,...row)
            // ordering index and scan an entire source for one client ID.
            // Unary + preserves integer ordering but removes that ordering
            // index preference; the existing client_id index narrows first.
            (keyColumn == "client_id" ? " ORDER BY +source_row;" : " ORDER BY source_row;");
        if (keyColumn is not null) command.Parameters.AddWithValue("$key", key!);
        var result = new List<ClientResourceRow>();
        using (var reader = command.ExecuteReader())
            while (reader.Read())
            {
                var count = reader.GetInt32(4);
                var values = new string[count];
                for (var i = 0; i < Math.Min(count, fields.Count); i++) values[i] = reader.GetString(i + 8);
                result.Add(new ClientResourceRow(reader.GetInt64(0), reader.GetString(1),
                    reader.IsDBNull(2) ? null : (uint)reader.GetInt64(2), reader.GetInt32(3),
                    values,
                    Text(reader, 5), Text(reader, 6), Text(reader, 7)));
            }
        foreach (var row in result.Where(row => row.Fields.Length > fields.Count))
        {
            command.CommandText = "SELECT field_ordinal,value FROM source_extra_fields WHERE source_id=$id AND source_row=$row" +
                (section is null ? "" : " AND section_name=$section") + " ORDER BY field_ordinal;";
            command.Parameters.Clear();
            command.Parameters.AddWithValue("$id", sourceId);
            command.Parameters.AddWithValue("$row", row.SourceRow);
            if (section is not null) command.Parameters.AddWithValue("$section", section);
            using var extra = command.ExecuteReader();
            var overflowOrdinal = fields.Count;
            while (extra.Read())
            {
                if (overflowOrdinal >= row.Fields.Length || extra.GetInt32(0) != overflowOrdinal + 1)
                    throw new InvalidDataException("Overflow field sequence differs.");
                row.Fields[overflowOrdinal++] = extra.GetString(1);
            }
            if (overflowOrdinal != row.Fields.Length) throw new InvalidDataException("Missing overflow fields.");
        }
        return result;
#else
        throw new InvalidOperationException("The Data directory is required.");
#endif
    }

#if HXSY_SQLITE_COMPATIBILITY
    private SqliteConnection Open()
    {
        var connection = ClientDataImporter.Connect(databasePath, SqliteOpenMode.ReadOnly, pooling: true);
        try
        {
            ClientDataImporter.ValidateIdentity(connection, expectedGameSha256, expectedPackageIndexSha256);
            using var version = connection.CreateCommand();
            version.CommandText = "PRAGMA user_version;";
            if (Convert.ToInt32(version.ExecuteScalar()) != ClientResourceSchema.Version)
                throw new InvalidDataException("Resource/scene queries require the complete reference schema.");
            return connection;
        }
        catch
        {
            connection.Dispose();
            throw;
        }
    }

    private static string? Text(SqliteDataReader reader, int index) => reader.IsDBNull(index) ? null : reader.GetString(index);
#endif
}
