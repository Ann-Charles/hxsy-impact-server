using System.Reflection;
using Impact.Persistence.Contracts;
using Impact.Server.Domain;
using Impact.Server.Persistence;
using Impact.Server.Persistence.Archive;
using Impact.Server.Persistence.ClientData;
using Npgsql;

internal static partial class FiveServicePublicFoundationTests
{
    internal static async Task ArchiveColdLoadPg()
    {
        var fixture = await DevelopmentDatabaseTestFixture.CreateAsync("archive-cold-load");
        var clean = false;
        try
        {
            var target = fixture.Target.ForArchiveExecution();
            var assembly = Assembly.LoadFrom(Path.Combine(Directory.GetCurrentDirectory(),
                "work/build/Impact.PersistenceHost/bin/Debug/net8.0/Impact.PersistenceHost.dll"));
            var executorType = assembly.GetType("Impact.PersistenceHost.ArchiveFixedAssetExecutor", throwOnError: true)!;
            var executor = Activator.CreateInstance(executorType, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic,
                binder: null, args: [target, 24L * 60 * 60 * 1000], culture: null)!;
            var loadMethod = executorType.GetMethod("Load", BindingFlags.Instance | BindingFlags.NonPublic)!;
            var ownerMethod = executorType.GetMethod("Owner", BindingFlags.Instance | BindingFlags.NonPublic)!;
            var referencePath = Path.Combine(Directory.GetCurrentDirectory(), "work/runtime/sqlite/impact_client_18_0_1_58.db");
            var resources = new ClientResourceCatalog(referencePath, ClientPlayerAttributeCatalog.CurrentGameSha256,
                ClientPlayerAttributeCatalog.CurrentPackageIndexSha256);
            var reference = new ClientItemCatalog(new ClientDataCatalog(referencePath,
                ClientPlayerAttributeCatalog.CurrentGameSha256, ClientPlayerAttributeCatalog.CurrentPackageIndexSha256), resources);
            foreach (var count in new[] { 0, CharacterQuestAssetState.MaximumPendingSceneSources })
            {
                var account = fixture.CreateAccount("cold-" + count); var character = fixture.CreateCharacter(account, 0, "cold-" + count);
                var inventory = new InventoryStore(target, reference.GetItem);
                var starter = StarterInventory.ForClass(4).Select(item => new InitialInventoryItem(item.ContainerId, item.Slot,
                    item.TemplateId, item.Quantity, item.BindFlags, item.Field58)).ToArray();
                _ = CharacterSessionInitialization.InitializeLocal(character, new CharacterProgressStore(target), inventory,
                    "Impact58ObservedClass4-v1", [new(0, 30), new(1, 32, InventoryContainerKind.Equipment)], starter,
                    [new(2, 32, InventoryContainerKind.Equipment, 1), new(3, 32, InventoryContainerKind.Equipment, 2)], initialGold: null);
                if (count != 0)
                {
                    var quests = (CharacterQuestAssetState.Empty with
                    {
                        PendingSceneEvents = Enumerable.Range(0, count).Select(index => new CharacterSceneEventPending(Guid.NewGuid(),
                            3, 112, index + 1, DateTimeOffset.UtcNow.AddDays(1).ToUnixTimeMilliseconds())).ToArray()
                    }).Freeze();
                    using var db = BusinessDatabase.Open(target); using var tx = db.BeginTransaction();
                    BusinessDatabase.RequireOwner(db, tx, account, character.Id);
                    CharacterQuestAssetStore.Save(db, tx, character.Id, CharacterQuestAssetState.Empty, quests); tx.Commit();
                }
                var game = Guid.NewGuid(); var token = Guid.NewGuid().ToString("N");
                Console.WriteLine($"Actual ArchiveFixedAssetExecutor.Load starting: character={character.Id}; pending={count}.");
                ArchiveCharacterLoadResponse loaded;
                try { loaded = (ArchiveCharacterLoadResponse)loadMethod.Invoke(executor, [game, new ArchiveCharacterLoadRequest(account, character.Id, token, 64)])!; }
                catch (Exception error)
                {
                    PrintSafeArchiveFailure(error);
                    throw new InvalidOperationException("Actual ArchiveFixedAssetExecutor.Load failed; inspect the safe type/stack/sqlstate diagnostic.");
                }
                var state = ArchiveDomainJson.Decode<CharacterAssetLoad>(loaded.Snapshot);
                Require(state.Quests.PendingSceneEvents.Count == count && state.OwnerEpoch == loaded.OwnerEpoch,
                    "Actual Archive cold snapshot changed its fixed role source prefix.");
                var owner = new ArchiveOwnerIdentity(account, character.Id, token, loaded.OwnerEpoch);
                var released = (ArchiveOwnerReceipt)ownerMethod.Invoke(executor,
                    [game, new ArchiveOwnerRequest(ArchiveOwnerAction.Release, owner, loaded.AssetVersion, loaded.LastSavedSequence)])!;
                Require(released.Status == ArchiveOwnerStatus.Released, "Actual Archive cold owner did not release through its original authority.");
                Console.WriteLine($"Actual ArchiveFixedAssetExecutor.Load passed: character={character.Id}; pending={count}.");
            }
            clean = true;
        }
        catch (Exception error)
        {
            PrintSafeArchiveFailure(error);
            throw new InvalidOperationException("Archive cold-load PG reproduction failed; original private fixture retained.");
        }
        finally
        {
            if (clean) await fixture.DisposeAsync();
            else Console.Error.WriteLine($"Archive cold-load reproduction retained: prefix={fixture.Prefix}; no uncertain owner was cleared.");
        }
    }
    private static void PrintSafeArchiveFailure(Exception error)
    {
        for (var depth = 0; error is not null && depth < 6; depth++)
        {
            Console.Error.WriteLine($"Archive cold-load minimal reproduction: depth={depth}; type={error.GetType().FullName}; sqlstate={(error as PostgresException)?.SqlState ?? "none"}.{Environment.NewLine}{error.StackTrace}");
            error = error.InnerException!;
        }
    }
}
