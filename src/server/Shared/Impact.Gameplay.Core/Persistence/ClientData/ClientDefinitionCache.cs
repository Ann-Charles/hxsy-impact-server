using System.Collections.Concurrent;

namespace Impact.Server.Persistence.ClientData;

// Only the winning lazy loads a key. Unrelated keys never share an I/O gate;
// failure removes exactly that attempt, without publishing a partial value.
internal sealed class ClientDefinitionCache<TKey, TValue>(IEqualityComparer<TKey>? comparer = null) where TKey : notnull
{
    private readonly ConcurrentDictionary<TKey, Lazy<TValue>> values = new(comparer ?? EqualityComparer<TKey>.Default);
    internal TValue Get(TKey key, Func<TKey, TValue> load)
    {
        var pending = values.GetOrAdd(key, id => new(() => load(id), LazyThreadSafetyMode.ExecutionAndPublication));
        try
        {
            var value = pending.Value;
            // An absent row can appear after an explicit reference import;
            // missing values are not a permanently poisoned catalog entry.
            if (value is null) ((ICollection<KeyValuePair<TKey, Lazy<TValue>>>)values).Remove(new(key, pending));
            return value;
        }
        catch
        {
            ((ICollection<KeyValuePair<TKey, Lazy<TValue>>>)values).Remove(new(key, pending));
            throw;
        }
    }
}

// A shared immutable dependency (rather than a row key), with retryable failed
// construction. CAS prevents an old failure from clearing a newer attempt.
internal sealed class ClientDeferredDefinition<TValue>(Func<TValue> load)
{
    private Lazy<TValue> pending = new(load, LazyThreadSafetyMode.ExecutionAndPublication);
    internal TValue Value
    {
        get
        {
            var attempt = Volatile.Read(ref pending);
            try { return attempt.Value; }
            catch
            {
                Interlocked.CompareExchange(ref pending, new(load, LazyThreadSafetyMode.ExecutionAndPublication), attempt);
                throw;
            }
        }
    }
}
