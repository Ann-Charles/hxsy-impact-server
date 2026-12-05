
namespace Impact.Server.Persistence;

// A no-op holds only a read snapshot. Never upgrade that snapshot to a writer:
// close it, acquire the write reservation and revalidate from the latest rows.
// Both phases share one connection; callers publish only the returned receipt.
internal static class BusinessDatabaseTransactions
{
    internal static T CommitIfChanged<T>(BusinessDatabaseTarget path,
        Func<BusinessConnection, BusinessTransaction, (T Result, bool Changed)> preview,
        Func<BusinessConnection, BusinessTransaction, T> commit)
    {
        using var connection = BusinessDatabase.Open(path);
        using (var read = connection.BeginTransaction(deferred: true, readOnly: true))
        {
            var candidate = preview(connection, read);
            read.Commit();
            if (!candidate.Changed) return candidate.Result;
        }
        using var write = connection.BeginTransaction(deferred: false);
        var result = commit(connection, write);
        write.Commit();
        return result;
    }
}
