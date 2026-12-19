using Impact.Server.Persistence.ClientData;
using Impact.Server.Persistence.Postgres;
using Impact.Server.Persistence;

// Explicit administrative commands. Never invoked by game startup or the test runner.
if (args.Length > 0 && args[0] == "init-empty")
{
    if (args.Length != 4)
    {
        Console.Error.WriteLine("Usage: Impact.PostgresSetup init-empty <connection-config.json> <business-schema> <mall-schema>");
        Environment.ExitCode = 2;
        return;
    }
    await PostgresRuntimeSchema.InitializeFreshAsync(PostgresDatabaseOptions.Load(args[1]), args[2], args[3]);
    Console.WriteLine("PG business and mall schemas initialized. No existing data or SQLite source was imported.");
    return;
}
if (args.Length == 2 && args[0] == "upgrade-bank")
{
    await using var databases = BusinessRuntimeSettings.Load(args[1]);
    PostgresBankSchema.Install(databases.Business);
    Console.WriteLine("Character bank container kind enabled; existing items and containers retained.");
    return;
}
if (args.Length == 2 && args[0] == "upgrade-social-cards")
{
    await using var databases = BusinessRuntimeSettings.Load(args[1]);
    PostgresSocialCardSchema.Install(databases.Business);
    Console.WriteLine("Account card ownership and guardian relation storage installed; existing assets retained.");
    return;
}
if (args.Length == 2 && args[0] == "upgrade-player-mail")
{
    await using var databases = BusinessRuntimeSettings.Load(args[1]);
    PostgresPlayerMailSchema.Install(databases.Business);
    Console.WriteLine("Player text mail queue installed; existing inboxes and assets retained.");
    return;
}
if (args.Length == 2 && args[0] == "upgrade-guilds")
{
    await using var databases = BusinessRuntimeSettings.Load(args[1]);
    PostgresGuildSchema.Install(databases.Business);
    Console.WriteLine("Guild creation and membership storage installed; existing assets retained.");
    return;
}
if (args.Length == 2 && args[0] == "upgrade-bag-expansion")
{
    await using var databases = BusinessRuntimeSettings.Load(args[1]);
    PostgresBagExpansionSchema.Install(databases.Business);
    Console.WriteLine("Ordinary expansion bag container kind enabled; no runtime process restarted.");
    return;
}
if (args.Length == 2 && args[0] == "upgrade-offline-map-moves")
{
    await using var databases = BusinessRuntimeSettings.Load(args[1]);
    GmOfflineMapMoveStore.Install(databases.Business);
    Console.WriteLine("Offline map move request receipts installed in the selected development business schema; no role was moved.");
    return;
}
if (args.Length == 2 && args[0] == "upgrade-quest-retests")
{
    await using var databases = BusinessRuntimeSettings.Load(args[1]);
    GmQuestRetestStore.Install(databases.Business);
    Console.WriteLine("GM quest retest receipt table installed in the selected development business schema.");
    return;
}
if (args.Length is 3 or 4 && args[0] is "preview-quest-retest" or "apply-quest-retest")
{
    await using var databases = BusinessRuntimeSettings.Load(args[1]);
    var resources = ClientResourceIdentity.OpenData(args[1]);
    var store = new GmQuestRetestStore(databases.Business, resources);
    var retestJson = new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web);
    var raw = await File.ReadAllTextAsync(args[2]);
    object result;
    if (args[0] == "preview-quest-retest")
    {
        var retestSelection = System.Text.Json.JsonSerializer.Deserialize<GmQuestRetestSelection>(raw, retestJson)!;
        if (retestSelection.AccountId == 0)
        {
            var retestCharacter = new GmManagementStore(databases.Business).Character(retestSelection.CharacterId)
                ?? throw new InvalidDataException("角色不存在。");
            retestSelection = retestSelection with { AccountId = long.Parse(retestCharacter.Character.AccountId) };
        }
        result = store.Preview(retestSelection);
    }
    else result = store.Apply(System.Text.Json.JsonSerializer.Deserialize<GmQuestRetestApply>(raw, retestJson)!);
    var output = System.Text.Json.JsonSerializer.Serialize(result, retestJson);
    if (args.Length == 4) await File.WriteAllTextAsync(args[3], output);
    else Console.WriteLine(output);
    return;
}
if (args.Length == 4 && args[0] is "inspect-completed-quest-items" or "repair-completed-quest-items")
{
    await DevelopmentQuestItemCleanup.RunAsync(args[1], long.Parse(args[2]), uint.Parse(args[3]),
        args[0] == "repair-completed-quest-items");
    return;
}
if (args.Length == 4 && args[0] is "prepare-character-customization" or "apply-character-customization")
{
    var request = System.Text.Json.JsonSerializer.Deserialize<DevelopmentCharacterCustomization>(await File.ReadAllTextAsync(args[2]))
        ?? throw new InvalidDataException("Customization request is empty.");
    var report = await new DevelopmentCharacterRoster(args[1]).CustomizeAsync(request, args[0] == "apply-character-customization");
    await File.WriteAllTextAsync(args[3], System.Text.Json.JsonSerializer.Serialize(report, new System.Text.Json.JsonSerializerOptions
    { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }));
    Console.WriteLine($"PG selected character customization: characters={report.Characters.Count}, applied={report.Applied}; report={args[3]}.");
    return;
}
if (args.Length == 2 && args[0] == "upgrade-weapon-gems")
{
    await using var databases = BusinessRuntimeSettings.Load(args[1]);
    PostgresWeaponGemSchema.Install(databases.Business);
    Console.WriteLine("Weapon gem ownership container kind installed in the selected development business schema.");
    return;
}
if (args.Length == 2 && args[0] == "upgrade-quest-gateway-selection")
{
    await using var databases = BusinessRuntimeSettings.Load(args[1]);
    PostgresQuestGatewaySelectionSchema.Install(databases.Business);
    Console.WriteLine("Quest native gateway selection column installed in the selected business schema; existing scene sources preserved.");
    return;
}
if (args.Length == 2 && args[0] == "upgrade-quest-client-trigger")
{
    await using var databases = BusinessRuntimeSettings.Load(args[1]);
    PostgresQuestClientTriggerSchema.Install(databases.Business);
    Console.WriteLine("Quest pending native client-trigger outbox installed in the selected business schema; no callback was executed.");
    return;
}
if (args.Length == 2 && args[0] == "upgrade-quest-eidolons")
{
    await using var databases = BusinessRuntimeSettings.Load(args[1]);
    PostgresQuestEidolonSchema.Install(databases.Business);
    Console.WriteLine("Quest Eidolon non-item acquisition source installed; existing partners preserved.");
    return;
}
if (args.Length == 2 && args[0] == "upgrade-item-lifetimes")
{
    await using var databases = BusinessRuntimeSettings.Load(args[1]);
    PostgresItemLifetimeSchema.Install(databases.Business);
    Console.WriteLine("PG inventory instance deadlines installed; no runtime process restarted.");
    return;
}
if (args.Length == 2 && args[0] == "upgrade-costumes")
{
    await using var databases = BusinessRuntimeSettings.Load(args[1]);
    PostgresCostumeSchema.Install(databases.Business);
    Console.WriteLine("PG costume abilities, inventory enchantments and asset-owner guards installed; no runtime process restarted.");
    return;
}
if (args.Length == 2 && args[0] == "upgrade-health-checkpoints")
{
    await using var databases = BusinessRuntimeSettings.Load(args[1]);
    PostgresHealthCheckpointSchema.Install(databases.Business);
    Console.WriteLine("PG HP checkpoint receipt schema installed; no runtime process restarted.");
    return;
}
if (args.Length == 2 && args[0] == "upgrade-mall-limits")
{
    await using var databases = BusinessRuntimeSettings.Load(args[1]);
    PostgresMallLimitSchema.Install(databases);
    Console.WriteLine("PG mall quota rules, bindings, account usage and order snapshots installed with Chinese comments; no runtime process restarted.");
    return;
}
#if HXSY_SQLITE_COMPATIBILITY
if (args.Length == 2 && args[0] == "refresh-equipment-level-fields")
{
    var changed = Impact.Server.Persistence.ClientData.ClientSemanticFieldNames.RefreshSources(
        Path.Combine(args[1], "work/runtime/sqlite/" + ClientResourceIdentity.DatabaseFileName),
        "21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2",
        ClientResourceIdentity.PackageIndexSha256, ["C_EquipmentLevel.ini"]);
    Console.WriteLine($"Current equipment budget fields renamed: {changed}; source bytes and values preserved.");
    return;
}
#endif
if (args.Length == 3 && args[0] is "prepare-character-roster" or "replace-character-roster")
{
    var roster = new DevelopmentCharacterRoster(args[1]);
    var report = args[0] == "prepare-character-roster" ? await roster.PrepareAsync() : await roster.ReplaceAsync();
    await File.WriteAllTextAsync(args[2], System.Text.Json.JsonSerializer.Serialize(report,
        new System.Text.Json.JsonSerializerOptions { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }));
    Console.WriteLine($"PG development roster: schema={report.Schema}, removed={report.RemovedCharacters}, prepared={report.Characters.Count}, accounts={report.Accounts.Count}, report={args[2]}.");
    return;
}
if (args.Length is 2 or 3 && args[0] is "comment-schemas" or "inspect-schema-comments")
{
    await using var databases = BusinessRuntimeSettings.Load(args[1]);
    var report = args[0] == "comment-schemas" ? PostgresSchemaComments.Install(databases) : PostgresSchemaComments.Inspect(databases);
    if (args.Length == 3)
        await File.WriteAllTextAsync(args[2], System.Text.Json.JsonSerializer.Serialize(report,
            new System.Text.Json.JsonSerializerOptions { WriteIndented = true }));
    Console.WriteLine($"PG schema comments: tables={report.Tables}, views={report.Views}, columns={report.Columns}, added={report.AddedComments}, missing_objects={report.MissingObjectComments}, missing_columns={report.MissingColumnComments}.");
    foreach (var schema in report.Objects.GroupBy(item => item.Schema))
        Console.WriteLine($"schema={schema.Key}, objects={schema.Count()}, columns={schema.Sum(item => item.Columns.Count)}");
    return;
}
if (args.Length == 2 && args[0] == "verify-profiles")
{
    await using var databases = BusinessRuntimeSettings.Load(args[1]);
    var count = PostgresRuntimeSchema.VerifyCharacterProfiles(databases.Business);
    Console.WriteLine($"PG character profiles verified: schema={databases.Business.Schema}, source_schema=23, core_rows={count}, residual_only=true.");
    return;
}
if (args.Length == 3 && args[0] == "verify-profiles")
{
    await using var target = BusinessDatabaseTarget.Postgres(PostgresDatabaseOptions.Load(args[1]), args[2]);
    var count = PostgresRuntimeSchema.VerifyCharacterProfiles(target);
    Console.WriteLine($"PG character profiles verified: schema={target.Schema}, source_schema=23, core_rows={count}, residual_only=true.");
    return;
}
if (args.Length is 3 or 4 && args[0] == "upgrade-profiles")
{
    await using var target = BusinessDatabaseTarget.Postgres(PostgresDatabaseOptions.Load(args[1]), args[2]);
    PostgresRuntimeSchema.UpgradeCharacterProfiles(target, args.Length == 4 ? args[3] : null);
    Console.WriteLine("PG runtime advanced through its explicit source-schema migrations; no game process or runtime selection changed.");
    return;
}
if (args.Length == 3 && args[0] == "upgrade-assets")
{
    await using var target = BusinessDatabaseTarget.Postgres(PostgresDatabaseOptions.Load(args[1]), args[2]);
    PostgresCharacterAssetSchema.Install(target);
    Console.WriteLine("PG character asset coordination upgrade installed; no game process or runtime selection changed.");
    return;
}
#if HXSY_SQLITE_COMPATIBILITY
if (args.Length == 6 && args[0] == "migrate")
{
    var migrationOptions = PostgresDatabaseOptions.Load(args[1]);
    var report = await PostgresRuntimeMigrator.MigratePairAsync(migrationOptions, args[2], args[3],
        Path.Combine(args[4], "impact.db"), Path.Combine(args[4], "mall.db"));
    await File.WriteAllTextAsync(args[5], System.Text.Json.JsonSerializer.Serialize(report, new System.Text.Json.JsonSerializerOptions { WriteIndented = true }));
    Console.WriteLine($"PG paired migration verified and committed: {report.Tables.Count} tables; source data not modified.");
    return;
}
if (args.Length == 5 && args[0] == "verify")
{
    var checkedTables = await PostgresRuntimeMigrator.VerifyAsync(PostgresDatabaseOptions.Load(args[1]), args[2], args[3], args[4] == "mall");
    Console.WriteLine($"PG source/target semantic verification passed: {checkedTables.Count} tables.");
    return;
}
if (args.Length == 6 && args[0] == "export")
{
    var tables = await PostgresRuntimeMigrator.ExportPairAsync(PostgresDatabaseOptions.Load(args[1]), args[2], args[3], args[4], args[5]);
    Console.WriteLine($"PG offline rollback export verified: {tables.Count} tables; no runtime configuration changed.");
    return;
}
#endif
var config = args.Length == 1 ? args[0] : throw new ArgumentException("Usage: Impact.PostgresSetup init-empty <connection-config.json> <business-schema> <mall-schema> | <ignored-test-config.json> | migrate | verify | export | upgrade-assets | upgrade-health-checkpoints <workspace> | upgrade-profiles <options-file> <business-schema> [ignored-backup-path] | verify-profiles <workspace> | verify-profiles <options-file> <business-schema> (see Taskfile.yml)");
var options = PostgresDatabaseOptions.Load(config);
await PostgresTestDatabaseProvisioner.CreateIfMissingAsync(options);
Console.WriteLine("PG configured test database is ready. No runtime data was imported.");
