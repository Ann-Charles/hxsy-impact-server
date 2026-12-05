using System.Buffers.Binary;
using System.Text.Json;
using Impact.Server.Domain;
using Impact.Server.Hosting;
using Impact.Server.Persistence;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Protocol;

internal static class PlayerReviveRuntimeTests
{
    public static async Task Run()
    {
        VerifyControlCleanupAndFailure();
        await PlayerTargetSkillSessionTests.VerifyPlayerReviveOnly();
    }

    private static void VerifyControlCleanupAndFailure()
    {
        var resources = new ClientResourceCatalog("work/runtime/sqlite/impact_client_18_0_1_58.db",
            "21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2",
            "0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388");
        var programs = new ClientCombatEffectProgramCatalog(new(resources), new(resources));
        var world = new SharedSceneInstance(new("S002"), []);
        var lease = world.RegisterPlayer(1, 1, new(10, 10), 100, 100);
        var owner = new CombatEffectEntity(lease.ActorId, lease.Token);
        var runtime = new CandidateCombatEffectRuntime(programs.Get, (_, _, _) => null, _ => 0,
            (_, _, _) => null, (_, _, _, _) => new(true, true, "qualified control cleanup fixture"));
        runtime.RegisterOwner(owner, SceneKnownEnchantState.KnownEmpty, CandidateEffectControlSnapshot.KnownEmpty);
        Require(world.TryCommitCombatEffectState(runtime.PrepareBatch([new(37201, owner, owner, 1, 1, 1000)],
            world.Snapshot().Elapsed)), "Revive control setup failed.");
        Require(world.TryCommitPlayerHealth(lease, _ => new ScenePersistedHealth<bool>(true, 0, 100), out _),
            "Revive dead setup failed.");
        try
        {
            world.TryRevivePlayer<bool>(lease, new(20, 20), _ => throw new InvalidDataException("storage unavailable"), out _);
            throw new InvalidOperationException("Failed storage unexpectedly revived an actor.");
        }
        catch (InvalidDataException) { }
        Require(runtime.Snapshot(owner).Count == 0 && world.Snapshot().Actors.Single().CurrentHp == 0,
            "Death retained transient controls, or failed revival changed dead HP.");
        Require(world.TryRevivePlayer(lease, new(20, 20), _ => new ScenePersistedHealth<bool>(true, 1, 100), out _)
            && runtime.Snapshot(owner).Count == 0 && world.MovePlayer(lease, new(21, 20)),
            "Revival retained a transient NoMove effect.");
        var replacement = world.RegisterPlayer(1, 1, new(30, 30), 0, 100);
        var called = false;
        Require(!world.TryRevivePlayer(lease, new(20, 20), _ =>
            { called = true; return new ScenePersistedHealth<bool>(true, 1, 100); }, out _)
            && !called && world.Snapshot().Actors.Single().CurrentHp == 0 && replacement != lease,
            "Stale lease revived a replacement login.");
        Console.WriteLine("PASS revive effect cleanup, storage failure rollback and exact lease isolation.");
    }

    private static void Require(bool value, string message) { if (!value) throw new InvalidOperationException(message); }
}

