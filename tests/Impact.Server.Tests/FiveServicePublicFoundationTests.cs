using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;
using Impact.Service.Contracts;
using Impact.Service.Hosting;
using Impact.Service.Transport;
using Impact.World.Operations;

internal static partial class FiveServicePublicFoundationTests
{
    private static readonly TimeSpan Bound = TimeSpan.FromSeconds(10);
    private static readonly string Hash = new('a', 64);

    internal static Task CommonCapacity()
    {
        var game = Identity(ServiceKind.Game); var map = Identity(ServiceKind.Map); var archive = Identity(ServiceKind.Archive);
        var owner = new CharacterOwnerIdentity(new(1, 1), game, 1, "capacity-owner");
        var actor = new SceneActorIdentity(new("capacity-map", 0, 1, map), 1, Guid.NewGuid(), Guid.NewGuid());
        var character = CommonParticipantIdentity.ForCharacter(owner); var scene = CommonParticipantIdentity.ForActor(actor);
        var limits = new CommonOperationLimits(1, 1, 1024 * 1024);
        var coordinator = new CommonOperationCoordinator(game, limits);
        var gameJournal = new CommonParticipantJournal(game, limits); var mapJournal = new CommonParticipantJournal(map, limits);
        CommonOperationPlan Plan(CommonOperationCapacityClass lane = CommonOperationCapacityClass.Data)
            => new(new(Guid.NewGuid(), Guid.NewGuid(), owner, actor, new("capacity", 1, 1, Hash, 1),
                CommonConsistency.OrdinaryMemory, null), [character, scene]) { CapacityClass = lane };
        void Complete(CommonOperationPlan plan, long sequence)
        {
            coordinator.Admit(plan, sequence, 1024);
            var local = gameJournal.Prepare(plan, character, sequence, Guid.NewGuid(), sequence - 1, Hash, 1024);
            var remote = mapJournal.Prepare(plan, scene, sequence, Guid.NewGuid(), sequence - 1, Hash, 1024);
            coordinator.RecordPrepared(game, local); coordinator.RecordPrepared(map, remote);
            var decision = coordinator.Decide(plan.Identity, Guid.NewGuid(), CommonDecisionKind.Commit);
            gameJournal.ObserveDecision(game, decision, character); mapJournal.ObserveDecision(game, decision, scene);
            coordinator.RecordApplied(game, gameJournal.RecordApplied(plan.Identity, character, sequence));
            coordinator.RecordApplied(map, mapJournal.RecordApplied(plan.Identity, scene, sequence));
            var finalize = coordinator.DecideFinalize(plan.Identity, Guid.NewGuid());
            gameJournal.ObserveFinalize(game, finalize, character); mapJournal.ObserveFinalize(game, finalize, scene);
            coordinator.RecordFinalized(game, gameJournal.RecordFinalized(plan.Identity, character));
            var proof = coordinator.RecordFinalized(map, mapJournal.RecordFinalized(plan.Identity, scene))!;
            Require(gameJournal.HasConflict(character) && mapJournal.HasConflict(scene), "Half completion released a real reservation.");
            coordinator.RecordCompletionConfirmed(game, gameJournal.ConfirmCompletion(game, proof, character));
            coordinator.RecordCompletionConfirmed(map, mapJournal.ConfirmCompletion(game, proof, scene));
            Require(!gameJournal.HasConflict(character) && !mapJournal.HasConflict(scene), "Both completion failed to release reservations.");
        }
        var data = Plan(); Complete(data, 1);
        Expect<CommonOperationCapacityException>(() => coordinator.Admit(Plan(), 2, 1024));
        var completion = Plan(CommonOperationCapacityClass.Completion); Complete(completion, 2);
        Expect<ServiceContractException>(() => coordinator.Admit(completion with { CapacityClass = CommonOperationCapacityClass.Data }, 2, 1024));
        Expect<CommonOperationCapacityException>(() => coordinator.Admit(Plan(CommonOperationCapacityClass.Completion), 3, 1024));
        var rejected = Plan(); coordinator.AdmitForRejection(rejected, 3, 1024);
        Expect<ServiceContractException>(() => coordinator.Decide(rejected.Identity, Guid.NewGuid(), CommonDecisionKind.Commit));
        var abort = coordinator.Decide(rejected.Identity, Guid.NewGuid(), CommonDecisionKind.Abort);
        coordinator.RecordAborted(game, gameJournal.RejectBeforePreparation(game, abort, character, 3, 1024));
        coordinator.RecordAborted(map, mapJournal.RejectBeforePreparation(game, abort, scene, 3, 1024));
        Expect<CommonOperationCapacityException>(() => coordinator.AdmitForRejection(Plan(), 4, 1024));
        Require(coordinator.CaptureOwner(owner).CommonCompletedPrefix == 3 && coordinator.Count == 3
            && gameJournal.Count == 3 && mapJournal.Count == 3, "Data, positive completion and negative control did not retain independent exact roots.");
        var saved = new CommonSavedPrefixReceipt(owner, 3, 3, new("snapshot-batch", "capacity-save", Hash), archive);
        gameJournal.ConfirmSavedPrefix(game, saved); mapJournal.ConfirmSavedPrefix(game, saved); coordinator.ConfirmSavedPrefix(archive, saved);
        Require(coordinator.Count == 0 && gameJournal.Count == 0 && mapJournal.Count == 0, "Committed prefix failed to release all three budgets.");
        Expect<ServiceContractException>(() => gameJournal.Prepare(data, character, 1, Guid.NewGuid(), 0, Hash, 1024));
        coordinator.Admit(Plan(), 4, 1024);
        CommonOwnerIndexes();
        CommonMetadataSeparation();
        CommonHundredOwnerWindow();
        VerifyActualGameOnlyParticipant();
        Console.WriteLine("Common capacity: real two-participant commits, Data/Completion/Abort saturation and saved-prefix release passed.");
        return Task.CompletedTask;
    }

