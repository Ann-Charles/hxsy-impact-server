using Impact.Server.Persistence.Postgres;
#if HXSY_SQLITE_COMPATIBILITY
using Microsoft.Data.Sqlite;
#endif
using Npgsql;

namespace Impact.Server.Persistence;

public static class StorageFailure
{
    public static bool IsDatabase(Exception error) => error is PostgresDatabaseException
#if HXSY_SQLITE_COMPATIBILITY
        or SqliteException
#endif
        ;
    public static bool IsBusy(Exception error) => error is PostgresDatabaseException { Kind: PostgresFailureKind.Conflict or PostgresFailureKind.LockTimeout }
#if HXSY_SQLITE_COMPATIBILITY
        or SqliteException { SqliteErrorCode: 5 or 6 }
#endif
        ;
    public static bool IsUnique(Exception error) => error is PostgresDatabaseException { InnerException: PostgresException { SqlState: "23505" } }
#if HXSY_SQLITE_COMPATIBILITY
        or SqliteException { SqliteErrorCode: 19 }
#endif
        ;
}
