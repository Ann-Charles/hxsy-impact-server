using System.Text;
using Impact.Server.Persistence.ClientData;
using Microsoft.Data.Sqlite;

internal static class ClientDataTests
{
    public static Task Run()
    {
        var directory = Path.Combine("work", "tmp", "tests", "client-data-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, "reference.db");
        var items = Table("C_Item.ini", 69, [(4294967295u, "多行\r\n名字\n末行"), (7u, "缺少翻译")], 7);
        var biology = Table("C_Biology.ini", 71, [(7u, "同 ID 的 NPC")], 5);
        var translatedItems = Table("T_Item_cn.ini", 3, [(4294967295u, "中文名"), (99u, "无主表文本")], 1);
        var translatedBiology = Table("T_Biology_cn.ini", 2, [(7u, "中文 NPC")], 1);
        var mission = Table("C_Mission.ini", 30, [(1u, "任務")], 2);
        var map = Table("C_Node.ini", 89, [(1u, "地圖")], 1);
        var partner = Table("C_Partner.ini", 137, [(1u, "瓦爾基麗")], 4);
        var translatedPartner = ClientDatasetLoader.Parse("T_Partner_cn.ini",
            Encoding.UTF8.GetBytes("V.1|6|1|4|5|8|128|129|1|翼盔英灵|瓦尔基丽|描述|||"), translation: true);
        Require(translatedPartner.Records.Count == 1 && translatedPartner.Records[0].Id == 1 &&
            translatedPartner.TranslationLayout![2] == "5", "Translation mapping collided with real ID 1.");
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        var transportFields = new string[17];
        Array.Fill(transportFields, "");
        transportFields[0] = "1";
        transportFields[1] = "聖城";
        var transport = ClientDatasetLoader.Parse("C_Transport.ini",
            Encoding.GetEncoding(950).GetBytes("V.1|17|" + string.Join('|', transportFields) + "|"), "big5");
        Require(transport.Records[0].Fields[1] == "聖城", "Big5 field changed.");
        var spell = Table("C_Spell.ini", 87, [(7u, "技能原值\n第二行")], 1);
        var enchant = Table("C_Enchant.ini", 63, [(7u, "效果原值")], 1);
        var dataset = new ClientDataset("synthetic", new string('a', 64), new string('b', 64), "{}",
            [items, biology, translatedItems, translatedBiology, mission, map, partner, translatedPartner, transport, spell, enchant]);
        var report = ClientDataImporter.Create(path, dataset);
        Require(report.ItemsWithoutTranslation == 1 && report.ItemTranslationsWithoutBase == 1,
            "Unmatched translations were merged, dropped, or counted incorrectly.");
        var catalog = new ClientDataCatalog(path, dataset.GameSha256, dataset.PackageIndexSha256);
        Require(catalog.GetItem(uint.MaxValue)?.NameCn == "中文名", "Unsigned ID was changed.");
        Require(catalog.GetItem(7)?.NameBase == "缺少翻译" && catalog.GetItem(7)?.NameCn is null,
            "Missing translation was assigned to the wrong ID.");
        Require(catalog.GetBiology(7)?.NameCn == "中文 NPC", "Item and biology IDs collided.");
        Require(catalog.GetItem(uint.MaxValue)!.RawFields[7] == "多行\r\n名字\n末行", "Multiline field changed.");
        Require(catalog.GetItem(123) is null, "Unknown ID was fabricated.");
        Require(catalog.GetMission(1)?.NameBase == "任務" && catalog.GetMap(1)?.NameBase == "地圖" &&
            catalog.GetPartner(1)?.NameCn == "瓦尔基丽", "Task/map/partner views changed original IDs or names.");
        Expect<InvalidDataException>(() => new ClientDataCatalog(path, new string('c', 64), dataset.PackageIndexSha256).GetItem(7));
        Expect<InvalidDataException>(() => new ClientDataCatalog(path, dataset.GameSha256, new string('c', 64)).GetItem(7));
        var before = ClientDatasetLoader.Hash(File.ReadAllBytes(path));
        Expect<IOException>(() => ClientDataImporter.Create(path, dataset));
        Require(before == ClientDatasetLoader.Hash(File.ReadAllBytes(path)), "Existing database was modified.");
        using (var readOnly = Open(path, SqliteOpenMode.ReadOnly))
        {
            using var query = readOnly.CreateCommand();
            query.CommandText = "SELECT count(*) FROM sqlite_master WHERE type='table' AND name='records';";
            Require(Convert.ToInt32(query.ExecuteScalar()) == 0, "Records were still stored in a shared JSON table.");
            query.CommandText = "SELECT s.field_002,e.field_002 FROM spell_definitions s JOIN enchant_definitions e ON e.id=s.id WHERE s.id=7;";
            using (var skills = query.ExecuteReader())
                Require(skills.Read() && skills.GetString(0) == "技能原值\n第二行" && skills.GetString(1) == "效果原值",
                    "Same numeric skill/effect ID collided or multiline field changed.");
            query.CommandText = "SELECT id FROM items WHERE required_level>=100 AND item_type=3;";
            Require(Convert.ToInt64(query.ExecuteScalar()) == uint.MaxValue, "Numeric filters used lexical comparison.");
            query.CommandText = "SELECT stack_limit_raw,stack_limit FROM item_definitions WHERE id=4294967295;";
            using (var raw = query.ExecuteReader())
            {
                Require(raw.Read() && raw.GetString(0) == "0002" && raw.GetInt32(1) == 2, "Raw numeric formatting changed.");
            }
            query.CommandText = "SELECT item_type FROM item_definitions WHERE id=7;";
            Require(query.ExecuteScalar() is DBNull, "Invalid numeric input became a fabricated zero.");
            query.CommandText = "SELECT meaning_status FROM field_dictionary WHERE source_table='C_Item.ini' AND source_column=2;";
            Require((string?)query.ExecuteScalar() == "unverified", "Unknown field semantics were invented.");
            using var write = readOnly.CreateCommand();
            write.CommandText = "DELETE FROM item_definitions;";
            Expect<SqliteException>(() => write.ExecuteNonQuery());
        }
        // Numeric duplicates, even differently formatted, must fail before an output is published.
        var fields = items.Records[1].Fields.ToArray();
        fields[0] = "007";
        var duplicate = dataset with
        {
            Tables = [items with { Records = [.. items.Records, new ClientRecord(7, fields)] },
                biology,
                translatedItems,
                translatedBiology]
        };
        var failedPath = Path.Combine(directory, "failed.db");
        Expect<SqliteException>(() => ClientDataImporter.Create(failedPath, duplicate));
        Require(!File.Exists(failedPath), "Partial failed import was published.");
        Expect<InvalidDataException>(() => ClientDatasetLoader.Parse("T_Biology_cn.ini",
            Encoding.UTF8.GetBytes("V.1|2|\r\n7|A|\r\n007|B|\r\n")));
        var publishedPath = Path.Combine(directory, "published.db");
        var partial = dataset with { Tables = dataset.Tables.Where(table => table.Name != "C_Spell.ini").ToArray() };
        ClientDataImporter.Publish(publishedPath, partial);
        ClientDataImporter.Publish(publishedPath, dataset);
        Require(ClientDataImporter.Verify(publishedPath, dataset).Tables.Count == dataset.Tables.Count,
            "Supplementing tables did not update the existing database.");
        var publishedHash = ClientDatasetLoader.Hash(File.ReadAllBytes(publishedPath));
        Expect<InvalidDataException>(() => ClientDataImporter.Publish(publishedPath, partial));
        Expect<InvalidDataException>(() => ClientDataImporter.Publish(publishedPath,
            dataset with { GameSha256 = new string('c', 64) }));
        Expect<InvalidDataException>(() => ClientDataImporter.Publish(publishedPath,
            dataset with { PackageIndexSha256 = new string('c', 64) }));
        Expect<InvalidDataException>(() => ClientDataImporter.Publish(publishedPath,
            dataset with { Tables = dataset.Tables.Select(table => table.Name == items.Name ? table with { Sha256 = new string('d', 64) } : table).ToArray() }));
        var failedReplacement = dataset with
        {
            Tables = dataset.Tables.Select(table => table.Name == items.Name ? duplicate.Tables[0] : table).ToArray()
        };
        Expect<SqliteException>(() => ClientDataImporter.Publish(publishedPath, failedReplacement));
        File.WriteAllText(publishedPath + "-wal", "active");
        Expect<IOException>(() => ClientDataImporter.Publish(publishedPath, dataset));
        File.Delete(publishedPath + "-wal");
        Require(publishedHash == ClientDatasetLoader.Hash(File.ReadAllBytes(publishedPath)),
            "Rejected or failed replacement changed the existing database.");
        Require(!Directory.EnumerateFiles(directory).Any(file => file.EndsWith(".replacement", StringComparison.Ordinal) ||
            file.EndsWith(".building", StringComparison.Ordinal)), "Failed replacement left build files behind.");
        var businessPath = Path.Combine(directory, "business.db");
        using (var business = Open(businessPath, SqliteOpenMode.ReadWriteCreate))
        {
            using var create = business.CreateCommand();
            create.CommandText = "CREATE TABLE characters(id INTEGER PRIMARY KEY); INSERT INTO characters VALUES(7);";
            create.ExecuteNonQuery();
        }
        var businessHash = ClientDatasetLoader.Hash(File.ReadAllBytes(businessPath));
        Expect<InvalidDataException>(() => ClientDataImporter.Publish(businessPath, dataset));
        Require(businessHash == ClientDatasetLoader.Hash(File.ReadAllBytes(businessPath)), "Business database was overwritten.");
        // Corrupt one field under the same ID; a count-only check would miss this.
        using (var writable = Open(path, SqliteOpenMode.ReadWrite))
        {
            using var mutate = writable.CreateCommand();
            mutate.CommandText = "UPDATE item_definitions SET name_base='changed' WHERE id=7;";
            mutate.ExecuteNonQuery();
        }
        Expect<InvalidDataException>(() => ClientDataImporter.Verify(path, dataset));
        return Task.CompletedTask;
    }

    private static ClientTable Table(string name, int columns, (uint Id, string Name)[] rows, int nameColumn)
    {
        var records = rows.Select(row =>
        {
            var fields = Enumerable.Repeat("", columns).ToArray();
            fields[0] = row.Id.ToString(System.Globalization.CultureInfo.InvariantCulture);
            fields[nameColumn] = row.Name;
            if (name == "C_Item.ini")
            {
                fields[8] = row.Id == uint.MaxValue ? "3" : "invalid";
                fields[13] = row.Id == uint.MaxValue ? "100" : "20";
                fields[27] = row.Id == uint.MaxValue ? "0002" : "";
            }
            return fields;
        }).ToArray();
        var raw = "\uFEFFV.1|" + columns + "|\r\n" +
            string.Join("\r\n", records.Select(fields => string.Join('|', fields) + "|")) + "\r\n";
        return ClientDatasetLoader.Parse(name, Encoding.UTF8.GetBytes(raw));
    }

    private static SqliteConnection Open(string path, SqliteOpenMode mode)
    {
        var connection = new SqliteConnection(new SqliteConnectionStringBuilder
        { DataSource = path, Mode = mode, Pooling = false, ForeignKeys = true }.ToString());
        connection.Open();
        return connection;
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
