using Impact.Map.Runtime;
using Impact.Server.Domain;
using Impact.Server.Protocol;
using Impact.Service.Contracts;

internal static partial class MapRuntimeProductionRetirementTests
{
    private static void VerifyProjectionInsideResourceCallback(MapRuntime runtime, SceneActorIdentity actor, SharedSceneInstance world)
    {
        var lease = new ScenePlayerLease(actor.ActorId, actor.LeaseToken);
        Require(world.TryReadPlayerState(lease, out var current, out _), "Projection callback fixture lost its source.");
        var percent = world.PlayerFuryAttackPercent(lease);
        var hp = current!.CurrentHp;
        var flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
        var entries = (System.Collections.IDictionary)typeof(MapRuntime).GetField("actors", flags)!.GetValue(runtime)!;
        var entry = entries[actor]!;
        var project = typeof(MapRuntime).GetMethod("ProjectEquipment", flags)!;
        var furyOwners = (System.Collections.IDictionary)typeof(SharedSceneInstance).GetField("playerFury", flags)!.GetValue(world)!;
        var furyOwner = furyOwners[lease]!;
        var authority = (ScenePlayerFuryAuthority)furyOwner.GetType().GetProperty("Authority")!.GetValue(furyOwner)!;
        Require(world.TryCommitPlayerHealth(lease, captured =>
        {
            var receipt = (PlayerWeaponResourceReceipt)project.Invoke(runtime, [entry, null, percent, hp])!;
            Require(receipt.Profile.CurrentHp == Math.Min(hp, receipt.Profile.MaxHp),
                "Explicit impact projection discarded its supplied phase HP.");
            Require(authority.Recalculate(percent).Profile.CurrentHp == 0,
                "Map Fury recalculation queried live HP or claimed health authority inside its pure stage.");
            return new ScenePersistedHealth<bool>(true, captured.CurrentHp, captured.MaxHp);
        }, out _, memoryOnly: true), "Actual Map projection reentered Fury or HP during a protected resource callback.");
        var latestHp = hp > 1 ? hp - 1 : hp;
        Require(world.TryCommitPlayerHealth(lease, captured => new ScenePersistedHealth<bool>(true, latestHp, captured.MaxHp),
            out _, memoryOnly: true), "Fury phase fixture could not update its actual live HP before commit.");
        var sceneGate = typeof(SharedSceneInstance).GetField("gate", flags)!.GetValue(world)!;
        lock (sceneGate)
        {
            var resources = (CandidatePlayerFuryResources)furyOwner.GetType().GetProperty("Resources")!.GetValue(furyOwner)!;
            var now = world.ReadSceneElapsed();
            resources.OnCast(30, now);
            Require(resources.TryTick(now + CandidateFuryState.TickDelay, world.ReadMapCommittedEnchants(lease),
                out var update, out _) && update is { EffectCommands.Count: > 0 },
                "Fury phase fixture did not generate its actual first tier transition.");
            var players = (System.Collections.IDictionary)typeof(SharedSceneInstance).GetField("actors", flags)!.GetValue(world)!;
            typeof(SharedSceneInstance).GetMethod("CommitPlayerFuryUpdate", flags)!
                .Invoke(world, [lease, players[lease.ActorId], furyOwner, update]);
            Require(world.TryReadPlayerState(lease, out var after, out _) && after.CurrentHp == latestHp,
                "Actual Fury committer used the pure zero HP or stale projection HP instead of the latest living value.");
        }
    }

