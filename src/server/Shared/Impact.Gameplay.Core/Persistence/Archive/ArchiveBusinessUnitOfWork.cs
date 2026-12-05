namespace Impact.Server.Persistence.Archive;

// Archive-local only. Store callbacks/connections never leave this process.
// A complete typed operation and its durable result share one physical commit.
internal static class ArchiveBusinessUnitOfWork
{
    [ThreadStatic] private static Scope? current;
    internal static bool Uses(BusinessConnection connection)
        => current is { } scope && ReferenceEquals(scope.Connection.Native, connection.Native);
    internal static IDisposable Enter(BusinessConnection connection, BusinessTransaction transaction)
    {
        if (current is not null) throw new InvalidOperationException("Archive business operations cannot nest roots.");
        current = new(connection, transaction); return current;
    }
    internal static BusinessConnection? Borrow(BusinessDatabaseTarget target, bool readOnly)
    {
        if (current is not { } scope) return null;
        if (scope.Connection.Target is not { } owner || !ReferenceEquals(owner.Pool,target.Pool))
            throw new InvalidOperationException("A typed Archive transaction cannot open a different PG pool.");
        return new(scope.Connection.Native, target, false, budget: scope.Connection.Budget,
            readOnly: readOnly || scope.Transaction.ReadOnly);
    }
    internal static BusinessTransaction? BorrowTransaction(BusinessConnection connection, bool readOnly)
    {
        if (current is not { } scope || !ReferenceEquals(scope.Connection.Native, connection.Native)) return null;
        var savepoint = "archive_store_" + (++scope.Ordinal).ToString(System.Globalization.CultureInfo.InvariantCulture);
        scope.Transaction.Native.Save(savepoint);
        return new(scope.Transaction.Native, connection, readOnly || scope.Transaction.ReadOnly, ownsNative: false,
            owners: scope.Transaction.CharacterOwners, savepoint: savepoint, accounts: scope.Transaction.AccountLocks);
    }
    internal static bool Prepare(BusinessConnection connection)
    {
        if(current is not { } scope || !ReferenceEquals(scope.Connection.Native,connection.Native)) return false;
        if(scope.Schema!=connection.Target!.Schema)
        {
            using var command=connection.Native.CreateCommand();command.Transaction=scope.Transaction.Native;
            command.CommandText=$"SET LOCAL search_path TO \"{connection.Target.Schema}\",pg_catalog;";
            command.ExecuteNonQuery();scope.Schema=connection.Target.Schema;
        }
        return true;
    }
    internal static void InvalidateSchema()=>current?.InvalidateSchema();
    private sealed class Scope(BusinessConnection connection, BusinessTransaction transaction) : IDisposable
    {
        internal BusinessConnection Connection { get; } = connection;
        internal BusinessTransaction Transaction { get; } = transaction;
        internal int Ordinal;
        internal string? Schema=connection.Target!.Schema;
        internal void InvalidateSchema()=>Schema=null;
        public void Dispose()
        {
            if (!ReferenceEquals(current, this)) throw new InvalidOperationException("Archive execution scope differs.");
            try
            {
                using var command=Connection.Native.CreateCommand();command.Transaction=Transaction.Native;
                command.CommandText=$"SET LOCAL search_path TO \"{Connection.Target!.Schema}\",pg_catalog;";
                command.ExecuteNonQuery();
            }
            finally{current = null;}
        }
    }
}
