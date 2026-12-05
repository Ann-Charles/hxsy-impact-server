using System.Security.Cryptography;
using System.Text;
using Impact.Server.Domain;
using Impact.Server.Domain.Quests;
using Impact.Server.Persistence.Postgres;

namespace Impact.Server.Persistence;

public sealed partial class DeathRewardDispatcher
{
    private sealed record SettledReward(MonsterRewardBatchReceipt? Monsters,
        IReadOnlyList<QuestEventCommit?> Quests, QuestClientSnapshot? Snapshot,
        IReadOnlyList<QuestProgress> Progress);
    private sealed class RewardSettlementProgress
    {
        internal IReadOnlyList<QuestEventCommit?>? Quests;
        internal bool MonstersDone, ObservationDone;
        internal MonsterRewardBatchReceipt? Monsters;
        internal QuestClientSnapshot? Snapshot;
        internal IReadOnlyList<QuestProgress> Refreshed = [];
    }

    // Called only under admissionGate. A failed head remains in this list until
    // the original ID succeeds; later accepted memory rewards may not pass it.
    private void RequirePredecessorsPending(DeathRewardWork job)
    {
        foreach (var id in rootOrder[job.CharacterId])
        {
            if (id == job.Id) return;
            if (!pending.ContainsKey(id))
                throw new IOException("An earlier reward root failed; this original root remains retained for retry.");
        }
        throw new InvalidOperationException("Reward root lost its ordered admission.");
    }

    private void ForgetRootOrder(DeathRewardWork job)
    {
        if (!rootOrder.TryGetValue(job.CharacterId, out var order)) return;
        order.Remove(job.Id);
        if (order.Count == 0) rootOrder.Remove(job.CharacterId);
    }

    private List<TaskCompletionSource<DeathRewardResult>> FailQueuedFollowers(DeathRewardWork failed)
    {
        var blocked = new List<TaskCompletionSource<DeathRewardResult>>();
        if (!characterQueues.TryGetValue(failed.CharacterId, out var backlog)) return blocked;
        var order = rootOrder[failed.CharacterId];
        var index = order.IndexOf(failed.Id);
        var previous = new List<(DeathRewardWork Job, TaskCompletionSource<DeathRewardResult> Reply)>();
        while (backlog.TryDequeue(out var work))
        {
            if (order.IndexOf(work.Job.Id) <= index) { previous.Add(work); continue; }
            pending.TryRemove(work.Job.Id, out _); slots.Release(); blocked.Add(work.Reply);
        }
        foreach (var work in previous) backlog.Enqueue(work);
        if (backlog.Count == 0 && !drivingCharacters.Contains(failed.CharacterId)) characterQueues.Remove(failed.CharacterId);
        return blocked;
    }

    private bool TryStartCharacter(long character)
    {
        if (drivingCharacters.Contains(character)
            || !characterQueues.TryGetValue(character, out var backlog) || !backlog.TryPeek(out var next)
            || !rootOrder.TryGetValue(character, out var order) || order[0] != next.Job.Id) return false;
        return drivingCharacters.Add(character);
    }

    private async Task RunCharacterAsync(long character)
    {
        // Admission publishes its preview before asynchronous persistence starts.
        await Task.Yield();
        while (true)
        {
            (DeathRewardWork Job, TaskCompletionSource<DeathRewardResult> Reply) work;
            lock (admissionGate)
            {
                var backlog = characterQueues[character];
                if (!backlog.TryPeek(out work) || rootOrder[character][0] != work.Job.Id)
                {
                    drivingCharacters.Remove(character);
                    if (backlog.Count == 0) characterQueues.Remove(character);
                    return;
                }
                backlog.Dequeue();
            }
            DeathRewardResult? result = null;
            Exception? failure = null;
            try { result = await ExecuteRewardAsync(work.Job).ConfigureAwait(false); }
            catch (Exception error) { failure = error; }

            var blocked = new List<TaskCompletionSource<DeathRewardResult>>();
            var nextReady = false;
            lock (admissionGate)
            {
                pending.TryRemove(work.Job.Id, out _); slots.Release();
                if (failure is null) ForgetRootOrder(work.Job);
                var backlog = characterQueues[character];
                if (failure is not null)
                {
                    // Retain every frozen root and its memory/receipt identity.
                    // Complete later waiters explicitly, so callers can retry in
                    // order and shutdown never waits on an unschedulable tail.
                    while (backlog.TryDequeue(out var later))
                    {
                        pending.TryRemove(later.Job.Id, out _); slots.Release();
                        blocked.Add(later.Reply);
                    }
                }
                nextReady = backlog.TryPeek(out var next)
                    && rootOrder.TryGetValue(character, out var order) && order[0] == next.Job.Id;
                if (!nextReady) drivingCharacters.Remove(character);
                if (backlog.Count == 0) characterQueues.Remove(character);
                ReleaseIdleCharacter(character);
                if (disposed && pending.IsEmpty) queue.Writer.TryComplete();
            }
            // Metadata is retired before continuations can re-submit an ID.
            if (failure is null) work.Reply.TrySetResult(result!);
            else work.Reply.TrySetException(failure);
            foreach (var reply in blocked)
                reply.TrySetException(new IOException("An earlier reward root is unconfirmed; retry the retained roots in order.", failure));
            if (!nextReady) return;
        }
    }

