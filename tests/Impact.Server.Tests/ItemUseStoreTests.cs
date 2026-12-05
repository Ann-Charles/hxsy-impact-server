using System.Text.Json;
using Impact.Server.Domain;
using Impact.Server.Persistence;
using Microsoft.Data.Sqlite;

internal static class ItemUseStoreTests
{
    internal static async Task Run()
    {
        TestCompiledRuntimeHealth();
        using var fixture = new Fixture();
        var baseline = fixture.Inventory.Get(fixture.Account, fixture.Character.Id);
        void Reject(ItemUseError expected, Action action)
        {
            var before = fixture.State();
            try { action(); }
            catch (ItemUseOperationException error)
            {
                Require(error.Error == expected, $"Expected {expected}, received {error.Error}.");
                Require(fixture.State() == before, "Rejected use changed inventory, progress, cooldown or recoveries.");
                return;
            }
            throw new InvalidOperationException($"Expected item-use rejection {expected}.");
        }
        Reject(ItemUseError.InvalidQuantity, () => fixture.Use(1001, quantity: 0));
        Reject(ItemUseError.InvalidQuantity, () => fixture.Use(1001, quantity: 2));
        Reject(ItemUseError.InvalidTime, () => fixture.Use(1001, now: -1));
        Reject(ItemUseError.InvalidTime, () => fixture.Use(1001, now: long.MaxValue));
        Reject(ItemUseError.UnknownContainer, () => fixture.Store.Use(fixture.Account, fixture.Character.Id, new(99, 0), 1001, 1, 1000));
        Reject(ItemUseError.NotBag, () => fixture.Store.Use(fixture.Account, fixture.Character.Id, new(1, 0), 1001, 1, 1000));
        Reject(ItemUseError.InvalidSlot, () => fixture.Store.Use(fixture.Account, fixture.Character.Id, new(0, 8), 1001, 1, 1000));
        Reject(ItemUseError.EmptySource, () => fixture.Store.Use(fixture.Account, fixture.Character.Id, new(0, 7), 1001, 1, 1000));
        Reject(ItemUseError.TemplateMismatch, () => fixture.Use(1002));
        Expect<InvalidDataException>(() => fixture.Store.Use(fixture.Stranger, fixture.Character.Id, new(0, 0), 1001, 1, 1000));
        Expect<InvalidDataException>(() => fixture.Store.Advance(fixture.Stranger, fixture.Character.Id, 1000));
        Require(fixture.State() == fixture.InitialState, "Ownership rejection changed state.");

        var definition = fixture.Definitions[1001];
        fixture.Definitions[1001] = definition with { RequiredLevel = 2 };
        Reject(ItemUseError.RequirementNotMet, () => fixture.Use(1001));
        fixture.Definitions[1001] = definition with { ClassMask = 2 };
        Reject(ItemUseError.RequirementNotMet, () => fixture.Use(1001));
        fixture.Definitions.Remove(1001);
        Reject(ItemUseError.UnsupportedDefinition, () => fixture.Use(1001));
        fixture.Definitions[1001] = definition;
        fixture.Definitions[1001] = definition with { CooldownMilliseconds = 0 };
        Reject(ItemUseError.InvalidTime, () => fixture.Use(1001, now: long.MaxValue - 1500));
        fixture.Definitions[1001] = definition;
        foreach (var invalid in new[]
        {
            definition with { ItemId = 9999 },
            definition with { CooldownGroup = 0 },
            definition with { CooldownMilliseconds = -1 },
            definition with { RecoveryEffects = [] },
            definition with { RecoveryEffects = [new(0, 50, 10, 1000)] },
            definition with { RecoveryEffects = [new(uint.MaxValue, 50, 10, 1000)] },
            definition with { RecoveryEffects = [new(35001, 0, 10, 1000)] },
            definition with { RecoveryEffects = [new(35001, 50, 0, 1000)] },
            definition with { RecoveryEffects = [new(35001, 50, 3601, 1000)] },
            definition with { RecoveryEffects = [new(35001, 50, 10, 0)] },
            definition with { RecoveryEffects = [new(35001, 50, 10, 60001)] },
            definition with { RecoveryEffects = [new(35001, 50, 10, 1000), new(35001, 50, 10, 1000)] }
        })
        {
            fixture.Definitions[1001] = invalid;
            Reject(ItemUseError.MalformedDefinition, () => fixture.Use(1001));
        }
        fixture.Definitions[1001] = definition;
        foreach (var hp in new uint[] { 0, 1000, 1100 })
        {
            fixture.SetHp(hp);
            Reject(hp == 0 ? ItemUseError.Dead : ItemUseError.FullHealth, () => fixture.Use(1001));
        }
        fixture.SetHp(100);

        var used = fixture.Use(1001);
        Require(used.Before.Items.SequenceEqual(baseline.Items) &&
            used.After.Items.Single(item => item.Slot == 0 && item.ContainerId == 0).Quantity == 2,
            "Use did not consume exactly one authoritative item.");
        Require(used.Profile.CurrentHp == 100 && used.CooldownGroup == 7 && used.CooldownReadyUtcMs == 21000 && used.RecoveryCount == 1,
            "HoT use applied immediate HP or lost its persistent cooldown.");
        var appliedBuff = used.AppliedBuffs.Single();
        Require(appliedBuff.InstanceId > 0 && appliedBuff.EffectId == 35001 && appliedBuff.ExpiresUtcMs == 11000,
            "Committed use did not expose its persisted buff identity and full expiry.");
        Reject(ItemUseError.Cooldown, () => fixture.Use(1001, now: 20999));
        // The other template shares group 7. Its own slot and definition cannot bypass that cooldown.
        Reject(ItemUseError.Cooldown, () => fixture.Store.Use(fixture.Account, fixture.Character.Id, new(0, 1), 1002, 1, 2000));
        var advanced = fixture.Store.Advance(fixture.Account, fixture.Character.Id, 1999);
        Require(advanced.Profile.CurrentHp == 100 && advanced.ProcessedTicks == 0 && advanced.NextTickUtcMs == 2000,
            "The first recovery tick must wait a full interval.");
        Require(advanced.ActiveBuffs.Single() == appliedBuff && advanced.RemovedEffectIds.Count == 0 && advanced.Ticks.Count == 0,
            "Reading an active buff changed its identity or generated a phantom tick.");
        advanced = fixture.Store.Advance(fixture.Account, fixture.Character.Id, 2000);
        Require(advanced.Profile.CurrentHp == 150 && advanced.PreviousHp == 100 && advanced.ProcessedTicks == 1 &&
            advanced.RemainingEffects == 1 && advanced.NextTickUtcMs == 3000,
            "The exact first-tick boundary is incorrect.");
        Require(advanced.ActiveBuffs.Single() == appliedBuff && advanced.Ticks.Single() == new ItemRecoveryTick(35001, 1, 50),
            "Healing presentation must receive the actual committed per-effect HP.");
        Require(fixture.Store.Advance(fixture.Account, fixture.Character.Id, 2000).ProcessedTicks == 0,
            "Repeated advance duplicated an already-processed tick.");
        var reopened = fixture.ReopenStore();
        advanced = reopened.Advance(fixture.Account, fixture.Character.Id, 6500);
        Require(advanced.Profile.CurrentHp == 350 && advanced.ProcessedTicks == 4 && advanced.NextTickUtcMs == 7000,
            "Offline catch-up did not preserve the original tick schedule.");
        advanced = reopened.Advance(fixture.Account, fixture.Character.Id, 11000);
        Require(advanced.Profile.CurrentHp == 600 && advanced.ProcessedTicks == 5 && advanced.RemainingEffects == 0 && advanced.NextTickUtcMs is null,
            "The tenth tick did not remove the completed recovery.");
        Require(advanced.ActiveBuffs.Count == 0 && advanced.RemovedEffectIds.SequenceEqual(new uint[] { 35001 })
            && advanced.Ticks.Single().RestoredHp == 250,
            "Buff completion did not expose a removal after its final committed ticks.");
        Require(fixture.ReadProfile().CurrentHp == 600 && fixture.Scalar("SELECT count(*) FROM character_item_recoveries;") == 0,
            "Recovery completion was not durable.");
        Require(fixture.Scalar("SELECT json_extract(profile_json,'$.UnknownFutureProperty') FROM character_progress;") == 123,
            "HP persistence overwrote an unknown profile JSON field.");

        // At the cooldown boundary a second use may begin, but it still does not heal immediately.
        var second = reopened.Use(fixture.Account, fixture.Character.Id, new(0, 0), 1001, 1, 21000);
        Require(second.After.Items.Single(item => item.ContainerId == 0 && item.Slot == 0).Quantity == 1 && second.Profile.CurrentHp == 600,
            "Cooldown expiry or delayed healing regressed.");
        Require(reopened.Advance(fixture.Account, fixture.Character.Id, 31000).Profile.CurrentHp == 1000,
            "The second schedule did not cap HP at the persisted maximum.");
        fixture.SetHp(100);
        var third = reopened.Use(fixture.Account, fixture.Character.Id, new(0, 0), 1001, 1, 41000);
        Require(third.After.Items.All(item => item.ContainerId != 0 || item.Slot != 0), "The last used item left a zero-quantity instance.");
        advanced = reopened.Advance(fixture.Account, fixture.Character.Id, 51000);
        Require(advanced.Profile.CurrentHp == 600 && advanced.ProcessedTicks == 10 && advanced.RemainingEffects == 0,
            "The last consumed item's recovery did not complete.");
        Require(fixture.ReopenStore().Advance(fixture.Account, fixture.Character.Id, 99999).Profile.CurrentHp == 600,
            "Re-entry changed the saved healed HP.");

        TestQueueAdvancesWithoutHealing(0);
        TestQueueAdvancesWithoutHealing(1000);
        TestQueueAdvancesWithoutHealing(1100);
        TestAuthoritativeSceneRecovery();
        TestRecoveryRollback();
        TestUseRollback();
        TestMultipleEffects();
        TestSameEffectRefresh();
        TestRecoveryTimestampBoundaries();
        TestInvalidPersistedBuffIdentity();
        TestSchemaFourMigration();
        await TestConcurrentUse();
    }

