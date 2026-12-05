namespace Impact.Server.Persistence;

[Flags]
internal enum PendingSceneEventKinds { None = 0, Quest = 1, Item = 2, Arrival = 4, All = Quest | Item | Arrival }

// Owned by one database target, never a process-wide registry. Publishing only
// marks memory: it cannot enter a session/scene gate, do I/O or invoke user code.
internal sealed class SceneEventNotifications
{
    private readonly object gate = new();
    private readonly Dictionary<long, HashSet<SceneEventInbox>> listeners = new();

    internal void Subscribe(long character, SceneEventInbox inbox)
    {
        lock (gate)
        {
            if (!listeners.TryGetValue(character, out var set)) listeners.Add(character, set = new());
            set.Add(inbox);
        }
    }
    internal void Unsubscribe(long character, SceneEventInbox inbox)
    {
        lock (gate)
            if (listeners.TryGetValue(character, out var set))
            {
                set.Remove(inbox);
                if (set.Count == 0) listeners.Remove(character);
            }
    }
    internal void Publish(long character, PendingSceneEventKinds events)
    {
        lock (gate)
            if (listeners.TryGetValue(character, out var set))
                foreach (var inbox in set) inbox.Request(events);
    }
}

// Subscribe before the cold/reconnect read. Exchange BEFORE querying so a
// concurrent commit stays pending for the next dispatch, including on failure.
internal sealed class SceneEventInbox : IDisposable
{
    private readonly long character;
    private readonly SceneEventNotifications[] sources;
    private int pending = (int)PendingSceneEventKinds.All;
    internal SceneEventInbox(long character, IEnumerable<SceneEventNotifications> sources)
    {
        this.character = character;
        this.sources = sources.Distinct().ToArray();
        foreach (var source in this.sources) source.Subscribe(character, this);
    }
    internal void Request(PendingSceneEventKinds events) => Interlocked.Or(ref pending, (int)events);
    internal PendingSceneEventKinds Take() => (PendingSceneEventKinds)Interlocked.Exchange(ref pending, 0);
    public void Dispose()
    {
        foreach (var source in sources) source.Unsubscribe(character, this);
    }
}