internal static partial class PlayerTargetSkillSessionTests
{
    internal static async Task VerifyPlayerReviveOnly()
    {
        var referenceBefore = ReferenceHash();
        await using var development = await DevelopmentDatabaseTestFixture.CreateAsync("revive");
        var resources = new ClientResourceCatalog(Canonical, GameHash, IndexHash);
        var map = new ClientSceneCatalog(Canonical, GameHash, IndexHash).GetMap(2)!;
        var fixture = new Fixture(resources, map, equip: true, development: development);
        var service = new PlayerReviveServices(new(fixture.Target), new(resources));
        uint PersistedHp()
        {
            using var db = BusinessDatabase.Open(fixture.Target, readOnly: true);
            using var read = db.CreateCommand();
            read.CommandText = "SELECT current_hp FROM character_vitals WHERE character_id=@character;";
            read.Parameters.AddWithValue("@character", fixture.Character.Id);
            return checked((uint)Convert.ToInt64(read.ExecuteScalar()));
        }
        void OfflineHealth(uint hp, bool setRevivePoint = false)
        {
            Require(!fixture.Target.RuntimeHealth.IsTracked(fixture.Character.Id), "Offline setup still has an online owner.");
            using var db = BusinessDatabase.OpenForCharacter(fixture.Target, fixture.Character.Id);
            using var tx = db.BeginTransaction();
            BusinessDatabase.RequireOwner(db, tx, fixture.Character.AccountId, fixture.Character.Id);
            var values = new Dictionary<string, object?> { [nameof(CharacterInitialProfile.CurrentHp)] = hp };
            if (setRevivePoint) values[nameof(CharacterInitialProfile.QuestRevivePoint)] = new Impact.Server.Domain.Quests.QuestRevivePoint(2, 11);
            CharacterProfilePersistence.Patch(db, tx, fixture.Character.Id, values);
            tx.Commit();
        }
        var point = service.Points.Resolve(fixture.Progress.GetOrCreate(fixture.Character), 2, new("S002"));
        Require(point.NodeId == 11 && point.Position == new ScenePoint(466.198f, 437.207f),
            "Current revive-area node failed to resolve by original IDs.");
        var savedPoint = fixture.Progress.GetOrCreate(fixture.Character) with
            { QuestRevivePoint = new(2, 11) };
        Require(service.Points.Resolve(savedPoint, 2, new("S002")) == point,
            "A persisted task revive point did not reuse its current-map position.");
        var assets = fixture.Target.EnableAssets();
        uint finalHp = 0;

        await using (var wire = await Transport.Open(fixture, service))
        {
            var entered = await wire.Enter();
            var initialRates = PlayerPanelAttributePackets.DerivedAttributeRates(checked((uint)fixture.Character.Id),
                fixture.Progress.GetOrCreate(fixture.Character));
            Require(initialRates.Count == 6 && initialRates.All(rate => entered.Any(packet => packet.SequenceEqual(rate))),
                "Qualified login omitted its complete native panel rates.");
            var lease = fixture.Fury!.OwnLease;
            var corpse = new ScenePoint(point.Position.X + 50, point.Position.Y + 50);
            Require(fixture.World.MovePlayer(lease, corpse), "Live corpse-position setup failed.");
            var durableHp = PersistedHp();
            Require(fixture.World.TryChangePlayerHealth(lease, _ => 0, out _), "Fatal memory setup failed.");
            await wire.Refresh();
            Require((await wire.Drain()).Any(packet => Id(packet) == PlayerDeathPackets.Message),
                "Online dead player never received its native revive window.");
            // A stale attribute baseline must fail before accepting any lasting
            // recovery/location mutation or publishing the scene's revival.
            await assets.ReadAsync(fixture.Character.AccountId, fixture.Character.Id);
            Require(fixture.World.TryReadGmPlayer(lease, out var corpseActor), "Dead lease disappeared.");
            var beforeRejected = await assets.ReadAsync(fixture.Character.AccountId, fixture.Character.Id);
            try
            {
                assets.Revive(fixture.Character.AccountId, fixture.Character.Id,
                    corpseActor! with { CommittedMaxHp = (corpseActor!.CommittedMaxHp ?? corpseActor.MaxHp) + 1 },
                    point, 0, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
                throw new InvalidOperationException("A stale MaxHp revived the player.");
            }
            catch (CharacterAssetUnavailableException) { }
            var afterRejected = await assets.ReadAsync(fixture.Character.AccountId, fixture.Character.Id);
            Require(afterRejected.LocalSequence == beforeRejected.LocalSequence && afterRejected.Recovery == beforeRejected.Recovery
                && fixture.Target.RuntimeHealth.TryRead(fixture.Character.Id, out var deadHealth) && deadHealth.CurrentHp == 0
                && PersistedHp() == durableHp, "Rejected memory revival changed assets, live HP or stored HP.");
            await wire.Request(new PacketWriter(PlayerRevivePackets.RequestMessage).U32(3).Build());
            var unsupported = await wire.Drain();
            Require(unsupported.Count == 1 && Id(unsupported[0]) == RequestFailurePackets.FailureMessage
                && fixture.Target.RuntimeHealth.TryRead(fixture.Character.Id, out deadHealth) && deadHealth.CurrentHp == 0,
                "Unqualified paid/in-place revival became a free safe-point request.");

            await wire.Request(new PacketWriter(PlayerRevivePackets.RequestMessage).U32(4).Build());
            var revived = await wire.Drain();
            var actor = fixture.World.Snapshot().Actors.Single(actor => actor.ActorId == lease.ActorId);
            Require(actor.CurrentHp == 1 && actor.Death is null && actor.Position == point.Position
                && fixture.Target.RuntimeHealth.TryRead(fixture.Character.Id, out var liveHealth) && liveHealth.CurrentHp == 1
                && PersistedHp() == durableHp,
                "Nearby revival did not publish only live 1HP/safe position, or wrote online HP to PG.");
            var order = revived.Select(Id).Where(id => id is ActorStatePackets.PropertyDeltaMessage
                or MovementPackets.PositionAcknowledgementMessage or SceneEntityPackets.MoveMessage
                or ActorStatePackets.ControlFlagsMessage or PlayerRevivePackets.RevivedMessage).ToArray();
            Require(order.SequenceEqual(new ushort[] { ActorStatePackets.PropertyDeltaMessage,
                MovementPackets.PositionAcknowledgementMessage, SceneEntityPackets.MoveMessage,
                ActorStatePackets.ControlFlagsMessage, PlayerRevivePackets.RevivedMessage }),
                "Revival HP/position/stop/alive/native UI ordering failed.");
            var notify = new PacketReader(revived.Single(packet => Id(packet) == PlayerRevivePackets.RevivedMessage));
            Require(notify.U16() == 57178 && notify.U32() == lease.ActorId && (notify.U32() & 1) == 0
                && notify.Byte() == 4, "Native revival remained dead or lost the UI closure notification.");
            notify.End();
            await assets.FlushAsync(fixture.Character.Id);
            var persistedLocation = new CharacterLocationStore(fixture.Target)
                .Get(fixture.Character.AccountId, fixture.Character.Id)!;
            Require(persistedLocation.Position == point.Position && persistedLocation.MapClientId == 2,
                "Accepted revival did not save its safe-point asset checkpoint.");
            Require(PersistedHp() == durableHp, "The revive asset batch wrote online HP.");
            await wire.Refresh();
            Require((await wire.Drain()).All(packet => Id(packet) != PlayerRevivePackets.RevivedMessage),
                "Unchanged revive state repeated native UI closure.");
            await wire.Request(new PacketWriter(PlayerRevivePackets.RequestMessage).U32(4).Build());
            Require((await wire.Drain()).Single() is { } duplicate && Id(duplicate) == RequestFailurePackets.FailureMessage,
                "Duplicate revive request was applied again.");
            // Corpse relocation removed the old nearby actor. Respect the existing
            // native fade/reentry deadline before using that same actor ID again.
            fixture.Clock.AdvanceTo(fixture.World.Snapshot().Elapsed
                + TimeSpan.FromMilliseconds(fixture.Scene.Policy.ReentryDelayMilliseconds));
            var liveTarget = TargetActor(fixture);
            Require(liveTarget.IsAlive && fixture.World.MovePlayer(lease, liveTarget.Position),
                "Revived player could not approach its living combat target.");
            await wire.Refresh(); await wire.Drain();
            await wire.Skill(51501, fixture.TargetActorId);
            var started = await wire.Drain();
            var plan = fixture.World.Snapshot().PlayerSkillEvents!.Single(item => item.Kind == SceneOrdinaryCombatEventKind.Started).Plan;
            Started(started, fixture, plan);
            fixture.Clock.AdvanceTo(plan.StartedAt + plan.Profile.HitOffsets[0]);
            Require(fixture.World.DispatchPlayerTargetSkills() == 1, "Revived player could not commit a skill hit.");
            await wire.Refresh();
            Cut(await wire.Drain(), fixture, plan);
            using var storedProfile = JsonDocument.Parse(fixture.RawProfile());
            Require(storedProfile.RootElement.GetProperty("FutureSkillField").GetInt32() == 73,
                "Revival or the next skill erased an unknown persisted profile field.");
            await wire.Request(new PacketWriter(JumpRequests.RelativeHeightMessage).U32(0).Build());
            await wire.Request(new PacketWriter(JumpRequests.ActionMessage).U16(JumpRequests.GroundJumpSkill).U32(0).U16(0).Build());
            Require((await wire.Drain()).Any(packet => Id(packet) == JumpPackets.AirMotionMessage),
                "Revived player retained the dead jump gate.");
            Require(fixture.World.MovePlayer(lease, corpse), "Revived player retained the dead movement gate.");
            finalHp = fixture.World.Snapshot().Actors.Single(value => value.ActorId == lease.ActorId).CurrentHp;
        }
        Require(!fixture.Target.RuntimeHealth.IsTracked(fixture.Character.Id) && PersistedHp() == finalHp,
            "Disconnect did not save the retired owner's final HP.");

        // An offline dead row must be repaired before S28745/S4038 or scene registration.
        OfflineHealth(0, setRevivePoint: true);
        await using (var rejoined = await Transport.Open(fixture, service))
        {
            var entered = await rejoined.Enter();
            var profile = fixture.Progress.GetOrCreate(fixture.Character);
            Require(profile.CurrentHp == 1 && profile.QuestRevivePoint == new Impact.Server.Domain.Quests.QuestRevivePoint(2, 11),
                "Dead login reset the task revive point or missed its 1HP policy.");
            Require(entered.Single(packet => Id(packet) == 4038).SequenceEqual(ZoneCharacterPackets.State(fixture.Character, profile)),
                "S4038 initialized the corpse before login revival.");
            Require(entered.Single(packet => Id(packet) == 28745).SequenceEqual(ZoneInitializationPackets.ScenePreparation(
                mapId: 2, field40: BitConverter.SingleToUInt32Bits(point.Position.X), field44: BitConverter.SingleToUInt32Bits(point.Position.Y))),
                "Dead login prepared the corpse location instead of the safe point.");
            Require(entered.All(packet => Id(packet) != PlayerDeathPackets.Message),
                "A revived login replayed its old death window.");
            var current = fixture.World.Snapshot().Actors.Single(actor => actor.ActorId == fixture.Character.Id);
            Require(current.Position == point.Position && current.CurrentHp == 1 && current.IsAlive,
                "Dead login registered the old corpse in the world.");
        }
        OfflineHealth(73);
        new CharacterLocationStore(fixture.Target).Save(fixture.Character.AccountId, fixture.Character.Id,
            new(2, "S002", 0, new(point.Position.X + 8, point.Position.Y + 8), DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()));
        await using (var alive = await Transport.Open(fixture, service))
        {
            await alive.Enter();
            var current = fixture.World.Snapshot().Actors.Single(actor => actor.ActorId == fixture.Character.Id);
            Require(current.CurrentHp == 73 && current.Position == new ScenePoint(point.Position.X + 8, point.Position.Y + 8),
                "Alive reconnect incorrectly applied death-login 1HP/safe-point recovery.");
        }
        Require(referenceBefore.SequenceEqual(ReferenceHash()), "Revival tests wrote canonical resource data.");
        Console.WriteLine("PASS native memory revive, ordered recovery/location assets, exit HP save, UI closure, repeat refusal, movement/jump, dead/alive relog.");
    }
}
