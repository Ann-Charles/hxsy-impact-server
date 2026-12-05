using Impact.Server.Domain;
using Impact.Server.Persistence;
using Impact.Server.Persistence.Archive;
using Impact.Persistence.Contracts;
using System.Reflection;

internal static class MonsterRewardDeathReadinessTests
{
    // A real scene HP commit is rewarded before its independent 500ms corpse
    // notification. Both delivery branches share the ordinary fixed algorithm.
    internal static Task Run()
    {
        var clock = new Clock();
        var scene = new SharedSceneInstance(new("reward-stage"),
            [new(1, 77, new(0, 0), IsOffensiveTarget: true, InitialMaxHp: 5, InitialLevel: 1,
                DeathCleanupProfile: new(false))], clock);
        var player = scene.RegisterPlayer(1, 1, new(0, 0), 100, 100);
        var target = scene.Snapshot().Actors.Single(value => value.Kind == SceneActorKind.Biology);
        Require(scene.TryDamage(player, target.ActorId, 5, 1).Change is { AfterHp: 0, Death: not null },
            "The fixture did not commit an actual scene death.");
        var committed = scene.ReadBiologyDeaths().Single();
        Require(committed.NotificationReadyAt is null && committed.RewardOwnerCharacterId == 1,
            "The regression skipped the pre-notification committed death stage.");
        var item = new ItemDefinition(1001, 10, 0, null, true, "fixed reward");
        var filler = new ItemDefinition(1002, 1, 0, null, true, "full bag");
        ItemDefinition? Definition(uint id) => id == item.Id ? item : id == filler.Id ? filler : null;
        var definition = new MonsterRewardDefinition(77, 0, [new(item.Id, 1, 1,
            InventoryItemFactory.CreateBase(item))], []);
        var entry = new MonsterRewardEntry(committed, definition)
            { PreparedDrops = [InventoryItemFactory.CreateBase(item) with { Quantity = 1 }] };
        // Base XP is zero: no growth/catalog or database dependency belongs to
        // this delivery/readiness test. Unexpected calls fail via absent inputs.
        var store = new MonsterRewardStore(Path.Combine("work", "tmp", "unused-reward-readiness.db"),
            new InventoryStore(Path.Combine("work", "tmp", "unused-reward-readiness.db"), Definition), new(null!, null!));
        long nextItem = 10, nextGround = 1;
        CharacterAssetMutationContext Context(bool full = false, bool duplicate = false) => new(
            new(new([new(0, 1)], full ? [new(1, 1, 0, 0, filler.Id, 1)] : []), CharacterInitialProfile.Create(4), 0, 0, 0),
            () => ++nextItem, () => nextGround++, _ => duplicate, _ => false);
        Reject(() => store.PlanDeferred(Context(), 1, scene.Key, [entry], 1000, null));
        var delivered = store.PlanDeferred(Context(), 1, scene.Key, [entry], 1000, null,
            MonsterRewardDeathReadiness.CommittedMapDeath);
        Require(delivered.Changed && delivered.Inventory.Items.Single().TemplateId == item.Id
            && delivered.Inventory.Items.Single().Quantity == 1 && delivered.Deaths.Count == 1,
            "A committed unready Map death did not use the real ordinary item delivery algorithm.");
        var overflow = store.PlanDeferred(Context(full: true), 1, scene.Key, [entry], 1000, null,
            MonsterRewardDeathReadiness.CommittedMapDeath);
        Require(overflow.Changed && overflow.GroundAdded is [{ OwnerCharacterId: 1, Item.CharacterId: 1, Item.TemplateId: 1001, Item.Quantity: 1 }]
            && overflow.Inventory.Items.Single().TemplateId == filler.Id && committed.NotificationReadyAt is null,
            "Full-bag committed rewards lost their actual ground result or fabricated corpse readiness.");
        Require(entry.PreparedDrops.Single().CharacterId == 0,
            "Binding ground ownership mutated the original Map-frozen reward prototype.");
        Require(GroundTreasureTransaction.Prepare(1, scene.Key, new(0, 0),
            entry.PreparedDrops.Single() with { CharacterId = 1 }, 1000, id: 10).Item.CharacterId == 1,
            "The shared ground path rejected an already owned delivery for the same character.");
        Reject(() => GroundTreasureTransaction.Prepare(1, scene.Key, new(0, 0),
            entry.PreparedDrops.Single() with { CharacterId = 2 }, 1000, id: 11));
        RequireArchiveGroundOwnership(overflow);
        var replay = store.PlanDeferred(Context(duplicate: true), 1, scene.Key, [entry], 1000, null,
            MonsterRewardDeathReadiness.CommittedMapDeath);
        Require(!replay.Changed && replay.Deaths.Count == 0 && replay.GroundAdded.Count == 0
            && replay.Inventory.Items.Count == 0, "A repeated fixed death produced a second item/ground reward.");
        foreach (var invalid in new[]
        {
            committed with { FinalActor = committed.FinalActor with { CurrentHp = 1 } },
            committed with { Death = committed.Death with { Sequence = 0 } },
            committed with { Death = committed.Death with { ActorId = committed.Death.ActorId + 1 } },
            committed with { FinalActor = committed.FinalActor with { Kind = SceneActorKind.Player } },
            committed with { Incarnation = Guid.Empty },
            committed with { RewardOwnerCharacterId = 2 },
            committed with { IsToolRemoval = true }
        })
            Reject(() => store.PlanDeferred(Context(), 1, scene.Key, [entry with { Death = invalid }], 1000, null,
                MonsterRewardDeathReadiness.CommittedMapDeath));
        clock.Advance(TimeSpan.FromSeconds(1));
        var notified = scene.ReadBiologyDeathNotifications().Single();
        Require(notified.NotificationReadyAt is not null, "Actual scene cleanup did not reach the legacy notification stage.");
        var legacy = store.PlanDeferred(Context(), 1, scene.Key, [entry with { Death = notified }], 2000, null);
        Require(legacy.Changed && legacy.Inventory.Items.Single().Quantity == 1,
            "The legacy notification-ready source stopped using its existing reward algorithm.");
        return Task.CompletedTask;
    }

