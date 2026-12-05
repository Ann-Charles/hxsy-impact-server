using Impact.Service.Contracts;
using Impact.World.Operations;

internal static partial class FiveServicePublicFoundationTests
{
    // Pending the next concentrated batch; no test project is built or run
    // during the implementation-only phase.
    private static void VerifyActualGameOnlyParticipant()
    {
        var game = Identity(ServiceKind.Game); var map = Identity(ServiceKind.Map); var archive = Identity(ServiceKind.Archive);
        var owner = new CharacterOwnerIdentity(new(911, 911), game, 1, "game-only-owner");
        var actor = new SceneActorIdentity(new("game-only-map", 0, 1, map), 911, Guid.NewGuid(), Guid.NewGuid());
        var identity = new CommonOperationIdentity(Guid.NewGuid(), Guid.NewGuid(), owner, actor,
            new("game-local", 1, 1, Hash, 1), CommonConsistency.OrdinaryMemory, null);
        var participant = CommonParticipantIdentity.ForCharacter(owner);
        var plan = new CommonOperationPlan(identity, [participant]);
        if (!plan.IsCharacterOnly) throw new InvalidOperationException("Actual Game-only plan lost its participant boundary.");
        Expect<ServiceContractException>(() => new CommonOperationPlan(identity, [CommonParticipantIdentity.ForActor(actor)]));
        Expect<ServiceContractException>(() => _ = plan with { CapacityClass = CommonOperationCapacityClass.Completion });
        var common = new CommonOperationCoordinator(game);
        var local = new CommonParticipantJournal(game); var remote = new CommonParticipantJournal(map);
        common.Admit(plan, 1, 1024);
        remote.RequireCharacterOnlyObservationWindow(plan, 1);
        Expect<ServiceContractException>(() => remote.Prepare(plan, CommonParticipantIdentity.ForActor(actor), 1,
            Guid.NewGuid(), 0, Hash, 1024));
        common.RecordPrepared(game, local.Prepare(plan, participant, 1, Guid.NewGuid(), 0, Hash, 1024));
        var decision = common.Decide(identity, Guid.NewGuid(), CommonDecisionKind.Commit);
        local.ObserveDecision(game, decision, participant);
        common.RecordApplied(game, local.RecordApplied(identity, participant, 1));
        var finalize = common.DecideFinalize(identity, Guid.NewGuid());
        local.ObserveFinalize(game, finalize, participant);
        var proof = common.RecordFinalized(game, local.RecordFinalized(identity, participant))!;
        var done = common.RecordCompletionConfirmed(game, local.ConfirmCompletion(game, proof, participant));
        if (done.Progress.Phase != CommonOperationPhase.Finalized || done.Plan.Participants.Count != 1
            || remote.Capture(CommonParticipantIdentity.ForActor(actor)).Operations.Count != 0)
            throw new InvalidOperationException("Game-only completion invented Map participation or omitted real Game confirmation.");
        var receipt = new CommonSavedPrefixReceipt(owner, 1, 1, new("snapshot-batch", "game-only-save", Hash), archive);
        remote.ConfirmSavedPrefix(game, receipt);
        Expect<ServiceContractException>(() => remote.RequireCharacterOnlyObservationWindow(plan, 1));
        var next = new CommonOperationPlan(new(Guid.NewGuid(), Guid.NewGuid(), owner, actor,
            new("game-local", 1, 1, Hash, 1), CommonConsistency.OrdinaryMemory, null), [participant]);
        remote.RequireCharacterOnlyObservationWindow(next, 2);
    }
}
