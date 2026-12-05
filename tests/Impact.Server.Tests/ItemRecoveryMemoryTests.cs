using Impact.Server.Domain;
using Impact.Server.Persistence;
using Impact.Server.Persistence.Postgres;

internal static class ItemRecoveryMemoryTests
{
    internal static async Task Verify(BusinessDatabaseTarget target)
    {
        var characters = new CharacterStore(target); characters.Initialize();
        var account = characters.GetOrCreateLocalAccount(DevelopmentDatabaseTestFixture.QualifyAccount("memory-potion-boundaries"));
        var role = characters.Create(account, 0, DevelopmentDatabaseTestFixture.Qualify("药剂内存边界"), 4, new byte[32]);
        var original = new CharacterProgressStore(target).GetOrCreate(role);
        using (var db = BusinessDatabase.Open(target))
        {
            using var set = db.CreateCommand();
            set.CommandText = "UPDATE character_vitals SET max_hp=1000,current_hp=500 WHERE character_id=@character;";
            set.Parameters.AddWithValue("@character", role.Id); set.ExecuteNonQuery();
        }
        var inventory = new InventoryStore(target, id => id == 1001 ? new(id, 10, 0, null, false, "Synthetic recovery") : null);
        inventory.EnsureInitial(account, role.Id, "memory-recovery", [new(0, 8)], [new(0, 0, 1001, 4)]);
        var use = new ItemUseStore(target, inventory, id => id == 1001
            ? new(id, 0, 0, 7, 100, [new(35001, 50, 3, 1000), new(35002, 25, 2, 2000)]) : null);
        Require(PostgresCharacterAssetSchema.IsInstalled(target), "PG asset schema is not installed.");
        var assets = target.EnableAssets(new(SaveIntervalMs: 5000, MaximumUnsavedAgeMs: 20000));
        var session = Guid.NewGuid(); await assets.AttachAsync(account, role.Id, session);
        var health = new PlayerRuntimeHealth(1000, 1100, 1000, original.Level);
        var receipt = use.UseMemory(account, role.Id, new(0, 0), 1001, 1000, health);
        Require(receipt.Profile is { CurrentHp: 1000, MaxHp: 1100 } && receipt.Recovery!.AppliedBuffs.All(b => b.HpRecoveryOnly),
            "Use ignored effective HP or did not expose its qualified recovery capability.");
        try { use.UseMemory(account, role.Id, new(0, 0), 1001, 1099, health); throw new Exception("Cooldown bypassed."); }
        catch (ItemUseOperationException e) when (e.Error == ItemUseError.Cooldown) { }
        var first = use.AdvanceMemory(account, role.Id, 2000, health);
        Require(first.Profile.CurrentHp == 1050 && first.ProcessedTicks == 1, "Temporary limit was not used for healing.");
        Require(assets.TryRead(account, role.Id, out var state) && state!.Profile.MaxHp == 1000
            && state.LocalSequence == 2 && state.Inventory.Items.Single().Quantity == 3,
            "Cooldown rejection changed the role or temporary maximum overwrote durable attribute inputs.");
        var again = use.AdvanceMemory(account, role.Id, 2000, health with { CurrentHp = 1050 });
        Require(again.ProcessedTicks == 0 && again.Profile.CurrentHp == 1050, "Repeated timestamp duplicated recovery.");
        // Damage happened after the previous snapshot. Refresh one effect family,
        // keeping the same display keys instead of stacking duplicate schedules.
        use.UseMemory(account, role.Id, new(0, 0), 1001, 2100, health with { CurrentHp = 10 });
        var refreshed = use.AdvanceMemory(account, role.Id, 3100, health with { CurrentHp = 10 });
        Require(refreshed.Profile.CurrentHp == 60 && refreshed.ActiveBuffs.Count == 2
            && refreshed.ActiveBuffs.Select(b => b.InstanceId).Distinct().Count() == 2, "Refresh stacked effects or overwrote incoming damage.");
        var dead = use.AdvanceMemory(account, role.Id, 10000, health with { CurrentHp = 0 });
        Require(dead.Profile.CurrentHp == 0 && dead.ProcessedTicks == 4 && dead.RemainingEffects == 0, "Expired schedules resurrected a dead actor.");
        use.UseMemory(account, role.Id, new(0, 0), 1001, 20000, health with { CurrentHp = 100 });
        await assets.FlushAsync(role.Id);
        await assets.DetachAsync(role.Id, session);
        var replacement = Guid.NewGuid(); await assets.AttachAsync(account, role.Id, replacement);
        Require(assets.TryRead(account, role.Id, out state) && state!.Profile.MaxHp == 1000
            && state.Inventory.Items.Single().Quantity == 1 && state.Recovery.Effects.Count == 2
            && state.Recovery.Cooldowns[7] == 20100, "Reconnect lost ordered consumption/cooldown/schedules.");
        var restored = use.AdvanceMemory(account, role.Id, 21000, health with { CurrentHp = 100 });
        Require(restored.ProcessedTicks == 1 && restored.Profile.CurrentHp == 150, "Reconnected schedule did not resume once.");
        await assets.DetachAsync(role.Id, replacement);
        Console.WriteLine("VERIFIED memory recovery: temporary max HP, incoming damage, cooldown atomic rejection, no duplicate ticks, family refresh, dead expiry and reconnect.");
    }
    private static void Require(bool value, string message) { if (!value) throw new InvalidOperationException(message); }
}