    private static void CommonOwnerIndexes()
    {
        var game = Identity(ServiceKind.Game); var map = Identity(ServiceKind.Map); var archive = Identity(ServiceKind.Archive);
        var a = new CharacterOwnerIdentity(new(1, 1), game, 1, "index-A");
        var b = new CharacterOwnerIdentity(new(1, 2), game, 1, "index-B");
        SceneActorIdentity Actor(uint id) => new(new("index-map", 0, 1, map), id, Guid.NewGuid(), Guid.NewGuid());
        var actorA = Actor(1); var actorB = Actor(2); var shared = CommonParticipantIdentity.ForActor(Actor(3));
        var limits = new CommonOperationLimits(16, 8, 4 * 1024 * 1024);
        var coordinator = new CommonOperationCoordinator(game, limits);
        var local = new CommonParticipantJournal(game, limits); var remote = new CommonParticipantJournal(map, limits);
        CommonOperationPlan Plan(CharacterOwnerIdentity owner, SceneActorIdentity actor) => new(
            new(Guid.NewGuid(), Guid.NewGuid(), owner, actor, new("index", 1, 1, Hash, 1), CommonConsistency.OrdinaryMemory, null),
            [CommonParticipantIdentity.ForCharacter(owner), CommonParticipantIdentity.ForActor(actor), shared]);
        CommonParticipantJournal Journal(CommonParticipantIdentity participant) => participant.Kind == CommonParticipantKind.Character ? local : remote;
        ServiceInstanceIdentity Authority(CommonParticipantIdentity participant) => participant.Kind == CommonParticipantKind.Character ? game : map;
        void Complete(CommonOperationPlan plan, long sequence)
        {
            coordinator.Admit(plan, sequence, 1024);
            foreach (var participant in plan.Participants)
                coordinator.RecordPrepared(Authority(participant), Journal(participant).Prepare(plan, participant, sequence, Guid.NewGuid(), 0, Hash, 1024));
            var decision = coordinator.Decide(plan.Identity, Guid.NewGuid(), CommonDecisionKind.Commit);
            foreach (var participant in plan.Participants)
            {
                Journal(participant).ObserveDecision(game, decision, participant);
                coordinator.RecordApplied(Authority(participant), Journal(participant).RecordApplied(plan.Identity, participant, sequence));
            }
            var finalize = coordinator.DecideFinalize(plan.Identity, Guid.NewGuid());
            CommonCompletionProof? proof = null;
            foreach (var participant in plan.Participants)
            {
                Journal(participant).ObserveFinalize(game, finalize, participant);
                proof = coordinator.RecordFinalized(Authority(participant), Journal(participant).RecordFinalized(plan.Identity, participant));
            }
            foreach (var participant in plan.Participants)
                coordinator.RecordCompletionConfirmed(Authority(participant), Journal(participant).ConfirmCompletion(game, proof!, participant));
        }
        void Save(CharacterOwnerIdentity owner, long prefix)
        {
            var receipt = new CommonSavedPrefixReceipt(owner, prefix, prefix, new("snapshot-batch", "index-" + owner.Key.CharacterId + "-" + prefix, Hash), archive);
            local.ConfirmSavedPrefix(game, receipt); remote.ConfirmSavedPrefix(game, receipt); coordinator.ConfirmSavedPrefix(archive, receipt);
        }
        var planA = Plan(a, actorA); var planB = Plan(b, actorB);
        Complete(planA, 1); Complete(planB, 1);
        Require(coordinator.CaptureOwner(a).Operations.Single().Plan.Identity == planA.Identity
            && coordinator.CaptureOwner(b).Operations.Single().Plan.Identity == planB.Identity
            && remote.Capture(shared).Operations.Count == 2
            && coordinator.ReadOwnerPrefixes(a) == (1, 1, 0) && coordinator.ReadOwnerPrefixes(b) == (1, 1, 0),
            "Different owners with the same sequence or one shared participant overwrote an indexed receipt.");
        Save(a, 1); Save(a, 1);
        Require(coordinator.Count == 1 && coordinator.RetainedBytes == CommonOperationMetadataBudget.Estimate(planB)
            && local.Count == 1 && remote.Count == 2 && remote.Capture(shared).Operations.Single().Plan.Identity == planB.Identity
            && coordinator.ReadOwnerPrefixes(a) == (1, 1, 1) && coordinator.ReadOwnerPrefixes(b) == (1, 1, 0),
            "A saved-prefix replay removed B's same-sequence receipt, capacity or owner prefix.");
        var negative = Plan(a, actorA); coordinator.AdmitForRejection(negative, 2, 1024);
        var abort = coordinator.Decide(negative.Identity, Guid.NewGuid(), CommonDecisionKind.Abort);
        foreach (var participant in negative.Participants)
            coordinator.RecordAborted(Authority(participant), Journal(participant).RejectBeforePreparation(game, abort, participant, 2, 1024));
        Save(b, 1);
        Require(coordinator.Count == 1 && local.Count == 1 && remote.Count == 2
            && remote.Capture(shared).Operations.Count == 0 && remote.Capture(shared).RejectedBeforePrepare!.Single().Plan.Identity == negative.Identity
            && coordinator.ReadOwnerPrefixes(a) == (2, 2, 1) && coordinator.ReadOwnerPrefixes(b) == (1, 1, 1),
            "B's save discarded A's retained negative participant or changed A's independent completion prefix.");
        Save(a, 2);
        Require(coordinator.Count == 0 && coordinator.RetainedBytes == 0 && local.Count == 0 && local.RetainedBytes == 0
            && remote.Count == 0 && remote.RetainedBytes == 0 && remote.Capture(shared).Operations.Count == 0
            && remote.Capture(shared).RejectedBeforePrepare!.Count == 0,
            "Indexed positive/negative cleanup left retained capacity or participant entries behind.");
        Expect<ServiceContractException>(() => remote.Prepare(planB, shared, 1, Guid.NewGuid(), 0, Hash, 1024));
        Console.WriteLine("Common indexes: distinct owners at equal sequences, shared multi-participant receipts, local prefix cleanup/replay, negative lane and exact zero retained budgets passed.");
    }

