using System.Reflection;
using Impact.Persistence.Contracts;
using Impact.Server.Domain;
using Impact.Server.Persistence;
using Impact.Server.Persistence.Archive;

internal static partial class FiveServicePublicFoundationTests
{
    private static async Task VerifyRemoteStrictInventoryWatermark()
    {
        await using var client = new ArchiveClient(new("127.0.0.1", 1, 2, Guid.NewGuid(), "strict-watermark")
            { DeploymentId = Guid.NewGuid() }, new byte[32]);
        var issuer = Guid.NewGuid(); var releases = 0;
        var state = new CharacterAssetLoad(new([new(0, 30)], []), CharacterInitialProfile.Create(4), 1, 1, [])
            { LastSavedSequence = 5 };
        var remote = new RemoteCharacterAssetPersistence(client, _ => { }, (_, _) => { }, call =>
        {
            object? value = null;
            var status = call.Mode == ArchivePersistenceCallMode.Resolve ? ArchivePersistenceCallStatus.NotStarted
                : call.Mode == ArchivePersistenceCallMode.Confirm ? ArchivePersistenceCallStatus.Confirmed
                : ArchivePersistenceCallStatus.Committed;
            if (call.Mode == ArchivePersistenceCallMode.Execute)
            {
                if (call.Kind == ArchivePersistenceCallKind.CharacterLoad)
                    value = new ArchiveCharacterLoadResponse(ArchiveDomainJson.Encode(state), 1, 1, long.MaxValue, 5);
                else
                {
                    var release = ArchiveDomainJson.Decode<ArchiveOwnerRequest>(call.Arguments);
                    Require(release.ExpectedAssetVersion == 3 && release.LastCommittedSequence == 5,
                        "A late ordinary Applied hook regressed the remote strict-commit watermark.");
                    releases++; value = new ArchiveOwnerReceipt(release.Owner, ArchiveOwnerStatus.Released, 3, 5, 0);
                }
            }
            var result = new ArchivePersistenceResult(call.Kind, ArchiveDomainJson.Encode(value))
            { OperationId = call.OperationId, CanonicalPayloadHash = call.CanonicalPayloadHash, Status = status };
            return Task.FromResult(new ArchiveVerifiedResponse<ArchivePersistenceResult>(result, issuer));
        });
        var loaded = remote.Load(1, 1, "strict-owner", 0); remote.Loaded(1, 1, loaded);
        remote.InventoryCommitted(new(new(new(1, 1, "strict-owner", 1), 1, 5), 3, 5, null, null));
        remote.Applied(new("older-ordinary", 1, 1, "strict-owner", 1, 0, 5, state.Inventory, state.Inventory, 0, 0), 1);
        remote.Release(1, "strict-owner");
        Require(releases == 1, "Strict persistence watermark was not used by the actual remote release.");
    }