    private static async Task VerifyNativeDependencyIsolation(MapRuntime runtime, MapRouteBinding binding,
        SharedSceneInstance world, MemoryOutput output, CancellationToken token)
    {
        var started = new TaskCompletionSource<MapGameBusinessRequest>(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var laterAsset = false; var barrierRan = false; var afterBarrier = false;
        runtime.BindGameBusiness(binding, async source =>
        {
            started.TrySetResult(source);
            await release.Task;
            return new(source.OperationId, true, false, "Fixture refused before common admission.", null)
                { RejectedBeforeAdmission = true };
        });
        var asset = new PacketWriter(HotbarPackets.UpdateMessage).U16(0).U16(0).Raw(new byte[8]).Build();
        var first = runtime.ScheduleNativeInputAsync(binding, 10, asset, async () =>
        {
            using var prefix = output.BindInput(10);
            Require(await runtime.ForwardGameBusinessAsync(binding, 10, asset), "Typed Game asset source was not handled.");
        });
        try
        {
            var source = await started.Task.WaitAsync(TimeSpan.FromSeconds(3), token);
            Require(source.ReceiveSequence == 10 && source.SourceAccess == MapGameBusinessSourceAccess.AssetObservation
                && !world.IsMapActionReserved(new(binding.Actor.ActorId, binding.Actor.LeaseToken)),
                "Native pure assets retained a mutable world owner or lost their exact receive prefix.");
            var empty = new MapAssetUpdate(source.OperationId, binding.Owner, binding.Actor,
                source.Facts.BeforeAssetRevision, source.Facts.BeforeAssetRevision, 0, 0);
            MapBusinessSourcePolicy.RequireObservationResult(empty);
            RejectBusinessSource(() => MapBusinessSourcePolicy.RequireObservationResult(empty with
                { SceneChange = new() { CurrentHp = 1 } }), "expanded HP mutation on a read-only source before Game Commit");
            RejectBusinessSource(() => MapBusinessSourcePolicy.RequireObservationResult(empty with
                { Profile = CharacterInitialProfile.Create(4) }), "expanded profile projection on a read-only source before Game Commit");
            var second = runtime.ScheduleNativeInputAsync(binding, 11, asset, () => { laterAsset = true; return Task.CompletedTask; });
            var lease = new ScenePlayerLease(binding.Actor.ActorId, binding.Actor.LeaseToken);
            Require(world.TryReadPlayerState(lease, out var before, out _), "Native dependency role vanished.");
            var x = before!.Position.X + 1; var y = before.Position.Y;
            var move = new PacketWriter(MovementRequests.MoveMessage).U32(BitConverter.SingleToUInt32Bits(x))
                .U32(BitConverter.SingleToUInt32Bits(y)).U32(BitConverter.SingleToUInt32Bits(x + 1))
                .U32(BitConverter.SingleToUInt32Bits(y)).U16(0).U16(0).U16(0).U32(0).Build();
            var moved = runtime.ScheduleNativeInputAsync(binding, 12, move, async () =>
            {
                using var prefix = output.BindInput(12);
                Require(await runtime.HandleNativeInputAsync(binding.Actor, move, output, token), "Actual native move was not handled.");
            });
            var unknown = new PacketWriter(ushort.MaxValue).Build();
            var barrier = runtime.ScheduleNativeInputAsync(binding, 13, unknown, () => { barrierRan = true; return Task.CompletedTask; });
            var laterMove = runtime.ScheduleNativeInputAsync(binding, 14, move, () => { afterBarrier = true; return Task.CompletedTask; });
            try
            {
                await moved.WaitAsync(TimeSpan.FromSeconds(3), token);
                Require(world.TryReadPlayerState(lease, out var current, out _) && current.Position.X == x
                    && !first.IsCompleted && !second.IsCompleted && !laterAsset && !barrierRan && !afterBarrier,
                    "Unrelated native movement waited for asset completion, reordered assets or bypassed an unknown dependency barrier.");
            }
            finally { release.TrySetResult(); }
            await Task.WhenAll(first, second, barrier, laterMove).WaitAsync(TimeSpan.FromSeconds(3), token);
            Require(laterAsset && barrierRan && afterBarrier && !world.IsMapActionReserved(lease),
                "Settled source failed to release native dependency suffix or mutating reservation state leaked.");
        }
        finally { release.TrySetResult(); }
    }
}