    private static void CommonMetadataSeparation()
    {
        var game = Identity(ServiceKind.Game); var map = Identity(ServiceKind.Map);
        var owner = new CharacterOwnerIdentity(new(1, 1), game, 1, "budget-owner");
        var actor = new SceneActorIdentity(new("budget-map", 0, 1, map), 1, Guid.NewGuid(), Guid.NewGuid());
        CommonOperationPlan Plan(CharacterOwnerIdentity selected, SceneActorIdentity selectedActor, long bodyBytes) => new(
            new(Guid.NewGuid(), Guid.NewGuid(), selected, selectedActor, new("budget", 1, 1, Hash, bodyBytes), CommonConsistency.OrdinaryMemory, null),
            [CommonParticipantIdentity.ForCharacter(selected), CommonParticipantIdentity.ForActor(selectedActor)]);
        var small = Plan(owner, actor, 1); var large = Plan(owner, actor, 8 * 1024 * 1024);
        Require(CommonOperationMetadataBudget.Estimate(small) == CommonOperationMetadataBudget.Estimate(large),
            "An external body length changed the charge for an identical retained metadata shape.");
        var derived = CommonOperationLimits.ForOwners(2, perOwner: 2);
        Require(derived.MaximumOperations == 4 && derived.MaximumOperationsPerOwner == 2
            && derived.MaximumRetainedBytes == 32L * 1024 * 1024
            && new Impact.Server.Persistence.CharacterAssetOptions().MaximumRetainedAssetBytes == 32L * 1024 * 1024,
            "Owner-window derivation changed the global metadata or actual per-role asset bound.");
        var common = new CommonOperationCoordinator(game, derived);
        common.Admit(small, 1, 1024); common.Admit(large, 2, 8 * 1024 * 1024);
        var ownerFailure = Capacity(() => common.Admit(Plan(owner, actor, 1), 3, 1024));
        Require(ownerFailure.Contains("reason=owner-count", StringComparison.Ordinal)
            && ownerFailure.Contains("current=2, limit=2", StringComparison.Ordinal),
            "Owner saturation lost its bounded classified diagnostic.");
        var b = new CharacterOwnerIdentity(new(1, 2), game, 1, "budget-owner");
        var actorB = new SceneActorIdentity(actor.Scene, 2, Guid.NewGuid(), Guid.NewGuid());
        var bPlan = Plan(b, actorB, 1); common.Admit(bPlan, 1, 1024);
        Require(common.Count == 3 && common.RetainedBytes == CommonOperationMetadataBudget.Estimate(small)
                + CommonOperationMetadataBudget.Estimate(large) + CommonOperationMetadataBudget.Estimate(bPlan),
            "A's large fixed asset reservation consumed B's unrelated metadata capacity.");
        common.Admit(Plan(b, actorB, 1), 2, 1024);
        var c = new CharacterOwnerIdentity(new(1, 3), game, 1, "budget-owner");
        var actorC = new SceneActorIdentity(actor.Scene, 3, Guid.NewGuid(), Guid.NewGuid());
        var countFailure = Capacity(() => common.Admit(Plan(c, actorC, 1), 1, 1024));
        Require(countFailure.Contains("reason=global-count", StringComparison.Ordinal)
            && countFailure.Contains("current=4, limit=4", StringComparison.Ordinal),
            "Global metadata count saturation lost its classified bounded diagnostic.");
        Expect<ServiceContractException>(() => common.Admit(large, 2, 8 * 1024 * 1024 + 1));
        var journal = new CommonParticipantJournal(game, derived);
        var reservation = Guid.NewGuid(); var character = CommonParticipantIdentity.ForCharacter(owner);
        journal.Prepare(large, character, 1, reservation, 0, Hash, 8 * 1024 * 1024);
        Require(journal.RetainedBytes == CommonOperationMetadataBudget.Estimate(large),
            "The participant journal charged the external asset body instead of its retained metadata.");
        Expect<ServiceContractException>(() => journal.Prepare(large, character, 1, reservation, 0, Hash, 8 * 1024 * 1024 + 1));
        var bytes = CommonOperationMetadataBudget.Estimate(small);
        var tight = new CommonOperationCoordinator(game, new(4, 2, bytes)); tight.Admit(small, 1, 1024);
        var byteFailure = Capacity(() => tight.Admit(bPlan, 1, 1024));
        Require(byteFailure.Contains("reason=metadata-bytes", StringComparison.Ordinal)
            && byteFailure.Contains($"current={bytes}", StringComparison.Ordinal)
            && byteFailure.Contains($"limit={bytes}", StringComparison.Ordinal), "Actual metadata saturation lost its numeric bound.");

        static string Capacity(Action action)
        {
            try { action(); }
            catch (CommonOperationCapacityException error) { return error.Message; }
            throw new InvalidOperationException("Expected a classified retained capacity rejection.");
        }
    }

