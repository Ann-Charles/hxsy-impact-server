using Impact.Server.Domain;
using Impact.Server.Persistence;

internal static class InventoryAssetPersistenceTests
{
    // Minimum reproduction for an actual equip -> frozen save -> reconnect fault.
    public static async Task Run()
    {
        await using var fixture = await DevelopmentDatabaseTestFixture.CreateAsync("asset-inventory-reconnect");
        using var scope = fixture.Enter();
        var target = fixture.Target;
        var account = fixture.CreateAccount("asset-inventory-reconnect");
        var role = fixture.CreateCharacter(account, 0, "资产换装");
        new CharacterProgressStore(target).GetOrCreate(role);
        ItemDefinition? Definition(uint id) => id == 990101
            ? new(id, 1, 100, 0, false, "Synthetic weapon") { WireUsesDurability = true }
            : id == 990102 ? new(id, 100, 0, null, true, "Synthetic material") : null;
        var inventory = new InventoryStore(target, Definition);
        inventory.EnsureInitial(account, role.Id, "asset-inventory-reconnect", [new(0, 8), new(1, 8, InventoryContainerKind.Equipment)],
            [new(0, 0, 990101, 1), new(1, 0, 990101, 1), new(0, 1, 990102, 10)]);
        var assets = target.EnableAssets(new(SaveIntervalMs: 60000, MaximumUnsavedAgeMs: 60000));
        var session = Guid.NewGuid();
        await assets.AttachAsync(account, role.Id, session);
        Require(assets.TryRead(account, role.Id, out var loaded), "Initial assets unavailable.");
        var before = loaded!.Inventory;
        var first = before.Items.Single(i => i.ContainerId == 0 && i.Slot == 0);
        var second = before.Items.Single(i => i.ContainerId == 1);
        var material = before.Items.Single(i => i.TemplateId == 990102);
        var after = before with { Items = [
            first with { ContainerId = 1, Durability = 80, BindFlags = 16, StrengthLevel = 2,
                StrengthPotential = 20, StrengthMultiplier = 1.1f, QualityCode = 3,
                AttributeQuality = ItemAttributeQuality.Baseline,
                QualityCombos = new(new(100, 50), default, default, default),
                Enchantments = new(new(200, new(300, 40), default), default) },
            second with { ContainerId = 0, Slot = 1 }, material with { Slot = 0, Quantity = 7 }] };
        var moves = InventoryStore.PlanAssetRelocations(role.Id, before, after);
        Require(moves.Count == 4 && moves.Any(m => m.Destination.Slot == ushort.MaxValue), "Three-item cycle did not use temporary relocation.");
        assets.Mutate(account, role.Id, context => new CharacterAssetMutation<bool>(after, context.State.Profile, true));
        await assets.FlushAsync(role.Id);
        await assets.DetachAsync(role.Id, session);
        var reconnect = Guid.NewGuid();
        await assets.AttachAsync(account, role.Id, reconnect);
        Require(assets.TryRead(account, role.Id, out var reloaded)
            && reloaded!.Inventory.Items.OrderBy(i => i.InstanceId).SequenceEqual(after.Items.OrderBy(i => i.InstanceId)),
            "Frozen equip/quantity/strength/quality/enchantment results failed reconnect.");
        // A strict login-side writer must no longer hit the quarantined old owner.
        using (assets.EnterTransaction(role.Id)) { }
        await assets.PrepareAsync(account, role.Id);
        await assets.DetachAsync(role.Id, reconnect);
    }
    private static void Require(bool value, string reason) { if (!value) throw new InvalidOperationException(reason); }
}