    private static void TestAuthoritativeSceneRecovery()
    {
        using var fixture = new Fixture();
        fixture.Use(1001);
        // Database HP is stale after a server-side hit. The actual recovery is 50 from 50,
        // even though the final 100 happens to equal the old saved value.
        var recovered = fixture.Store.Advance(fixture.Account, fixture.Character.Id, 2000,
            authoritativeCurrentHp: 50);
        Require(recovered.PreviousHp == 50 && recovered.Profile.CurrentHp == 100
            && recovered.Ticks.Single().RestoredHp == 50 && fixture.ReadProfile().CurrentHp == 100,
            "Recovery did not use the shared HP baseline or returned a stale profile.");
        var dead = fixture.Store.Advance(fixture.Account, fixture.Character.Id, 3000,
            authoritativeCurrentHp: 0);
        Require(dead.PreviousHp == 0 && dead.Profile.CurrentHp == 0 && dead.Ticks.Single().RestoredHp == 0
            && fixture.ReadProfile().CurrentHp == 0, "A stale saved profile revived a dead scene actor.");

        using var failing = new Fixture();
        failing.Use(1001);
        failing.Sql("""
            CREATE TRIGGER reject_scene_hp BEFORE UPDATE ON character_progress
            BEGIN SELECT RAISE(ABORT,'synthetic shared HP failure'); END;
            """);
        var before = failing.State();
        Expect<SqliteException>(() => failing.Store.Advance(failing.Account, failing.Character.Id, 2000,
            authoritativeCurrentHp: 25));
        Require(failing.State() == before, "Failed shared HP persistence consumed a recovery tick.");
    }

