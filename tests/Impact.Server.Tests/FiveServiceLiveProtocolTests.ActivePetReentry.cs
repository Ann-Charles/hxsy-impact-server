using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Text.Json;
using Impact.Server.Domain;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Protocol;

internal static partial class FiveServiceLiveProtocolTests
{
    private sealed record ActivePetReentryFrame(long Observer, string Phase, long Timestamp,
        DateTimeOffset Utc, ushort Opcode, uint Actor, string Hex);

    private static async Task VerifyPartyActivePetReentry(IReadOnlyList<Role> roles, uint[] targets,
        ClientSkillCatalog skills, ClientCombatEffectProgramCatalog programs, PersistentCombatRoster roster,
        List<PartyCastReceipt> receipts, string evidence)
    {
        var directory = Path.Combine(evidence, "active-pet-reentry");
        Directory.CreateDirectory(directory);
        var owner = roles.Single(role => role.Character.ClassId == 2048);
        var peers = roles.Where(role => role != owner).ToArray();
        Require(peers.Length == 3, "Active-pet reentry requires three independent peers to remain in Map.");
        var peerWires = peers.ToDictionary(peer => peer.Character.Id, peer => peer.PartyWire);
        var priorObservers = roles.ToDictionary(role => role, role => role.partyActivePetReentryObserver);
        var wire = new ConcurrentQueue<ActivePetReentryFrame>();
        var checkpoints = new List<object>();
        var firstReceipt = receipts.Count;
        var phase = "before-active-owner-exit";
        var passed = false;
        Exception? failure = null;
        var oldActors = new HashSet<uint>();
        foreach (var role in roles)
        {
            role.partyScythePrograms = programs;
            var prior = priorObservers[role];
            Volatile.Write(ref role.partyActivePetReentryObserver, packet =>
            {
                prior?.Invoke(packet);
                var opcode = Id(packet);
                if (opcode != SceneEntityPackets.SpawnMessage && opcode != SceneEntityPackets.RemoveMessage
                    || opcode == SceneEntityPackets.SpawnMessage && packet.Length < 8
                    || opcode == SceneEntityPackets.RemoveMessage && packet.Length != 6) return;
                wire.Enqueue(new(role.Character.Id, Volatile.Read(ref phase), Stopwatch.GetTimestamp(), DateTimeOffset.UtcNow,
                    opcode, BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(2)), Convert.ToHexString(packet)));
            });
        }
        try
        {
            var before = owner.CapturePartyScytheHealing(checked((uint)owner.Character.Id), "live-pets-before-owner-exit");
            oldActors = before.Pets.Select(pet => pet.Actor).ToHashSet();
            var peerBefore = peers.Select(peer => peer.CapturePartyScytheHealing(checked((uint)owner.Character.Id),
                "peer-live-pets-before-owner-exit")).ToArray();
            checkpoints.Add(new { Phase = phase, Owner = before, Peers = peerBefore });
            Require(before.Pets.Count == 3 && oldActors.Count == 3 && before.Pets.All(pet => pet.Owner == owner.Character.Id
                && pet.CurrentHp is > 0) && before.Pets.Select(pet => pet.Template).Distinct().Count() == 3,
                "Active-pet reentry must begin with three exact distinct live owned pets; none were fabricated.");
            Require(peerBefore.All(view => view.Pets.Select(pet => pet.Actor).ToHashSet().SetEquals(oldActors)
                && view.Pets.All(pet => pet.Owner == owner.Character.Id && pet.CurrentHp is > 0)),
                "Every retained peer must actually see all three live old owned pets before the owner leaves.");
            var oldOwner = roster.ReadOwner(owner.Character);
            Require(oldOwner.OwnerPresent, "Active-pet exit has no actual current owner epoch.");
            var departedAt = Stopwatch.GetTimestamp();
            Volatile.Write(ref phase, "old-owner-selection-and-confirmed-release");
            await owner.ReturnToSelection();
            await WaitReleased(roster.Target, owner.Character);
            var releasedOwner = roster.ReadOwner(owner.Character);
            Require(!releasedOwner.OwnerPresent && releasedOwner.OwnerEpoch == oldOwner.OwnerEpoch,
                "The departing active-pet owner did not reach its exact old epoch Confirmed release.");
            await Until(() => peers.All(peer => oldActors.All(actor => wire.Any(frame => frame.Observer == peer.Character.Id
                && frame.Opcode == SceneEntityPackets.RemoveMessage && frame.Actor == actor && frame.Timestamp >= departedAt))),
                "A retained peer did not receive exact S34024 removal for every old pet actor.");
            var removedViews = peers.Select(peer => peer.CapturePartyScytheHealing(checked((uint)owner.Character.Id),
                "peer-after-old-pet-removals")).ToArray();
            Require(removedViews.All(view => view.Pets.All(pet => !oldActors.Contains(pet.Actor))),
                "A retained peer still holds an old pet after its native removal.");
            checkpoints.Add(new { Phase = phase, BeforeOwner = oldOwner, ConfirmedOwner = releasedOwner,
                Peers = removedViews, ExactRemovals = wire.Where(frame => frame.Timestamp >= departedAt
                    && frame.Opcode == SceneEntityPackets.RemoveMessage && oldActors.Contains(frame.Actor)).ToArray() });

            Volatile.Write(ref phase, "new-owner-entry-before-summon");
            var enteredAt = Stopwatch.GetTimestamp();
            await owner.EnterZone();
            var newOwner = roster.ReadOwner(owner.Character);
            Require(newOwner.OwnerPresent && newOwner.OwnerEpoch == checked(oldOwner.OwnerEpoch + 1),
                "Active-pet reentry did not acquire the actual next owner epoch.");
            await owner.ReturnToPartyBoss(roles[0].whipSpawnPositionForParty);
            await AwaitPartyVisibility([owner], targets);
            var reentered = owner.CapturePartyScytheHealing(checked((uint)owner.Character.Id), "new-owner-before-native-summon");
            checkpoints.Add(new { Phase = phase, Owner = newOwner, Pets = reentered });
            Require(reentered.Pets.Count == 0 && owner.PartyOwnedScytheSummons().Length == 0
                && !wire.Any(frame => frame.Observer == owner.Character.Id && frame.Timestamp >= enteredAt
                    && frame.Opcode == SceneEntityPackets.SpawnMessage && oldActors.Contains(frame.Actor)),
                "Old pets or an unrequested owned pet returned with the new owner incarnation.");
            await owner.SelectScytheSummons(); // Preserve the three real persistent choices; fill only a genuine gap.

            Volatile.Write(ref phase, "first-new-three-pets");
            var summon = SelectPartyRotation(owner, skills, null).Single(skill => PartySkillGroup(skill) == 52503);
            var summoned = await owner.PartyCast(summon, targets, "active-pet-reentry-first-summon", 7000);
            receipts.Add(summoned);
            Require(PartyCastCompleted(summoned), "The actually granted post-reentry summon did not complete.");
            await owner.WaitPartyScytheSummons();
            var born = owner.CapturePartyScytheHealing(checked((uint)owner.Character.Id), "first-new-owned-actors-after-reentry");
            var newActors = born.Pets.Select(pet => pet.Actor).ToHashSet();
            Require(born.Pets.Count == 3 && newActors.Count == 3 && !newActors.Overlaps(oldActors)
                && born.Pets.All(pet => pet.Owner == owner.Character.Id && pet.CurrentHp is > 0
                    && pet.BirthTimestamp >= summoned.RequestSentTimestamp)
                && born.Pets.Select(pet => pet.Template).Distinct().Count() == 3,
                "The native post-reentry summon did not produce three distinct fresh live actors with the actual owner.");
            await Until(() => peers.All(peer => peer.CapturePartyScytheHealing(checked((uint)owner.Character.Id),
                    "retained-peer-new-pets").Pets.Select(pet => pet.Actor).ToHashSet().SetEquals(newActors)),
                "The retained peers did not receive the three actual new owned pet births.");
            Require(peers.All(peer => ReferenceEquals(peer.PartyWire, peerWires[peer.Character.Id])),
                "A peer changed its Zone connection during the isolated owner-exit/new-pet stage.");
            Require(peers.All(peer => newActors.All(actor => wire.Any(frame => frame.Observer == peer.Character.Id
                && frame.Opcode == SceneEntityPackets.SpawnMessage && frame.Actor == actor
                && frame.Timestamp >= summoned.RequestSentTimestamp))),
                "A retained peer lacks raw S36124 evidence for a fresh post-reentry pet.");
            checkpoints.Add(new { Phase = phase, Summon = summoned, Owner = born, PeersStayedInMap = true,
                Peers = peers.Select(peer => peer.CapturePartyScytheHealing(checked((uint)owner.Character.Id),
                    "first-new-actors-retained-peer")).ToArray() });

            Volatile.Write(ref phase, "post-reentry-attack");
            var attacking = SelectPartyRotation(owner, skills, null).First(skill => skill.Targeting?.TargetMode == 4);
            var attack = await owner.PartyCast(attacking, targets, "active-pet-reentry-attack", 7000);
            receipts.Add(attack);
            Require(PartyCastCompleted(attack) && attack.DamageResults > 0 && attack.TargetHpDelta < 0,
                "The reentered owner could not execute its actual granted attack and corresponding boss HP damage.");

            // Separate qualification stage: fresh summons and, when needed, a
            // peer's normal visibility reentry supply the current maximum HP.
            // These later actor/observer sets never prove the old removals above.
            Volatile.Write(ref phase, "post-reentry-three-pet-healing");
            var healingObserver = await PreparePartyScytheHealing(owner, roles, targets, skills, programs, receipts,
                directory, peer => WaitReleased(roster.Target, peer.Character));
            var healing = SelectPartyRotation(owner, skills, null).Single(skill => skill.SkillId == 52513);
            var healed = await owner.PartyCast(healing, targets, "active-pet-reentry-three-pet-healing", 7000,
                beforeSend: () => healingObserver.CapturePartyScytheHealing(checked((uint)owner.Character.Id),
                    "post-reentry52513-send-fence") with
                    { CasterPets = owner.CapturePartyScytheHealing(checked((uint)owner.Character.Id), "post-reentry-caster52513-send-fence").Pets });
            receipts.Add(healed);
            Require(PartyCastCompleted(healed), "The post-reentry actually granted52513 did not complete.");
            VerifyExactPartyCastRoot(owner, healing, healed, checked((uint)owner.Character.Id));
            await VerifyPartyScytheHealing(owner, healingObserver, healing, healed, programs, directory);
            Require(!wire.Any(frame => frame.Timestamp >= enteredAt && frame.Opcode == SceneEntityPackets.SpawnMessage
                && oldActors.Contains(frame.Actor)), "An old pet actor reappeared after the new owner entry.");
            passed = true;
            Volatile.Write(ref phase, "complete");
            Console.WriteLine($"PARTY active-pet reentry PASS: char={owner.Character.Id}; old={string.Join(',', oldActors.Order())}; firstNew={string.Join(',', newActors.Order())}; ownerEpoch={oldOwner.OwnerEpoch}->{newOwner.OwnerEpoch}");
        }
        catch (Exception error) when (error is not OutOfMemoryException)
        {
            failure = error;
            throw;
        }
        finally
        {
            foreach (var role in roles) Volatile.Write(ref role.partyActivePetReentryObserver, priorObservers[role]);
            try
            {
                await File.WriteAllTextAsync(Path.Combine(directory, "active-pet-reentry.json"), JsonSerializer.Serialize(new
                {
                    Passed = passed, Phase = phase, Failure = failure?.ToString(), Owner = owner.Character.Id, OldActors = oldActors.Order(),
                    Checkpoints = checkpoints, Receipts = receipts.Skip(firstReceipt).ToArray(), Wire = wire.ToArray(),
                    Boundary = "Three peers keep the same Zone connection through old-pet removal, owner reentry and the first new three births. The later52513 stage may resummon and refresh one peer's current maximum through normal reentry; it has independent actor and visibility generations. S36124 carries owner actor, not a server incarnation; actual owner epoch is read separately after native admission. This optional case does not establish the cause of the earlier collision."
                }, new JsonSerializerOptions { WriteIndented = true }));
            }
            catch (Exception writeError) when (failure is not null && writeError is not OutOfMemoryException)
            { Console.Error.WriteLine($"PARTY active-pet evidence write failed; original failure preserved: {writeError}"); }
        }

        static async Task Until(Func<bool> observed, string failure)
        {
            using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(15));
            try { while (!observed()) await Task.Delay(25, deadline.Token); }
            catch (OperationCanceledException error) when (deadline.IsCancellationRequested)
            { throw new TimeoutException(failure, error); }
        }
    }

    private sealed partial class Role
    {
        internal Action<byte[]>? partyActivePetReentryObserver;
        private void ObserveActivePetReentryPacket(byte[] packet)
            => Volatile.Read(ref partyActivePetReentryObserver)?.Invoke(packet);
    }
}
