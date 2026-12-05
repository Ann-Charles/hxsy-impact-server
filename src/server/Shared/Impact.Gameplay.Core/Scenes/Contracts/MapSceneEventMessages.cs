using Impact.Server.Domain;
using Impact.Server.Persistence;

namespace Impact.Map.Runtime;

// These values describe the original role outbox and a single ordered graph
// turn. The scene program and actual reservation stay in Map.
public enum MapSceneEventOriginKind { Quest = 1, Item = 2, Arrival = 3, Runtime = 4 }
public sealed record MapSceneEventProducedSource(Guid SourceId, long SourceSequence, uint MapId, uint EventId,
    ScenePlayerLease Owner, Guid ProducerIncarnation, uint GatewayId = 0)
{
    public long NotBeforeUtcMs { get; init; }
    public MapSceneClientTriggerSource? ClientTrigger { get; init; }
}
public sealed record MapSceneEventProduction(Guid CutId, IReadOnlyList<MapSceneEventProducedSource> Sources);
public sealed record MapSceneEventOrigin(Guid RunId, MapSceneEventOriginKind Kind, uint MapId,
    uint RootEventId, uint StartNpc, uint DelaySeconds)
{
    public QuestSceneEventKey? QuestKey { get; init; }
    public Guid OriginIdentity { get; init; }
    public SceneGatewaySelection? NativeGatewaySelection { get; init; }
}
public sealed record MapSceneEventScheduled(uint EventId, long DueUtcMs, long Sequence);
public sealed record MapSceneEventCursor(uint EventId, int BranchIndex, int ActionIndex, bool? BranchAccepted);
public enum MapSceneEventTermination { Completed = 0, RetiredByTransfer = 1, SceneRetired = 2 }
public sealed record MapSceneEventProgress(long StepSequence, long QueueSequence,
    IReadOnlyList<MapSceneEventScheduled> Pending, MapSceneEventCursor? Cursor, bool Completed)
{
    public MapSceneEventTermination Termination { get; init; }
}
public sealed record MapSceneEventConditionFact(int ConditionIndex, bool Satisfied);
public sealed record MapSceneEventStep(MapSceneEventOrigin Origin, MapSceneEventProgress Before,
    MapSceneEventCursor Dispatch, bool EventEnabled, IReadOnlyList<MapSceneEventConditionFact> SceneConditions)
{
    public MapGameSelfItemFact? SelfBuff { get; init; }
    public MapSceneClientTriggerSource? ClientTrigger { get; init; }
}
public sealed record MapSceneEventStepResult(MapSceneEventOrigin Origin, string SourceHash,
    MapSceneEventProgress After)
{
    public bool BranchAccepted { get; init; }
}
public sealed record MapSceneEventRegistration(MapSceneEventOrigin Origin, MapSceneEventProgress Progress);

public static class MapSceneEventProgression
{
    public static MapSceneEventProgress Start(MapSceneEventOrigin origin, long now)
    {
        if (origin.RunId == Guid.Empty || origin.MapId == 0 || origin.RootEventId == 0
            || origin.DelaySeconds > 3600) throw new InvalidDataException("Invalid scene graph origin.");
        return new(0, 1, [new(origin.RootEventId, checked(now + origin.DelaySeconds * 1000L), 1)], null, false);
    }

    public static MapSceneEventCursor? Dispatch(MapSceneEventProgress progress, long now)
    {
        Validate(progress);
        if (progress.Completed) return null;
        if (progress.Cursor is { } cursor) return cursor;
        var due = progress.Pending.OrderBy(value => value.DueUtcMs).ThenBy(value => value.Sequence).FirstOrDefault();
        return due is not null && due.DueUtcMs <= now ? new(due.EventId, 0, 0, null) : null;
    }

    // Actual dispatch time schedules a child. Expired ancestors never cause
    // recursive catch-up; every condition and action owns its own common turn.
    public static MapSceneEventProgress Advance(MapSceneEventStep step, SceneEventProgram program,
        long now, bool branchAccepted, bool retiredByTransfer = false)
    {
        var before = step.Before;
        var cursor = Dispatch(before, now) ?? throw new InvalidDataException("Scene graph turn is not due.");
        if (cursor != step.Dispatch || program.EventId != cursor.EventId || cursor.BranchIndex >= program.Branches.Count)
            throw new InvalidDataException("Scene graph turn changed its canonical dispatch.");
        var queue = before.Pending.ToList();
        if (before.Cursor is null)
        {
            var due = queue.OrderBy(value => value.DueUtcMs).ThenBy(value => value.Sequence).First();
            queue.Remove(due);
        }
        var sequence = before.QueueSequence;
        if (retiredByTransfer)
        {
            if (cursor.BranchAccepted != true || branchAccepted != true
                || program.Branches[cursor.BranchIndex].Actions[cursor.ActionIndex] is not ScenePlayerTransport transport
                || transport.MapId == step.Origin.MapId)
                throw new InvalidDataException("Scene graph transfer retirement requires its actual cross-map terminal action.");
            return new(checked(before.StepSequence + 1), sequence, [], null, true) { Termination = MapSceneEventTermination.RetiredByTransfer };
        }
        MapSceneEventCursor? next;
        var branch = program.Branches[cursor.BranchIndex];
        if (!step.EventEnabled) next = null;
        else if (cursor.BranchAccepted is null)
            next = branchAccepted && branch.Actions.Count != 0 ? cursor with { BranchAccepted = true }
                : NextBranch(program, cursor);
        else
        {
            if (cursor.BranchAccepted != true || cursor.ActionIndex >= branch.Actions.Count)
                throw new InvalidDataException("Scene graph action has no accepted original branch.");
            if (branch.Actions[cursor.ActionIndex] is SceneTriggerEvent trigger)
                queue.Add(new(trigger.EventId, checked(now + trigger.DelaySeconds * 1000L), checked(++sequence)));
            next = cursor.ActionIndex + 1 < branch.Actions.Count
                ? cursor with { ActionIndex = cursor.ActionIndex + 1 } : NextBranch(program, cursor);
        }
        if (queue.Count > 1024 || before.StepSequence >= 131072)
            throw new InvalidDataException("Scene graph progression exceeds its canonical closure budget.");
        return new(checked(before.StepSequence + 1), sequence,
            queue.OrderBy(value => value.DueUtcMs).ThenBy(value => value.Sequence).ToArray(), next,
            next is null && queue.Count == 0);
    }

    public static void Validate(MapSceneEventProgress progress)
    {
        if (progress.StepSequence < 0 || progress.QueueSequence < 0 || progress.Pending.Count > 1024
            || progress.Pending.Any(value => value.EventId == 0 || value.DueUtcMs < 0 || value.Sequence <= 0
                || value.Sequence > progress.QueueSequence)
            || progress.Pending.Select(value => value.Sequence).Distinct().Count() != progress.Pending.Count
            || progress.Cursor is { } cursor && (cursor.EventId == 0 || cursor.BranchIndex < 0 || cursor.ActionIndex < 0)
            || !Enum.IsDefined(progress.Termination) || progress.Termination != MapSceneEventTermination.Completed && !progress.Completed
            || progress.Completed != (progress.Cursor is null && progress.Pending.Count == 0))
            throw new InvalidDataException("Invalid fixed scene graph progress.");
    }

    private static MapSceneEventCursor? NextBranch(SceneEventProgram program, MapSceneEventCursor current)
        => current.BranchIndex + 1 < program.Branches.Count ? new(current.EventId, current.BranchIndex + 1, 0, null) : null;
}
