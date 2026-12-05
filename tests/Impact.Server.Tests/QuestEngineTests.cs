using System.Globalization;
using System.Text;
using Impact.Server.Domain.Quests;
using Impact.Server.Persistence;
using Impact.Server.Persistence.ClientData;
using Microsoft.Data.Sqlite;

internal static class QuestEngineTests
{
    public static async Task Run()
    {
        var fields = Fields(42);
        var definition = QuestDefinition.Parse(fields);
        Require(definition.Scripts[QuestPhase.Objective].Instructions.Select(i => i.Slot).SequenceEqual(new[] { 1, 3 }),
            "Empty source slots changed goal identity.");
        Require(QuestDefinition.ParseScript("unknown#:SyntheticFact level", QuestPhase.AcceptCondition).Error is not null,
            "Unknown header silently disappeared.");
        Require(QuestDefinition.ParseScript("#:SyntheticFact level#", QuestPhase.AcceptCondition).Error is not null,
            "Malformed section count accepted.");
        Require(QuestDefinition.ParseScript("#::::", QuestPhase.Objective).Error is not null,
            "Empty goals became automatically complete.");
        var rules = Rules();
        var engine = new QuestEngine(rules);
        var context = new QuestContext(1, 1, new Dictionary<string, long> { ["level"] = 1, ["talk"] = 1, ["kills"] = 0 });
        Require(!engine.Plan(definition, context with { Facts = new Dictionary<string, long>() }, null, QuestOperation.Accept).Success,
            "Unmet prerequisites allowed acceptance.");
        var emptyScripts = new Dictionary<QuestPhase, QuestScript>(definition.Scripts)
        {
            [QuestPhase.Objective] = new("", [], null)
        };
        Require(!engine.Plan(definition with { Scripts = emptyScripts }, context, null, QuestOperation.Accept).Success,
            "Constructed empty goals bypassed parser validation.");
        var active = new QuestProgress(42, QuestStatus.Active, 1);
        Require(!engine.Plan(definition, context, active, QuestOperation.TurnIn).Success,
            "One satisfied goal bypassed the remaining goal.");
        var unsupported = Fields(43);
        unsupported[19] = "#:UnverifiedReward 9";
        var rejection = engine.Plan(QuestDefinition.Parse(unsupported), context, null, QuestOperation.Accept);
        Require(!rejection.Success && rejection.Diagnostics.Single().Phase == QuestPhase.RewardAction,
            "Unknown future reward allowed partial mission acceptance.");
        var malformed = Fields(44);
        malformed[15] = "#:SyntheticCount kills nonsense";
        Require(!engine.Plan(QuestDefinition.Parse(malformed), context, null, QuestOperation.Accept).Success,
            "Malformed arguments passed the whole-mission preflight.");

        using var artifacts = new SqliteTestDirectory("quest-tests");
        var directory = artifacts.Path;
        var path = Path.Combine(directory, "business.db");
        var characters = new CharacterStore(path);
        characters.Initialize(); characters.Initialize();
        var account = characters.GetOrCreateLocalAccount("quest-synthetic");
        var other = characters.GetOrCreateLocalAccount("quest-other");
        var character = characters.Create(account, 0, "任务合成测试", 2, []);
        using (var db = Open(path))
        using (var setup = db.CreateCommand())
        {
            setup.CommandText = "CREATE TABLE quest_test_facts(amount INTEGER,level INTEGER,talk INTEGER,kills INTEGER); INSERT INTO quest_test_facts VALUES(0,1,1,2);";
            setup.ExecuteNonQuery();
        }
        var store = new QuestStore(path);
        Expect<InvalidDataException>(() => store.Get(other, character.Id, 42));
        Expect<InvalidDataException>(() => store.Execute(other, character.Id, definition, engine,
            QuestOperation.Accept, ReadFacts, Apply));
        Expect<InvalidOperationException>(() => store.Execute(account, character.Id, definition, engine,
            QuestOperation.Accept, ReadFacts, (db, tx, effects) => { Apply(db, tx, effects); throw new InvalidOperationException("Synthetic full-bag failure"); }));
        Require(store.Get(account, character.Id, 42) is null && Money() == 0,
            "Failed accept committed its grant or progress.");
        var accepted = await Task.WhenAll(Enumerable.Range(0, 2).Select(_ => Task.Run(() =>
            store.Execute(account, character.Id, definition, engine, QuestOperation.Accept, ReadFacts, Apply))));
        Require(accepted.Count(result => result.Planning.Success) == 1 && Money() == 5,
            "Concurrent accept duplicated its side effects.");
        var ready = store.Execute(account, character.Id, definition, engine, QuestOperation.Refresh, ReadFacts, Apply);
        Require(ready.Progress is { Status: QuestStatus.Ready, Revision: 2 }, "Active goal refresh failed.");
        SetKills(0);
        Require(!store.Execute(account, character.Id, definition, engine, QuestOperation.TurnIn, ReadFacts, Apply).Planning.Success && Money() == 5,
            "Turn-in relied on stale ready status instead of authoritative goals.");
        SetKills(2);
        Expect<InvalidOperationException>(() => store.Execute(account, character.Id, definition, engine,
            QuestOperation.TurnIn, ReadFacts, (db, tx, effects) => { Apply(db, tx, effects); throw new InvalidOperationException("Synthetic reward failure"); }));
        Require(Money() == 5 && store.Get(account, character.Id, 42)?.Status == QuestStatus.Ready,
            "Failed reward committed partial effects or completed progress.");
        var delivered = await Task.WhenAll(Enumerable.Range(0, 2).Select(_ => Task.Run(() =>
            store.Execute(account, character.Id, definition, engine, QuestOperation.TurnIn, ReadFacts, Apply))));
        Require(delivered.Count(result => result.Planning.Success) == 1 && Money() == 25,
            "Concurrent/replayed delivery duplicated rewards.");
        Require(new QuestStore(path).Get(account, character.Id, 42) is { Status: QuestStatus.Completed, Revision: 3 },
            "Completed mission did not survive store reopening.");
        Require(!store.Execute(account, character.Id, definition, engine, QuestOperation.Accept, ReadFacts, Apply).Planning.Success,
            "One-shot mission could be accepted after completion.");
        VerifyCatalog(directory, fields);
        artifacts.Complete();
        await NativeQuestLifecycleTests.Run();

        static IReadOnlyDictionary<string, long> ReadFacts(BusinessConnection db, BusinessTransaction tx)
        {
            using var command = db.CreateCommand(); command.Transaction = tx;
            command.CommandText = "SELECT level,talk,kills FROM quest_test_facts;";
            using var reader = command.ExecuteReader(); reader.Read();
            return new Dictionary<string, long> { ["level"] = reader.GetInt64(0), ["talk"] = reader.GetInt64(1), ["kills"] = reader.GetInt64(2) };
        }
        static void Apply(BusinessConnection db, BusinessTransaction tx, IReadOnlyList<QuestEffect> effects)
        {
            foreach (var effect in effects)
            {
                using var command = db.CreateCommand(); command.Transaction = tx;
                command.CommandText = "UPDATE quest_test_facts SET amount=amount+$grant;";
                command.Parameters.AddWithValue("$grant", long.Parse(effect.Arguments.Single(), CultureInfo.InvariantCulture));
                command.ExecuteNonQuery();
            }
        }
        long Money()
        {
            using var db = Open(path); using var command = db.CreateCommand();
            command.CommandText = "SELECT amount FROM quest_test_facts;"; return (long)command.ExecuteScalar()!;
        }
        void SetKills(long value)
        {
            using var db = Open(path); using var command = db.CreateCommand();
            command.CommandText = "UPDATE quest_test_facts SET kills=$value;";
            command.Parameters.AddWithValue("$value", value); command.ExecuteNonQuery();
        }
    }

