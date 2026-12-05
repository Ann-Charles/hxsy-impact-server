using Impact.Server.Domain;
using Impact.Server.Persistence.ClientData;

internal static class ClientCombatEffectProgramCacheTests
{
    internal static async Task Run(ClientResourceCatalog resources)
    {
        var definitions = new ClientCombatEffectCatalog(resources);
        var factory = new ClientEffectCommandFactory(definitions, new(resources));
        var first = definitions.Get(121005).Definition
            ?? throw new InvalidOperationException("The current pursuit definition is required by the program cache fixture.");
        var other = definitions.Get(52209).Definition
            ?? throw new InvalidOperationException("The second current pursuit definition is required by the program cache fixture.");
        await VerifyConcurrentCompilation(factory, first, other);
        VerifyRetryAfterException(factory, first);
        VerifyNegativeLookupCache(resources);
    }

    private static async Task VerifyConcurrentCompilation(ClientEffectCommandFactory factory,
        CurrentCombatEffectDefinition first, CurrentCombatEffectDefinition other)
    {
        // Exercise the production helper with the real public compiler callback.
        // A winning slow key must compile once without blocking an unrelated key.
        var cache = new ClientDefinitionCache<uint, CandidateCombatEffectProgramLookup>();
        using var start = new ManualResetEventSlim();
        using var loadEntered = new ManualResetEventSlim();
        using var releaseLoad = new ManualResetEventSlim();
        using var readsStarted = new CountdownEvent(8);
        var builds = 0;
        CandidateCombatEffectProgramLookup Load(uint id)
        {
            if (id == first.EffectId)
            {
                Interlocked.Increment(ref builds);
                loadEntered.Set();
                if (!releaseLoad.Wait(TimeSpan.FromSeconds(10)))
                    throw new TimeoutException("Program cache fixture did not release its first compilation.");
            }
            return new(factory.Compile(id == first.EffectId ? first : other), null);
        }
        var readers = Enumerable.Range(0, 8).Select(_ => Task.Factory.StartNew(() =>
        {
            if (!start.Wait(TimeSpan.FromSeconds(10)))
                throw new TimeoutException("Program cache readers were not started.");
            readsStarted.Signal();
            return cache.Get(first.EffectId, Load);
        }, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default)).ToArray();
        try
        {
            start.Set();
            Require(readsStarted.Wait(TimeSpan.FromSeconds(10)) && loadEntered.Wait(TimeSpan.FromSeconds(10)),
                "Concurrent program readers did not reach the cache.");
            var unrelated = await Task.Run(() => cache.Get(other.EffectId, Load)).WaitAsync(TimeSpan.FromSeconds(10));
            Require(unrelated.Program is { Gaps.Count: 0 } && !readers.Any(task => task.IsCompleted),
                "An unrelated definition waited behind the first key or a reader bypassed its pending compilation.");
        }
        finally { releaseLoad.Set(); }
        var results = await Task.WhenAll(readers).WaitAsync(TimeSpan.FromSeconds(10));
        Require(builds == 1 && results[0].Program is { Gaps.Count: 0 }
            && results.All(value => ReferenceEquals(value, results[0]))
            && ReferenceEquals(cache.Get(first.EffectId, Load), results[0]) && builds == 1,
            "A concurrent effect key was compiled more than once or did not retain the canonical lookup.");
    }

    private static void VerifyRetryAfterException(ClientEffectCommandFactory factory, CurrentCombatEffectDefinition definition)
    {
        var cache = new ClientDefinitionCache<uint, CandidateCombatEffectProgramLookup>();
        var failure = new InvalidDataException("program-cache-fixture-transient-compiler-failure");
        var builds = 0;
        CandidateCombatEffectProgramLookup Load(uint _)
        {
            if (Interlocked.Increment(ref builds) == 1) throw failure;
            return new(factory.Compile(definition), null);
        }
        Exception? observed = null;
        try { cache.Get(definition.EffectId, Load); }
        catch (InvalidDataException error) { observed = error; }
        Require(ReferenceEquals(observed, failure) && builds == 1,
            "A failed program compilation changed or suppressed its original diagnostic exception.");
        var recovered = cache.Get(definition.EffectId, Load);
        Require(recovered.Program is { Gaps.Count: 0 } && builds == 2
            && ReferenceEquals(cache.Get(definition.EffectId, Load), recovered) && builds == 2,
            "A failed program attempt poisoned its key or a successful retry was compiled again.");
    }

    private static void VerifyNegativeLookupCache(ClientResourceCatalog resources)
    {
        var cache = new ClientDefinitionCache<uint, CandidateCombatEffectProgramLookup>();
        var catalog = new ClientCombatEffectProgramCatalog(new(resources), new(resources));
        var absent = catalog.Get(uint.MaxValue);
        Require(absent.Program is null && !string.IsNullOrWhiteSpace(absent.Reason)
            && ReferenceEquals(catalog.Get(uint.MaxValue), absent),
            "An absent effect definition lost its negative lookup or its cached resource diagnostic.");
        var reads = 0;
        CandidateCombatEffectProgramLookup Load(uint _) { reads++; return absent; }
        Require(ReferenceEquals(cache.Get(uint.MaxValue, Load), absent)
            && ReferenceEquals(cache.Get(uint.MaxValue, Load), absent) && reads == 1,
            "The common cache treated a nonnull negative program lookup as an uncached null value.");
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
