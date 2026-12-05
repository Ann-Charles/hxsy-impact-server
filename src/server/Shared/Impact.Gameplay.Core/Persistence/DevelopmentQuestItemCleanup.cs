using Impact.Server.Persistence;
using Impact.Server.Persistence.ClientData;

namespace Impact.Server.Persistence;

public static class DevelopmentQuestItemCleanup
{
    public static async Task RunAsync(string workspace, long character, uint mission, bool apply)
    {
        if (character <= 0 || mission == 0) throw new ArgumentOutOfRangeException(nameof(character));
        await using var databases = BusinessRuntimeSettings.Load(workspace);
        if (!databases.Business.IsPostgres) throw new InvalidDataException("Selected PG business target is required.");
        long account;
        using (var db = BusinessDatabase.Open(databases.Business))
        using (var command = db.CreateCommand())
        {
            command.CommandText = "SELECT account_id FROM characters WHERE id=@character;";
            command.Parameters.AddWithValue("@character", character);
            account = Convert.ToInt64(command.ExecuteScalar() ?? throw new InvalidDataException("Selected character is missing."));
        }
        var resources = new ClientResourceCatalog(Path.Combine(workspace, "work/runtime/sqlite/" + ClientResourceIdentity.DatabaseFileName),
            ClientPlayerAttributeCatalog.CurrentGameSha256, ClientPlayerAttributeCatalog.CurrentPackageIndexSha256);
        var items = new ClientItemCatalog(new ClientDataCatalog(resources), resources);
        var inventory = new InventoryStore(databases.Business, items.GetItem);
        var equipment = new ClientStrengtheningAttributeCatalog(resources, items.GetItem, new(resources));
        var quests = NativeQuestStore.CreateCurrent(databases.Business, resources, inventory, equipment);
        if (!apply)
        {
            var progress = quests.Get(account, character, mission);
            var cleanup = quests.GetDefinition(mission).CompletionItemCleanup;
            var templates = cleanup.Instructions.Select(instruction => uint.Parse(instruction.Arguments[0])).ToHashSet();
            var persisted = inventory.Get(account, character);
            Console.WriteLine(System.Text.Json.JsonSerializer.Serialize(new
            {
                character,
                mission,
                progress,
                cleanup,
                items = persisted.Items.Where(item => templates.Contains(item.TemplateId)).ToArray()
            }));
            return;
        }
        var assets = databases.Business.EnableAssets();
        var session = Guid.NewGuid();
        // The existing PG owner lease fences an online Game owner; never
        // clear/replace its token or fall back to direct inventory SQL.
        await assets.AttachAsync(account, character, session);
        try
        {
            var result = await assets.RunCommandAsync(account, character, "selected-completed-item-cleanup",
                () => Task.FromResult(assets.Mutate(account, character,
                    source => quests.PlanCompletedItemCleanupMemory(source, account, character, mission))));
            await assets.FlushAsync(character);
            var removed = result.Before.Items.Select(item => new
            {
                item.TemplateId,
                item.InstanceId,
                Removed = item.Quantity - (result.After.Items.SingleOrDefault(after => after.InstanceId == item.InstanceId)?.Quantity ?? 0)
            }).Where(item => item.Removed > 0).ToArray();
            Console.WriteLine(System.Text.Json.JsonSerializer.Serialize(new { character, mission, removed }));
        }
        finally { await assets.DetachAsync(character, session); }
    }
}
