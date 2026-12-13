using System.Reflection;
using System.Diagnostics;
using Impact.Persistence.Contracts;
using Impact.Server.Domain;
using Impact.Server.Persistence;
using Impact.Server.Persistence.Archive;
using Impact.Server.Persistence.ClientData;
using Impact.Service.Contracts;

internal static partial class FiveServicePublicFoundationTests
{
    internal static async Task BankPurePlanningRefusalBaseline()
    {
        var persistence = new StrictBaselinePersistence();
        await using var assets = new CharacterAssetCoordinator(persistence,
            new(SaveIntervalMs: 30000, MaximumUnsavedAgeMs: 600000));
        await assets.PrepareAsync(1, 1);
        var game = Identity(ServiceKind.Game); var map = Identity(ServiceKind.Map);
        var owner = assets.CaptureCommonOwner(game, 1, 1)!;
        try
        {
            await assets.ExecuteStrictStorageAsync<int>(1, "bank-eligibility-refusal", () =>
                assets.PlanReservedInventory<int>(1, 1, _ => throw new InventoryOperationException(InventoryError.AccountStorageForbidden)));
            throw new Exception("A forbidden item was accepted.");
        }
        catch (InventoryOperationException e) when (e.Error == InventoryError.AccountStorageForbidden) { }
        Require(assets.TryRead(1, 1, out _) && persistence.Loads == 1
            && assets.CaptureCommonOwner(game, 1, 1) == owner,
            "Pure bank refusal invalidated the real loaded owner and poisoned subsequent Map commands.");
        var actor = new SceneActorIdentity(new("bank-refusal", 0, 1, map), 1, Guid.NewGuid(), Guid.NewGuid());
        var root = new CommonOperationIdentity(Guid.NewGuid(), Guid.NewGuid(), owner, actor,
            new("bank-refusal-followup", 1, 1, Hash, 1), CommonConsistency.OrdinaryMemory, null);
        var proposal = assets.PlanCommonMutation(game, root,
            context => new CharacterAssetMutation<bool>(context.State.Inventory, context.State.Profile, true) { Changed = false },
            _ => (Hash, 1024L));
        assets.RequireCommonProposalCapacity(game, proposal, CommonOperationCapacityClass.Completion,
            Math.Max(proposal.RequiredBytes, 8192));
        await assets.ReadAsync(1, 1);
        try
        {
            await assets.ExecuteStrictStorageAsync<int>(1, "unknown-before-planning-refusal", () =>
            {
                _ = assets.TrackStrictArchiveCall(1, Guid.NewGuid());
                return assets.PlanReservedInventory<int>(1, 1,
                    _ => throw new InventoryOperationException(InventoryError.AccountStorageForbidden));
            });
        }
        catch (InventoryOperationException) { }
        Require(!assets.TryRead(1, 1, out _), "Pure refusal hid a preceding storage attempt with an unknown outcome.");
        Console.WriteLine("PASS bank pure rejection preserves original Game owner and subsequent common planning; unknown storage is not cleared.");
    }

    internal static async Task StrictRejectionRetirementBaseline()
    {
        var persistence = new StrictBaselinePersistence();
        await using var assets = new CharacterAssetCoordinator(persistence,
            new(SaveIntervalMs: 30000, MaximumUnsavedAgeMs: 600000));
        await assets.PrepareAsync(1, 1);
        var game = Identity(ServiceKind.Game); var map = Identity(ServiceKind.Map);
        var owner = assets.CaptureCommonOwner(game, 1, 1)!;
        var actor = new SceneActorIdentity(new("strict-retirement", 0, 1, map), 1, Guid.NewGuid(), Guid.NewGuid());
        try
        {
            await assets.ExecuteStrictStorageAsync<int>(1, "confirmed-rejection", () =>
            {
                var rejected = assets.TrackStrictArchiveCall(1, Guid.NewGuid())!;
                rejected(); // The exact Archive Rejected receipt, after rollback.
                throw new InvalidDataException("Confirmed rolled-back business refusal.");
            });
            throw new Exception("Expected the original business refusal.");
        }
        catch (InvalidDataException) { }
        Require(assets.TryRead(1, 1, out _) && persistence.Loads == 1
            && assets.CaptureCommonOwner(game, 1, 1) == owner,
            "A proven rejection invalidated the unchanged role or replaced its original owner.");
        var identity = new CommonOperationIdentity(Guid.NewGuid(), Guid.NewGuid(), owner, actor,
            new("retirement-after-rejection", 1, 1, Hash, 1), CommonConsistency.OrdinaryMemory, null);
        var proposal = assets.PlanCommonMutation(game, identity,
            context => new CharacterAssetMutation<bool>(context.State.Inventory, context.State.Profile, true) { Changed = false },
            _ => (Hash, 1024L));
        assets.RequireCommonProposalCapacity(game, proposal, CommonOperationCapacityClass.Completion,
            Math.Max(proposal.RequiredBytes, 8192));

        foreach (var kind in new[] { "committed", "unknown", "mixed" })
        {
            await assets.ReadAsync(1, 1);
            try
            {
                await assets.ExecuteStrictStorageAsync(1, kind, () =>
                {
                    _ = assets.TrackStrictArchiveCall(1, Guid.NewGuid());
                    if (kind == "mixed") assets.TrackStrictArchiveCall(1, Guid.NewGuid())!();
                    if (kind == "unknown") throw new IOException("Original transaction result is still unknown.");
                    return true;
                });
            }
            catch (IOException) when (kind == "unknown") { }
            Require(!assets.TryRead(1, 1, out _),
                "A committed/unknown root was hidden by a later rejection or kept a stale baseline.");
        }
        await assets.ReadAsync(1, 1);
        await VerifyRemoteStrictInventoryWatermark();
    }