    private static void TestQueueAdvancesWithoutHealing(uint hp)
    {
        using var fixture = new Fixture();
        fixture.Use(1001);
        fixture.SetHp(hp);
        var result = fixture.Store.Advance(fixture.Account, fixture.Character.Id, 11000);
        Require(result.Profile.CurrentHp == hp && result.ProcessedTicks == 10 && result.RemainingEffects == 0,
            "Expired recovery revived a dead actor, reduced above-max HP, or banked full-health ticks.");
        fixture.SetHp(100);
        Require(fixture.ReopenStore().Advance(fixture.Account, fixture.Character.Id, 12000).Profile.CurrentHp == 100,
            "Completed recovery resurrected after HP changed.");
    }

    private static void TestRecoveryRollback()
    {
        using var fixture = new Fixture();
        fixture.Use(1001);
        fixture.Sql("""
            CREATE TRIGGER fail_hp BEFORE UPDATE OF current_hp ON character_vitals
            BEGIN SELECT RAISE(ABORT,'synthetic HP failure'); END;
            """);
        var before = fixture.State();
        Expect<SqliteException>(() => fixture.Store.Advance(fixture.Account, fixture.Character.Id, 11000));
        Require(fixture.State() == before, "HP failure committed queue advancement or partial healing.");
        fixture.Sql("DROP TRIGGER fail_hp;");
        Require(fixture.ReopenStore().Advance(fixture.Account, fixture.Character.Id, 11000).ProcessedTicks == 10,
            "Recovery rollback lost due ticks.");
    }

