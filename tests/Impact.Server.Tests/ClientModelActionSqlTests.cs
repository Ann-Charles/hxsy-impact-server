using System.Text;
using Impact.Server.Persistence.ClientData;
using Microsoft.Data.Sqlite;

internal static class ClientModelActionSqlTests
{
    public static Task Run()
    {
        using var directory = new SqliteTestDirectory("model-action-sql-tests");
        var path = Path.Combine(directory.Path, "reference.db");
        var game = new string('a', 64); var index = new string('b', 64);
        var text = Encoding.UTF8.GetBytes("[INFO]\nVersion=104\n[Table]\n");
        var source = new ClientResourceSource("BiologyList.ini", "config", "data/db/BiologyList.ini", "0000000000000001",
            ClientDatasetLoader.Hash(text), "utf-8-sig", null, text, ClientResourceDatasetLoader.Parse("BiologyList.ini", "config", text));
        var dataset = new ClientResourceDataset("synthetic-model-sql", game, index, "{}", [source], []);
        ClientResourceImporter.Publish(path, dataset);
        ClientKfmResourceImporter.Publish(path, game, index, [Input("biology/a.kfm", Payload()), Input("biology/b.kfm", Payload()), Input("biology/bad.kfm", Payload(duplicate: true))]);
        Require(Scalar(path, "SELECT count(*) FROM model_actions;") == 4, "Model-scoped duplicate action IDs were not preserved.");
        Require(Scalar(path, "SELECT count(*) FROM model_action_sources WHERE parse_status='invalid_payload';") == 1, "Invalid model was not isolated.");
        var catalog = new ClientModelActionCatalog(new ClientResourceCatalog(path, game, index));
        Require(catalog.Get("biology/a.kfm").Definition?.FindAction(1020)?.SequenceId == 7
            && catalog.Get("biology/bad.kfm").IssueKind == ModelActionIssueKind.InvalidPayload
            && catalog.Issues.Count == 1, "SQL catalog lost typed fields or isolated invalid-source status.");
        var original = Rows(path);
        Execute(path, "DROP TABLE model_actions; DROP TABLE model_action_sources; DROP TABLE model_action_fields; DROP TABLE model_action_metadata;");
        Expect<InvalidDataException>(() => ClientModelActionImporter.Materialize(path, new string('c', 64), index));
        Require(Scalar(path, "SELECT count(*) FROM sqlite_master WHERE name='model_actions';") == 0, "Wrong identity left a partial migration.");
        using (var pinnedReader = Open(path))
        using (var readTransaction = pinnedReader.BeginTransaction(deferred: true))
        {
            using var query = pinnedReader.CreateCommand();
            query.Transaction = readTransaction;
            query.CommandText = "SELECT count(*) FROM model_resources;";
            _ = query.ExecuteScalar();
            Expect<SqliteException>(() => ClientModelActionImporter.Materialize(path, game, index));
            readTransaction.Rollback();
        }
        Require(Scalar(path, "SELECT count(*) FROM sqlite_master WHERE name='model_actions';") == 0, "Pinned read snapshot left a partially committed action extension.");
        var report = ClientModelActionImporter.Materialize(path, game, index);
        Require(report is { Models: 3, Actions: 4, InvalidModels: 1, AddedModels: 3 } && Rows(path) == original, "Legacy archive migration changed action fields or IDs.");
        var before = ClientDatasetLoader.Hash(File.ReadAllBytes(path));
        Require(ClientModelActionImporter.Materialize(path, game, index).AddedModels == 0
            && ClientDatasetLoader.Hash(File.ReadAllBytes(path)) == before, "Idempotent migration modified the database.");
        Expect<SqliteException>(() => Execute(path, "INSERT INTO model_actions(model_resource_id,action_id,kf_path,sequence_index,source_byte_offset,source_byte_length) SELECT model_resource_id,action_id,kf_path,sequence_index,999,1 FROM model_actions LIMIT 1;"));
        Expect<SqliteException>(() => Execute(path, "INSERT INTO model_actions(model_resource_id,action_id,kf_path,sequence_index,source_byte_offset,source_byte_length) VALUES(9999,1,'x.kf',0,0,1);"));
        Execute(path, "UPDATE sqlite_sequence SET seq=1000 WHERE name='model_actions'; UPDATE sqlite_sequence SET seq=100 WHERE name='model_action_sources';");
        ClientResourceImporter.Publish(path, dataset);
        Require(Rows(path) == original && Scalar(path, "SELECT seq FROM sqlite_sequence WHERE name='model_actions';") == 1000
            && Scalar(path, "SELECT seq FROM sqlite_sequence WHERE name='model_action_sources';") == 100, "Rebuild lost actions, IDs or reserved sequences.");
        ClientKfmResourceImporter.Publish(path, game, index, [Input("biology/c.kfm", Payload())]);
        Require(Scalar(path, "SELECT count(*) FROM model_actions WHERE id>1000;") == 2
            && Rows(path, "WHERE a.id<=1000") == original, "Append recycled IDs or changed existing actions.");
        using (var locked = Open(path))
        using (var transaction = locked.BeginTransaction(deferred: false))
        {
            Expect<SqliteException>(() => ClientModelActionImporter.Materialize(path, game, index));
            transaction.Rollback();
        }
        Execute(path, "UPDATE model_actions SET sequence_index=99 WHERE id=(SELECT min(id) FROM model_actions);");
        Expect<InvalidDataException>(() => ClientModelActionImporter.Materialize(path, game, index));
        Expect<InvalidDataException>(() => new ClientModelActionCatalog(new ClientResourceCatalog(path, game, index)));
        Expect<InvalidDataException>(() => ClientResourceImporter.Publish(path, dataset));
        directory.Complete();
        Console.WriteLine("PASS model action SQL migration, model scope, constraints, immutable IDs, rebuild, append, rollback, lock and tamper checks");
        return Task.CompletedTask;
    }

