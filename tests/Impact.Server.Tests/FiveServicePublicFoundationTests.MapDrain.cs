using Impact.Game;

internal static partial class FiveServicePublicFoundationTests
{
    private static async Task VerifyMapDrainDependency()
    {
        var retirementEntered = Signal(); var worldDrainEntered = Signal(); var mapDrainEntered = Signal();
        var peerActuallyClosed = Signal(); var acceptedSourceCompleted = Signal();
        var worldReplyWritten = Signal(); var mapReplyWritten = Signal();
        var sourceCompletions = 0;
        var draining = GameApplication.DrainAcceptedMapWorkAsync(async () =>
        {
            retirementEntered.TrySetResult();
            await peerActuallyClosed.Task;
            Interlocked.Increment(ref sourceCompletions);
            acceptedSourceCompleted.TrySetResult();
        }, async () =>
        {
            worldDrainEntered.TrySetResult();
            await acceptedSourceCompleted.Task; await worldReplyWritten.Task;
        }, async () =>
        {
            mapDrainEntered.TrySetResult();
            await acceptedSourceCompleted.Task; await mapReplyWritten.Task;
        });
        await Task.WhenAll(retirementEntered.Task, worldDrainEntered.Task, mapDrainEntered.Task).WaitAsync(Bound);
        Require(!draining.IsCompleted && sourceCompletions == 0,
            "Game drain skipped the original source or waited on its RPC before starting actual route closure.");
        peerActuallyClosed.TrySetResult(); await acceptedSourceCompleted.Task.WaitAsync(Bound);
        Require(!draining.IsCompleted && sourceCompletions == 1,
            "Game drain treated source completion as both actual accepted reply prefixes.");
        worldReplyWritten.TrySetResult();
        Require(!draining.IsCompleted, "Game drain lost its remaining Map reply prefix.");
        mapReplyWritten.TrySetResult(); await draining.WaitAsync(Bound);
        Require(sourceCompletions == 1, "A request drain re-executed the original Map source.");
    }
}