    private static void TestInvalidPersistedBuffIdentity()
    {
        using var fixture = new Fixture();
        fixture.Use(1001);
        fixture.Sql("UPDATE character_item_recoveries SET effect_id=4294967295;");
        var before = fixture.State();
        Expect<InvalidDataException>(() => fixture.Store.Advance(fixture.Account, fixture.Character.Id, 11000));
        Require(fixture.State() == before, "An unsupported persisted buff identity healed or committed before rejection.");
    }

    private static void TestUseRollback()
    {
        using var fixture = new Fixture();
        fixture.Sql("""
            CREATE TRIGGER fail_cooldown BEFORE INSERT ON character_item_cooldowns
            BEGIN SELECT RAISE(ABORT,'synthetic cooldown failure'); END;
            """);
        var before = fixture.State();
        Expect<SqliteException>(() => fixture.Use(1001));
        Require(fixture.State() == before, "Cooldown failure consumed the item or retained an effect queue.");
        fixture.Sql("DROP TRIGGER fail_cooldown;");
        Require(fixture.Use(1001).After.Items.Single(item => item.ContainerId == 0 && item.Slot == 0).Quantity == 2,
            "Retry after failed use was not possible.");
    }

    private static void TestMultipleEffects()
    {
        using var fixture = new Fixture();
        fixture.Definitions[1001] = fixture.Definitions[1001] with
        {
            RecoveryEffects = [new(35001, 50, 3, 1000), new(35002, 25, 2, 2000)]
        };
        var used = fixture.Use(1001);
        Require(used.RecoveryCount == 2 && used.After.Items.Single(item => item.ContainerId == 0 && item.Slot == 0).Quantity == 2,
            "A multi-effect definition must still consume one item.");
        var result = fixture.ReopenStore().Advance(fixture.Account, fixture.Character.Id, 5000);
        Require(result.Profile.CurrentHp == 300 && result.ProcessedTicks == 5 && result.RemainingEffects == 0,
            "Multi-effect schedules did not settle independently.");
    }

