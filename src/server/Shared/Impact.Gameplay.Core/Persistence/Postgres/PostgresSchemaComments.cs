using System.Text;
using System.Text.RegularExpressions;
using Impact.Server.Domain;

namespace Impact.Server.Persistence.Postgres;

public sealed record PostgresColumnComment(string Name, string? Comment);
public sealed record PostgresObjectComment(string Schema, string Name, string Kind, string? Comment,
    IReadOnlyList<PostgresColumnComment> Columns);
public sealed record PostgresSchemaCommentReport(IReadOnlyList<PostgresObjectComment> Objects, int AddedComments)
{
    public int Tables => Objects.Count(item => item.Kind == "TABLE");
    public int Views => Objects.Count(item => item.Kind != "TABLE");
    public int Columns => Objects.Sum(item => item.Columns.Count);
    public int MissingObjectComments => Objects.Count(item => string.IsNullOrWhiteSpace(item.Comment));
    public int MissingColumnComments => Objects.Sum(item => item.Columns.Count(column => string.IsNullOrWhiteSpace(column.Comment)));
}

// Descriptions live with the reviewed PG schemas. Only pg_description metadata is written.
// Existing descriptions supplied by another author are preserved.
public static class PostgresSchemaComments
{
    private sealed record Definition(string Table, string? Column, string Kind, string Text)
    {
        internal string Key => Column is null ? Table : Table + "." + Column;
    }

    public static PostgresSchemaCommentReport Inspect(BusinessRuntimeSettings databases)
    {
        RequirePostgres(databases);
        using var db = BusinessDatabase.Open(databases.Business, readOnly: true);
        using var tx = db.BeginTransaction(readOnly: true);
        var objects = Read(db, tx, databases.Business.Schema!).Concat(Read(db, tx, databases.Mall.Schema!)).ToArray();
        tx.Commit();
        return new(objects, 0);
    }

    public static PostgresSchemaCommentReport Install(BusinessRuntimeSettings databases)
    {
        RequirePostgres(databases);
        using var db = BusinessDatabase.Open(databases.Business);
        using var tx = db.BeginTransaction();
        var business = Read(db, tx, databases.Business.Schema!);
        var mall = Read(db, tx, databases.Mall.Schema!);
        // Validate both inventories before issuing any COMMENT statements.
        var businessDefinitions = Definitions(mall: false);
        var mallDefinitions = Definitions(mall: true);
        ValidateCoverage(business, businessDefinitions);
        ValidateCoverage(mall, mallDefinitions);
        var added = Apply(db, tx, business, businessDefinitions) + Apply(db, tx, mall, mallDefinitions);
        var after = Read(db, tx, databases.Business.Schema!).Concat(Read(db, tx, databases.Mall.Schema!)).ToArray();
        var report = new PostgresSchemaCommentReport(after, added);
        if (report.MissingObjectComments != 0 || report.MissingColumnComments != 0)
            throw new InvalidDataException("PG schema descriptions remain incomplete; no comments were committed.");
        tx.Commit(); return report;
    }

    internal static void Install(BusinessConnection db, BusinessTransaction tx, string schema, bool mall = false)
    {
        var objects = Read(db, tx, schema);
        var definitions = Definitions(mall);
        // Fresh initialization applies comments only for objects that have a definition.
        // Tables such as inventory_item_lifetimes carry their own COMMENT statements from the
        // schema module, so an uncovered object is skipped instead of aborting the transaction.
        Apply(db, tx, objects, definitions);
    }

    private static void RequirePostgres(BusinessRuntimeSettings databases)
    {
        if (!databases.Business.IsPostgres || !databases.Mall.IsPostgres)
            throw new ArgumentException("Schema descriptions require the selected PostgreSQL business and mall targets.");
    }

