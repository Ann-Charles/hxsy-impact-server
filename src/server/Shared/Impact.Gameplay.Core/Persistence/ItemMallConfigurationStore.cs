using System.Text.Json;
using Impact.Server.Domain;
using Impact.Server.Protocol;
using Impact.Persistence.Contracts;

namespace Impact.Server.Persistence;

public sealed record ManagedMallConfiguration(long Revision, MallTreeConfiguration Tree, MallActivityConfiguration Activities);

public sealed partial class ItemMallManagementStore
{
    // Additive schema extension: keep existing product, archive and audit tables intact.
    private static void InitializeConfiguration(BusinessConnection connection, BusinessTransaction transaction)
    {
        using var command = connection.CreateCommand(); command.Transaction = transaction;
        command.CommandText = "CREATE TABLE IF NOT EXISTS mall_configuration(section TEXT PRIMARY KEY,value_json TEXT NOT NULL CHECK(json_valid(value_json)));";
        command.ExecuteNonQuery();
        InitializeConfigurationRows(connection, transaction);
    }

    internal static void InitializeConfigurationRows(BusinessConnection connection, BusinessTransaction transaction)
    {
        using var command = connection.CreateCommand(); command.Transaction = transaction;
        command.CommandText = "SELECT count(*) FROM mall_configuration WHERE section='tree';";
        var hadTree = (long)command.ExecuteScalar()! != 0;
        foreach (var entry in new[] { ("tree", JsonSerializer.Serialize(MallTreeConfiguration.Default())), ("activities", JsonSerializer.Serialize(MallActivityConfiguration.Empty())) })
        {
            command.CommandText = "INSERT INTO mall_configuration VALUES(@key,@value) ON CONFLICT DO NOTHING;";
            command.Parameters.Clear(); command.Parameters.AddWithValue("@key", entry.Item1); command.Parameters.AddJson("@value", entry.Item2);
            command.ExecuteNonQuery();
        }
        command.Parameters.Clear();
        command.CommandText = "SELECT count(*) FROM mall_configuration WHERE section='tree-layout-version';";
        if ((long)command.ExecuteScalar()! == 0)
        {
            var tree = ReadConfiguration<MallTreeConfiguration>(connection, transaction, "tree");
            var missing = MallTreeConfiguration.Default().Nodes.Where(n => n.Category % 100 == 9 &&
                !tree.Nodes.Any(existing => existing.Category == n.Category && existing.Page == n.Page)).ToArray();
            if (hadTree && missing.Length != 0)
            {
                tree = tree with { Nodes = tree.Nodes.Concat(missing).ToArray() };
                WriteConfiguration(connection, transaction, "tree", tree, Revision(connection, transaction) + 1, "补入当前客户端商品筛选控件节点，保留已有目录配置");
            }
            command.CommandText = "INSERT INTO mall_configuration VALUES('tree-layout-version','2');";
            command.ExecuteNonQuery();
        }
    }
    private static T ReadConfiguration<T>(BusinessConnection connection, BusinessTransaction transaction, string section, string prefix = "")
    {
        using var command = connection.CreateCommand(); command.Transaction = transaction;
        command.CommandText = $"SELECT value_json FROM {prefix}mall_configuration WHERE section=@section;";
        command.Parameters.AddWithValue("@section", section);
        return JsonSerializer.Deserialize<T>((string)command.ExecuteScalar()!) ?? throw new InvalidDataException("商城配置无效。");
    }
    public ManagedMallConfiguration Configuration()
    {
        if (DatabasePath.Archive is { } archive)
            return archive.Invoke<ManagedMallConfiguration>(ArchiveBusinessOperation.MallConfigurationRead, new { });
        using var connection = Open(); using var transaction = connection.BeginTransaction();
        return new(Revision(connection, transaction), ReadConfiguration<MallTreeConfiguration>(connection, transaction, "tree"),
            ReadConfiguration<MallActivityConfiguration>(connection, transaction, "activities"));
    }
    public long SaveTree(MallTreeConfiguration tree, long expectedRevision, string reason)
    {
        tree.Validate();
        if (DatabasePath.Archive is { } archive)
        {
            var committed = archive.Invoke<long>(ArchiveBusinessOperation.MallTreeUpdate, new { tree, expectedRevision, reason });
            RefreshCommittedCatalog();
            return committed;
        }
        return SaveConfiguration("tree", tree, expectedRevision, reason);
    }
    public long SaveActivities(MallActivityConfiguration activities, long expectedRevision, string reason)
    {
        activities.Validate();
        if (DatabasePath.Archive is { } archive)
        {
            var committed = archive.Invoke<long>(ArchiveBusinessOperation.MallActivitiesUpdate, new { activities, expectedRevision, reason });
            RefreshCommittedCatalog();
            return committed;
        }
        return SaveConfiguration("activities", activities, expectedRevision, reason);
    }
    private long SaveConfiguration<T>(string section, T value, long expectedRevision, string reason)
    {
        ValidateReason(reason);
        using var connection = Open(); using var transaction = connection.BeginTransaction();
        var revision = RequireRevision(connection, transaction, expectedRevision);
        WriteConfiguration(connection, transaction, section, value, revision + 1, reason);
        transaction.Commit(); RefreshCommittedCatalog(); return revision + 1;
    }
    private static void WriteConfiguration<T>(BusinessConnection connection, BusinessTransaction transaction, string section, T value, long revision, string reason)
    {
        using var command = connection.CreateCommand(); command.Transaction = transaction;
        command.CommandText = "SELECT value_json FROM mall_configuration WHERE section=@section;";
        command.Parameters.AddWithValue("@section", section); var before = (string)command.ExecuteScalar()!;
        var after = JsonSerializer.Serialize(value);
        command.CommandText = "UPDATE mall_configuration SET value_json=@value WHERE section=@section;";
        command.Parameters.AddJson("@value", after); command.ExecuteNonQuery();
        Audit(connection, transaction, revision, "configure-" + section, reason, before, after);
    }
    public long ImportArchivedActivities(long expectedRevision, string reason)
    {
        ValidateReason(reason);
        if (DatabasePath.Archive is { } archive)
        {
            var committed = archive.Invoke<long>(ArchiveBusinessOperation.MallArchivedActivitiesImport, new { expectedRevision, reason });
            RefreshCommittedCatalog();
            return committed;
        }
        using var connection = Open(); using var transaction = connection.BeginTransaction();
        var revision = RequireRevision(connection, transaction, expectedRevision);
        var current = ReadConfiguration<MallActivityConfiguration>(connection, transaction, "activities");
        if (current.Alchemy.Length + current.Wish.Length + current.Hero.Length != 0)
            throw new ArgumentException("活动已配置，禁止重新导入覆盖维护内容。");
        byte[] Packet(int message)
        {
            using var command = connection.CreateCommand(); command.Transaction = transaction;
            command.CommandText = "SELECT payload FROM mall_capture_packets WHERE message_id=@message AND client_sha256=@hash ORDER BY imported_utc DESC,sha256 LIMIT 1;";
            command.Parameters.AddWithValue("@message", message); command.Parameters.AddWithValue("@hash", CurrentClientHash);
            return command.ExecuteScalar() as byte[] ?? throw new ArgumentException($"缺少当前样本商城采集S{message}。");
        }
        var activities = MallActivityImport.Alchemy(Packet(13481)) with { Hero = MallActivityImport.Hero(Packet(46458)) };
        WriteConfiguration(connection, transaction, "activities", activities, revision + 1, reason);
        transaction.Commit(); RefreshCommittedCatalog(); return revision + 1;
    }
}