    private static void TestSameEffectRefresh()
    {
        using var fixture = new Fixture();
        fixture.Definitions[1001] = fixture.Definitions[1001] with { CooldownMilliseconds = 6000 };
        var firstUse = fixture.Use(1001);
        var old = fixture.Store.Advance(fixture.Account, fixture.Character.Id, 7000);
        Require(old.Profile.CurrentHp == 400 && old.ProcessedTicks == 6,
            "Due old ticks must settle before refreshing a recovery.");
        var refreshed = fixture.Use(1001, now: 7000);
        Require(refreshed.AppliedBuffs.Single().InstanceId == firstUse.AppliedBuffs.Single().InstanceId
            && refreshed.AppliedBuffs.Single().ExpiresUtcMs == 17000,
            "A refresh changed the stable effect identity or failed to extend expiry.");
        Require(fixture.Scalar("SELECT count(*) FROM character_item_recoveries;") == 1 &&
            fixture.Scalar("SELECT remaining_ticks FROM character_item_recoveries;") == 10 &&
            fixture.Scalar("SELECT next_tick_utc_ms FROM character_item_recoveries;") == 8000,
            "Same-effect reuse stacked duplicate rows instead of refreshing the local schedule.");
        var next = fixture.ReopenStore().Advance(fixture.Account, fixture.Character.Id, 8000);
        Require(next.ProcessedTicks == 1 && next.Profile.CurrentHp == 450,
            "The refreshed effect healed twice at the first new tick.");
        var final = fixture.Store.Advance(fixture.Account, fixture.Character.Id, 17000);
        Require(final.Profile.CurrentHp == 900 && final.ProcessedTicks == 9 && final.RemainingEffects == 0,
            "Refreshed effect expiry retained or replayed the cancelled old schedule.");
    }

    private static void TestRecoveryTimestampBoundaries()
    {
        using var fixture = new Fixture();
        fixture.Definitions[1001] = fixture.Definitions[1001] with
        {
            CooldownMilliseconds = 0,
            RecoveryEffects = [new(35001, 50, 3, 1)]
        };
        fixture.Use(1001, now: long.MaxValue - 3);
        var first = fixture.Store.Advance(fixture.Account, fixture.Character.Id, long.MaxValue - 2);
        Require(first.ProcessedTicks == 1 && first.NextTickUtcMs == long.MaxValue - 1,
            "A representable schedule near the timestamp limit failed its first tick.");
        var last = fixture.Store.Advance(fixture.Account, fixture.Character.Id, long.MaxValue);
        Require(last.ProcessedTicks == 2 && last.Profile.CurrentHp == 250 && last.RemainingEffects == 0,
            "The final representable tick overflowed or repeated.");

        using var zeroNext = new Fixture();
        zeroNext.Definitions[1001] = zeroNext.Definitions[1001] with
        {
            CooldownMilliseconds = 0,
            RecoveryEffects = [new(35001, 50, 3, 1)]
        };
        zeroNext.Use(1001, now: 0);
        // Schema 5 permits zero. The elapsed-interval arithmetic must also support that bound.
        zeroNext.Sql("UPDATE character_item_recoveries SET next_tick_utc_ms=0;");
        var caughtUp = zeroNext.Store.Advance(zeroNext.Account, zeroNext.Character.Id, long.MaxValue);
        Require(caughtUp.ProcessedTicks == 3 && caughtUp.Profile.CurrentHp == 250 && caughtUp.RemainingEffects == 0,
            "Catch-up overflowed when the schema-valid timestamp difference was long.MaxValue.");
        Require(zeroNext.Store.Advance(zeroNext.Account, zeroNext.Character.Id, long.MaxValue).ProcessedTicks == 0,
            "Catch-up at the timestamp bound duplicated completed ticks.");
    }