    private Task<T> ExecuteStage<T>(Func<T> execute)
    {
        var reply = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        // At most one stage per bounded character head is queued. A dependency
        // continuation never enters twice and never queues its following stage
        // before this stage's reply; the queue cannot outgrow the owner budget.
        if (!queue.Writer.TryWrite(() =>
        {
            try { reply.TrySetResult(execute()); }
            catch (Exception error) { reply.TrySetException(error); }
        })) reply.TrySetException(new IOException("Death reward execution is closed before its admitted head drained."));
        return reply.Task;
    }

    private async Task RunAsync()
    {
        await foreach (var execute in queue.Reader.ReadAllAsync().ConfigureAwait(false)) execute();
    }

    private async Task<DeathRewardResult> ExecuteRewardAsync(DeathRewardWork original)
    {
        var job = await ExecuteStage(() => Resolve(original)).ConfigureAwait(false);
        var memory = deferred.GetValueOrDefault(job.Id);
        if (!job.LegacyJournal && memory is null && target.Assets is { } liveAssets
            && liveAssets.OwnerToken(job.CharacterId) is not null)
        {
            // This role retains its FIFO head, but no execution worker, while
            // loading/reloading the owning asset incarnation.
            await liveAssets.PrepareAsync(job.AccountId, job.CharacterId).ConfigureAwait(false);
            memory = await AdmitOrderedMemoryRewardAsync(job, liveAssets).ConfigureAwait(false);
        }
        if (memory is not null)
        {
            var result = memory.Preview;
            // Accepted role assets already own their async batch/receipt. This
            // driver's FIFO orders admission, not PG completion, so a later
            // kill cannot wait behind the five-second merge/save period.
            return await ExecuteStage(() => CompleteReward(job, memory,
                new(result.Monsters, result.Quests, result.QuestSnapshot, result.ChangedProgress))).ConfigureAwait(false);
        }
        var settled = await SettleOutsideAssetWaitAsync(job, memory).ConfigureAwait(false);
        // Quest compatibility writes invalidate the snapshot. Their reload is
        // another dependency wait, never part of the shared execution stage.
        if (quests is not null && target.Assets is { } assets && assets.OwnerToken(job.CharacterId) is not null)
            await assets.PrepareAsync(job.AccountId, job.CharacterId).ConfigureAwait(false);
        return await ExecuteAttemptAsync(job, "publication", () => CompleteReward(job, memory, settled)).ConfigureAwait(false);
    }

    private async Task<SettledReward> SettleOutsideAssetWaitAsync(DeathRewardWork job, DeferredAdmission? memory)
    {
        var progress = new RewardSettlementProgress();
        if (target.Assets is not { } assets || quests is null && (memory is not null || job.Monsters.Length == 0))
            return await ExecuteAttemptAsync(job, "settlement", () => SettleReward(job, memory, progress)).ConfigureAwait(false);
        // Acquire role ordering and drain dirty assets before entering the
        // shared executor. Activate borrows that ownership without suppressing
        // database FOR UPDATE/version/Authorize checks inside each transaction.
        using var budget = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        using var reservation = await assets.ReserveTransactionAsync(job.CharacterId, budget.Token).ConfigureAwait(false);
        return await ExecuteAttemptAsync(job, "settlement", () => SettleReward(job, memory, progress), reservation).ConfigureAwait(false);
    }