    internal static void InstallMallLimits(BusinessConnection db, BusinessTransaction tx, string businessSchema, string mallSchema)
    {
        foreach (var pair in new[] { (Schema: businessSchema, Mall: false), (Schema: mallSchema, Mall: true) })
        {
            var tables = pair.Mall ? new[] { "mall_purchase_limit_rules", "mall_product_limit_bindings" }
                : new[] { "item_mall_purchase_limit_usage", "item_mall_order_limits" };
            var definitions = Definitions(pair.Mall).Values.Where(d => tables.Contains(d.Table, StringComparer.Ordinal));
            using var command = db.CreateCommand(); command.Transaction = tx;
            foreach (var definition in definitions)
            {
                var target = $"\"{pair.Schema}\".\"{definition.Table}\"" + (definition.Column is null ? "" : $".\"{definition.Column}\"");
                command.CommandText = $"COMMENT ON {definition.Kind} {target} IS '{definition.Text.Replace("'", "''", StringComparison.Ordinal)}';";
                command.ExecuteNonQuery();
            }
        }
    }

    private static PostgresObjectComment[] Read(BusinessConnection db, BusinessTransaction tx, string schema)
    {
        using var command = db.CreateCommand(); command.Transaction = tx;
        command.CommandText = """
            SELECT c.relname,c.relkind::text,obj_description(c.oid,'pg_class'),
                a.attname,col_description(c.oid,a.attnum)
            FROM pg_catalog.pg_class c JOIN pg_catalog.pg_namespace n ON n.oid=c.relnamespace
            LEFT JOIN pg_catalog.pg_attribute a ON a.attrelid=c.oid AND a.attnum>0 AND NOT a.attisdropped
            WHERE n.nspname=@schema AND c.relkind IN('r','p','v','m')
            ORDER BY c.relname,a.attnum;
            """;
        command.Parameters.AddWithValue("@schema", schema);
        using var reader = command.ExecuteReader();
        var objects = new List<PostgresObjectComment>();
        var columns = new List<PostgresColumnComment>();
        string? current = null; string? description = null; string kind = "TABLE";
        while (reader.Read())
        {
            var name = reader.GetString(0);
            if (current != name)
            {
                if (current is not null) objects.Add(new(schema, current, kind, description, columns.ToArray()));
                current = name; columns.Clear();
                kind = reader.GetString(1) switch { "v" => "VIEW", "m" => "MATERIALIZED VIEW", _ => "TABLE" };
                description = reader.IsDBNull(2) ? null : reader.GetString(2);
            }
            if (!reader.IsDBNull(3)) columns.Add(new(reader.GetString(3), reader.IsDBNull(4) ? null : reader.GetString(4)));
        }
        if (current is not null) objects.Add(new(schema, current, kind, description, columns.ToArray()));
        return objects.ToArray();
    }