    private static void TestSchemaFourMigration()
    {
        using var fixture = new Fixture();
        fixture.Sql("""
            INSERT INTO character_quests(character_id,mission_id,status,revision)
            SELECT id,100,1,7 FROM characters;
            """);
        var previous = fixture.State();
        fixture.RemoveLaterModules();
        fixture.Sql("""
            DROP TABLE local_account_credentials;
            DROP TABLE character_item_recoveries;
            DROP TABLE character_item_cooldowns;
            PRAGMA user_version=4;
            """);
        var characters = new CharacterStore(fixture.Path);
        characters.Initialize();
        characters.Initialize();
        Require(fixture.Scalar("PRAGMA user_version;") == CharacterStore.SchemaVersion && fixture.State() == previous,
            "Schema 4 migration altered saved inventory or the old progress JSON.");
        var character = characters.List(fixture.Account).Single();
        Require(character.Id == fixture.Character.Id && character.ClassId == fixture.Character.ClassId &&
            character.Appearance.SequenceEqual(fixture.Character.Appearance) &&
            characters.GetOrCreateLocalAccount("item-use-owner") == fixture.Account,
            "Schema 4 migration changed account or character identities.");
        Require(fixture.Scalar("SELECT status FROM character_quests;") == 1 &&
            fixture.Scalar("SELECT revision FROM character_quests;") == 7,
            "Schema 4 migration reset existing task progress.");
        var use = fixture.ReopenStore().Use(fixture.Account, fixture.Character.Id, new(0, 0), 1001, 1, 1000);
        Require(use.After.Items.Single(item => item.ContainerId == 0 && item.Slot == 0).Quantity == 2 &&
            fixture.ReopenStore().Advance(fixture.Account, fixture.Character.Id, 2000).Profile.CurrentHp == 150,
            "The migrated item-use tables are not operational.");
    }

