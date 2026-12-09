using System.Text.Json;
using Impact.Persistence.Contracts;
using Impact.Server.Domain;

namespace Impact.Server.Persistence.Archive;

// Cold session initialization is one deterministic local transaction. No Game
// random result, callback, connection or runtime authority crosses this DTO.
public static class ArchiveSessionInitializationOperations
{
    public static bool TryExecute(ArchiveBusinessOperation operation, BusinessDatabaseTarget target,
        JsonElement arguments, long account, long character, out object? result)
    {
        result = null;
        if (operation is not (ArchiveBusinessOperation.SessionInitialize or ArchiveBusinessOperation.StrengtheningInitialGold)) return false;
        if (target.IsArchive || !target.IsPostgres || target.RuntimePublicationEnabled)
            throw new InvalidOperationException("Archive session initialization requires the local persistence-only PG target.");
        var owned = new CharacterStore(target).List(account).SingleOrDefault(c => c.Id == character)
            ?? throw new InvalidDataException("Session initialization requires the actual owned character.");
        var progress = new CharacterProgressStore(target);
        if (operation == ArchiveBusinessOperation.SessionInitialize)
        {
            var request = ArchiveDomainJson.Decode<CharacterSessionInitializeRequest>(arguments);
            if (request.Containers is null || request.Starter is null || request.AdditionalContainers is null)
                throw new InvalidDataException("Session initialization requires fixed declared inventory values.");
            var inventory = ArchiveCharacterOperations.Inventory(target);
            result = CharacterSessionInitialization.InitializeLocal(owned, progress, inventory, request.InventoryProfile,
                request.Containers, request.Starter, request.AdditionalContainers, request.InitialGold,
                request.InitialSkillShortcuts);
        }
        else
        {
            var initialGold = arguments.GetProperty("initialGold").GetInt32();
            using var db = BusinessDatabase.OpenForCharacter(target, character); using var tx = db.BeginTransaction();
            BusinessDatabase.RequireOwner(db, tx, account, character);
            var profile = progress.GetOrCreate(db, tx, owned);
            result = StrengtheningStore.EnsureInitialGold(db, tx, character, profile, initialGold);
            tx.Commit();
        }
        return true;
    }
}
