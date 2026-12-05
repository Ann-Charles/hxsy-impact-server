using Impact.Server.Domain;
using Impact.Server.Persistence.ClientData;

internal static class MonsterRewardSourceTests
{
    // Read-only current sources: no fixture accounts, business writes or copied DB.
    internal static Task Run()
    {
        const string database = "work/runtime/sqlite/impact_client_18_0_1_58_idx_f6ca849d0efe.db";
        var resources = new ClientResourceCatalog(database, ClientPlayerAttributeCatalog.CurrentGameSha256,
            ClientPlayerAttributeCatalog.CurrentPackageIndexSha256);
        var data = new ClientDataCatalog(database, resources.GameSha256, resources.PackageIndexSha256);
        var items = new ClientItemCatalog(data, resources);
        var scenes = new ClientSceneCatalog(database, resources.GameSha256, resources.PackageIndexSha256);
        var rewards = new ClientMonsterRewardCatalog(resources, items.GetItem, data);
        var drops = new ClientDropRewardCatalog(resources);

        foreach (var id in new[] { 21827u, 21832u, 21834u, 13870u, 20203u })
        {
            var definition = scenes.GetBiologyDefinition(id);
            Require(!LocalSceneInteraction.FromDefinition(definition).IsOffensiveTarget
                && !rewards.IsOrdinarySource(id), $"Special source {id} became an ordinary combat/reward target.");
            var reward = rewards.Get(id);
            Require(reward.BaseExperience == 0 && reward.NormalDrops.Count == 0 && reward.ExtraDrops.Count == 0
                && reward.DropSourceDiagnostic is not null, $"Special source {id} received an ordinary kill reward.");
        }
        // This independently exercises ownership exclusion, even if a caller
        // already stopped the archaeology object at the combat qualification.
        foreach (var id in new[] { 21832u, 21834u })
        {
            var itemPool = drops.Get(id);
            Require(itemPool is { Normal.Count: > 0 } && drops.GetForMonster(id, out var reason) is null
                && reason is not null && reason.Contains("item-container", StringComparison.Ordinal),
                $"Item pool {id} leaked across namespaces or lost its source diagnostic.");
        }
        Require(drops.Get(21834)!.Normal.Any(value => value.ItemId == 21847),
            "Cuisine identification pool was removed to repair a monster binding.");
        foreach (var sample in new[] { (Biology: 40736u, Item: 10966u), (Biology: 40727u, Item: 13648u) })
            Require(rewards.IsOrdinarySource(sample.Biology)
                && rewards.Get(sample.Biology).NormalDrops.Any(value => value.TemplateId == sample.Item),
                $"An actual recipe reward {sample.Biology}/{sample.Item} was filtered by the source fix.");
        Require(LocalSceneInteraction.FromDefinition(scenes.GetBiologyDefinition(40328)).IsOffensiveTarget
            && rewards.Get(40328) is { BaseExperience: 105, NormalDrops.Count: 0, DropSourceDiagnostic: null },
            "Ordinary bird combat, XP or its real drop pool was changed.");
        Console.WriteLine("VERIFIED read-only current-source qualification: archaeology/trap combat protection, foreign container pools excluded, cuisine pool and ordinary XP/recipe drops retained.");
        return Task.CompletedTask;
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