    private static async Task TestConcurrentUse()
    {
        using var fixture = new Fixture();
        var outcomes = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => Task.Run(() =>
        {
            try
            {
                fixture.ReopenStore().Use(fixture.Account, fixture.Character.Id, new(0, 0), 1001, 1, 1000);
                return true;
            }
            catch (ItemUseOperationException error) when (error.Error == ItemUseError.Cooldown) { return false; }
        })));
        Require(outcomes.Count(success => success) == 1 &&
            fixture.Inventory.Get(fixture.Account, fixture.Character.Id).Items.Single(item => item.ContainerId == 0 && item.Slot == 0).Quantity == 2 &&
            fixture.Scalar("SELECT count(*) FROM character_item_recoveries;") == 1,
            "Concurrent stores bypassed the shared persistent cooldown or duplicated consumption.");
        var results = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => Task.Run(() =>
            fixture.ReopenStore().Advance(fixture.Account, fixture.Character.Id, 2000))));
        Require(results.Sum(result => result.ProcessedTicks) == 1 && fixture.ReadProfile().CurrentHp == 150,
            "Concurrent advance duplicated a recovery tick.");
    }

    private static void TestCompiledRuntimeHealth()
    {
        using var f = new Fixture();
        f.SetHp(1000);
        var stored = f.ReadProfile();
        var health = new PlayerRuntimeHealth(1000, 1100, 1000, stored.Level);
        var rejected = f.State();
        Expect<InvalidDataException>(() => f.Store.Use(f.Account, f.Character.Id, new(0, 0), 1001, 1, 1000,
            health with { CommittedMaxHp = 999 }));
        Require(f.State() == rejected, "Invalid runtime limit consumed a potion or created its schedule.");
        f.Store.Use(f.Account, f.Character.Id, new(0, 0), 1001, 1, 1000, health);
        var tick = f.Store.Advance(f.Account, f.Character.Id, 2000, 1000, health);
        Require(tick.Profile.CurrentHp == 1050 && tick.Profile.MaxHp == 1100 && f.ReadProfile().MaxHp == 1000,
            "Recovery used the durable limit or persisted the temporary limit over equipment inputs.");
        var gm = new GmHealthStore(f.Path);
        gm.Set(f.Account, f.Character.Id, 1050, 1100, 1100, health with { CurrentHp = 1050 });
        Require(PlayerCombatCacheSnapshot.TryCreate(f.ReadProfile(), out var cache), "Runtime damage cache fixture failed.");
        var final = stored with { CurrentHp = 1100, MaxHp = 1100, DerivedField36 = stored.DerivedField36 + 10 };
        var factory = new PlayerAttributeFactory(1, PlayerAttributeMacroFactory.QualifiedDefinitions);
        factory.CompileCombatCore(_ => PlayerCombatAttributeCore.FromProfile(final));
        var actor = new SharedSceneActor(1, SceneActorKind.Player, 0, 0, new(0, 0), stored.Level, 1100, 1100, false,
            CombatCache: cache) { CommittedMaxHp = 1000, Attributes = factory.ReadSnapshot(DateTimeOffset.UnixEpoch) };
        var combat = new CharacterCombatStore(f.Path);
        var damageBefore = f.State();
        Expect<InvalidDataException>(() => combat.CommitRuntimeSceneDamage(f.Account, f.Character.Id,
            actor with { CurrentHp = 1099 }, 1050));
        Require(f.State() == damageBefore, "Stale live HP was allowed to overwrite a newer persistent damage state.");
        var damage = combat.CommitRuntimeSceneDamage(f.Account, f.Character.Id, actor, 1050);
        Require(damage.CurrentHp == 1050 && damage.MaxHp == 1100 && damage.CommittedProfile is null
            && f.ReadProfile().MaxHp == 1000 && f.ReadProfile().DerivedField36 == stored.DerivedField36,
            "Damage compared the temporary defensive core with persistence or wrote transient attributes.");
        var damagedActor = actor with { CurrentHp = 1050 };
        var healBefore = f.State();
        Expect<ArgumentOutOfRangeException>(() => combat.CommitRuntimeSceneDamage(f.Account, f.Character.Id, damagedActor, 1075));
        Expect<ArgumentOutOfRangeException>(() => combat.CommitRuntimeSceneHealth(f.Account, f.Character.Id, damagedActor, 1101));
        Expect<InvalidDataException>(() => combat.CommitRuntimeSceneHealth(f.Account, f.Character.Id, actor, 1100));
        Expect<InvalidDataException>(() => combat.CommitRuntimeSceneHealth(f.Stranger, f.Character.Id, damagedActor, 1075));
        Require(PlayerCombatCacheSnapshot.TryCreate(stored with { DerivedField36 = stored.DerivedField36 + 1 },
            out var wrongCache), "Healing cache mismatch fixture failed.");
        Expect<InvalidDataException>(() => combat.CommitRuntimeSceneHealth(f.Account, f.Character.Id,
            damagedActor with { CombatCache = wrongCache }, 1075));
        Require(f.State() == healBefore, "Rejected healing changed durable HP or unrelated state.");
        var healing = combat.CommitRuntimeSceneHealth(f.Account, f.Character.Id, damagedActor, 1100);
        Require(healing.CurrentHp == 1100 && healing.MaxHp == 1100 && healing.CommittedProfile is null
            && f.ReadProfile().CurrentHp == 1100 && f.ReadProfile().MaxHp == 1000
            && f.ReadProfile().DerivedField36 == stored.DerivedField36,
            "Shared runtime healing failed SQLite persistence or overwrote the durable attribute baseline.");
        var expired = new PlayerRuntimeHealth(1000, 1000, 1000, stored.Level);
        gm.Set(f.Account, f.Character.Id, 1000, 1000, 900, expired);
        Require(f.ReadProfile().CurrentHp == 900 && f.ReadProfile().MaxHp == 1000,
            "Expiry clamp left stale stored HP unable to accept the next authoritative write.");
        Console.WriteLine("Runtime HP: effective Buff limit for potion/GM/damage/healing, baseline qualification, atomic rejection, no transient persistence and expiry clamp reconciliation PASS.");
    }

    private sealed class Fixture : IDisposable
    {
        internal readonly string Path;
        internal readonly Character Character;
        internal readonly long Account;
        internal readonly long Stranger;
        internal readonly InventoryStore Inventory;
        internal readonly ItemUseStore Store;
        internal readonly Dictionary<uint, ItemUseDefinition> Definitions = new()
        {
            [1001] = new(1001, 1, 4, 7, 20000, [new(35001, 50, 10, 1000)]),
            [1002] = new(1002, 1, 4, 7, 20000, [new(35002, 75, 10, 1000)])
        };
        internal readonly string InitialState;

        internal Fixture()
        {
            var directory = System.IO.Path.Combine(Directory.GetCurrentDirectory(), "work", "tmp", "tests", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(directory);
            Path = System.IO.Path.Combine(directory, "item-use.db");
            var characters = new CharacterStore(Path);
            characters.Initialize();
            Account = characters.GetOrCreateLocalAccount("item-use-owner");
            Stranger = characters.GetOrCreateLocalAccount("item-use-stranger");
            Character = characters.Create(Account, 0, "药水事务测试", 4, new byte[32]);
            new CharacterProgressStore(Path).GetOrCreate(Character);
            Inventory = new(Path, id => id is 1001 or 1002
                ? new(id, 999, 0, null, null, "Synthetic HP recovery") { RequiredLevel = 1, ClassMask = 4 }
                : null);
            Inventory.EnsureInitial(Account, Character.Id, "item-use-synthetic",
                [new(0, 8), new(1, 32, InventoryContainerKind.Equipment)],
                [new(0, 0, 1001, 3), new(0, 1, 1002, 2)]);
            SetHp(100);
            Sql("UPDATE character_progress SET profile_json=json_set(profile_json,'$.UnknownFutureProperty',123);");
            Store = ReopenStore();
            InitialState = State();
        }

        internal ItemUseResult Use(uint templateId, uint quantity = 1, long now = 1000) =>
            Store.Use(Account, Character.Id, new(0, 0), templateId, quantity, now);

        internal ItemUseStore ReopenStore() => new(Path, Inventory, id => Definitions.GetValueOrDefault(id));

        internal void SetHp(uint hp) => Sql($"UPDATE character_vitals SET current_hp={hp},max_hp=1000;");

        internal CharacterInitialProfile ReadProfile() => new CharacterProgressStore(Path).GetOrCreate(Character);

        internal string State()
        {
            var inventory = Inventory.Get(Account, Character.Id);
            return JsonSerializer.Serialize(new
            {
                inventory,
                Profile = Text("SELECT profile_json FROM character_profile_snapshots;"),
                Cooldowns = Text("SELECT coalesce(json_group_array(json_array(cooldown_group,ready_utc_ms)),'[]') FROM character_item_cooldowns;"),
                Recoveries = Text("SELECT coalesce(json_group_array(json_array(id,source_template_id,effect_id,hp_per_tick,remaining_ticks,tick_interval_ms,next_tick_utc_ms)),'[]') FROM character_item_recoveries;")
            });
        }

        internal long Scalar(string sql)
        {
            using var connection = Open();
            using var command = connection.CreateCommand();
            command.CommandText = sql;
            return (long)command.ExecuteScalar()!;
        }

        private string Text(string sql)
        {
            using var connection = Open();
            using var command = connection.CreateCommand();
            command.CommandText = sql;
            return (string)command.ExecuteScalar()!;
        }

        internal void Sql(string sql)
        {
            using var connection = Open();
            using var command = connection.CreateCommand();
            command.CommandText = sql;
            command.ExecuteNonQuery();
        }

        internal void RemoveLaterModules()
        {
            using var connection = Open();
            MigrationTestSupport.RemoveModulesAfterVersion6(connection);
        }

        private SqliteConnection Open()
        {
            var connection = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = Path, ForeignKeys = true }.ToString());
            connection.Open();
            return connection;
        }

        public void Dispose() { }
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    private static void Expect<T>(Action action) where T : Exception
    {
        try { action(); }
        catch (T) { return; }
        throw new InvalidOperationException($"Expected {typeof(T).Name}.");
    }
}
