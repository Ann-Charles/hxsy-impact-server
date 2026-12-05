using System.Reflection;
using Impact.Game;
using Impact.Map.Runtime;
using Impact.Persistence.Contracts;
using Impact.Server.Domain;
using Impact.Server.Hosting;
using Impact.Server.Persistence;
using Impact.Server.Persistence.Archive;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Protocol;
using Impact.Service.Contracts;

internal static class EntryFailureCleanupTests
{
    internal static async Task CertainFailureAndReentry()
    {
        await ClientWaitRetainsOriginalWork();
        await StrictRootBlocksCleanup();
        Require(EntryQualificationFailures.IsCertain(new InvalidDataException())
            && EntryQualificationFailures.IsCertain(new InventoryOperationException(InventoryError.InvalidQuantity))
            && EntryQualificationFailures.IsCertain(new ArgumentOutOfRangeException())
            && EntryQualificationFailures.IsCertain(new ServiceContractException(ServiceContractError.InvalidValue, "invalid input"))
            && !EntryQualificationFailures.IsCertain(new ServiceContractException(ServiceContractError.IdentityConflict, "other owner"))
            && !EntryQualificationFailures.IsCertain(new IOException())
            && !EntryQualificationFailures.IsCertain(new CharacterAssetUnavailableException("unknown"))
            && !EntryQualificationFailures.IsCertain(new CharacterAssetVersionConflictException("owner conflict")),
            "Entry classification converted an unknown/owner conflict into a safe rejection.");
        var persistence = new MemoryPersistence();
        var archive = new Gateway(persistence);
        await using var target = BusinessDatabaseTarget.Remote(archive);
        var assets = target.EnableAssets(new(SaveIntervalMs: 5000, MaximumUnsavedAgeMs: 20000));
        var store = new CharacterStore(target);
        var server = new LocalServer(new(Directory.GetCurrentDirectory(), ExternalListenersEnabled: false), store);
        var combat = new CharacterCombatStore(target);
        var output = new Output();
        var lifecycle = new GameCharacterLifecycle(store, null!, null!, 6548, _ => null,
            (_, _, _, _) => Task.CompletedTask, (_, _, _, _) => { }, _ => { });
        var world = await lifecycle.AuthenticateAsync(1, 1, output, CancellationToken.None);
        var character = Gateway.Character;
        var game = Identity(ServiceKind.Game); var gateway = Identity(ServiceKind.Gateway);
        var negatives = new GameZoneEntryRejections(game);
        var issue = typeof(GameCharacterLifecycle).GetMethod("IssueZoneTicket", BindingFlags.Instance | BindingFlags.NonPublic)!;
        for (var attempt = 0; attempt < 2; attempt++)
        {
            world.Select(character.Id);
            var token = (byte[])issue.Invoke(lifecycle, [world, character.Id])!;
            var connection = new GatewayConnectionIdentity(gateway, attempt + 10, Guid.NewGuid(), ClientEndpoint.Zone);
            using var selection = await lifecycle.AuthorizeZoneAsync(token, connection.ConnectionId, connection.ConnectionGeneration, CancellationToken.None);
            await assets.AttachAsync(1, character.Id, connection.ConnectionGeneration);
            var owner = assets.CaptureCommonOwner(game, 1, character.Id)!;
            _ = combat.OpenRuntimeHealth(1, character.Id, 1);
            try
            {
                await assets.RunCommandAsync<int>(1, character.Id, "map-entry-qualification", () =>
                {
                    // Earlier accepted memory work is saved as one prefix,
                    // rather than rolled back or granted again on retry.
                    assets.Mutate(1, character.Id, source => new CharacterAssetMutation<int>(source.State.Inventory,
                        source.State.Profile with { Experience = source.State.Profile.Experience + 1 }, 0));
                    throw new InvalidDataException("qualified-entry-refusal");
                }, expectedFailure: EntryQualificationFailures.IsCertain);
                throw new Exception("Expected entry refusal.");
            }
            catch (InvalidDataException) { }
            Require(!assets.Commands.HasQuarantinedOwner(new(1, character.Id)), "A terminal entry refusal quarantined its role queue.");
            try
            {
                await server.AbortMapSeedAsync(new(owner.Key, owner.Authority, owner.Epoch + 1, "other-owner"), connection);
                throw new Exception("Cleanup released another owner epoch.");
            }
            catch (InvalidDataException) { }
            if (attempt == 0) archive.CleanupFailures = 1;
            await server.AbortMapSeedAsync(owner, connection).WaitAsync(TimeSpan.FromSeconds(5));
            var released = assets.CaptureCommonReleasedOwner(owner)!;
            Require(released.Receipt.Status == ArchiveOwnerStatus.Released && assets.ActiveCharacters == 0,
                "Failed entry did not save/release its original actual owner.");
            Require(target.RuntimeHealth.Checkpoints.Count == 0, "Failed entry left a health incarnation blocking the next retry.");
            var proof = new CommonGameFenceEvidence(owner, CommonGameFenceEvidenceKind.ReleasedByArchive,
                new(ServiceKind.Archive, Guid.NewGuid(), released.ArchiveInstanceId), Guid.NewGuid(), Hash);
            var root = Guid.NewGuid(); var request = new GameZoneEntryRequest(connection, 1, token);
            var receipt = negatives.Record(request, root, GameZoneAuthorizationFailure.PreparationOwnerReleased, proof);
            new GameZoneEntryResolution(connection, null, true, 0) { EarlyRejection = receipt }.Validate(game, connection, root);
            Require(negatives.Replay(request, root) == receipt && negatives.Observe(new(connection, root)) == receipt,
                "Lost negative response did not preserve its original release receipt.");
            assets.ForgetReleasedEntryOwner(owner);
            var before = output.Frames.Count;
            await lifecycle.ReturnFailedEntryAsync(selection, connection.ConnectionId, connection.ConnectionGeneration, 2);
            Require(world.SelectedCharacter is null && output.Frames.Skip(before).Select(Message).Contains((ushort)60647)
                && Message(output.Frames[before]) == SessionExitPackets.WorldTransitionMessage,
                "A safe refusal did not send the native selection transition and character list.");
        }
        Require(persistence.Releases == 2 && persistence.Saves == 2 && persistence.Profile.Experience == 2,
            "Repeated failed entries leaked owners, lost accepted work or duplicated its asset prefix.");
        Require(world.Gate.Wait(0), "Entry rejection retained the original World selection gate."); world.Gate.Release();
        Require(!output.Aborted, "Successful selection return aborted its unrelated World connection.");
        world.Select(character.Id);
        var finalToken = (byte[])issue.Invoke(lifecycle, [world, character.Id])!;
        var finalGeneration = Guid.NewGuid();
        using var finalSelection = await lifecycle.AuthorizeZoneAsync(finalToken, 50, finalGeneration, CancellationToken.None);
        try { await lifecycle.ReturnFailedEntryAsync(finalSelection, 51, finalGeneration, 2); throw new Exception("Foreign Zone closed the active selection."); }
        catch (InvalidDataException) { }
        Require(world.SelectedCharacter == character.Id, "A stale refusal cleared a newer World selection.");
        output.FailSelection = true;
        await lifecycle.ReturnFailedEntryAsync(finalSelection, 50, finalGeneration, 2);
        Require(output.Aborted && world.SelectedCharacter is null, "Failed UI delivery rolled back closure or left its client loading.");
    }