    internal static async Task MallClaimArchivePgFence()
    {
        var profile = Environment.GetEnvironmentVariable("HXSY_MALL_CLAIM_TIMINGS") == "1";
        T Timed<T>(string stage, Func<T> execute)
        {
            var started = Stopwatch.GetTimestamp();
            try { return execute(); }
            finally { if (profile) Console.WriteLine($"mall_timing stage={stage}; elapsedMs={Stopwatch.GetElapsedTime(started).TotalMilliseconds:F2}"); }
        }
        await using var fixture = await DevelopmentDatabaseTestFixture.CreateAsync("mall-claim-fence");
        var target = fixture.Target.ForArchiveExecution();
        var path = Path.Combine(Directory.GetCurrentDirectory(), "work/runtime/sqlite/impact_client_18_0_1_58.db");
        var resources = new ClientResourceCatalog(path, ClientPlayerAttributeCatalog.CurrentGameSha256,
            ClientPlayerAttributeCatalog.CurrentPackageIndexSha256);
        var items = new ClientItemCatalog(new ClientDataCatalog(path, ClientPlayerAttributeCatalog.CurrentGameSha256,
            ClientPlayerAttributeCatalog.CurrentPackageIndexSha256), resources);
        var rejectStorage = false;
        long failureCharacter = 0;
        ArchiveAssetBusinessOperations.Configure(resources, items, store =>
        {
            if (rejectStorage)
            {
                // Process-local handler, fixture transaction only; no live
                // service fault or shared trigger/schema mutation is involved.
                using var db = BusinessDatabase.Open(store); using var tx = db.BeginTransaction();
                using var command = db.CreateCommand(); command.Transaction = tx;
                command.CommandText = "UPDATE inventory_items SET quantity=quantity+1 WHERE instance_id=(SELECT instance_id FROM inventory_items WHERE character_id=@character ORDER BY instance_id LIMIT 1); SELECT 1/0;";
                command.Parameters.AddWithValue("@character", failureCharacter); command.ExecuteScalar();
            }
            return new ItemMallStore(store, new(store, items.GetItem), ItemMallCatalog.Empty);
        });
        var account = fixture.CreateAccount("claim"); var character = fixture.CreateCharacter(account, 0, "claim");
        failureCharacter = character.Id;
        var inventory = new InventoryStore(target, items.GetItem);
        if (profile)
        {
            using var db = BusinessDatabase.Open(target, readOnly: true);
            using var command = db.CreateCommand(); command.CommandText = "SELECT 1;";
            for (var i = 0; i < 5; i++) _ = Timed("pg-round-trip", command.ExecuteScalar);
        }
        var starter = StarterInventory.ForClass(4).Select(item => new InitialInventoryItem(item.ContainerId, item.Slot,
            item.TemplateId, item.Quantity, item.BindFlags, item.Field58)).ToArray();
        _ = CharacterSessionInitialization.InitializeLocal(character, new CharacterProgressStore(target), inventory,
            "Impact58ObservedClass4-v1", [new(0, 30), new(1, 32, InventoryContainerKind.Equipment)], starter,
            [new(2, 32, InventoryContainerKind.Equipment, 1), new(3, 32, InventoryContainerKind.Equipment, 2)], initialGold: null);
        var template = starter[0].TemplateId;
        uint delivery;
        using (var db = BusinessDatabase.Open(target))
        using (var tx = db.BeginTransaction())
        using (var command = db.CreateCommand())
        {
            command.Transaction = tx;
            command.CommandText = "INSERT INTO item_mall_orders(account_id,catalog_version,category,position,template_id,quantity,total_price) VALUES(@account,1,101,1,@item,1,1) RETURNING id;";
            command.Parameters.AddWithValue("@account", account); command.Parameters.AddWithValue("@item", (long)template);
            delivery = checked((uint)Convert.ToInt64(command.ExecuteScalar())); tx.Commit();
        }
        var assembly = Assembly.LoadFrom(Path.Combine(Directory.GetCurrentDirectory(),
            "work/build/Impact.PersistenceHost/bin/Debug/net8.0/Impact.PersistenceHost.dll"));
        object Make(string name, params object[] args) => Activator.CreateInstance(assembly.GetType("Impact.PersistenceHost." + name, true)!,
            BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic, null, args, null)!;
        var fixedExecutor = Make("ArchiveFixedAssetExecutor", target, 24L * 60 * 60 * 1000);
        var executor = Make("ArchiveBusinessExecutor", target, fixture.Mall.ForArchiveExecution());
        var game = Guid.NewGuid(); var token = Guid.NewGuid().ToString("N");
        var load = fixedExecutor.GetType().GetMethod("Load", BindingFlags.Instance | BindingFlags.NonPublic)!;
        var ownerMethod = fixedExecutor.GetType().GetMethod("Owner", BindingFlags.Instance | BindingFlags.NonPublic)!;
        ArchiveCharacterLoadResponse Reload() => Timed("full-role-load", () => (ArchiveCharacterLoadResponse)load.Invoke(fixedExecutor,
            [game, new ArchiveCharacterLoadRequest(account, character.Id, token, 0)])!);
        var loaded = Reload();
        var owner = new ArchiveOwnerIdentity(account, character.Id, token, loaded.OwnerEpoch);
        ArchiveBusinessCall Call(ArchiveOwnerIdentity participant, long version) => new(ArchiveBusinessOperation.MallClaimPrepared,
            ArchiveStoreKind.Business, ArchiveDomainJson.Encode(new { deliveryId = delivery, expectedItemId = template,
                expectedQuantity = (ushort)1, prototype = InventoryItemFactory.CreateBase(items.GetItem(template)!, character.Id) }),
            Guid.NewGuid(), "", [participant]) { ProducerGameInstanceId = game, AccountId = account, CharacterId = character.Id,
                Baselines = [new(participant, version, loaded.LastSavedSequence)] };
        async Task<ArchiveBusinessResult> Execute(ArchiveBusinessCall call)
        {
            var started = Stopwatch.GetTimestamp();
            try
            {
            if (call.Mode == ArchiveBusinessCallMode.Execute) call = call with { CanonicalPayloadHash = ArchiveBusinessPolicy.Hash(call) };
            var envelope = ArchiveEnvelope.Create(ArchiveMessageKind.TypedOperation, Guid.NewGuid(), game, Guid.NewGuid(), call);
            var task = (Task<ArchiveEnvelope>)executor.GetType().GetMethod("ExecuteAsync", BindingFlags.Instance | BindingFlags.NonPublic)!
                .Invoke(executor, [envelope, CancellationToken.None])!;
            return ArchiveJson.Deserialize<ArchiveBusinessResult>((await task).Payload);
            }
            finally { if (profile) Console.WriteLine($"mall_timing stage=typed-{call.Mode}; elapsedMs={Stopwatch.GetElapsedTime(started).TotalMilliseconds:F2}"); }
        }
        try
        {
            foreach (var invalid in new[] { Call(owner with { OwnerToken = "wrong-owner" }, loaded.AssetVersion),
                Call(owner, loaded.AssetVersion + 1) })
            {
                try { await Execute(invalid); throw new Exception("Forged owner/version gained a SQL capability."); }
                catch (TargetInvocationException error) when (error.InnerException is ArchiveProtocolException { Code: ArchiveFailureCode.Conflict }) { }
            }
            var before = inventory.Get(account, character.Id).Items.Sum(item => item.Quantity);
            if (profile) _ = Timed("pending-deliveries", () => new ItemMallStore(target, inventory, ItemMallCatalog.Empty).Pending(account));
            var original = Call(owner, loaded.AssetVersion);
            original = original with { CanonicalPayloadHash = ArchiveBusinessPolicy.Hash(original) };
            var result = await Execute(original);
            Require(result.Status == ArchiveBusinessStatus.Committed
                && ArchiveDomainJson.Decode<ItemMallClaimResult>(result.Value).Status == 0, "Actual leased Archive claim was not committed.");
            Require(inventory.Get(account, character.Id).Items.Sum(item => item.Quantity) == before + 1,
                "Authorized delivery did not add exactly one item.");
            var replay = await Execute(original);
            Require(replay.Status == result.Status && replay.OperationId == result.OperationId
                && replay.CanonicalPayloadHash == result.CanonicalPayloadHash
                && ArchiveJson.Canonicalize(replay.Value).AsSpan().SequenceEqual(ArchiveJson.Canonicalize(result.Value)),
                "A retained claim changed its fixed receipt.");
            Require(inventory.Get(account, character.Id).Items.Sum(item => item.Quantity) == before + 1,
                "Replay duplicated the already-committed delivery.");
            var preserved = await Execute(original with { Mode = ArchiveBusinessCallMode.RejectUncommitted });
            Require(preserved.Status == ArchiveBusinessStatus.Committed
                && ArchiveJson.Canonicalize(preserved.Value).AsSpan().SequenceEqual(ArchiveJson.Canonicalize(result.Value)),
                "Session failure cleanup overwrote a committed claim.");
            loaded = Reload();
            var abandoned = Call(owner, loaded.AssetVersion);
            abandoned = abandoned with { CanonicalPayloadHash = ArchiveBusinessPolicy.Hash(abandoned) };
            Require((await Execute(abandoned with { Mode = ArchiveBusinessCallMode.RejectUncommitted })).Status == ArchiveBusinessStatus.Rejected,
                "An absent old root was not retired at its original serial point.");
            Require((await Execute(abandoned)).Status == ArchiveBusinessStatus.Rejected,
                "A delayed Execute bypassed the session cleanup tombstone.");
            rejectStorage = true;
            var failed = Call(owner, loaded.AssetVersion);
            failed = failed with { CanonicalPayloadHash = ArchiveBusinessPolicy.Hash(failed) };
            var rejected = await Execute(failed);
            Require(rejected.Status == ArchiveBusinessStatus.Rejected && rejected.FailureKind == "PostgresDatabaseException",
                "A proved SQL rollback was incorrectly retained as commit-unknown.");
            rejectStorage = false;
            Require((await Execute(failed with { Mode = ArchiveBusinessCallMode.Resolve })).Status == ArchiveBusinessStatus.Rejected,
                "A lost refusal reply could not recover its durable rejection.");
            Require((await Execute(failed)).Status == ArchiveBusinessStatus.Rejected,
                "A failed request was executed again after the error source was removed.");
            Require(Reload().AssetVersion == loaded.AssetVersion, "Rolled-back SQL changed the persistent asset version.");
            Require(inventory.Get(account, character.Id).Items.Sum(item => item.Quantity) == before + 1,
                "A rejected SQL operation leaked its partial inventory change.");
        }
        finally
        {
            rejectStorage = false;
            var current = Reload();
            var release = (ArchiveOwnerReceipt)ownerMethod.Invoke(fixedExecutor,
                [game, new ArchiveOwnerRequest(ArchiveOwnerAction.Release, owner, current.AssetVersion, current.LastSavedSequence)])!;
            Require(release.Status == ArchiveOwnerStatus.Released, "Fixture owner did not release with its actual final version.");
        }
        await VerifyInventoryInstallationPg(target, fixedExecutor, game, account, character.Id, template,
            items.GetItem(template)!, Execute);
    }

    private sealed class StrictBaselinePersistence : ICharacterAssetPersistence
    {
        private long id;
        internal int Loads;
        public CharacterAssetLoad Load(long account, long character, string token, int reserve)
        { Loads++; return new(new([new(0, 30)], []), CharacterInitialProfile.Create(4), 0, 1, ReserveInstances(reserve)); }
        public long Save(CharacterAssetBatch batch) => throw new InvalidOperationException("No mutation was installed by this reproduction.");
        public IReadOnlyList<long> ReserveInstances(int count) => Enumerable.Range(0, count).Select(_ => Interlocked.Increment(ref id)).ToArray();
        public IReadOnlyList<long> Renew(IReadOnlyList<CharacterAssetLease> leases) => leases.Select(lease => lease.Character).ToArray();
        public void Release(long character, string token) { }
    }
}
