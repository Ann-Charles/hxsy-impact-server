namespace Impact.Server.Persistence;

// Shared immutable-snapshot mechanism. A rejected load never replaces Current.
internal sealed class ConfigurationSnapshot<T> : IAsyncDisposable where T : class
{
    private readonly Func<T?, T?> load;
    private int loading;
    private int pending;
    private T current;
    public T Current => Volatile.Read(ref current);

    public ConfigurationSnapshot(Func<T?, T?> load, bool startPolling, Action<string>? log)
    {
        this.load = load;
        if (startPolling) throw new NotSupportedException("Operating snapshots use committed publication or explicit reload; periodic discovery is prohibited.");
        current = load(null) ?? throw new InvalidDataException("Missing initial configuration.");
    }

    public bool Reload()
    {
        // A refresh claim is nonblocking metadata, never a shared I/O lock.
        // A single publisher prevents an older load overtaking a newer load.
        Interlocked.Exchange(ref pending, 1);
        if (Interlocked.CompareExchange(ref loading, 1, 0) != 0) return false;
        var changed = false;
        try
        {
            do
            {
                Interlocked.Exchange(ref pending, 0);
                var next = load(Current);
                if (next is not null) { Volatile.Write(ref current, next); changed = true; }
            } while (Volatile.Read(ref pending) != 0);
        }
        finally { Volatile.Write(ref loading, 0); }
        // A request arriving between the final observation and claim release
        // must still be drained. There is no timer or database discovery loop.
        return Volatile.Read(ref pending) != 0 ? Reload() || changed : changed;
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;
}