    internal static async Task MapReservationNegative()
    {
        const string path = "work/runtime/sqlite/impact_client_18_0_1_58.db";
        var resources = new ClientResourceCatalog(path, ClientPlayerAttributeCatalog.CurrentGameSha256, ClientPlayerAttributeCatalog.CurrentPackageIndexSha256);
        var maps = new ClientSceneCatalog(path, resources.GameSha256, resources.PackageIndexSha256);
        var entries = new ClientSceneEntryCatalog(resources);
        var worlds = new LocalSceneRegistry(1, maps.GetMap, value => entries.Resolve(value.MapClientId, value.SceneKey).Position);
        var game = Identity(ServiceKind.Game); var map = Identity(ServiceKind.Map);
        await using var runtime = new MapRuntime(map, game, worlds, resources.GameSha256, resources.PackageIndexSha256, new NoAssets());
        var equipment = new InventorySnapshot([new(0, 30), new(1, 18, InventoryContainerKind.Equipment)], []);
        var profile = CharacterInitialProfile.Create(4) with { CurrentHp = 1, MaxHp = 10 };
        var owner = new CharacterOwnerIdentity(new(1, 1), game, 1, "entry-failure");
        var connection = new GatewayConnectionIdentity(Identity(ServiceKind.Gateway), 1, Guid.NewGuid(), ClientEndpoint.Zone);
        var seed = new MapActorSeed(owner, connection, 2, 0, 1, 0, profile, new(0, 0, 0, 0), equipment,
            [], [], new Dictionary<ushort, ushort>(), new(0, 0), 1, resources.GameSha256, resources.PackageIndexSha256);
        var root = Guid.NewGuid(); var invalid = seed with { CurrentHp = 11 };
        var refused = runtime.ReserveActorForEntry(root, invalid);
        Require(refused.Admission is null && refused.Rejection is not null && runtime.PendingActorCount == 0,
            "Invalid seed fabricated an actor or lacked a certain Map refusal.");
        refused.Validate(map, owner, root, refused.Rejection!.FixedSeedHash);
        var release = new CommonGameFenceEvidence(owner, CommonGameFenceEvidenceKind.ReleasedByArchive,
            Identity(ServiceKind.Archive), Guid.NewGuid(), Hash);
        var terminal = new GameZoneEntryEarlyRejection(game, connection, root, GameZoneAuthorizationFailure.MapReservationOwnerReleased)
            { PreparationRelease = release, MapReservationRejection = refused.Rejection };
        terminal.Validate(game, connection, root);
        ArchiveJson.DeserializeValue<GameZoneEntryEarlyRejection>(ArchiveJson.ToElement(terminal)).Validate(game, connection, root);
        try { (terminal with { PreparationRelease = null }).Validate(game, connection, root); throw new Exception("Unreleased writer was accepted as terminal."); }
        catch (ServiceContractException) { }
        try { refused.Rejection.Validate(Identity(ServiceKind.Map), owner, root, refused.Rejection.FixedSeedHash); throw new Exception("Another Map impersonated the refusal."); }
        catch (ServiceContractException) { }
        Require(runtime.ReserveActorForEntry(root, invalid) == refused, "Negative reservation replay changed its fixed result.");
        Require(runtime.ReserveActorForEntry(root, seed).Rejection is not null && runtime.PendingActorCount == 0,
            "A delayed corrected seed created an actor after its owner epoch was fenced.");
        var renewed = seed with { Owner = new(owner.Key, game, 2, "entry-retry") };
        var retryRoot = Guid.NewGuid();
        var accepted = runtime.ReserveActorForEntry(retryRoot, renewed);
        Require(accepted.Admission is not null && runtime.PendingActorCount == 1, "A new actual owner epoch could not retry entry.");
        try
        {
            try { runtime.ReserveActorForEntry(Guid.NewGuid(), renewed with { CurrentHp = 11 }); throw new Exception("Existing actor was declared absent."); }
            catch (InvalidDataException) { }
            Require(runtime.PrepareActor(retryRoot, renewed) == accepted.Admission,
                "A refused duplicate poisoned the existing active owner's reservation.");
        }
        finally { runtime.AbortPreparedActor(accepted.Admission!); }

    }

