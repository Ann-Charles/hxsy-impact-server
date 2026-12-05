using Impact.Server.Runtime;
using Impact.Server.Domain;

namespace Impact.Server.Persistence.Archive;

// Explicit Game-side adapter for tools/cold callers. All algorithms and random
// draws remain in Game and commit through the existing memory planner. Archive
// receives only the common frozen checkpoint, never these delegates.
internal static class ArchiveMemoryOperation
{
    internal static T Run<T>(BusinessDatabaseTarget target, long account, long character, Func<T> execute)
    {
        if (!target.IsArchive) throw new InvalidOperationException("The cold memory adapter requires an Archive target.");
        var assets = target.EnableAssets();
        if (!assets.TryRead(account, character, out _))
        {
            if (assets.HasPendingPersistence(account, character) || assets.Commands.CurrentExecution is not null)
                throw new CharacterAssetUnavailableException("A reserved/retiring role cannot recursively cold-load its memory authority.");
            assets.PrepareAsync(account, character).GetAwaiter().GetResult();
        }
        // Ordinary changes retain the shared dirty prefix and asynchronous save
        // policy. Final owner retirement/explicit tool disposal performs Flush.
        var operation = CharacterRoleOperation.Capture(account, character, "cold-memory-operation",
            new { AccountId = account, CharacterId = character }, storageLane: true,
            access: CharacterCommandAccess.Legacy);
        return assets.SubmitRoleOperationAsync(operation, () => Task.FromResult(execute()),
            expectedFailure: error => error is InvalidDataException or CharacterAssetUnavailableException
                or InventoryOperationException or ItemUseOperationException or FormatException or OverflowException or OperationCanceledException,
            cancellationToken: default).GetAwaiter().GetResult();
    }

    internal static void Run(BusinessDatabaseTarget target, long account, long character, Action execute)
        => Run(target, account, character, () => { execute(); return true; });
}
