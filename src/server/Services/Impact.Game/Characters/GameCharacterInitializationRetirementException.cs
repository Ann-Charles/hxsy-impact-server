namespace Impact.Server.Hosting;

// A partially constructed session never grants permission to release the
// character/Zone lease when exact retirement could not actually complete.
public sealed class GameCharacterInitializationRetirementException(Exception initialization, IReadOnlyList<Exception> failures)
    : InvalidOperationException("Exact character initialization retirement remains unresolved.",
        new AggregateException(new[] { initialization }.Concat(failures)));
