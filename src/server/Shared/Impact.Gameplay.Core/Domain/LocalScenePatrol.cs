using System.Globalization;

namespace Impact.Server.Domain;

public sealed record ScenePatrolSlot(int SourceSlot, ScenePoint Position, int WalkRunMode, float EventCandidate);
public sealed record ScenePatrolRoute(int Mode, IReadOnlyList<ScenePatrolSlot> Slots);
public sealed record ScenePatrolMotion(ScenePoint Goal, float Speed, bool IsMoving, long Revision, int SourceSlot);
public sealed record ScenePatrolPendingEvent(long Sequence, int SourceSlot, float EventCandidate, TimeSpan SelectedAt);
public sealed record ScenePatrolRuntimeState(int Mode, int Cursor, bool Arrived, bool Completed,
    bool OneMoveInvulnerable, long LinkedCompletionSequence, long LastEventSequence);
public sealed record SceneActorPatrolSnapshot(uint ActorId, Guid Incarnation, ScenePatrolRuntimeState State,
    IReadOnlyList<ScenePatrolPendingEvent> PendingEvents);

public static class LocalScenePatrol
{
    // .58 movement consumer 0x14052B5C0 ignores targets less than one unit away.
    // Compare the actual 1/16-unit wire points and accumulate smaller server steps.
    public static bool ShouldSendMovement(ScenePoint source, ScenePoint target)
    {
        var dx = MathF.Round(target.X * 16) - MathF.Round(source.X * 16);
        var dy = MathF.Round(target.Y * 16) - MathF.Round(source.Y * 16);
        return float.IsFinite(dx) && float.IsFinite(dy) && (double)dx * dx + (double)dy * dy >= 256;
    }

    // .58 0x1411FDDF0 parses sixteen source slots. col6 is a player map lookup
    // gate, not an AI permission. Preserve source identity and repeated XY slots.
    // Event/WalkRun interpretation is a V15 candidate, mapped to current columns.
    public static ScenePatrolRoute? ReadRoute(ScenePatrolDefinition? patrol)
    {
        if (patrol is null || patrol.RawFields.Count != 115
            || !int.TryParse(patrol.RawFields[113], CultureInfo.InvariantCulture, out var mode)) return null;
        var slots = new List<ScenePatrolSlot>();
        for (var index = 0; index < 16; index++)
        {
            var start = 1 + 7 * index;
            if (!Float(patrol.RawFields[start], out var x) || !Float(patrol.RawFields[start + 1], out var y)) return null;
            if (x <= 0 && y <= 0) continue;
            if (!Float(patrol.RawFields[start + 5], out var eventCandidate)
                || !int.TryParse(patrol.RawFields[start + 6], CultureInfo.InvariantCulture, out var walkRun)) return null;
            slots.Add(new(index, new(x, y), walkRun, eventCandidate));
        }
        return new(mode, Array.AsReadOnly(slots.ToArray()));
    }

    // Mode semantics are V15 candidates. Unknown speed selectors retain the current
    // running state; events are recorded for a separate, currently unmapped consumer.
    public static bool SupportsPatrol(ScenePatrolRoute? route) => route is { Mode: >= 0 and <= 6, Slots.Count: > 0 }
        && route.Slots.All(slot => float.IsFinite(slot.Position.X) && float.IsFinite(slot.Position.Y)
            && float.IsFinite(slot.EventCandidate));

    internal static ScenePatrolRoute ExpandRoute(ScenePatrolRoute route)
    {
        var slots = route.Slots.ToList();
        // Reverse internal points only: A,B,C,D,C,B then wrap to A. Retain each
        // original source slot and speed; V15 has no reverse-leg event entries.
        if (route.Mode == 1)
            for (var index = route.Slots.Count - 2; index >= 1; index--)
                slots.Add(route.Slots[index] with { EventCandidate = 0 });
        return route with { Slots = Array.AsReadOnly(slots.ToArray()) };
    }

    public static IReadOnlyList<ScenePoint> ReadPoints(ScenePatrolDefinition? patrol) =>
        ReadRoute(patrol) is { } route && SupportsPatrol(route)
            ? Array.AsReadOnly(route.Slots.Select(slot => slot.Position).ToArray()) : [];

    private static bool Float(string value, out float number) =>
        float.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out number) && float.IsFinite(number);
}