    private static async Task VerifyInventoryInstallationPg(BusinessDatabaseTarget target, object executor, Guid game,
        long account, long character, uint template, ItemDefinition definition,
        Func<ArchiveBusinessCall, Task<ArchiveBusinessResult>> execute)
    {
        var persistence = new PgInventoryCommitPersistence(executor, game);
        await using var assets = new CharacterAssetCoordinator(persistence,
            new(SaveIntervalMs: 30000, MaximumUnsavedAgeMs: 600000));
        await assets.PrepareAsync(account, character);
        var initial = await assets.ReadAsync(account, character);
        uint Order()
        {
            using var db = BusinessDatabase.Open(target); using var tx = db.BeginTransaction();
            using var command = db.CreateCommand(); command.Transaction = tx;
            command.CommandText = "INSERT INTO item_mall_orders(account_id,catalog_version,category,position,template_id,quantity,total_price) VALUES(@account,1,101,1,@item,1,1) RETURNING id;";
            command.Parameters.AddWithValue("@account", account); command.Parameters.AddWithValue("@item", (long)template);
            var delivery = checked((uint)Convert.ToInt64(command.ExecuteScalar())); tx.Commit(); return delivery;
        }
        ArchiveBusinessCall Call(uint delivery)
        {
            var baseline = assets.CaptureArchiveBaseline(account, character)!;
            var call = new ArchiveBusinessCall(ArchiveBusinessOperation.MallClaimPrepared, ArchiveStoreKind.Business,
                ArchiveDomainJson.Encode(new { deliveryId = delivery, expectedItemId = template, expectedQuantity = (ushort)1,
                    prototype = InventoryItemFactory.CreateBase(definition, character) }), Guid.NewGuid(), "", [baseline.Owner])
            { ProducerGameInstanceId = game, AccountId = account, CharacterId = character, Baselines = [baseline] };
            return call with { CanonicalPayloadHash = ArchiveBusinessPolicy.Hash(call) };
        }
        var first = Order();
        ArchiveBusinessCall original = null!; ArchiveBusinessResult committed = null!;
        try
        {
            await assets.ExecuteStrictStorageAsync<int>(character, "inventory-committed-bad-proof", () =>
            {
                original = Call(first); _ = assets.TrackStrictArchiveCall(character, original.OperationId);
                committed = execute(original).GetAwaiter().GetResult();
                Require(committed.InventoryCommit is not null, "Archive omitted the committed inventory watermark.");
                var corrupt = committed with { InventoryCommit = committed.InventoryCommit! with { AfterInventoryHash = new string('0', 64) } };
                assets.TryInstallStrictInventoryCommit(original, corrupt, ArchiveDomainJson.Decode<ItemMallClaimResult>(committed.Value));
                throw new Exception("A corrupted committed inventory proof was installed.");
            });
        }
        catch (InvalidDataException) { }
        Require(!assets.TryRead(account, character, out _) && persistence.Loads == 1,
            "An uninstalled result was published or silently reloaded.");
        var committedValue = ArchiveDomainJson.Decode<ItemMallClaimResult>(committed.Value);
        // Replay after a lost/unusable reply resolves the same persisted root.
        // The retained before/hash/version can repair this exact invalidated cache.
        for (var replay = 0; replay < 2; replay++)
            await assets.ExecuteStrictStorageAsync(character, "inventory-committed-replay", () =>
            {
                _ = assets.TrackStrictArchiveCall(character, original.OperationId);
                var resolved = execute(original).GetAwaiter().GetResult();
                return assets.TryInstallStrictInventoryCommit(original, resolved,
                    ArchiveDomainJson.Decode<ItemMallClaimResult>(resolved.Value));
            });
        Require(assets.TryRead(account, character, out var installed) && persistence.Loads == 1
            && installed!.Version == committed.InventoryCommit!.AssetVersion
            && installed.LocalSequence == initial.LocalSequence && installed.PersistedSequence == initial.PersistedSequence
            && installed.Inventory.Items.Sum(item => item.Quantity) == initial.Inventory.Items.Sum(item => item.Quantity) + 1,
            "Game replay reloaded, duplicated inventory or changed the ordinary saved prefix.");

        assets.Mutate(account, character, context => new CharacterAssetMutation<bool>(context.State.Inventory,
            context.State.Profile with { Experience = context.State.Profile.Experience + 1 }, true));
        await assets.FlushAsync(character);
        Require(persistence.Loads == 1 && persistence.SaveCalls == 1
            && persistence.LastExpectedVersion == committed.InventoryCommit!.AssetVersion,
            "The first ordinary save used the old strict version or forced a full load.");
        var persistedInventory = new InventoryStore(target, _ => definition).Get(account, character);
        Require(persistedInventory.Items.Sum(item => item.Quantity) == initial.Inventory.Items.Sum(item => item.Quantity) + 1,
            "Ordinary profile saving overwrote the committed delivery.");

        var second = Order();
        var beforeSecond = await assets.ReadAsync(account, character);
        await assets.ExecuteStrictStorageAsync(character, "inventory-next-committed-root", () =>
        {
            var next = Call(second); _ = assets.TrackStrictArchiveCall(character, next.OperationId);
            var result = execute(next).GetAwaiter().GetResult();
            return assets.TryInstallStrictInventoryCommit(next, result, ArchiveDomainJson.Decode<ItemMallClaimResult>(result.Value));
        });
        Require(assets.TryRead(account, character, out var afterSecond) && persistence.Loads == 1
            && afterSecond!.Version > beforeSecond.Version && afterSecond.LocalSequence == beforeSecond.LocalSequence
            && afterSecond.Profile.Experience == beforeSecond.Profile.Experience
            && afterSecond.Inventory.Items.Sum(item => item.Quantity) == initial.Inventory.Items.Sum(item => item.Quantity) + 2,
            "A second delivery changed unrelated profile state or failed after the ordinary save.");
        await assets.FlushAsync(character);
        Require(persistence.SaveCalls == 1, "Already committed inventory was redundantly saved as a new ordinary mutation.");
        try
        {
            await assets.ExecuteStrictStorageAsync(character, "inventory-stale-root", () =>
            {
                _ = assets.TrackStrictArchiveCall(character, original.OperationId);
                return assets.TryInstallStrictInventoryCommit(original, committed, committedValue);
            });
            throw new Exception("An old committed root overwrote newer Game state.");
        }
        catch (CharacterAssetVersionConflictException) { }
        // Explicit verification/recovery after the intentional stale-proof
        // refusal is separate from the two successful no-load deliveries.
        var reloaded = await assets.ReadAsync(account, character);
        Require(reloaded.Profile.Experience == afterSecond!.Profile.Experience
            && reloaded.Inventory.Items.Sum(item => item.Quantity) == initial.Inventory.Items.Sum(item => item.Quantity) + 2,
            "Refusing stale evidence lost a later delivery or profile change.");
        Console.WriteLine("VERIFIED committed inventory: two actual PG deliveries/replay and intervening ordinary save; one initial load, no per-delivery load; stale/hash guards and real final release.");
    }