    private static async Task ClientWaitRetainsOriginalWork()
    {
        var assembly = Assembly.LoadFrom(Path.Combine(Directory.GetCurrentDirectory(), "work/build/Impact.GatewayHost/bin/Debug/net8.0/Impact.Gateway.dll"));
        var method = assembly.GetType("Impact.Gateway.GatewayApplication", true)!
            .GetMethod("WaitForEntryResponseAsync", BindingFlags.Static | BindingFlags.NonPublic)!.MakeGenericMethod(typeof(int));
        var output = new Output(); var original = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
        var calls = 0;
        var waiting = (Task<int>)method.Invoke(null, [output, CancellationToken.None, 20,
            (Func<Task<int>>)(() => { calls++; return original.Task; })])!;
        await output.AbortSignal.Task.WaitAsync(TimeSpan.FromSeconds(2));
        Require(!waiting.IsCompleted && !original.Task.IsCanceled && calls == 1,
            "Client entry deadline canceled, forgot or re-issued accepted business work.");
        original.SetResult(7);
        Require(await waiting == 7 && calls == 1, "Original late completion was discarded after closing its loading client.");
        var fast = new Output(); using var stopped = new CancellationTokenSource();
        var completed = (Task<int>)method.Invoke(null, [fast, stopped.Token, 10000, (Func<Task<int>>)(() => Task.FromResult(9))])!;
        Require(await completed == 9, "A completed entry changed its result."); stopped.Cancel();
        Require(!fast.Aborted, "Disposed entry deadline later aborted a healthy active client.");
    }