    private static Dictionary<string, Definition> Definitions(bool mall)
    {
        var definitions = new Dictionary<string, Definition>(StringComparer.Ordinal);
        var resources = mall ? new[] { "comments-common.sql", "comments-mall.sql" }
            : new[] { "comments-common.sql", "comments-character.sql", "comments-assets.sql", "comments-costume.sql", "comments-config.sql", "comments-health-checkpoints.sql" };
        var pattern = new Regex(@"^COMMENT ON (?<kind>TABLE|VIEW|COLUMN) (?<table>[a-z_][a-z0-9_]*)(?:\.(?<column>[a-z_][a-z0-9_]*))? IS (?<literal>'(?:[^']|'')*');\s*$",
            RegexOptions.CultureInvariant);
        foreach (var resource in resources)
        {
            using var stream = typeof(PostgresSchemaComments).Assembly.GetManifestResourceStream(
                "Impact.Server.Persistence.Postgres.Schema." + resource)
                ?? throw new InvalidDataException($"PG comment resource is missing: {resource}.");
            using var reader = new StreamReader(stream);
            while (reader.ReadLine() is { } source)
            {
                var line = source.Trim();
                if (line.Length == 0 || line.StartsWith("--", StringComparison.Ordinal)) continue;
                var match = pattern.Match(line);
                if (!match.Success) throw new InvalidDataException($"Unrecognized PG comment definition in {resource}: {line}.");
                var kind = match.Groups["kind"].Value;
                var column = match.Groups["column"].Success ? match.Groups["column"].Value : null;
                if ((kind == "COLUMN") != (column is not null)) throw new InvalidDataException($"Invalid PG comment target in {resource}.");
                var literal = match.Groups["literal"].Value;
                Add(new(match.Groups["table"].Value, column, kind, literal[1..^1].Replace("''", "'", StringComparison.Ordinal)));
            }
        }
        if (!mall)
        {
            Add(new("character_profile_snapshots", null, "VIEW", "角色Profile只读投影；由核心业务列、明细表及剩余JSON重建协议/属性计算DTO，不保存第二份角色状态。"));
            Add(new("character_profile_snapshots", "character_id", "COLUMN", "角色ID，关联characters.id；一个已初始化角色对应一行投影。"));
            Add(new("character_profile_snapshots", "profile_json", "COLUMN", "即时重建的Profile JSON；核心字段以对应列/明细表为权威，货币另由character_currency_balances统一加载。"));
            Add(new("character_currency_summary", null, "VIEW", "角色货币只读便捷投影；权威为character_currency_balances，超过有符号64位范围的值不在本视图中截断或近似。"));
            Add(new("character_currency_summary", "character_id", "COLUMN", "角色ID，关联characters.id；货币余额按角色与账本类别查询。"));
            foreach (var currency in CurrentCurrencies.Definitions.Where(item => item.JsonPath is not null))
                Add(new("character_currency_summary", currency.FieldName, "COLUMN",
                    $"当前货币键{currency.Key}的{(currency.BalanceSource == CurrencyBalanceSource.GuildMember ? "公会成员快照" : "角色账本")}余额便捷投影；来源客户端名称文本ID={currency.NameTextClientId}；仅高32位为0时显示低32位，否则为NULL，完整余额须组合账本balance与balance_high。"));
        }
        return definitions;

        void Add(Definition definition)
        {
            if (string.IsNullOrWhiteSpace(definition.Text) || !definitions.TryAdd(definition.Key, definition))
                throw new InvalidDataException($"Empty or duplicate PG comment definition: {definition.Key}.");
        }
    }

    private static void ValidateCoverage(IReadOnlyList<PostgresObjectComment> objects, IReadOnlyDictionary<string, Definition> definitions)
    {
        var missing = new List<string>();
        foreach (var item in objects)
        {
            if (!definitions.TryGetValue(item.Name, out var definition) || definition.Kind != item.Kind) missing.Add(item.Schema + "." + item.Name);
            foreach (var column in item.Columns)
                if (!definitions.ContainsKey(item.Name + "." + column.Name)) missing.Add(item.Schema + "." + item.Name + "." + column.Name);
        }
        if (missing.Count != 0) throw new InvalidDataException("PG comment definitions are missing: " + string.Join(", ", missing));
    }

    private static int Apply(BusinessConnection db, BusinessTransaction tx, IReadOnlyList<PostgresObjectComment> objects,
        IReadOnlyDictionary<string, Definition> definitions)
    {
        var sql = new StringBuilder(); var count = 0;
        foreach (var item in objects)
        {
            if (string.IsNullOrWhiteSpace(item.Comment))
            {
                Append(item.Kind, Q(item.Schema) + "." + Q(item.Name), definitions[item.Name].Text);
            }
            foreach (var column in item.Columns)
                if (string.IsNullOrWhiteSpace(column.Comment))
                    Append("COLUMN", Q(item.Schema) + "." + Q(item.Name) + "." + Q(column.Name), definitions[item.Name + "." + column.Name].Text);
        }
        if (count == 0) return 0;
        using var command = db.CreateCommand(); command.Transaction = tx; command.CommandText = sql.ToString(); command.ExecuteNonQuery();
        return count;

        void Append(string kind, string target, string text)
        { sql.Append("COMMENT ON ").Append(kind).Append(' ').Append(target).Append(" IS '").Append(text.Replace("'", "''", StringComparison.Ordinal)).AppendLine("';"); count++; }
    }

    private static string Q(string identifier) => "\"" + identifier.Replace("\"", "\"\"", StringComparison.Ordinal) + "\"";
}
