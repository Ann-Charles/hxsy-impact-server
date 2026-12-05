using Impact.Server.Domain;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Protocol;

internal static class MountIntegrationTests
{
    // Concentrated-test entry only: not executed as part of development builds.
    public static Task Run()
    {
        var resources = new ClientResourceCatalog("work/runtime/sqlite/impact_client_18_0_1_58.db",
            ClientLevelFieldEvidence.GameSha256, ClientLevelFieldEvidence.PackageIndexSha256);
        var programs = new ClientCombatEffectProgramCatalog(new(resources), new(resources));
        var catalog = new ClientMountCatalog(resources, programs);
        var ordinary = catalog.Get(11149);
        var mall = catalog.Get(42336);
        Require(ordinary is { EffectId: 35143, Ride.PictureId: 1010 }
            && mall is { EffectId: 66837, Ride.PictureId: 372010 }, "Ordinary/mall mount provenance changed.");
        foreach (uint item in new uint[] { 40743, 45781, 55872 })
        {
            var rejected = false;
            try { _ = catalog.Get(item); } catch (InvalidDataException) { rejected = true; }
            Require(rejected, "Material, missing effect or missing action family acquired a success fallback.");
        }

        var clock = new Clock();
        var world = new SharedSceneInstance(new("mount-tests"), [], clock);
        var lease = world.RegisterPlayer(1, 1, new(10, 10), 100, 100, movementSpeed: 10);
        var owner = new CombatEffectEntity(lease.ActorId, lease.Token);
        var runtime = new CandidateCombatEffectRuntime(programs.Get, (_, _, _) => null, _ => 0);
        Require(world.TryCommitCombatEffectState(runtime.PrepareOwnerRegistrations(
            [new(owner, SceneKnownEnchantState.KnownEmpty, CandidateEffectControlSnapshot.KnownEmpty)])), "Owner binding failed.");
        var generic = runtime.PrepareBatch([new(ordinary.EffectId, owner, owner, 1, 1, -2)], TimeSpan.Zero);
        Require(!generic.Result.Accepted && runtime.Snapshot(owner).Count == 0,
            "Generic spell acquired equipped-ride admission.");
        var source = new SceneMountSource(77, ordinary, 0, 0);
        Require(!world.TrySetPlayerMount(lease, source, 3, out _) && runtime.Snapshot(owner).Count == 0,
            "Node restriction applied a partial speed effect.");
        Require(world.TrySetPlayerMount(lease, source, 1, out _), "Qualified mount failed.");
        var mounted = world.Snapshot().Actors.Single();
        Require(mounted.Mount?.Source == source && mounted.MovementSpeed > 10 && runtime.PersistentSnapshot(owner).Count == 0,
            "Ride lost its shared attribute contribution or became persistent.");
        Require(world.TrySetPlayerMount(lease, null, 0, out _) && world.Snapshot().Actors.Single() is { Mount: null, MovementSpeed: 10 }
            && runtime.Snapshot(owner).Count == 0, "Dismount did not undo both model and speed.");
        clock.Advance(TimeSpan.FromSeconds(1)); _ = world.Snapshot();
        Require(world.TrySetPlayerMount(lease, source, 1, out _), "Remount failed after cooldown.");
        var reservation = world.TryReserveMapAction(Guid.NewGuid(), lease, [], requiresAlive: false)!;
        var cut = world.PrepareMapMountEquipment(reservation, null)!;
        Require(world.Snapshot().Actors.Single().Mount is not null, "Preparation published an equipment removal.");
        reservation.Install(() =>
        {
            world.ValidateMapMountEquipment(cut);
            world.SynchronizePlayerProfession(lease, 1);
            world.InstallMapMountEquipment(cut);
            return true;
        });
        reservation.ConfirmCompletion();
        Require(world.Snapshot().Actors.Single() is { Mount: null, MovementSpeed: 10 }
            && runtime.ProfessionResource(owner)?.ClassMask == 1,
            "Equipment settlement retained a stale mount or lost the same root's profession update.");
        clock.Advance(TimeSpan.FromSeconds(1)); _ = world.Snapshot();
        Require(world.TrySetPlayerMount(lease, source, 1, out _), "Combat fixture mount failed.");
        world.DismountForCombat(lease);
        Require(world.Snapshot().Actors.Single().Mount is null && runtime.Snapshot(owner).Count == 0,
            "Combat admission retained ride/speed.");

        VerifyPacket(lease.ActorId, new(source, Guid.NewGuid(), ordinary.Ride));
        return Task.CompletedTask;
    }

    private static void VerifyPacket(uint actor, SceneMountState state)
    {
        var bytes = new PacketReader(MountPackets.State(actor, state));
        Require(bytes.U16() == 38006 && bytes.U32() == actor && bytes.Byte() == 0 && bytes.U32() == 2
            && bytes.U16() == 3 && bytes.U32() == state.Ride.PictureId && bytes.U32() == (uint)state.Ride.AttackRange
            && bytes.U32() == state.Ride.Mode && bytes.U16() == 1 && bytes.U32() == actor,
            "Mount state lost native parameter or driver ordering.");
        bytes.End();
        var fixedRide = state with { Ride = state.Ride with { Mode = 1, FixedMovement = true, Seats = 2 } };
        var fixedBytes = new PacketReader(MountPackets.State(actor, fixedRide));
        _ = fixedBytes.U16(); _ = fixedBytes.U32(); _ = fixedBytes.Byte();
        Require(fixedBytes.U32() == 0x4002 && fixedBytes.U16() == 4, "Fixed mount did not include movement projection.");
        _ = fixedBytes.U32(); _ = fixedBytes.U32(); _ = fixedBytes.U32();
        Require(fixedBytes.U32() == 0x20 && fixedBytes.U16() == 2 && fixedBytes.U32() == actor && fixedBytes.U32() == 0,
            "Fixed movement or empty passenger seat changed.");
        fixedBytes.End();
        var restored = new PacketReader(MountPackets.State(actor, null, 7, true));
        _ = restored.U16(); _ = restored.U32(); _ = restored.Byte();
        Require(restored.U32() == 0x4002 && restored.U16() == 4 && restored.U32() == 0 && restored.U32() == 0
            && restored.U32() == 0 && restored.U32() == 7 && restored.U16() == 0, "Dismount lost baseline movement flags.");
        restored.End();
    }
    private sealed class Clock : TimeProvider
    {
        private long ticks;
        public override long TimestampFrequency => TimeSpan.TicksPerSecond;
        public override long GetTimestamp() => ticks;
        public void Advance(TimeSpan time) => ticks += time.Ticks;
    }
    private static void Require(bool value, string reason) { if (!value) throw new InvalidOperationException(reason); }
}