    private static void RequireArchiveGroundOwnership(CharacterAssetMutation<MonsterRewardBatchReceipt> mutation)
    {
        var gold = mutation.Profile.ExtendedProperties.GetValueOrDefault((ushort)1);
        var batch = new CharacterAssetBatch(Guid.NewGuid().ToString("N"), 1, 1, "reward-ground-owner", 1, 0, 1,
            mutation.Inventory, mutation.Inventory, gold, gold)
        {
            BeforeProfile = mutation.Profile, AfterProfile = mutation.Profile,
            GroundAdded = mutation.GroundAdded, Deaths = mutation.Deaths
        };
        var frozen = ArchiveAssetBatchAdapter.Freeze(Guid.NewGuid(), batch, 0);
        var roundTrip = ArchiveDomainJson.Decode<CharacterAssetBatch>(frozen.ToSubmitBatch().FixedResults);
        var assembly = Assembly.LoadFrom(Path.Combine(Directory.GetCurrentDirectory(),
            "work/build/Impact.PersistenceHost/bin/Debug/net8.0/Impact.PersistenceHost.dll"));
        var validate = assembly.GetType("Impact.PersistenceHost.ArchiveFixedAssetExecutor", throwOnError: true)!
            .GetMethod("RequireBatchIdentity", BindingFlags.Static | BindingFlags.NonPublic)!;
        void Validate(CharacterAssetBatch value)
        {
            try { validate.Invoke(null, [frozen.Identity, value]); }
            catch (TargetInvocationException error) when (error.InnerException is not null)
            { System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(error.InnerException).Throw(); throw; }
        }
        Validate(roundTrip);
        foreach (var owner in new long[] { 0, 2 })
        {
            var bad = roundTrip with { GroundAdded = roundTrip.GroundAdded.Select(ground =>
                ground with { Item = ground.Item with { CharacterId = owner } }).ToArray() };
            try { Validate(bad); }
            catch (ArchiveProtocolException error) when (error.Code == ArchiveFailureCode.InvalidRequest) { continue; }
            throw new InvalidOperationException("Archive accepted a ground item without the exact batch owner.");
        }
    }

    private sealed class Clock : TimeProvider
    {
        private long ticks;
        public override long TimestampFrequency => TimeSpan.TicksPerSecond;
        public override long GetTimestamp() => ticks;
        public override DateTimeOffset GetUtcNow() => DateTimeOffset.UnixEpoch.AddTicks(ticks);
        internal void Advance(TimeSpan duration) => ticks += duration.Ticks;
    }
    private static void Reject(Action action)
    {
        try { action(); }
        catch (InvalidDataException) { return; }
        throw new InvalidOperationException("An unqualified reward source was accepted.");
    }
    private static void Require(bool valid, string message) { if (!valid) throw new InvalidOperationException(message); }
}
