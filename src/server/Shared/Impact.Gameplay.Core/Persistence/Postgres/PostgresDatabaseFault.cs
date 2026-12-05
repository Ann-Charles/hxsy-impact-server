using Npgsql;

namespace Impact.Server.Persistence.Postgres;

public enum PostgresFailureKind { Conflict, LockTimeout, Cancelled, Unavailable, CommitUnknown, Rejected }

// After business execution callers must reuse the fixed operation and durable
// receipt. Only the explicit pre-Open marker permits safe scheduler retry.
public sealed class PostgresDatabaseException(PostgresFailureKind kind, Exception cause)
    : Exception($"PG operation failed: {kind}; cause={cause.GetType().Name}" +
        (cause is PostgresException server ? $"; sqlstate={server.SqlState}." : "."), cause)
{
    public PostgresFailureKind Kind { get; } = kind;
    // Set only by the common Open boundary, before a business connection or
    // transaction has been returned. Never infer this from a command timeout.
    public bool BeforeOperation { get; init; }
    public static PostgresFailureKind Classify(Exception error, bool commitStarted)
        => error switch
        {
            PostgresException { SqlState: "40003" or "08007" } => PostgresFailureKind.CommitUnknown,
            PostgresException postgres when postgres.SqlState.StartsWith("08", StringComparison.Ordinal) ||
                postgres.SqlState is "57P01" or "57P02" or "57P03"
                => commitStarted ? PostgresFailureKind.CommitUnknown : PostgresFailureKind.Unavailable,
            PostgresException { SqlState: "40001" or "40P01" } => PostgresFailureKind.Conflict,
            PostgresException { SqlState: "55P03" } => PostgresFailureKind.LockTimeout,
            PostgresException { SqlState: "57014" } => PostgresFailureKind.Cancelled,
            PostgresException => PostgresFailureKind.Rejected,
            _ when commitStarted => PostgresFailureKind.CommitUnknown,
            OperationCanceledException => PostgresFailureKind.Cancelled,
            _ => PostgresFailureKind.Unavailable
        };
}
