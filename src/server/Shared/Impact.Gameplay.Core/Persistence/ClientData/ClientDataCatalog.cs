using System.Text.Json;

namespace Impact.Server.Persistence.ClientData;

public sealed record ClientDefinition(uint Id, string NameBase, string? NameCn, string[] RawFields);

public sealed class ClientDataCatalog(string databasePath, string expectedGameSha256, string expectedPackageIndexSha256)
{
    private readonly ClientResourceCatalog? fileResources;

    public ClientDataCatalog(ClientResourceCatalog resources)
        : this(resources.DatabasePath, resources.GameSha256, resources.PackageIndexSha256)
        => fileResources = resources.Files is null ? null : resources;

    public ClientDefinition? GetItem(uint id) => Get("items", "C_Item.ini", id);
    public ClientDefinition? GetBiology(uint id) => Get("biology", "C_Biology.ini", id);
    public ClientDefinition? GetMission(uint id) => Get("missions", "C_Mission.ini", id);
    public ClientDefinition? GetMap(uint id) => Get("maps", "C_Node.ini", id);
    public ClientDefinition? GetPartner(uint id) => Get("partners", "C_Partner.ini", id);

    private ClientDefinition? Get(string view, string source, uint id)
    {
        if (fileResources is { } resources) return ReadDefinition(resources, source, id);
#if HXSY_SQLITE_COMPATIBILITY
        using var connection = ClientDataImporter.Connect(databasePath, Microsoft.Data.Sqlite.SqliteOpenMode.ReadOnly, pooling: true);
        ClientDataImporter.ValidateIdentity(connection, expectedGameSha256, expectedPackageIndexSha256);
        using var command = connection.CreateCommand();
        command.CommandText = "PRAGMA user_version;";
        var version = Convert.ToInt32(command.ExecuteScalar());
        var relational = version >= 3;
        var layout = ClientRelationalSchema.Get(source);
        var projection = layout.Projection;
        var fieldCount = layout.Fields.Length;
        if (version >= ClientResourceSchema.Version)
        {
            using var fields = connection.CreateCommand();
            // The full resource schema indexes source_id/section/source_column.
            // Filtering its source_table text instead scans every resource field.
            fields.CommandText = """
                SELECT sql_column FROM field_dictionary
                WHERE source_id=(SELECT id FROM source_tables WHERE table_name=$source)
                    AND section_name='' ORDER BY source_column;
                """;
            fields.Parameters.AddWithValue("$source", source);
            using var mapping = fields.ExecuteReader();
            var columns = new List<string>();
            while (mapping.Read()) columns.Add(ClientResourceSchema.Quote(mapping.GetString(0)));
            if (columns.Count != fieldCount) throw new InvalidDataException("Definition field mapping differs.");
            projection = string.Join(',', columns);
        }
        var clientId = version >= ClientResourceSchema.Version ? "client_id" : "id";
        // View is selected internally, never supplied by a caller.
        command.CommandText = $"SELECT {clientId},name_base,name_cn,{(relational ? projection : "raw_fields_json")} FROM {view} WHERE {clientId}=$id;";
        command.Parameters.AddWithValue("$id", (long)id);
        using var reader = command.ExecuteReader();
        if (!reader.Read()) return null;
        var definition = new ClientDefinition((uint)reader.GetInt64(0), reader.GetString(1),
            reader.IsDBNull(2) ? null : reader.GetString(2),
            relational ? Enumerable.Range(0, fieldCount).Select(i => reader.GetString(i + 3)).ToArray()
                : JsonSerializer.Deserialize<string[]>(reader.GetString(3))!);
        if (reader.Read()) throw new InvalidDataException("Client definition ID is ambiguous.");
        return definition;
#else
        return ReadDefinition(ClientResourceCatalog.OpenDirectory(databasePath, expectedGameSha256, expectedPackageIndexSha256), source, id);
#endif
    }

    private static ClientDefinition? ReadDefinition(ClientResourceCatalog resources, string source, uint id)
    {
        var layout = ClientRelationalSchema.Get(source);
        if (resources.GetSourceInfo(source)?.ColumnCount != layout.Fields.Length)
            throw new InvalidDataException("Definition field mapping differs.");
        var rows = resources.GetByClientId(source, id);
        if (rows.Count == 0) return null;
        if (rows.Count != 1) throw new InvalidDataException("Client definition ID is ambiguous.");

        var nameColumn = Array.IndexOf(layout.Fields, "name_base");
        var translation = "T_" + source[2..^4] + "_cn.ini";
        var name = resources.GetByClientId(translation, id).FirstOrDefault()?.Fields.ElementAtOrDefault(source == "C_Partner.ini" ? 2 : 1);
        return new(id, rows[0].Fields[nameColumn], name, rows[0].Fields);
    }
}
