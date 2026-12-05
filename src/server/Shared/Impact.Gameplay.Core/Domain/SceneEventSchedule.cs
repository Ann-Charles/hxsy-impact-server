namespace Impact.Server.Domain;

// V15 delayed callbacks use actual dispatch time for each child, never a
// recursive catch-up through all expired ancestors. Equal deadlines keep order.
public sealed class SceneEventSchedule(IReadOnlyDictionary<uint, SceneEventProgram> programs)
{
    private readonly PriorityQueue<SceneEventProgram, (TimeSpan At, long Sequence)> queue = new();
    private long sequence;
    public bool IsComplete => queue.Count == 0;
    public bool HasDue(TimeSpan now) => queue.TryPeek(out _, out var due) && due.At <= now;
    public void Enqueue(uint eventId, uint delaySeconds, TimeSpan now)
    {
        if (delaySeconds > 3600 || !programs.TryGetValue(eventId, out var program))
            throw new InvalidDataException($"Unqualified delayed scene event={eventId}.");
        queue.Enqueue(program, (now + TimeSpan.FromSeconds(delaySeconds), ++sequence));
    }
    public SceneEventProgram? TakeDue(TimeSpan now) => HasDue(now)
        ? queue.Dequeue() : null;
    public SceneEventProgram? PeekDue(TimeSpan now) => HasDue(now) && queue.TryPeek(out var program, out _) ? program : null;
}