    private static void CommonHundredOwnerWindow()
    {
        var game = Identity(ServiceKind.Game); var map = Identity(ServiceKind.Map); var archive = Identity(ServiceKind.Archive);
        var limits = CommonOperationLimits.ForOwners(100);
        var common = new CommonOperationCoordinator(game, limits);
        var local = new CommonParticipantJournal(game, limits); var remote = new CommonParticipantJournal(map, limits);
        var owners = new List<CharacterOwnerIdentity>();
        for (var index = 1; index <= 100; index++)
        {
            var owner = new CharacterOwnerIdentity(new(1, index), game, 1, "window-" + index); owners.Add(owner);
            var actor = new SceneActorIdentity(new("window-map", 0, 1, map), (uint)index, Guid.NewGuid(), Guid.NewGuid());
            var character = CommonParticipantIdentity.ForCharacter(owner); var scene = CommonParticipantIdentity.ForActor(actor);
            for (var sequence = 1; sequence <= 6; sequence++)
            {
                var plan = new CommonOperationPlan(new(Guid.NewGuid(), Guid.NewGuid(), owner, actor,
                    new("window", 1, 1, Hash, 8 * 1024 * 1024), CommonConsistency.OrdinaryMemory, null), [character, scene]);
                common.Admit(plan, sequence, 8 * 1024 * 1024);
                common.RecordPrepared(game, local.Prepare(plan, character, sequence, Guid.NewGuid(), sequence - 1, Hash, 8 * 1024 * 1024));
                common.RecordPrepared(map, remote.Prepare(plan, scene, sequence, Guid.NewGuid(), sequence - 1, Hash, 8 * 1024 * 1024));
                var decision = common.Decide(plan.Identity, Guid.NewGuid(), CommonDecisionKind.Commit);
                local.ObserveDecision(game, decision, character); remote.ObserveDecision(game, decision, scene);
                common.RecordApplied(game, local.RecordApplied(plan.Identity, character, sequence));
                common.RecordApplied(map, remote.RecordApplied(plan.Identity, scene, sequence));
                var finalize = common.DecideFinalize(plan.Identity, Guid.NewGuid());
                local.ObserveFinalize(game, finalize, character); remote.ObserveFinalize(game, finalize, scene);
                common.RecordFinalized(game, local.RecordFinalized(plan.Identity, character));
                var proof = common.RecordFinalized(map, remote.RecordFinalized(plan.Identity, scene))!;
                common.RecordCompletionConfirmed(game, local.ConfirmCompletion(game, proof, character));
                common.RecordCompletionConfirmed(map, remote.ConfirmCompletion(game, proof, scene));
            }
        }
        Require(common.Count == 600 && local.Count == 600 && remote.Count == 600
            && common.RetainedBytes <= limits.MaximumRetainedBytes && local.RetainedBytes <= limits.MaximumRetainedBytes
            && remote.RetainedBytes <= limits.MaximumRetainedBytes
            && owners.All(owner => common.ReadOwnerPrefixes(owner) == (6, 6, 0)),
            "The declared hundred-owner window still shared an old 512-item or external body-size barrier.");
        var retainedBytes = common.RetainedBytes;
        foreach (var owner in owners)
        {
            var saved = new CommonSavedPrefixReceipt(owner, 6, 6, new("snapshot", "window-" + owner.Key.CharacterId, Hash), archive);
            local.ConfirmSavedPrefix(game, saved); remote.ConfirmSavedPrefix(game, saved); common.ConfirmSavedPrefix(archive, saved);
        }
        Require(common.Count == 0 && local.Count == 0 && remote.Count == 0
            && common.RetainedBytes == 0 && local.RetainedBytes == 0 && remote.RetainedBytes == 0,
            "The complete hundred-owner saved prefix failed to retire all actual charged metadata.");
        Console.WriteLine($"Common metadata: 100 owners x 6 retained completions, 8MiB caller reservations, charged={retainedBytes} within unchanged 32MiB metadata/asset bounds, per-owner caps and exact final charge cleanup passed.");
    }

