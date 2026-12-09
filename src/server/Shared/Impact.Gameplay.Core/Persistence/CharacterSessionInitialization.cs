using Impact.Server.Domain;
using Impact.Persistence.Contracts;
using Impact.Server.Persistence.Archive;

namespace Impact.Server.Persistence;

internal sealed record CharacterSessionInitialState(CharacterInitialProfile Profile, InventorySnapshot Inventory);
internal sealed record CharacterSessionInitializeRequest(string InventoryProfile, InventoryContainer[] Containers,
    InitialInventoryItem[] Starter, InventoryContainer[] AdditionalContainers, int? InitialGold,
    ulong[]? InitialSkillShortcuts);

// Existing state uses one read snapshot. Missing/changed state is revalidated
// under one owner lock and commit through the existing initialization primitives.
internal static class CharacterSessionInitialization
{
    internal static CharacterSessionInitialState Initialize(Character character, CharacterProgressStore progress,
        InventoryStore inventory, StrengtheningStore? strengthening, string inventoryProfile,
        IReadOnlyList<InventoryContainer> containers, IReadOnlyList<InitialInventoryItem> starter,
        IReadOnlyList<InventoryContainer> additionalContainers,
        IReadOnlyList<ulong>? initialSkillShortcuts = null)
    {
        var target = progress.DatabasePath;
        if (!target.SameDatabase(inventory.DatabasePath)
            || strengthening is not null && !target.SameDatabase(strengthening.DatabasePath))
            throw new InvalidDataException("Session initialization Stores use different business targets.");
        if (additionalContainers.Select(c => c.Id).Distinct().Count() != additionalContainers.Count
            || additionalContainers.Select(c => (c.Kind, c.GroupId)).Distinct().Count() != additionalContainers.Count)
            throw new InvalidDataException("Session declared containers are duplicated.");
        var initialGold = strengthening?.SessionInitialGold;
        if (target.Archive is { } remote)
        {
            remote.ClearFailedSessionOperations(character.AccountId, character.Id);
            remote.PrepareSessionInitialization(character.AccountId, character.Id,
                ArchiveDomainJson.Encode(new CharacterSessionInitializeRequest(inventoryProfile, containers.ToArray(), starter.ToArray(),
                    additionalContainers.ToArray(), initialGold, initialSkillShortcuts?.ToArray())));
            // Initialization runs after acquiring the new owner, inside the
            // same fixed cold load transaction and its durable receipt.
            var assets = target.EnableAssets();
            assets.PrepareAsync(character.AccountId, character.Id).GetAwaiter().GetResult();
            if (!assets.TryRead(character.AccountId, character.Id, out var state))
                throw new CharacterAssetUnavailableException("Initialized character memory authority is not ready.");
            return new(state!.Profile, state.Inventory);
        }
        return InitializeLocal(character, progress, inventory, inventoryProfile, containers, starter, additionalContainers,
            initialGold, initialSkillShortcuts);
    }

    internal static CharacterSessionInitialState InitializeLocal(Character character, CharacterProgressStore progress,
        InventoryStore inventory, string inventoryProfile, IReadOnlyList<InventoryContainer> containers,
        IReadOnlyList<InitialInventoryItem> starter, IReadOnlyList<InventoryContainer> additionalContainers, int? initialGold,
        IReadOnlyList<ulong>? initialSkillShortcuts = null)
    {
        var target = progress.DatabasePath;
        if (!target.SameDatabase(inventory.DatabasePath) || string.IsNullOrWhiteSpace(inventoryProfile)
            || inventoryProfile.Length > 128 || initialGold < 0 || initialSkillShortcuts is { Count: > 64 })
            throw new InvalidDataException("Session initialization semantic values differ.");
        if (containers.Count > 4096 || starter.Count > 4096 || additionalContainers.Count > 4096
            || additionalContainers.Select(c => c.Id).Distinct().Count() != additionalContainers.Count
            || additionalContainers.Select(c => (c.Kind, c.GroupId)).Distinct().Count() != additionalContainers.Count)
            throw new InvalidDataException("Session initialization container values are duplicated or exceed their bounded contract.");
        return BusinessDatabaseTransactions.CommitIfChanged<CharacterSessionInitialState?>(target,
            (connection, transaction) =>
            {
                BusinessDatabase.RequireOwner(connection, transaction, character.AccountId, character.Id);
                using var read = connection.CreateCommand(); read.Transaction = transaction;
                read.CommandText = """
                    SELECT p.profile_json,
                        EXISTS(SELECT 1 FROM inventory_initialization WHERE character_id=@id),
                        EXISTS(SELECT 1 FROM character_strengthening_initialization WHERE character_id=@id)
                    FROM character_profile_snapshots p WHERE p.character_id=@id;
                    """;
                read.Parameters.AddWithValue("@id", character.Id);
                string? json;
                using (var rows = read.ExecuteReader())
                {
                    if (!rows.Read()) return (null, true);
                    json = rows.GetString(0);
                    if (rows.GetInt64(1) == 0 || initialGold is not null && rows.GetInt64(2) == 0) return (null, true);
                }
                var snapshot = InventoryStore.ReadSnapshot(connection, transaction, character.Id);
                if (inventory.NeedsDurabilityRepair(snapshot)
                    || InventoryStore.NeedsContainers(connection, transaction, character.Id, additionalContainers, snapshot.Containers))
                    return (null, true);
                var profile = CharacterProgressStore.ReadExisting(connection, transaction, character, json);
                // Main-bar skill shortcuts are part of the same fixed cold state:
                // a role that still misses its qualified values must be completed here.
                if (initialSkillShortcuts is { Count: > 0 } pending
                    && SkillHotbarPlanner.Plan(HotbarStore.Read(connection, transaction, character.Id, fillEmpty: true), pending).Count > 0)
                    return (null, true);
                return (new CharacterSessionInitialState(profile, snapshot), false);
            },
            (connection, transaction) =>
            {
                BusinessDatabase.RequireOwner(connection, transaction, character.AccountId, character.Id);
                var profile = progress.GetOrCreate(connection, transaction, character);
                if (initialGold is { } gold)
                    profile = StrengtheningStore.EnsureInitialGold(connection, transaction, character.Id, profile, gold);
                var snapshot = inventory.EnsureInitial(connection, transaction, character.Id,
                    inventoryProfile, containers, starter, additionalContainers);
                if (initialSkillShortcuts is { Count: > 0 } shortcuts)
                    HotbarStore.EnsureInitial(connection, transaction, character.Id, shortcuts);
                return new(profile, snapshot);
            }) ?? throw new InvalidDataException("Session initialization did not produce a state.");
    }
}
