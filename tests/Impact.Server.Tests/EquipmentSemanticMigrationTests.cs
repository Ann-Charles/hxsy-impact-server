using Impact.Server.Domain;
using Impact.Server.Persistence.ClientData;
using Microsoft.Data.Sqlite;

internal static class EquipmentSemanticMigrationTests
{
    internal static Task Run()
    {
        const string index = "0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388";
        string[] sources = ["C_Item.ini", "C_ItemMall.ini", "C_SpellFormula.ini"];
        using var temporary = new SqliteTestDirectory("equipment-semantic-migration");
        string path = Path.Combine(temporary.Path, "reference.db");
        using (var db = new SqliteConnection($"Data Source={path};Pooling=False"))
        {
            db.Open(); using var command = db.CreateCommand();
            command.CommandText = "ATTACH DATABASE $reference AS reference;";
            command.Parameters.AddWithValue("$reference", Path.GetFullPath("work/runtime/sqlite/impact_client_18_0_1_58.db"));
            command.ExecuteNonQuery(); command.Parameters.Clear();
            command.CommandText = """
                CREATE TABLE dataset AS SELECT * FROM reference.dataset;
                CREATE TABLE source_tables AS SELECT * FROM reference.source_tables WHERE table_name IN ('C_Item.ini','C_ItemMall.ini','C_SpellFormula.ini');
                CREATE TABLE source_layouts AS SELECT * FROM reference.source_layouts WHERE source_id IN (SELECT id FROM source_tables);
                CREATE TABLE source_payloads AS SELECT * FROM reference.source_payloads WHERE source_id IN (SELECT id FROM source_tables);
                CREATE TABLE field_dictionary AS SELECT * FROM reference.field_dictionary WHERE source_id IN (SELECT id FROM source_tables);
                CREATE TABLE data_item AS SELECT * FROM reference.data_item LIMIT 2;
                CREATE TABLE data_item_mall AS SELECT * FROM reference.data_item_mall LIMIT 2;
                CREATE TABLE data_spell_formula AS SELECT * FROM reference.data_spell_formula LIMIT 2;
                PRAGMA user_version=5; PRAGMA application_id=1213748036;
                """;
            command.ExecuteNonQuery();
        }
        var resources = new ClientResourceCatalog(path, PlayerCombatCacheSnapshot.ClientSha256, index);
        var before = sources.ToDictionary(s => s, s => resources.GetAll(s).Select(r => string.Join('|', r.Fields)).ToArray());
        ClientSemanticFieldNames.RefreshSources(path, PlayerCombatCacheSnapshot.ClientSha256, index, sources);
        if (ClientSemanticFieldNames.RefreshSources(path, PlayerCombatCacheSnapshot.ClientSha256, index, sources) != 0)
            throw new InvalidOperationException("Equipment semantic migration is not idempotent.");
        foreach (string source in sources)
            if (!before[source].SequenceEqual(resources.GetAll(source).Select(r => string.Join('|', r.Fields))))
                throw new InvalidOperationException("Equipment semantic migration changed source values.");
        using (var db = new SqliteConnection($"Data Source={path};Pooling=False"))
        {
            db.Open(); using var command = db.CreateCommand();
            command.CommandText = "SELECT count(*) FROM field_dictionary WHERE (source_table IN ('C_Item.ini','C_ItemMall.ini') AND source_column IN (16,17) OR source_table='C_SpellFormula.ini' AND source_column IN (21,22)) AND meaning_status='confirmed' AND sql_column NOT GLOB 'field_[0-9]*';";
            if ((long)command.ExecuteScalar()! != 6) throw new InvalidOperationException("Equipment confirmed fields remain anonymous.");
        }
        temporary.Complete(); return Task.CompletedTask;
    }
}
