using Impact.Server.Domain;
using Impact.Server.Persistence;
using Impact.Server.Persistence.ClientData;

internal static class CombatEquipmentSnapshotTests
{
    public static Task Run()
    {
        using var directory = new SqliteTestDirectory("combat-snapshot-tests");
        Verify(Path.Combine(directory.Path, "business.db")).GetAwaiter().GetResult();
        directory.Complete();
        return Task.CompletedTask;
    }

    public static Task Verify(BusinessDatabaseTarget path)
    {
        const string source = "work/runtime/sqlite/impact_client_18_0_1_58.db";
        const string index = "0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388";
        var resources = new ClientResourceCatalog(source, PlayerCombatCacheSnapshot.ClientSha256, index);
        var items = new ClientItemCatalog(new ClientDataCatalog(source, PlayerCombatCacheSnapshot.ClientSha256, index), resources);
        var weapons = new ClientMainWeaponCatalog(resources, new ClientMainWeaponStrengtheningAdapter(resources, items.GetItem));
        using var directory = new SqliteTestDirectory("combat-snapshot-offline");
        var characters = new CharacterStore(path); characters.Initialize();
        var account = characters.GetOrCreateLocalAccount(DevelopmentDatabaseTestFixture.QualifyAccount("combat-snapshot-fixture"));
        var character = characters.Create(account, 0, DevelopmentDatabaseTestFixture.Qualify("装备快照"), 4, new byte[32]);
        var progress = new CharacterProgressStore(path); progress.GetOrCreate(character);
        var inventory = new InventoryStore(path, items.GetItem);
        inventory.EnsureInitial(account, character.Id, "snapshot-fixture",
            [new(0, 30), new(1, 32, InventoryContainerKind.Equipment)],
            StarterInventory.ForClass(4).Select(e => new InitialInventoryItem(1, e.Slot, e.TemplateId, 1, e.BindFlags, e.Field58))
                .Append(new(1, 5, 10002, 1)).Append(new(0, 0, 10534, 2)).ToArray());
        var store = new PlayerWeaponResourceStore(path, weapons, durabilityDecrementPercent: 100);
        var initial = store.Recalculate(account, character.Id);
        // There is deliberately no schema or database at this target. Opening it
        // would create a file and any actual business read would fail.
        var absentPath = Path.Combine(directory.Path, "must-not-open.db");
        var disconnected = new PlayerWeaponResourceStore(absentPath, weapons);
        var memory = disconnected.ProjectSnapshot(initial.Profile, initial.After);
        var boosted = disconnected.ProjectSnapshot(initial.Profile, initial.After, new(5, 0, 0, 0, 0, 0));
        Require(boosted.Capability!.FinalMagicDamage > memory.Capability!.FinalMagicDamage, "Memory Fury projection lost its combat contribution.");
        var noWear = new FixedRandom(99);
        for (var i = 0; i < 100; i++)
        {
            var cast = disconnected.CommitSnapshotSkill(account, character.Id, memory, null, 4, _ => 1);
            var hit = disconnected.CommitSnapshotWear(account, character.Id, memory, noWear, null, true, 4, _ => 1);
            Require(cast.Profile.CurrentHp == 1 && hit.Profile.CurrentHp == 1 && !hit.DurabilityChanged
                && hit.Capability!.Weapon == memory.Capability.Weapon && hit.Profile.MaxHp == memory.Profile.MaxHp,
                "Cached equipment replaced live health or changed durability on a no-wear hit.");
        }
        Require(noWear.Calls == 100 && !File.Exists(absentPath), "No-op combat accessed the business database or redrew durability.");
        Expect(() => disconnected.CommitSnapshotSkill(account, character.Id, memory, null, 8, _ => 1));
        var unarmedInventory = new InventorySnapshot(initial.After.Containers,
            initial.After.Items.Select(i => i == memory.Capability.Weapon ? i with { ContainerId = 0, Slot = 1 } : i).ToArray());
        var unarmed = disconnected.ProjectSnapshot(initial.Profile, unarmedInventory);
        Require(unarmed.Capability is null && unarmed.UnarmedCapability is { ActionId: 1020 }, "Removing the weapon retained a cached armed action.");
        Expect(() => disconnected.CommitSnapshotSkill(account, character.Id, unarmed, null, 4, _ => 1));
        var consumed = store.CommitSnapshotSkill(account, character.Id, memory, null, 4, p => p.CurrentHp, 10534);
        Require(consumed.After.Items.Single(i => i.TemplateId == 10534).Quantity == 1, "Actual cast consumption did not commit once.");
        var refreshed = store.ProjectSnapshot(consumed.Profile, consumed.After);
        var wear = new FixedRandom(0);
        var worn = store.CommitSnapshotWear(account, character.Id, refreshed, wear, null, true, 4, p => p.CurrentHp);
        Require(wear.Calls == 1 && worn.DurabilityChanged && worn.Capability!.Weapon.Durability == memory.Capability.Weapon.Durability - 1,
            "Actual wear did not qualify and commit its one draw.");
        Expect(() => store.CommitSnapshotWear(account, character.Id, refreshed, new FixedRandom(0), null, true, 4, p => p.CurrentHp));
        Require(inventory.Get(account, character.Id).Items.Single(i => i.TemplateId == 10002).Durability == worn.Capability!.Weapon.Durability,
            "A stale wear source changed the committed inventory.");
        directory.Complete();
        return Task.CompletedTask;
    }
    private sealed class FixedRandom(int value) : ICandidateOrdinaryMeleeRandom
    { public int Calls { get; private set; } public int Next(int upperExclusive) { Calls++; return value; } }
    private static void Require(bool value, string message) { if (!value) throw new InvalidOperationException(message); }
    private static void Expect(Action action)
    { try { action(); } catch (InvalidDataException) { return; } throw new InvalidOperationException("An unqualified equipment source was accepted."); }
}
