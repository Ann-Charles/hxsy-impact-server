using System.Buffers.Binary;
using System.Text.Json;
using Impact.Server.Domain;
using Impact.Server.Domain.Quests;
using Impact.Server.Hosting;
using Impact.Server.Persistence;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Protocol;

internal static class QuestSceneEventTests
{
    public static async Task Run()
    {
        using var directory = new SqliteTestDirectory("quest-scene-events");
        await Verify(Path.Combine(directory.Path, "business.db"));
        directory.Complete();
    }

    internal static async Task Verify(BusinessDatabaseTarget target)
    {
        const string reference = "work/runtime/sqlite/impact_client_18_0_1_58.db";
        if (!File.Exists(reference)) throw new InvalidDataException("Current scene-event fixture requires canonical reference data.");
        const string game = "21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2";
        const string index = "0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388";
        var resources = new ClientResourceCatalog(reference, game, index);
        var catalog = new ClientQuestSceneEventCatalog(resources);
        var lookup = catalog.Get(10213, 2);
        Require(lookup.Graph is not null, "Real task3236 full current event graph is still blocked: " + lookup.Diagnostic);
        Require(lookup.Graph!.RootEventId == 2 && lookup.Graph.Events.Keys.Order().SequenceEqual(new uint[] { 2, 4, 23, 25 }),
            "Real task graph was replaced with a cinematic descendant.");
        Require(ReferenceEquals(lookup.Graph, catalog.GetForMap(2, 2).Graph),
            "Explicit map origins did not share the complete NPC event graph.");
        Require(catalog.GetForMap(0, 2).Graph is null && catalog.GetForMap(uint.MaxValue, 2).Graph is null,
            "An unresolved item map silently used an NPC/default map.");
        Require(catalog.GetForMap(2, 1).Graph is { } selfGraph && selfGraph.Events.Keys.Order().SequenceEqual(new uint[] { 1, 12 }),
            "Painkiller root did not retain the complete movement/control/deletion chain.");
        var followup = catalog.GetForMap(2, 12).Graph;
        Require(followup is not null && followup.Events[12].Branches.SelectMany(b => b.Actions)
            .OfType<ScenePlayerBuffRemoval>().Single().EffectId == 45132,
            "The current delayed item event lost its typed self Buff deletion.");
        var cinematic = catalog.Get(10213, 25);
        Require(cinematic.Graph is not null, "Independent cinematic descendants are not qualified: " + cinematic.Diagnostic);
        Require(cinematic.Graph!.Events.Keys.Order().SequenceEqual(new uint[] { 4, 23, 25 }), "Cinematic closure lost a delayed child.");
        Require(ReferenceEquals(cinematic.Graph, catalog.GetForMap(2, 25).Graph),
            "Explicit map cinematic origin lost shared closure qualification.");
        var graph = cinematic.Graph;
        var position = graph.Events[4].Branches.SelectMany(b => b.Actions).OfType<ScenePlayerTransport>().Single().Position;
        Require(position == new ScenePoint(206.033f, 346.401f), "Transport did not resolve current normal_area22 -> geometry15.");
        Require(catalog.Get(10213, uint.MaxValue).Graph is null, "Missing current event was accepted.");
        var schedule = new SceneEventSchedule(graph.Events);
        schedule.Enqueue(25, 1, TimeSpan.Zero);
        Require(schedule.TakeDue(TimeSpan.FromMilliseconds(999)) is null, "Root ran before its delay.");
        Require(schedule.TakeDue(TimeSpan.FromSeconds(20))!.EventId == 25, "Late root was lost.");
        schedule.Enqueue(25, 2, TimeSpan.FromSeconds(20));
        Require(schedule.TakeDue(TimeSpan.FromSeconds(21)) is null && schedule.TakeDue(TimeSpan.FromSeconds(22))!.EventId == 25,
            "Child caught up against the ancestor deadline rather than actual dispatch time.");

        var characters = new CharacterStore(target); characters.Initialize();
        var account = characters.GetOrCreateLocalAccount(DevelopmentDatabaseTestFixture.QualifyAccount("quest-scene-events"));
        var character = characters.Create(account, 0, DevelopmentDatabaseTestFixture.Qualify("任务剧情"), 4, new byte[32]);
        var items = new ClientItemCatalog(new ClientDataCatalog(reference, game, index), resources);
        var inventory = new InventoryStore(characters.DatabasePath, items.GetItem);
        inventory.EnsureInitial(account, character.Id, "scene-events", [new(0, 30), new(1, 32, InventoryContainerKind.Equipment)], []);
        var adapter = new ClientMainWeaponStrengtheningAdapter(resources, items.GetItem);
        var equipment = new ClientStrengtheningAttributeCatalog(resources, items.GetItem, new ClientMainWeaponCatalog(resources));
        var progress = new CharacterProgressStore(characters.DatabasePath);
        var profile = equipment.Rebuild(progress.GetOrCreate(character), inventory.Get(account, character.Id)).Profile;
        using (var db = BusinessDatabase.Open(characters.DatabasePath))
        using (var write = db.CreateCommand())
        {
            CharacterProfileTestSupport.WriteJson(db, character.Id, JsonSerializer.Serialize(profile));
            write.CommandText = "INSERT INTO character_quests VALUES(@character,3235,1,3);";
            write.Parameters.AddWithValue("@character", character.Id); write.ExecuteNonQuery();
        }
        var starter = new QuestStarterEffects(resources, inventory);
        var store = NativeQuestStore.CreateCurrent(characters.DatabasePath, resources, inventory, equipment, starterEffects: starter);
        Require(store.Check(3236).Count == 0, "Real canonical task3236 did not pass complete MC qualification.");
        Require(store.Check(3244).Count == 0, "The current pure transport MC family is still blocked.");
        Require(store.AcceptancePrerequisitesMet(account, character.Id, 3236), "Diagnostic path lost the actual completed prerequisite.");
        var roots = new QuestSceneEventStore(characters.DatabasePath);
        using var notifications = new SceneEventInbox(character.Id, [target.SceneEvents]);
        notifications.Take();
        // Rollback includes the root receipt, not just the quest status/profile.
        try { store.ExecuteWithReceipt(account, character.Id, 3236, QuestOperation.Accept, _ => throw new InvalidDataException("rollback fixture")); }
        catch (InvalidDataException) { }
        Require(store.Get(account, character.Id, 3236) is null && roots.Pending(account, character.Id).Count == 0, "Rejected task left an event root behind.");
        Require(notifications.Take() == PendingSceneEventKinds.None, "Rolled-back task activation published a root.");
        var services = new QuestSessionServices(new(resources), store, _ => store, starter.SceneEvents, roots);
        var fullMap = new ClientSceneCatalog(reference, game, index).GetMap(2)!;
        var map = fullMap with { Biology = fullMap.Biology.Where(b => b.BiologyClientId is 10213 or 10215 || b.ClientId == 9).ToArray() };
        var clock = new Clock();
        var world = ZoneSceneRuntime.CreateSharedScene(map, timeProvider: clock);
        var targetSkills = new PlayerTargetSkillServices(new(resources), new(resources), new(resources), new(resources), new(resources));
        var mainWeapon = new ClientMainWeaponCatalog(resources, adapter);
        var initialSkills = new ClientSkillCatalog(resources);
        var weaponResources = new PlayerWeaponResourceStore(characters.DatabasePath, mainWeapon);
        await using var transport = await NativeQuestSessionTests.Transport.Open(character, progress, inventory, map, world,
            new(resources), services, mainWeapon, initialSkills, weaponResources, targetSkills: targetSkills,
            locationStore: new(characters.DatabasePath));
        await transport.Enter();
        await transport.WaitForSceneEventColdReadsAsync(minimumPendingReads: 2);
        var idleReads = transport.SceneEventDatabaseReads;
        clock.Advance(5); await Task.Delay(1100);
        Require(transport.SceneEventDatabaseReads == idleReads, "Idle tick queried scene-event tables.");
        await transport.Operation(9, 3236);
        Require((await transport.Drain()).Any(p => Id(p) == 14457 && BinaryPrimitives.ReadUInt16LittleEndian(p.AsSpan(2)) == 1), "Next task did not open its acceptance window.");
        await transport.Operation(1, 3236); var accepted = await transport.Drain();
        Require(store.Get(account, character.Id, 3236)?.Status == QuestStatus.Active && roots.Pending(account, character.Id).Count == 1,
            "Next task acceptance did not atomically queue its real event2 root.");
        Require(notifications.Take() == PendingSceneEventKinds.Quest, "Committed task activation did not notify.");
        await transport.Operation(1, 3236); await transport.Drain();
        Require(roots.Pending(account, character.Id).Count == 1, "Replayed acceptance duplicated the root.");
        await transport.WaitForSceneEventColdReadsAsync(idleReads.PendingReads + 1);
        var waitingReads = transport.SceneEventDatabaseReads;
        await Task.Delay(1100);
        Require(transport.SceneEventDatabaseReads == waitingReads, "Delayed event polled before its deadline.");
        clock.Advance(1); await transport.ReadUntil(p => Id(p) == 17501);
        Require(world.World.Snapshot().Actors.Single(a => a.ActorId == transport.Lease.ActorId).Position != position,
            "Real event2 skipped directly to terminal transport.");
        var oldPosition = world.World.Snapshot().Actors.Single(a => a.ActorId == transport.Lease.ActorId).Position;
        world.World.MovePlayer(transport.Lease, new(oldPosition.X + 1, oldPosition.Y));
        Require(world.World.Snapshot().Actors.Single(a => a.ActorId == transport.Lease.ActorId).Position == oldPosition,
            "Real event control Buff appeared without authoritative movement blocking.");
        clock.Advance(2); await transport.ReadUntil(p => Id(p) == 21882);
        clock.Advance(5); await transport.ReadUntil(p => Id(p) == 8155);
        clock.Advance(1); await transport.ReadUntil(p => Id(p) == 65238);
        Require(world.World.Snapshot().Actors.Single(a => a.ActorId == transport.Lease.ActorId).Position == position
            && new CharacterLocationStore(characters.DatabasePath).Get(account, character.Id)!.Position == position
            && roots.Pending(account, character.Id).Count == 0, "Terminal transport did not persist position/complete the root.");
        clock.Advance(4); await Task.Delay(350); await transport.Drain();
        var npc = world.World.Snapshot().Actors.Single(a => a.BiologyId == 10215);
        world.World.MovePlayer(transport.Lease, npc.Position);
        await transport.Handle(27827, new PacketWriter(27827).U32(npc.ActorId).Build()[2..]); await transport.Drain();
        Require(store.Get(account, character.Id, 3236)?.Status == QuestStatus.Ready, "Post-cinematic NPC talk did not complete the task.");
        await transport.Operation(2, 3236); await transport.Drain();
        Require(store.Get(account, character.Id, 3236)?.Status == QuestStatus.Completed, "Cinematic task could not be delivered.");
    }
    private static ushort Id(byte[] packet) => BinaryPrimitives.ReadUInt16LittleEndian(packet);
    private static void Require(bool value, string reason) { if (!value) throw new InvalidOperationException(reason); }
    private sealed class Clock : TimeProvider
    {
        private long timestamp;
        public override long TimestampFrequency => TimeSpan.TicksPerSecond;
        public override long GetTimestamp() => Interlocked.Read(ref timestamp);
        public void Advance(int seconds) => Interlocked.Add(ref timestamp, TimeSpan.FromSeconds(seconds).Ticks);
    }
}