    private static async Task StrictRootBlocksCleanup()
    {
        var directory = Path.Combine(Directory.GetCurrentDirectory(), "work/runtime/entry-cleanup-tests", Guid.NewGuid().ToString("N"));
        var key = System.Security.Cryptography.RandomNumberGenerator.GetBytes(32);
        var journal = new ArchiveBusinessJournal(directory, key);
        var client = new ArchiveClient(new("127.0.0.1", 6550, 6551, Guid.NewGuid(), "entry-cleanup")
            { DeploymentId = Guid.NewGuid() }, key);
        await using var gateway = new ArchiveBusinessGateway(client, "test-no-network", journal);
        gateway.RequireResolvedRoleOperations(1, 1);
        var call = new ArchiveBusinessCall(ArchiveBusinessOperation.MallClaimPrepared, ArchiveStoreKind.Business,
            ArchiveJson.ToElement(new { }), Guid.NewGuid(), "", [])
            { ProducerGameInstanceId = client.GameInstanceId, AccountId = 1, CharacterId = 1 };
        call = call with { CanonicalPayloadHash = ArchiveBusinessPolicy.Hash(call) };
        journal.Add(call);
        try
        {
            try { gateway.RequireResolvedRoleOperations(1, 1); throw new Exception("Unresolved strict root permitted owner cleanup."); }
            catch (CharacterAssetUnavailableException) { }
            gateway.RequireResolvedRoleOperations(1, 2);
        }
        finally { journal.Remove(call); Directory.Delete(directory); }
        gateway.RequireResolvedRoleOperations(1, 1);
    }