    private async Task<T> ExecuteAttemptAsync<T>(DeathRewardWork job, string operation, Func<T> execute,
        CharacterAssetCoordinator.CharacterAssetTransactionReservation? reservation = null)
    {
        var deadline = reservation?.DeadlineTick ?? Environment.TickCount64 + 5000;
        while (true)
        {
            try
            {
                return await ExecuteStage(() =>
                {
                    if (Environment.TickCount64 >= deadline)
                        throw new TimeoutException($"Death reward {operation} deadline exceeded: character={job.CharacterId}, root={job.Id:N}.");
                    using var attempt = CharacterPersistenceWorkPool.EnterAttempt(new(job.CharacterId, PostgresWorkClass.Foreground, deadline));
                    using var borrowed = reservation?.Activate();
                    return execute();
                }).ConfigureAwait(false);
            }
            catch (Exception error) when (CharacterPersistenceWorkPool.IsBusy(error))
            {
                if (Environment.TickCount64 >= deadline)
                    throw new TimeoutException($"Death reward {operation} remained busy: character={job.CharacterId}, root={job.Id:N}.", error);
                await Task.Delay(50).ConfigureAwait(false);
            }
        }
    }

    private SettledReward SettleReward(DeathRewardWork job, DeferredAdmission? memory, RewardSettlementProgress progress)
    {
        var now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        if (job.QuestDeaths.Length != 0 && quests is null || job.Monsters.Length != 0 && monsters is null)
            throw new InvalidDataException("Pending death reward requires its original configured consumer.");
        // This stage is reached only by offline/legacy or retired-owner replay.
        // Live memory admission returns above and never enters another SQL task transaction.
        var questStore = quests?.ForDurableReplay();
        var questResults = progress.Quests ??= job.QuestDeaths.Length == 0 ? [] : questStore!.RecordOwnedDeaths(job.AccountId,
            job.CharacterId, job.PlayerActorId, job.QuestDeaths, job.Scene, now,
            deathDraw: death =>
            {
                var hash = SHA256.HashData(Encoding.UTF8.GetBytes($"{death:N}/{job.CharacterId}/{job.Scene.MapId}/{job.Scene.InstanceId}"));
                var random = new Random(System.Buffers.Binary.BinaryPrimitives.ReadInt32LittleEndian(hash));
                return () => random.Next(100);
            }, prepareItem: (death, template, create) =>
            {
                var key = $"{death:N}/{template}";
                if (!job.QuestItems.TryGetValue(key, out var item))
                {
                    item = create(); job.QuestItems.Add(key, item);
                    Freeze(job);
                }
                return item;
            });
        if (!progress.MonstersDone)
        {
            progress.Monsters = memory?.Receipt ?? (job.Monsters.Length == 0 ? null : monsters!.SettleBatch(job.AccountId, job.CharacterId,
                job.Scene, job.Monsters, now, runtimeDetached: true, capturedPolicy: job.Policy));
            progress.MonstersDone = true;
        }
        if (!progress.ObservationDone)
        {
            var observation = job.RuntimeContextCaptured
                ? questStore?.WithEnchantFacts(job.Enchants).RefreshActiveWithSnapshot(job.AccountId, job.CharacterId) : null;
            progress.Refreshed = observation?.Changed ?? [];
            progress.Snapshot = observation?.Snapshot;
            progress.ObservationDone = true;
        }
        progress.Snapshot ??= questStore?.ReadClientSnapshot(job.AccountId, job.CharacterId);
        var changed = questResults.Where(c => c is not null).SelectMany(c => c!.Progress)
            .Concat(progress.Refreshed).GroupBy(p => p.MissionId).Select(g => g.Last()).ToArray();
        return new(progress.Monsters, questResults, progress.Snapshot, changed);
    }

    private DeathRewardResult CompleteReward(DeathRewardWork job, DeferredAdmission? memory, SettledReward settled)
    {
        // Memory admission owns a complete immutable receipt. A paused or
        // retired owner must not turn its completion into a synchronous SQL
        // fallback on a shared reward worker.
        var after = memory is not null ? memory.Preview.Inventory
            : settled.Monsters?.After ?? inventory.Get(job.AccountId, job.CharacterId);
        if (job.LegacyJournal)
        {
            foreach (var child in job.StagedIds) File.Delete(PathFor(child));
            File.Delete(PathFor(job.Id));
        }
        lock (admissionGate)
        {
            foreach (var child in job.StagedIds)
            { staged.Remove(child); claimedStaged.Remove(child); journalFiles.Remove(child); ReleaseSource(job.CharacterId, child); }
            staged.Remove(job.Id); journalFiles.Remove(job.Id); ReleaseSource(job.CharacterId, job.Id);
            retainedWork.TryRemove(job.Id, out _);
        }
        deferred.TryRemove(job.Id, out _);
        var retired = memory is not null && (memory.OwnerToken is null || target.Assets?.OwnerToken(job.CharacterId) != memory.OwnerToken);
        return new(retired ? null : settled.Monsters, retired ? [] : settled.Quests, after,
            retired ? null : settled.Snapshot, retired ? [] : settled.Progress) { MemoryAccepted = memory is not null };
    }
}