    private static QuestRules Rules()
    {
        // Synthetic adapters exercise the general algorithm; these names are not Impact macros.
        var rules = new QuestRules();
        rules.Register(QuestPhase.AcceptCondition, "SyntheticFact", new QuestRuleHandler
        {
            Validate = i => i.Arguments.Count == 1 ? null : "Expected one fact name.",
            Evaluate = (i, c) => c.Facts.GetValueOrDefault(i.Arguments[0]) > 0
        });
        rules.Register(QuestPhase.Objective, "SyntheticCount", new QuestRuleHandler
        {
            Validate = i => i.Arguments.Count == 2 && long.TryParse(i.Arguments[1], NumberStyles.None,
                CultureInfo.InvariantCulture, out var value) && value > 0 ? null : "Expected a fact name and positive target.",
            Evaluate = (i, c) => c.Facts.GetValueOrDefault(i.Arguments[0]) >= long.Parse(i.Arguments[1], CultureInfo.InvariantCulture)
        });
        foreach (var phase in new[] { QuestPhase.AcceptAction, QuestPhase.RewardAction })
            rules.Register(phase, "SyntheticGrant", new QuestRuleHandler
            {
                Validate = i => i.Arguments.Count == 1 && long.TryParse(i.Arguments[0], NumberStyles.None,
                    CultureInfo.InvariantCulture, out var value) && value > 0 ? null : "Expected a positive grant.",
                PlanEffects = (i, _) => [new("money", i.Arguments)]
            });
        return rules;
    }