    private sealed class PgInventoryCommitPersistence(object executor, Guid game) : ICharacterAssetPersistence, IStrictInventoryCommitPersistence
    {
        private ArchiveOwnerIdentity owner = null!;
        private long version, sequence;
        internal int Loads, SaveCalls;
        internal long LastExpectedVersion;
        private T Invoke<T>(string method, params object[] args)
        {
            try { return (T)executor.GetType().GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(executor, args)!; }
            catch (TargetInvocationException error) when (error.InnerException is not null)
            { System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(error.InnerException).Throw(); throw; }
        }
        public CharacterAssetLoad Load(long account, long character, string token, int reserve)
        {
            var result = Invoke<ArchiveCharacterLoadResponse>("Load", game, new ArchiveCharacterLoadRequest(account, character, token, reserve));
            owner = new(account, character, token, result.OwnerEpoch); version = result.AssetVersion; sequence = result.LastSavedSequence; Loads++;
            return ArchiveDomainJson.Decode<CharacterAssetLoad>(result.Snapshot) with { LastSavedSequence = sequence };
        }
        public void InventoryCommitted(ArchiveInventoryCommit commit)
        {
            Require(commit.Before.Owner == owner && version <= commit.AssetVersion && sequence == commit.SavedSequence,
                "Direct install changed the persistence adapter owner or saved prefix.");
            version = commit.AssetVersion;
        }
        public long Save(CharacterAssetBatch batch)
        {
            Require(batch.ExpectedVersion == version, "Normal save missed the direct-install persistence watermark.");
            LastExpectedVersion = batch.ExpectedVersion; SaveCalls++;
            var fixedValue = ArchiveAssetBatchAdapter.Freeze(game, batch, sequence);
            var result = Invoke<ArchiveReceipt>("Save", game, fixedValue.ToSubmitBatch());
            Require(result.Status == ArchiveReceiptStatus.Committed, "Actual Archive ordinary save was not committed.");
            version = result.AssetVersion!.Value; sequence = result.LastSequence!.Value; return version;
        }
        public IReadOnlyList<long> ReserveInstances(int count) => throw new InvalidOperationException("Initial reservation covers this fixed reproduction.");
        public IReadOnlyList<long> Renew(IReadOnlyList<CharacterAssetLease> leases) => leases.Select(lease => lease.Character).ToArray();
        public void Release(long character, string token)
        {
            var result = Invoke<ArchiveOwnerReceipt>("Owner", game,
                new ArchiveOwnerRequest(ArchiveOwnerAction.Release, owner, version, sequence));
            Require(result.Status == ArchiveOwnerStatus.Released, "Direct-install owner did not release with its latest persisted watermark.");
        }
    }
}