    private static string Rows(string path, string where = "")
    {
        using var connection = Open(path);
        using var command = connection.CreateCommand();
        command.CommandText = $"SELECT a.id,r.virtual_path,a.action_id,a.kf_path,a.sequence_index,a.source_byte_offset,a.source_byte_length FROM model_actions a JOIN model_resources r ON r.id=a.model_resource_id {where} ORDER BY a.id;";
        using var reader = command.ExecuteReader();
        var rows = new List<string>();
        while (reader.Read()) rows.Add(string.Join('|', Enumerable.Range(0, reader.FieldCount).Select(i => reader.GetValue(i).ToString())));
        return string.Join('\n', rows);
    }

    private static byte[] Payload(bool duplicate = false)
    {
        using var stream = new MemoryStream(); using var writer = new BinaryWriter(stream, Encoding.ASCII, leaveOpen: true);
        writer.Write(Encoding.ASCII.GetBytes(";Gamebryo KFM File Version 2.2.0.0b\n")); writer.Write((byte)1);
        Text(writer, "MODEL.nif"); Text(writer, "Scene Root");
        for (var i = 0; i < 4; i++) writer.Write(0);
        writer.Write(2);
        writer.Write(1020); Text(writer, "different.kf"); writer.Write(7); writer.Write(0);
        writer.Write(duplicate ? 1020 : 1120); Text(writer, "second.kf"); writer.Write(3); writer.Write(0);
        writer.Write(0); writer.Flush(); return stream.ToArray();
    }
    private static void Text(BinaryWriter writer, string value) { var bytes = Encoding.ASCII.GetBytes(value); writer.Write(bytes.Length); writer.Write(bytes); }
    private static ClientKfmResourceInput Input(string path, byte[] bytes) => new(path,
        ClientKfmPrefixReader.ModelResourceHash(path), ClientDatasetLoader.Hash(bytes), "synthetic/container", new string('c', 64),
        0, 1, bytes.Length, "00000000", "00000000", bytes);
    private static SqliteConnection Open(string path)
    {
        var connection = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = path, Mode = SqliteOpenMode.ReadWrite, ForeignKeys = true, Pooling = false }.ToString());
        connection.Open(); return connection;
    }
    private static void Execute(string path, string sql) { using var connection = Open(path); using var command = connection.CreateCommand(); command.CommandText = sql; command.ExecuteNonQuery(); }
    private static long Scalar(string path, string sql) { using var connection = Open(path); using var command = connection.CreateCommand(); command.CommandText = sql; return Convert.ToInt64(command.ExecuteScalar()); }
    private static void Require(bool value, string detail) { if (!value) throw new InvalidOperationException(detail); }
    private static void Expect<T>(Action action) where T : Exception
    {
        try { action(); } catch (T) { return; }
        throw new InvalidOperationException($"Expected {typeof(T).Name}.");
    }
}