    private static string[] Fields(uint id)
    {
        var fields = Enumerable.Repeat("", 30).ToArray();
        fields[0] = id.ToString(CultureInfo.InvariantCulture); fields[2] = "Synthetic mission";
        fields[11] = "#:SyntheticFact level::::"; fields[14] = "#:SyntheticGrant 5::::";
        fields[15] = "#:SyntheticCount talk 1::SyntheticCount kills 2::::"; fields[19] = "#:SyntheticGrant 20::::";
        return fields;
    }

    private static void VerifyCatalog(string directory, string[] fields)
    {
        var payload = Encoding.UTF8.GetBytes("V.3|30|\r\n" + string.Join('|', fields) + "|");
        var source = new ClientResourceSource("C_Mission.ini", "data", "data/db/C_Mission.ini", "0000000000000001",
            ClientDatasetLoader.Hash(payload), "utf-8-sig", null, payload, ClientResourceDatasetLoader.Parse("C_Mission.ini", "data", payload));
        var dataset = new ClientResourceDataset("synthetic-quest", new string('a', 64), new string('b', 64), "{}", [source], []);
        var path = Path.Combine(directory, "reference.db");
        ClientResourceImporter.Publish(path, dataset);
        var catalog = new ClientQuestCatalog(new ClientResourceCatalog(path, dataset.GameSha256, dataset.PackageIndexSha256));
        Require(catalog.Get(42)?.Id == 42 && catalog.GetAll().Single().Name == "Synthetic mission" && catalog.Get(99) is null,
            "Reference row ID replaced mission client ID.");
        Expect<InvalidDataException>(() => new ClientQuestCatalog(new ClientResourceCatalog(path, new string('c', 64), dataset.PackageIndexSha256)).Get(42));
        var duplicate = source with { Payload = [.. payload, .. Encoding.UTF8.GetBytes(string.Join('|', fields) + "|")] };
        duplicate = duplicate with { Sha256 = ClientDatasetLoader.Hash(duplicate.Payload), Tables = ClientResourceDatasetLoader.Parse("C_Mission.ini", "data", duplicate.Payload) };
        var duplicatePath = Path.Combine(directory, "duplicate-reference.db");
        ClientResourceImporter.Publish(duplicatePath, dataset with { Sources = [duplicate] });
        var ambiguous = new ClientQuestCatalog(new ClientResourceCatalog(duplicatePath, dataset.GameSha256, dataset.PackageIndexSha256));
        Expect<InvalidDataException>(() => ambiguous.Get(42));
        Expect<InvalidDataException>(() => ambiguous.GetAll());
    }

    private static SqliteConnection Open(string path)
    {
        var db = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = path }.ToString()); db.Open(); return db;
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
