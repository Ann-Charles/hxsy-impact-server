using System.Buffers.Binary;
using System.Diagnostics;
using Impact.Server.Domain;
using Impact.Server.Domain.Quests;
using Impact.Server.Hosting;
using Impact.Server.Persistence;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Persistence.Postgres;
using Impact.Server.Protocol;

internal static class DeathRewardCombatSessionTests
{
    internal static Task Verify(BusinessDatabaseTarget target) => VerifyCore(target, false);
    internal static Task VerifyDeferred(BusinessDatabaseTarget target) => VerifyCore(target, true);
    internal static Task VerifyDeferredWithQuests(BusinessDatabaseTarget target) => VerifyCore(target, true, true);
    internal static Task VerifyRecovery(BusinessDatabaseTarget target) => VerifyCore(target, true, false, true);
    private static async Task VerifyCore(BusinessDatabaseTarget target, bool deferred, bool withQuests = false, bool withRecovery = false)
    {
        const string source = "work/runtime/sqlite/impact_client_18_0_1_58.db";
        const string packages = "0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388";
        var resources = new ClientResourceCatalog(source, PlayerCombatCacheSnapshot.ClientSha256, packages);
        var raw = new ClientDataCatalog(source, PlayerCombatCacheSnapshot.ClientSha256, packages);
        var items = new ClientItemCatalog(raw, resources);
        var equipment = new ClientStrengtheningAttributeCatalog(resources, items.GetItem, new(resources));
        var adapter = new ClientMainWeaponStrengtheningAdapter(resources, items.GetItem);
        var characters = new CharacterStore(target); characters.Initialize();
        var account = characters.GetOrCreateLocalAccount(DevelopmentDatabaseTestFixture.QualifyAccount("death-cast-pg"));
        var character = characters.Create(account, 0, DevelopmentDatabaseTestFixture.Qualify("奖励不阻塞施法"), 4, new byte[32]);
        var progress = new CharacterProgressStore(target); progress.GetOrCreate(character);
        var inventory = new InventoryStore(target, items.GetItem);
        var starter = StarterInventory.ForClass(4).Select(i => new InitialInventoryItem(1, i.Slot, i.TemplateId,
            i.Quantity, i.BindFlags, i.Field58)).Append(new(0, 0, 10002, 1)).Append(new(0, 1, 10067, 1)).Concat(withRecovery ? new[] { new InitialInventoryItem(0, 2, 10534, 3) } : []).ToArray();
        inventory.EnsureInitial(account, character.Id, "Impact58ObservedClass4-v1",
            [new(0, 30), new(1, 32, InventoryContainerKind.Equipment)], starter);
        inventory.Move(account, character.Id, new(0, 0), new(1, 5), 1);
        var weapons = new ClientMainWeaponCatalog(resources, adapter);
        var weaponStore = new PlayerWeaponResourceStore(target, weapons, deferred ? 100 : 3);
        var rewards = new MonsterRewardStore(target, inventory, new(new(resources), equipment, adapter));
        var services = new MonsterRewardServices(new(resources, items.GetItem, raw), rewards);
        var canonicalMap = new ClientSceneCatalog(source, PlayerCombatCacheSnapshot.ClientSha256, packages).GetMap(2)!;
        var biology = canonicalMap.Biology.First(p => p.BiologyClientId == 40323).Definition with { TemplateMaxHp = deferred ? 1000000u : 100u };
        var map = new SceneMapData(2, "Reward cast fixture", "S002",
            [SceneTestData.Placement(1, biology, 466.198f, 437.207f), SceneTestData.Placement(2, biology, 466.198f, 437.207f)], [], []);
        var world = ZoneSceneRuntime.CreateSharedScene(map);
        NativeQuestStore? quests = null;
        if (withQuests)
        {
            var fields = Enumerable.Repeat("", 30).ToArray();
            fields[0] = "49997"; fields[2] = "Blocked save quest observation fixture"; fields[3] = "1"; fields[4] = "1";
            fields[11] = "#:If_CharLevel 1 1"; fields[14] = "#:";
            fields[15] = "#:MonsterKilled 40323 2 0"; fields[19] = "#:RewardGold 1 1";
            var definition = QuestDefinition.Parse(fields);
            quests = new NativeQuestStore(target, id => id == definition.Id ? definition : null,
                QuestTransactionalEffects.ForInventoryRewards(inventory));
            Require(quests.Execute(account, character.Id, definition.Id, QuestOperation.Accept).Planning.Success,
                "Blocked save quest did not accept.");
        }
        if (deferred)
        {
            Require(PostgresCharacterAssetSchema.IsInstalled(target), "PG asset schema is not installed.");
            target.EnableAssets(new(SaveIntervalMs: 5000, MaximumUnsavedAgeMs: 20000));
        }
        var potionCatalog = new ClientItemUseCatalog(resources);
        var itemUse = withRecovery ? new ItemUseStore(target, inventory, potionCatalog.GetByClientId, plans: potionCatalog.Plan) : null;
        await using var wire = await MonsterRewardSessionTests.Transport.Open(character, progress, inventory, map, world,
            new(resources), services, weapons, new(resources), weaponStore,
            new(new(resources), new(resources), new(resources), new(resources), new(resources)), new(resources), new(target),
            quests is null ? null : new(new(resources), quests, _ => quests), itemUse);
        await wire.Enter();
        if (withQuests)
        {
            var observeWait = Stopwatch.StartNew();
            while (!wire.HasObservedQuestInventory && observeWait.Elapsed < TimeSpan.FromSeconds(4)) await Task.Delay(10);
            Require(wire.HasObservedQuestInventory, "Initial task observation did not finish before the held reward lock.");
            await wire.Drain();
        }
        var targets = world.World.Snapshot().Actors.Where(a => a.Kind == SceneActorKind.Biology).ToArray();
        var beforeWear = inventory.Get(account, character.Id).Items.Single(i => i.TemplateId == 10002).Durability;
        var options = target.Pool!.Options;
        await using var external = BusinessDatabaseTarget.Postgres(options, target.Schema!);
        if (withRecovery)
            Require(world.World.TryCommitPlayerHealth(wire.Lease,
                actor => new ScenePersistedHealth<bool>(true, 1, actor.MaxHp), out _, memoryOnly: true), "Could not set memory HP.");
        Task? mutation = null, pendingSave = null;
        using (var db = BusinessDatabase.Open(external)) using (var held = db.BeginTransaction())
        {
            held.LockCharacter(character.Id);
            if (withRecovery)
            {
                var watch = Stopwatch.StartNew();
                await wire.Handle(ItemUseRequests.NormalMessage, new PacketWriter(ItemUseRequests.NormalMessage)
                    .U16(0).U16(0).U16(2).U32((uint)character.Id).U32(10534).String("").U16(0).U16(0).U16(0).Build()[2..])
                    .WaitAsync(TimeSpan.FromSeconds(2));
                Require(target.Assets!.TryRead(account, character.Id, out var owner)
                    && owner!.Recovery.Effects.Count != 0 && inventory.Get(account, character.Id).Items.Single(i => i.TemplateId == 10534).Quantity == 2,
                    "Potion was not consumed/scheduled in the live owner.");
                Console.WriteLine($"VERIFIED potion use while PG held: handler_ms={watch.Elapsed.TotalMilliseconds:F3}; ordered consumption and cooldown.");
                var due = owner!.Recovery.Effects.Min(e => e.NextTickUtcMs);
                var recoveryCommitted = await target.Assets.RunCommandAsync(account, character.Id, "test-recovery-tick", () =>
                    Task.FromResult(world.World.TryCommitPlayerHealth(wire.Lease, actor =>
                    {
                        var advanced = itemUse!.AdvanceMemory(account, character.Id, due, PlayerRuntimeHealth.FromActor(actor));
                        Require(advanced.ProcessedTicks > 0 && advanced.Profile.CurrentHp > 1, "Memory recovery did not heal.");
                        return new ScenePersistedHealth<ItemRecoveryAdvanceResult>(advanced, advanced.Profile.CurrentHp, advanced.Profile.MaxHp);
                    }, out _, memoryOnly: true)));
                Require(recoveryCommitted, "Recovery scene commit refused.");
            }
            Require(world.World.TryDamage(wire.Lease, targets[0].ActorId, targets[0].CurrentHp, 1).Accepted, "Could not create the reward source.");
            var wait = Stopwatch.StartNew();
            if (deferred)
            {
                var packets = await wire.ReadUntil(p => BinaryPrimitives.ReadUInt16LittleEndian(p) == ChannelTextPackets.Message
                    && p[2] == (byte)PlayerNotificationCategory.Experience).WaitAsync(TimeSpan.FromSeconds(3));
                Require(packets.Any(p => BinaryPrimitives.ReadUInt16LittleEndian(p) == 19201)
                    && target.Assets!.TryRead(account, character.Id, out var live) && live!.Profile.Experience == 46,
                    "Native XP notification waited for PG or memory XP was missing.");
            }
            else
            {
                while (wire.PendingReward is null && wait.Elapsed < TimeSpan.FromSeconds(3)) await Task.Delay(10);
                Require(wire.PendingReward is { IsCompleted: false }, "Reward did not wait on its PG character lock.");
            }
            // Let the next automatic task observation run after the XP preview.
            // Its database dependency must never hold the skill input gate.
            if (withQuests) await Task.Delay(350);
            mutation = wire.Handle(InventoryRequests.DiscardMessage,
                new PacketWriter(InventoryRequests.DiscardMessage).U16(0).U16(1).U16(0).U16(1).Build()[2..]);
            if (deferred)
            {
                await mutation.WaitAsync(TimeSpan.FromSeconds(2));
                Require(!inventory.Get(account, character.Id).Items.Any(i => i.ContainerId == 0 && i.Slot == 1),
                    "Memory discard did not complete while PG was locked.");
                pendingSave = target.Assets!.FlushAsync(character.Id);
            }
            if (withRecovery)
            {
                Require(await wire.HandleUnknown(CombatRequests.ReleasePreparationMessage).WaitAsync(TimeSpan.FromSeconds(1)),
                    "Native preparation release waited on assets or was not handled.");
                Require(!await wire.HandleUnknown(44069).WaitAsync(TimeSpan.FromSeconds(1)), "Unknown family waited on pending inventory.");
            }
            var castWatch = Stopwatch.StartNew();
            await wire.Handle(CombatRequests.TargetedSkillMessage,
                new PacketWriter(CombatRequests.TargetedSkillMessage).U16(51501).U32(targets[1].ActorId).U16(0).Build()[2..])
                .WaitAsync(TimeSpan.FromSeconds(2));
            var events = world.World.Snapshot().PlayerSkillEvents!;
            Require(events.Any(e => e.Plan.Profile.Definition.SkillId == 51501)
                && (deferred ? pendingSave is { IsCompleted: false } : wire.PendingReward is { IsCompleted: false } && !mutation.IsCompleted),
                "Queued reward/asset request blocked the real cast or the cast was refused.");
            Console.WriteLine($"VERIFIED PG TCP: learned skill51501 reserved while reward row lock and inventory request were pending; cast handler_ms={castWatch.Elapsed.TotalMilliseconds:F3}.");
            if (deferred)
            {
                var impactWait = Stopwatch.StartNew();
                while (inventory.Get(account, character.Id).Items.Single(i => i.TemplateId == 10002).Durability == beforeWear
                    && impactWait.Elapsed < TimeSpan.FromSeconds(3))
                {
                    // This TCP fixture has no LocalServer scene host. Drive the
                    // same instance dispatch entry used by that host.
                    world.World.DispatchPlayerTargetSkills();
                    await Task.Delay(10);
                }
                Require(inventory.Get(account, character.Id).Items.Single(i => i.TemplateId == 10002).Durability == beforeWear - 1
                    && world.World.Snapshot().PlayerSkillEvents!.Any(e => e.Kind == SceneOrdinaryCombatEventKind.CutCommitted)
                    && pendingSave is { IsCompleted: false }
                    && target.Assets!.TryRead(account, character.Id, out var acceptedReward)
                    && acceptedReward!.Profile.Experience == 46,
                    $"First hit/wear failed: durability={inventory.Get(account, character.Id).Items.Single(i => i.TemplateId == 10002).Durability}/{beforeWear}, events={string.Join(',', world.World.Snapshot().PlayerSkillEvents!.Select(e => e.Kind))}, mutation_done={mutation.IsCompleted}, deferred_rewards={wire.DeferredRewards}.");
                Console.WriteLine("VERIFIED PG TCP: XP published before save; first skill damage and exactly one real wear occurred while PG remained locked.");
            }
            held.Rollback();
        }
        await mutation!.WaitAsync(TimeSpan.FromSeconds(10));
        if (pendingSave is not null) await pendingSave.WaitAsync(TimeSpan.FromSeconds(10));
        Require(progress.GetOrCreate(character).Experience == 46
            && !inventory.Get(account, character.Id).Items.Any(i => i.ContainerId == 0 && i.Slot == 1),
            "Ordered inventory mutation lost the reward or was overwritten by an older receipt.");
        if (withRecovery)
        {
            await target.Assets!.FlushAsync(character.Id);
            using var db = BusinessDatabase.Open(target, readOnly: true); using var read = db.CreateCommand();
            read.CommandText = "SELECT (SELECT count(*) FROM character_item_recoveries WHERE character_id=@character)+(SELECT count(*) FROM character_item_cooldowns WHERE character_id=@character);";
            read.Parameters.AddWithValue("@character", character.Id);
            Require(Convert.ToInt64(read.ExecuteScalar()) >= 2, "Recovery schedule/cooldown did not save with inventory.");
            Console.WriteLine("VERIFIED HP-only potion Buff permits native skill/first impact; unknown requests bypass pending asset barrier; recovery state saved atomically.");
        }
        if (quests is not null)
        {
            // Verify the committed result through the existing independent
            // observer, rather than a memory owner in a maintenance reload.
            var persistedQuests = new NativeQuestStore(external, _ => null,
                QuestTransactionalEffects.ForInventoryRewards(new InventoryStore(external, items.GetItem)));
            Require(persistedQuests.ReadObjectives(account, character.Id, 49997).Values.Single() == 1,
                "Deferred task kill was lost or counted more than once.");
            Console.WriteLine("VERIFIED PG TCP: active task observation did not block the real cast during the pending reward save; kill persisted once.");
        }
    }
    private static void Require(bool value, string message) { if (!value) throw new InvalidOperationException(message); }
}