    internal static async Task OutboxPrefixes()
    {
        var writes = new List<int>();
        await using (var clean = new FairTransportOutbox<int>((frame, _) => { writes.Add(frame); return Task.CompletedTask; }, _ => { }))
        {
            Require(clean.TryEnqueue(new Frames([1, 2]), "A"), "Clean prefix was refused.");
            await clean.FlushAcceptedPrefixAsync().WaitAsync(Bound);
            clean.Abort(new IOException("Remote closed after write."));
            await clean.FlushAcceptedPrefixAsync().WaitAsync(Bound); await clean.DrainAsync(1000).WaitAsync(Bound);
            Require(writes.SequenceEqual([1, 2]) && !clean.TryEnqueue(new Frames([3]), "A"), "A clean closed link admitted new output or changed its completed prefix.");
        }
        var entered = Signal(); var release = Signal(); var failed = Signal();
        await using (var lost = new FairTransportOutbox<int>(async (_, token) =>
            { entered.TrySetResult(); await release.Task.WaitAsync(token); }, _ => failed.TrySetResult()))
        {
            Require(lost.TryEnqueue(new Frames([1, 2]), "A"), "Lost prefix was refused.");
            await entered.Task.WaitAsync(Bound);
            var prefix = lost.FlushAcceptedPrefixAsync();
            lost.Abort(new IOException("Actual mid-frame loss."));
            await ExpectAsync<IOException>(() => prefix); await ExpectAsync<IOException>(() => lost.FlushAcceptedPrefixAsync());
            await ExpectAsync<IOException>(() => lost.DrainAsync(1000)); await failed.Task.WaitAsync(Bound);
        }
        var first = Signal(); var unblock = Signal(); var observed = new List<int>();
        await using (var fair = new FairTransportOutbox<int>(async (frame, token) =>
        { lock (observed) observed.Add(frame); if (frame == 1) { first.TrySetResult(); await unblock.Task.WaitAsync(token); } }, _ => { },
            maximumRequests: 4, maximumBytes: 4096, reservedRequests: 1, reservedBytes: 1024))
        {
            Require(fair.TryEnqueue(new Frames([1]), "A"), "First data refused."); await first.Task.WaitAsync(Bound);
            Require(fair.TryEnqueue(new Frames([2]), "A") && fair.TryEnqueue(new Frames([3]), "B"), "Data reserve was unavailable.");
            Require(!fair.TryEnqueue(new Frames([4]), "C") && fair.TryEnqueue(new Frames([9]), "control", useReservedCapacity: true),
                "Data filled or bypassed the independent control reserve.");
            unblock.TrySetResult(); await fair.DrainAsync(1000).WaitAsync(Bound);
            Require(observed.Count == 4 && observed.IndexOf(3) < observed.IndexOf(2), "One routing owner blocked an unrelated accepted owner.");
        }
        Console.WriteLine("Outbox: completed closed prefix, real lost multi-frame prefix and fair reserved capacity passed.");
    }

    private sealed class Frames(int[] values) : IFrozenTransportMessage<int>
    {
        public long PayloadBytes => values.Length * 128;
        public int FrameCount => values.Length;
        public int Frame(int index) => values[index];
    }
    private static ServiceInstanceIdentity Identity(ServiceKind kind) => new(kind, Guid.NewGuid(), Guid.NewGuid());
    private static TaskCompletionSource Signal() => new(TaskCreationOptions.RunContinuationsAsynchronously);
    private static void Require(bool accepted, string diagnostic) { if (!accepted) throw new InvalidOperationException(diagnostic); }
    private static void Expect<T>(Action action) where T : Exception
    { try { action(); } catch (T) { return; } throw new InvalidOperationException("Expected " + typeof(T).Name); }
    private static async Task<T> ExpectAsync<T>(Func<Task> action) where T : Exception
    { try { await action().WaitAsync(Bound); } catch (T error) { return error; } throw new InvalidOperationException("Expected " + typeof(T).Name); }
    private static async Task Eventually(Func<bool> observed)
    {
        using var deadline = new CancellationTokenSource(Bound);
        while (!observed()) await Task.Delay(10, deadline.Token);
    }
}
