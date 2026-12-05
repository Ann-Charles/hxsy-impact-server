using Impact.Server.Persistence;
using Impact.Server.Persistence.Archive;
using Impact.Server.Domain;
using Impact.Persistence.Contracts;
using System.Reflection;

internal static partial class FiveServicePublicFoundationTests
{
    internal static async Task RetainedCompletionQueue()
    {
        var pool = new CharacterPersistenceWorkPool(16, 1, foregroundWorkers: 1, timeoutMilliseconds: 100,
            attemptTimeoutMilliseconds: 1000, shutdownTimeoutMilliseconds: 100);
        using var observer = new CancellationTokenSource();
        var entered = Signal(); var allow = 0; var attempts = 0; var freshAttempts = 0; var followerCalls = 0;
        long firstDeadline = 0, latestDeadline = 0;
        Func<bool>? lateAdmission = null;
        var root = Guid.NewGuid();
        var retained = pool.Queue(1, true, () =>
        {
            var attempt = CharacterPersistenceWorkPool.CurrentAttempt!;
            if (Interlocked.Increment(ref attempts) == 1) Interlocked.Exchange(ref firstDeadline, attempt.DeadlineTick);
            Interlocked.Exchange(ref latestDeadline, attempt.DeadlineTick); entered.TrySetResult();
            if (Volatile.Read(ref allow) == 0) throw new CharacterPersistenceRecoveryRequiredException("Actual submitted fixed root awaits receipt resolution.");
            return root;
        }, "retained-completion", cancellationToken: observer.Token);
        Task? disposing = null;
        try
        {
            await entered.Task.WaitAsync(Bound); observer.Cancel();
            var follower = pool.Queue(1, true, () => { Interlocked.Increment(ref followerCalls); return 1; }, "fresh-dependent-work");
            var other = pool.Queue(2, true, () => 2, "unrelated-role-work");
            var fresh = pool.Queue<int>(3, true, () =>
            {
                lateAdmission = CharacterPersistenceWorkPool.CurrentAttempt!.TryRetainCompletion;
                Interlocked.Increment(ref freshAttempts); throw new CharacterPersistenceBusyException("Not admitted yet.");
            }, "fresh-capacity-refusal");
            Require(await other.WaitAsync(Bound) == 2 && !retained.IsCompleted, "Retained recovery held the only foreground worker against another role.");
            await ExpectAsync<TimeoutException>(() => fresh); await ExpectAsync<TimeoutException>(() => follower);
            Require(lateAdmission is not null && !lateAdmission(), "Expired fresh async work was allowed to acquire a hidden late owner.");
            await Task.Delay(150);
            Require(!retained.IsCompleted && attempts > 1 && freshAttempts > 0 && followerCalls == 0
                && Interlocked.Read(ref latestDeadline) > Interlocked.Read(ref firstDeadline),
                "Old observer cutoff cancelled the accepted completion, or fresh refused work lost its bounded deadline.");
            disposing = pool.DisposeAsync().AsTask(); await Task.Delay(180);
            Require(!disposing.IsCompleted && !retained.IsCompleted, "Shutdown observation discarded an unresolved fixed root.");
            Expect<CharacterAssetUnavailableException>(() => pool.Queue(4, true, () => 4));
            Volatile.Write(ref allow, 1);
            Require(await retained.WaitAsync(Bound) == root, "Recovery returned another semantic source after its observation deadline.");
            await disposing.WaitAsync(Bound);
            Require(pool.Snapshot().Admitted == 0, "Actually resolved completion retained scheduler admission.");
        }
        finally
        {
            Volatile.Write(ref allow, 1);
            try { await retained.WaitAsync(Bound); } catch { }
            await (disposing ?? pool.DisposeAsync().AsTask()).WaitAsync(Bound);
        }
        await ColdFlightWorkerIsolation();
        Console.WriteLine("Retained completion queue: original root survives observer/caller/shutdown cutoffs, retries with fresh attempt budget, releases workers, and fresh work remains bounded; actual Remote Cold flights preserve one submission and retire expired unsubmitted slots.");
    }
    private static async Task ColdFlightWorkerIsolation()
    {
        await using var client = new ArchiveClient(new("127.0.0.1", 1, 2, Guid.NewGuid(), "cold-flight-regression")
            { DeploymentId = Guid.NewGuid() }, new byte[32]);
        var executing = Signal(); var release = Signal(); var executeCalls = 0; var confirms = 0;
        var releaseExecuting = Signal(); var allowRelease = Signal(); var ownerReleases = 0;
        var releaseConfirms = 0;
        Guid submittedRoot = default;
        var loadedValue = new CharacterAssetLoad(new([new(0, 1)], []), CharacterInitialProfile.Create(4), 0, 1, [],
            DateTimeOffset.UtcNow.AddMinutes(1).ToUnixTimeMilliseconds());
        var remote = new RemoteCharacterAssetPersistence(client, _ => { }, (_, _) => { }, async call =>
        {
            ArchivePersistenceCallIdentity.Validate(call, client.GameInstanceId);
            if (call.Mode == ArchivePersistenceCallMode.Resolve)
                return Reply(call, ArchivePersistenceCallStatus.NotStarted);
            if (call.Mode == ArchivePersistenceCallMode.Confirm)
            {
                if (call.Kind == ArchivePersistenceCallKind.ReleaseOwner)
                {
                    await Task.Delay(60);
                    if (Interlocked.Increment(ref releaseConfirms) == 1)
                        throw new ArchiveTransportUnavailableException("Controlled lost confirmation reply.", true);
                }
                Interlocked.Increment(ref confirms); return Reply(call, ArchivePersistenceCallStatus.Confirmed);
            }
            if (call.Kind == ArchivePersistenceCallKind.ReleaseOwner)
            {
                Interlocked.Increment(ref ownerReleases); releaseExecuting.TrySetResult(); await allowRelease.Task;
                var request = ArchiveDomainJson.Decode<ArchiveOwnerRequest>(call.Arguments);
                return Reply(call, ArchivePersistenceCallStatus.Committed, ArchiveDomainJson.Encode(
                    new ArchiveOwnerReceipt(request.Owner, ArchiveOwnerStatus.Released, request.ExpectedAssetVersion, request.LastCommittedSequence, 0)));
            }
            submittedRoot = call.OperationId; Interlocked.Increment(ref executeCalls); executing.TrySetResult(); await release.Task;
            return Reply(call, ArchivePersistenceCallStatus.Committed, ArchiveDomainJson.Encode(new ArchiveCharacterLoadResponse(
                ArchiveDomainJson.Encode(loadedValue), 0, 1, loadedValue.LeaseUntilUtcMs, 0)));
        });
        await using var pool = new CharacterPersistenceWorkPool(16, 1, 1, timeoutMilliseconds: 100);
        var attempts = 0;
        var loading = pool.Queue(11, true, () => { Interlocked.Increment(ref attempts); return remote.Load(1, 11, "flight-owner", 0); });
        try
        {
            await executing.Task.WaitAsync(Bound);
            var unrelated = pool.Queue(22, true, () => 22);
            Require(await unrelated.WaitAsync(Bound) == 22, "An asynchronous Cold flight occupied the shared worker.");
            await Task.Delay(220);
            Require(!loading.IsCompleted && executeCalls == 1 && attempts > 1 && submittedRoot != Guid.Empty,
                "Cold observation cutoff lost or resubmitted its original in-flight root.");
            release.TrySetResult(); var loaded = await loading.WaitAsync(Bound);
            Require(confirms == 0, "Receiving the Cold RPC confirmed it before actual role installation.");
            remote.Loaded(1, 11, loaded);
            await Eventually(() => PendingColdCount(remote) == 0);
            Require(confirms == 1, "Actual Cold installation did not confirm its one original receipt.");
            var retiring = pool.Queue(11, true, () => { remote.Release(11, "flight-owner"); return true; },
                "accepted-final-release", retainCompletion: true);
            try
            {
                await releaseExecuting.Task.WaitAsync(Bound);
                Require(await pool.Queue(22, true, () => 22).WaitAsync(Bound) == 22,
                    "Final release occupied the shared worker while waiting for its actual Archive result.");
                await Task.Delay(220);
                Require(!retiring.IsCompleted && ownerReleases == 1 && confirms == 1,
                    "Final release timed out, submitted twice or confirmed before installing actual Released evidence.");
                allowRelease.TrySetResult(); Require(await retiring.WaitAsync(Bound), "Actual final release never completed.");
                Require(remote.CaptureReleasedOwner(11)?.ArchiveInstanceId == RecoveryFixtureArchive,
                    "Final release lost the verified issuer of its exact durable result.");
                await Eventually(() => PendingColdCount(remote) == 0);
            }
            finally { allowRelease.TrySetResult(); }
        }
        finally { release.TrySetResult(); try { await loading.WaitAsync(Bound); } catch { } }

        var resolving = Signal(); var allowResolve = Signal(); var lateExecutes = 0;
        var late = new RemoteCharacterAssetPersistence(client, _ => { }, (_, _) => { }, async call =>
        {
            if (call.Mode == ArchivePersistenceCallMode.Resolve)
            { resolving.TrySetResult(); await allowResolve.Task; return Reply(call, ArchivePersistenceCallStatus.NotStarted); }
            Interlocked.Increment(ref lateExecutes); return Reply(call, ArchivePersistenceCallStatus.Committed);
        });
        var expired = pool.Queue(33, true, () => late.Load(1, 33, "expired-flight", 0));
        try
        {
            await resolving.Task.WaitAsync(Bound); await ExpectAsync<TimeoutException>(() => expired);
            allowResolve.TrySetResult(); await Eventually(() => PendingColdCount(late) == 0);
            Require(lateExecutes == 0, "Expired fresh Cold Resolve acquired a hidden owner or retained its bounded pending slot.");
        }
        finally { allowResolve.TrySetResult(); }
        var refusedRoots = new System.Collections.Concurrent.ConcurrentBag<Guid>();
        var refused = new RemoteCharacterAssetPersistence(client, _ => { }, (_, _) => { }, call =>
        {
            refusedRoots.Add(call.OperationId);
            return Task.FromException<ArchiveVerifiedResponse<ArchivePersistenceResult>>(new ArchiveRemoteFailureException(new(ArchiveFailureCode.Busy, "Fresh request was not admitted.")));
        });
        var refusedSource = pool.Queue(44, true, () => refused.Load(1, 44, "refused-flight", 0));
        await ExpectAsync<TimeoutException>(() => refusedSource);
        await Eventually(() => PendingColdCount(refused) == 0);
        Require(refusedRoots.Count > 1 && refusedRoots.Distinct().Count() == 1,
            "Fresh pre-admission refusals created new semantic roots or leaked their ended source slot.");
        await SaveFlightWorkerIsolation(client, loadedValue);
        await LeaseFlightWorkerIsolation(client, loadedValue);
    }
    private static async Task LeaseFlightWorkerIsolation(ArchiveClient client, CharacterAssetLoad loadedValue)
    {
        var enteredA = Signal(); var enteredC = Signal(); var completedB = Signal();
        var allowA = Signal(); var allowC = Signal(); var aFinished = 0; var cFinished = 0;
        var renewals = new System.Collections.Concurrent.ConcurrentDictionary<long, int>();
        var releases = new System.Collections.Concurrent.ConcurrentDictionary<long, int>();
        var remote = new RemoteCharacterAssetPersistence(client, _ => { }, (_, _) => { }, coldTransport: call =>
        {
            if (call.Mode == ArchivePersistenceCallMode.Resolve) return Task.FromResult(Reply(call, ArchivePersistenceCallStatus.NotStarted));
            if (call.Mode == ArchivePersistenceCallMode.Confirm) return Task.FromResult(Reply(call, ArchivePersistenceCallStatus.Confirmed));
            if (call.Kind == ArchivePersistenceCallKind.ReleaseOwner)
            {
                var request = ArchiveDomainJson.Decode<ArchiveOwnerRequest>(call.Arguments);
                Require(request.Owner.CharacterId != 71 || Volatile.Read(ref aFinished) != 0,
                    "Final release crossed A's real in-flight renewal.");
                Require(request.Owner.CharacterId != 72 || Volatile.Read(ref cFinished) != 0,
                    "Shutdown release crossed another owner's real in-flight renewal.");
                releases.AddOrUpdate(request.Owner.CharacterId, 1, (_, value) => value + 1);
                return Task.FromResult(Reply(call, ArchivePersistenceCallStatus.Committed, ArchiveDomainJson.Encode(
                    new ArchiveOwnerReceipt(request.Owner, ArchiveOwnerStatus.Released, request.ExpectedAssetVersion, request.LastCommittedSequence, 0))));
            }
            return Task.FromResult(Reply(call, ArchivePersistenceCallStatus.Committed, ArchiveDomainJson.Encode(
                new ArchiveCharacterLoadResponse(ArchiveDomainJson.Encode(loadedValue), 0, 1, loadedValue.LeaseUntilUtcMs, 0))));
        }, renewalTransport: async request =>
        {
            renewals.AddOrUpdate(request.Owner.CharacterId, 1, (_, value) => value + 1);
            if (request.Owner.CharacterId == 71)
            { enteredA.TrySetResult(); await allowA.Task; Interlocked.Exchange(ref aFinished, 1); }
            else if (request.Owner.CharacterId == 72)
            { enteredC.TrySetResult(); await allowC.Task; Interlocked.Exchange(ref cFinished, 1); }
            else completedB.TrySetResult();
            return new(request.Owner, ArchiveOwnerStatus.Renewed, request.ExpectedAssetVersion, request.LastCommittedSequence,
                DateTimeOffset.UtcNow.AddMinutes(1).ToUnixTimeMilliseconds());
        });
        var assets = new CharacterAssetCoordinator(remote,
            new(LeaseRenewalIntervalMs: 20, SaveIntervalMs: 5000, MaximumUnsavedAgeMs: 10000, ShutdownTimeoutMilliseconds: 5000));
        var session = Guid.NewGuid(); Task? shuttingDown = null; Task? detaching = null;
        try
        {
            await assets.AttachAsync(1, 71, session); await assets.PrepareAsync(1, 72); await assets.PrepareAsync(1, 73);
            await Task.WhenAll(enteredA.Task, enteredC.Task, completedB.Task).WaitAsync(Bound);
            var a = assets.CaptureCommonOwner(Identity(Impact.Service.Contracts.ServiceKind.Game), 1, 71)!;
            var lease = new CharacterAssetLease(71, a.Epoch, a.Token);
            var duplicateA = remote.RenewOneAsync(lease); var duplicateAgain = remote.RenewOneAsync(lease);
            Require(ReferenceEquals(duplicateA, duplicateAgain) && !duplicateA.IsCompleted
                && renewals[71] == 1 && renewals[72] == 1 && renewals[73] >= 1,
                "Two slow owner renewals occupied the dispatchers or a duplicate observation resubmitted A.");
            Require((await remote.RenewOneAsync(lease with { Token = "wrong-token" })).Status == CharacterAssetLeaseRenewalStatus.OwnerLost
                && (await remote.RenewOneAsync(lease with { Epoch = lease.Epoch + 1 })).Status == CharacterAssetLeaseRenewalStatus.OwnerLost
                && renewals[71] == 1, "A stale token/epoch submitted a new owner renewal.");
            detaching = assets.DetachAsync(71, session); await Task.Delay(30);
            Require(!detaching.IsCompleted && releases.GetValueOrDefault(71) == 0,
                "Final detach released its owner before the accepted renewal truly finished.");
            allowA.TrySetResult(); await duplicateA.WaitAsync(Bound); await detaching.WaitAsync(Bound);
            shuttingDown = assets.DisposeAsync().AsTask(); await Task.Delay(30);
            Require(!shuttingDown.IsCompleted && releases.GetValueOrDefault(72) == 0,
                "Dispose discarded a pending renewal after merely stopping its timer.");
            allowC.TrySetResult(); await shuttingDown.WaitAsync(Bound);
            Require(releases.GetValueOrDefault(71) == 1 && releases.GetValueOrDefault(72) == 1
                && releases.GetValueOrDefault(73) == 1, "Actual joined renewal completion duplicated or lost final ownership release.");
        }
        finally
        {
            allowA.TrySetResult(); allowC.TrySetResult();
            if (detaching is not null) try { await detaching.WaitAsync(Bound); } catch { }
            await (shuttingDown ?? assets.DisposeAsync().AsTask()).WaitAsync(Bound);
        }
        Console.WriteLine("Lease flights: two pending Remote owners do not occupy renewal dispatchers against B; one flight per exact owner, stale token/epoch refused, detach and Dispose join actual completion before release.");
    }
    private static async Task SaveFlightWorkerIsolation(ArchiveClient client, CharacterAssetLoad loaded)
    {
        var entered = Signal(); var allow = Signal(); var calls = 0;
        var saveRoots = new System.Collections.Concurrent.ConcurrentBag<string>();
        var remote = new RemoteCharacterAssetPersistence(client, _ => { }, (_, _) => { }, call =>
            Task.FromResult(Reply(call, call.Mode == ArchivePersistenceCallMode.Resolve ? ArchivePersistenceCallStatus.NotStarted
                : call.Mode == ArchivePersistenceCallMode.Confirm ? ArchivePersistenceCallStatus.Confirmed : ArchivePersistenceCallStatus.Committed,
                ArchiveDomainJson.Encode(new ArchiveCharacterLoadResponse(ArchiveDomainJson.Encode(loaded), 0, 1, loaded.LeaseUntilUtcMs, 0)))),
            async frozen =>
            {
                var attempt = Interlocked.Increment(ref calls); saveRoots.Add(frozen.Identity.BatchId!);
                entered.TrySetResult(); await allow.Task;
                if (attempt == 1) throw new ArchiveTransportUnavailableException("Controlled lost save reply.", true);
                if (attempt == 2) throw new ArchiveRemoteFailureException(new(ArchiveFailureCode.Busy, "Controlled admission refusal."));
                return new(new(frozen.Identity, frozen.CanonicalPayloadHash, ArchiveReceiptStatus.Committed,
                    frozen.Identity.ExpectedAssetVersion + 1, frozen.Identity.LastSequence), RecoveryFixtureArchive);
            });
        await using var pool = new CharacterPersistenceWorkPool(16, 1, 1, timeoutMilliseconds: 100);
        var state = await pool.Queue(55, true, () => remote.Load(1, 55, "save-flight", 0));
        remote.Loaded(1, 55, state);
        var batch = new CharacterAssetBatch(Guid.NewGuid().ToString("N"), 1, 55, "save-flight", 1, 0, 1,
            loaded.Inventory, loaded.Inventory, 0, 0)
        { BeforeProfile = loaded.Profile, AfterProfile = loaded.Profile with { Experience = loaded.Profile.Experience + 1 } };
        var saving = pool.Queue(55, false, () => remote.Save(batch));
        try
        {
            await entered.Task.WaitAsync(Bound);
            Require(await pool.Queue(66, false, () => 66).WaitAsync(Bound) == 66,
                "A pending fixed save occupied the only background worker against another role.");
            await Task.Delay(220);
            Require(!saving.IsCompleted && calls == 1, "Save wait expired or started another network flight.");
            allow.TrySetResult(); Require(await saving.WaitAsync(Bound) == 1, "Fixed save lost its exact committed version.");
            Require(calls == 3 && saveRoots.Distinct().Count() == 1,
                "Lost save reply or Busy changed the original fixed batch or failed its retained completion.");
            Require(remote.CaptureCommittedSave(55)?.ArchiveInstanceId == RecoveryFixtureArchive,
                "Fixed save lost its actual committed receipt issuer.");
        }
        finally { allow.TrySetResult(); }
    }
    private static readonly Guid RecoveryFixtureArchive = Guid.NewGuid();
    private static ArchiveVerifiedResponse<ArchivePersistenceResult> Reply(ArchivePersistenceCall call, ArchivePersistenceCallStatus status,
        System.Text.Json.JsonElement? value = null)
        => new(new(call.Kind, value ?? ArchiveJson.ToElement(new { }))
        { OperationId = call.OperationId, CanonicalPayloadHash = call.CanonicalPayloadHash, Status = status }, RecoveryFixtureArchive);
    private static int PendingColdCount(RemoteCharacterAssetPersistence remote)
        => ((System.Collections.IDictionary)typeof(RemoteCharacterAssetPersistence).GetField("cold", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(remote)!).Count;
}