    private const string Hash = "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa";
    private static ushort Message(byte[] frame) => System.Buffers.Binary.BinaryPrimitives.ReadUInt16LittleEndian(frame);
    private static ServiceInstanceIdentity Identity(ServiceKind kind) => new(kind, Guid.NewGuid(), Guid.NewGuid());
    private static void Require(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
    private sealed class NoAssets : IMapGameAssets
    {
        public Task<MapAssetCostResult> CommitCostAsync(MapAssetCostRequest request, CancellationToken cancellationToken)
            => throw new InvalidOperationException("Reservation refusal must not mutate any Game asset.");
    }
    private sealed class MemoryPersistence : ICharacterAssetPersistence, IVerifiedCharacterAssetPersistence
    {
        internal CharacterInitialProfile Profile = CharacterInitialProfile.Create(4) with { CurrentHp = 1, MaxHp = 10 };
        internal int Saves, Releases; private long epoch, version, next = 1000;
        private ArchiveOwnerIdentity? owner; private CharacterAssetArchiveReleaseEvidence? release;
        public CharacterAssetLoad Load(long account, long character, string token, int reserve)
        {
            owner = new(account, character, token, ++epoch);
            return new(new([], []), Profile, version, epoch, ReserveInstances(reserve));
        }
        public long Save(CharacterAssetBatch batch) { Saves++; Profile = batch.AfterProfile!; return ++version; }
        public IReadOnlyList<long> ReserveInstances(int count) => Enumerable.Range(0, count).Select(_ => ++next).ToArray();
        public IReadOnlyList<long> Renew(IReadOnlyList<CharacterAssetLease> leases) => leases.Select(value => value.Character).ToArray();
        public void Release(long character, string token)
        { Require(owner!.CharacterId == character && owner.OwnerToken == token, "Release changed its owner."); Releases++; release = new(new(owner, ArchiveOwnerStatus.Released), Guid.NewGuid()); }
        public CharacterAssetArchiveSaveEvidence? CaptureCommittedSave(long character) => null;
        public CharacterAssetArchiveReleaseEvidence? CaptureReleasedOwner(long character) => release;
        public void ForgetRetiredEvidence(ArchiveOwnerIdentity value) { Require(release!.Receipt.Owner == value, "Forgot another owner."); release = null; }
    }
    private sealed class Gateway(ICharacterAssetPersistence persistence) : IArchiveBusinessGateway
    {
        internal int CleanupFailures;
        internal static Character Character => new(1, 1, 0, "entry-test", 4, new byte[32]);
        public Guid GameInstanceId { get; } = Guid.NewGuid();
        public string StorageIdentity => "entry-failure-memory";
        public ArchiveStoreKind Store => ArchiveStoreKind.Business;
        public int PersistenceWorkers => 2; public int ForegroundCapacity => 4; public int MaximumQueued => 32;
        public ICharacterAssetPersistence CharacterPersistence => persistence;
        public IArchiveBusinessGateway ForStore(ArchiveStoreKind store) => this;
        public void ClearFailedSessionOperations(long account, long character)
        { if (CleanupFailures-- > 0) throw new IOException("Temporary cleanup transport loss"); }
        public void RequireResolvedRoleOperations(long account, long character,
            ArchiveBusinessOperation? resumingOperation = null) { }
        public T Invoke<T>(ArchiveBusinessOperation operation, object arguments, long account = 0, long character = 0)
            => (T)(operation switch {
                ArchiveBusinessOperation.CharacterList => (object)new[] { Character },
                ArchiveBusinessOperation.CharacterListProgress => new CharacterListProgress(1, 0),
                _ => throw new InvalidOperationException("Entry test must not write Archive business state.") });
        public void Invoke(ArchiveBusinessOperation operation, object arguments, long account = 0, long character = 0) => throw new InvalidOperationException();
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
    private sealed class Output : IGameConnection
    {
        internal readonly List<byte[]> Frames = [];
        internal bool Aborted;
        internal bool FailSelection;
        internal TaskCompletionSource AbortSignal = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public bool IsClosed => Aborted; public Guid Generation { get; } = Guid.NewGuid();
        public ConnectionOutputSnapshot? OutputSnapshot => null; public ConnectionInputSnapshot? InputSnapshot => null;
        public Task HandshakeAsync(CancellationToken cancellationToken) => Task.CompletedTask;
        public void EnableReceiveQueue(ConnectionInputOptions? inputOptions = null) { }
        public Task<byte[]?> ReceiveAsync(CancellationToken cancellationToken) => Task.FromResult<byte[]?>(null);
        public Task SendAsync(ReadOnlyMemory<byte> payload, CancellationToken cancellationToken)
        {
            if (FailSelection && Message(payload.ToArray()) == SessionExitPackets.WorldTransitionMessage) throw new IOException("World output lost");
            Frames.Add(payload.ToArray()); return Task.CompletedTask;
        }
        public Task SendBatchAsync(IReadOnlyList<byte[]> frames, CancellationToken cancellationToken) { Frames.AddRange(frames); return Task.CompletedTask; }
        public Task FlushAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task<bool> TrySendAsync(ReadOnlyMemory<byte> payload, Func<bool> eligible, CancellationToken cancellationToken) => Task.FromResult(false);
        public void Abort(Exception? reason = null) { Aborted = true; AbortSignal.TrySetResult(); }
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
