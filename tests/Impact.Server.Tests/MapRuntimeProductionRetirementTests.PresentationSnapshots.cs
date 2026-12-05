using System.Buffers.Binary;
using Impact.Server.Domain;
using Impact.Server.Hosting;
using Impact.Server.Protocol;

internal static partial class MapRuntimeProductionRetirementTests
{
    internal static async Task PresentationSnapshots()
    {
        var clock = new Clock(); var scene = ZoneSceneRuntime.CreateSharedScene(null, clock);
        var world = scene.World;
        var lease = world.RegisterPlayer(901, 901, new(0, 0), 77, 100);
        world.UseScheduledSnapshots();
        var owner = new CombatEffectEntity(lease.ActorId, lease.Token);
        var once = Program(1, 0) with { Once = [new CandidateEffectScreenMessageCommand(1, 1, "snapshot fixture", 1)] };
        var buff = Program(2, 0) with { Start = [new(1, 1, CandidateEffectElementField.ReceivedSpellRate, 7, true)] };
        var definitions = new[] { once, buff }.ToDictionary(program => program.Definition.EffectId);
        var effects = new CandidateCombatEffectRuntime(id => new(definitions[id], null), (_, _, _) => null, _ => 0);
        Require(world.TryCommitCombatEffectState(effects.PrepareOwnerRegistrations(
            [new(owner, SceneKnownEnchantState.KnownEmpty, CandidateEffectControlSnapshot.KnownEmpty)])),
            "Snapshot event fixture could not bind its real effect owner.");

        var empty = world.Snapshot(); var repeated = world.Snapshot();
        Require(SameJournals(empty, repeated), "Unchanged event sequences allocated another observer journal.");
        void Append()
        {
            var proposal = effects.PrepareBatch([new(1, owner, owner, 1, 1, 0)], TimeSpan.Zero);
            Require(proposal.Result.Accepted && world.TryCommitCombatEffectState(proposal),
                "Actual screen event failed to commit through the shared effect/world algorithm.");
        }
        Append();
        var first = world.Snapshot(); var firstFrame = WorldEffectPackets.FromEvent(first.WorldEffectEvents.Single(), first.Elapsed);
        Require(first.LastWorldEffectSequence == 1 && first.WorldEffectEvents.Count == 1
            && !ReferenceEquals(empty.WorldEffectEvents, first.WorldEffectEvents)
            && SameJournals(first, world.Snapshot()) && empty.WorldEffectEvents.Count == 0,
            "Appending an event failed to invalidate only its exact immutable journal.");
        for (var index = 1; index < 2050; index++) Append();
        var trimmed = world.Snapshot();
        Require(trimmed.LastWorldEffectSequence == 2050 && trimmed.WorldEffectEvents.Count == 2048
            && trimmed.WorldEffectEvents[0].Sequence == 3 && trimmed.WorldEffectEvents[^1].Sequence == 2050
            && first.WorldEffectEvents.Count == 1 && first.WorldEffectEvents[0].Sequence == 1
            && firstFrame.AsSpan().SequenceEqual(WorldEffectPackets.FromEvent(first.WorldEffectEvents[0], first.Elapsed))
            && SameJournals(trimmed, world.Snapshot()),
            "Append/upper-bound trim reused a stale journal, mutated an older observer or changed native output.");
        Require(ReferenceEquals(empty.CombatEvents, trimmed.CombatEvents)
            && ReferenceEquals(empty.PlayerOrdinaryEvents, trimmed.PlayerOrdinaryEvents)
            && ReferenceEquals(empty.PlayerSkillEvents, trimmed.PlayerSkillEvents)
            && ReferenceEquals(empty.PlayerEffectDamageEvents, trimmed.PlayerEffectDamageEvents)
            && ReferenceEquals(empty.PlayerFuryEvents, trimmed.PlayerFuryEvents)
            && ReferenceEquals(empty.GeneratorActions, trimmed.GeneratorActions)
            && ReferenceEquals(empty.MonsterSkillEvents, trimmed.MonsterSkillEvents),
            "One event family invalidated unrelated unchanged event arrays.");
        var immutable = false;
        try { ((IList<SceneWorldEffectEvent>)trimmed.WorldEffectEvents).Clear(); }
        catch (NotSupportedException) { immutable = true; }
        Require(immutable, "An observer can mutate a shared event array.");

        var output = new MemoryOutput();
        await using var view = new ZoneSceneRuntime(scene, lease, effectNames: _ => "snapshot fixture",
            publicationAllowed: () => !world.IsMapActionReserved(lease));
        var reservation = world.TryReserveMapAction(Guid.NewGuid(), lease, [])
            ?? throw new InvalidOperationException("Actual before-image reservation failed.");
        var fixedBuff = reservation.Inspect(() => effects.PrepareBatch([new(2, owner, owner, 1, 1, 100)], TimeSpan.Zero));
        Require(reservation.Install(() =>
        {
            world.InstallMapBusinessChange(lease, new() { CurrentHp = 90 });
            return world.TryCommitCombatEffectState(fixedBuff,
                CurrentOrdinaryEffectBuffBindings.Resolve(fixedBuff.Result, _ => 1, "Synthetic snapshot publication"));
        }), "Actual reserved HP/Buff installation failed.");
        var hidden = world.Snapshot();
        Require(hidden.Actors.Single(actor => actor.ActorId == lease.ActorId).CurrentHp == 77
            && !hidden.CombatBuffs!.Active.Any(value => value.Owner == owner && value.Instance.Definition.EffectId == 2),
            "Caching published a reserved private HP/Buff before its actual release.");
        var privateGroup = new List<byte[]>();
        await view.EnqueueCommittedResultAsync(CharacterInitialProfile.Create(4) with { CurrentHp = 90, MaxHp = 100 }, [],
            frames => privateGroup.AddRange(frames), [new(2, 1, 13)]);
        Require(privateGroup.Any(packet => OwnHp(packet)
            && BinaryPrimitives.ReadInt32LittleEndian(packet.AsSpan(8)) == 13), "The real private HP publication was not admitted.");
        await view.RefreshAsync(output, CancellationToken.None);
        Require(!output.Frames.Any(OwnHp), "An old reserved before-image rolled back already privately published HP.");
        reservation.ConfirmCompletion();
        var published = world.Snapshot();
        Require(published.Actors.Single(actor => actor.ActorId == lease.ActorId).CurrentHp == 90
            && published.CombatBuffs!.Active.Any(value => value.Owner == owner && value.Instance.Definition.EffectId == 2)
            && hidden.Actors.Single(actor => actor.ActorId == lease.ActorId).CurrentHp == 77
            && ReferenceEquals(published.WorldEffectEvents, trimmed.WorldEffectEvents),
            "Event reuse cached an entire frame, hid the actual released HP/Buff or mutated an older before-image.");
        await view.RefreshAsync(output, CancellationToken.None);
        Require(!output.Frames.Any(OwnHp), "Fresh post-release presentation duplicated or rolled back the private HP result.");

        var oldBuff = published.CombatBuffs!.Active.Single(value => value.Owner == owner && value.Instance.Definition.EffectId == 2);
        Require(effects.TryReadEffectInstance(owner, oldBuff.Instance.InstanceId, out var oldInstance)
            && ReferenceEquals(oldInstance, oldBuff.Instance), "A public buff did not use its exact current immutable instance.");
        var refreshReservation = world.TryReserveMapAction(Guid.NewGuid(), lease, [])
            ?? throw new InvalidOperationException("Buff refresh before-image reservation failed.");
        var refresh = refreshReservation.Inspect(() => effects.PrepareBatch([new(2, owner, owner, 1, 1, 200)], TimeSpan.Zero));
        Require(refreshReservation.Install(() => world.TryCommitCombatEffectState(refresh,
                CurrentOrdinaryEffectBuffBindings.Resolve(refresh.Result, _ => 1, "Exact buff read refresh")))
            && effects.TryReadEffectInstance(owner, oldBuff.Instance.InstanceId, out var currentInstance)
            && currentInstance.ExpiresAt == TimeSpan.FromSeconds(20),
            "The installed runtime refresh did not expose its actual new deadline.");
        var protectedBuff = world.Snapshot().CombatBuffs!.Active.Single(value => value.Owner == owner && value.Instance.Definition.EffectId == 2);
        Require(ReferenceEquals(protectedBuff.Instance, oldBuff.Instance) && protectedBuff.Instance.ExpiresAt == TimeSpan.FromSeconds(10),
            "The exact runtime reader bypassed the existing reserved public buff before-image.");
        refreshReservation.ConfirmCompletion();
        var freshBuff = world.Snapshot().CombatBuffs!.Active.Single(value => value.Owner == owner && value.Instance.Definition.EffectId == 2);
        Require(freshBuff.Instance.ExpiresAt == TimeSpan.FromSeconds(20) && oldBuff.Instance.ExpiresAt == TimeSpan.FromSeconds(10),
            "Release returned a stale exact instance or mutated the older observer's deadline.");
        Require(world.TryCommitCombatEffectState(effects.PrepareRemoval(owner, [2]))
            && !effects.TryReadEffectInstance(owner, oldBuff.Instance.InstanceId, out _)
            && !world.Snapshot().CombatBuffs!.Active.Any(value => value.Owner == owner && value.Instance.Definition.EffectId == 2),
            "An exact runtime removal remained in the next public buff snapshot.");

        bool OwnHp(byte[] packet) => packet.Length == 12
            && BinaryPrimitives.ReadUInt16LittleEndian(packet) == ActorStatePackets.PropertyDeltaMessage
            && BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(2)) == lease.ActorId
            && BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(6)) == ActorStatePackets.CurrentHpProperty;
        static bool SameJournals(SharedSceneSnapshot a, SharedSceneSnapshot b)
            => ReferenceEquals(a.CombatEvents, b.CombatEvents) && ReferenceEquals(a.PlayerOrdinaryEvents, b.PlayerOrdinaryEvents)
                && ReferenceEquals(a.PlayerSkillEvents, b.PlayerSkillEvents) && ReferenceEquals(a.PlayerEffectDamageEvents, b.PlayerEffectDamageEvents)
                && ReferenceEquals(a.PlayerFuryEvents, b.PlayerFuryEvents) && ReferenceEquals(a.GeneratorActions, b.GeneratorActions)
                && ReferenceEquals(a.MonsterSkillEvents, b.MonsterSkillEvents) && ReferenceEquals(a.WorldEffectEvents, b.WorldEffectEvents);
    }
}
