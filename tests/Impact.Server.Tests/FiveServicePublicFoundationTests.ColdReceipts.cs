using System.Reflection;
using System.Text.Json;
using Impact.Persistence.Contracts;
using Impact.Server.Domain;
using Impact.Server.Persistence;
using Impact.Server.Persistence.Archive;
using Npgsql;

internal static partial class FiveServicePublicFoundationTests
{
    internal static async Task ArchiveColdReceiptsPg()
    {
        var fixture = await DevelopmentDatabaseTestFixture.CreateAsync("archive-cold-receipts");
        var clean = false; var fixtureDisposed = false;
        try
        {
            var target = fixture.Target.ForArchiveExecution();
            var account = fixture.CreateAccount("cold-receipts"); var character = fixture.CreateCharacter(account, 0, "cold-receipts");
            _ = CharacterSessionInitialization.InitializeLocal(character, new CharacterProgressStore(target), new InventoryStore(target, _ => null),
                "cold-receipts", [new(0, 30)], [], [], null);
            var assembly = Assembly.LoadFrom(Environment.GetEnvironmentVariable("HXSY_ARCHIVE_COLD_REPRO_ASSEMBLY")
                ?? Path.Combine(Directory.GetCurrentDirectory(), "work/build/Impact.PersistenceHost/bin/Debug/net8.0/Impact.PersistenceHost.dll"));
            var type = assembly.GetType("Impact.PersistenceHost.ArchiveFixedAssetExecutor", throwOnError: true)!;
            var executor = Activator.CreateInstance(type, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic,
                null, [target, 24L * 60 * 60 * 1000], null)!;
            var coldMethod = type.GetMethod("Cold", BindingFlags.Instance | BindingFlags.NonPublic)!;
            var game = Guid.NewGuid(); var token = Guid.NewGuid().ToString("N");
            ArchivePersistenceResult Call(ArchivePersistenceCall call, Guid? caller = null)
            {
                try { return (ArchivePersistenceResult)coldMethod.Invoke(executor, [caller ?? game, call])!; }
                catch (TargetInvocationException error) when (error.InnerException is not null)
                { System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(error.InnerException).Throw(); throw; }
            }
            ArchivePersistenceCall Fixed(ArchivePersistenceCallKind kind, object arguments)
            {
                var call = new ArchivePersistenceCall(kind, ArchiveDomainJson.Encode(arguments))
                { OperationId = Guid.NewGuid(), ProducerGameInstanceId = game, AccountId = account, CharacterId = character.Id };
                return call with { CanonicalPayloadHash = ArchivePersistenceCallIdentity.Hash(call) };
            }
            var load = Fixed(ArchivePersistenceCallKind.CharacterLoad, new ArchiveCharacterLoadRequest(account, character.Id, token, 8));
            Require(Call(load with { Mode = ArchivePersistenceCallMode.Resolve }).Status == ArchivePersistenceCallStatus.NotStarted,
                "A fresh original root did not resolve to certain NotStarted.");
            ArchivePersistenceResult committed;
            await using (var hold = new NpgsqlConnection(fixture.Options.Build(fixture.Schema).ConnectionString))
            {
                await hold.OpenAsync(); await using var transaction = await hold.BeginTransactionAsync();
                await using (var locked = new NpgsqlCommand("SELECT id FROM characters WHERE id=@id FOR UPDATE", hold, transaction))
                { locked.Parameters.AddWithValue("@id", character.Id); await locked.ExecuteScalarAsync(); }
                var executing = Task.Run(() => Call(load));
                var key = BitConverter.ToInt64(load.OperationId.ToByteArray());
                await Eventually(() =>
                {
                    using var probe = BusinessDatabase.Open(target); using var command = probe.CreateCommand();
                    command.CommandText = "SELECT NOT pg_try_advisory_xact_lock(@key);"; command.Parameters.AddWithValue("@key", key);
                    return Convert.ToBoolean(command.ExecuteScalar());
                });
                var resolving = Task.Run(() => Call(load with { Mode = ArchivePersistenceCallMode.Resolve }));
                await Task.Delay(30);
                Require(!executing.IsCompleted && !resolving.IsCompleted, "Resolve reported absence while original execution could still commit.");
                await transaction.RollbackAsync();
                committed = await executing.WaitAsync(Bound);
                var resolved = await resolving.WaitAsync(Bound);
                Require(resolved.Status == ArchivePersistenceCallStatus.Committed
                    && ArchiveJson.Canonicalize(resolved.Result).AsSpan().SequenceEqual(ArchiveJson.Canonicalize(committed.Result)),
                    "A discarded ACK did not resolve to the exact original snapshot under the same serial point.");
            }
            var different = load with { Arguments = ArchiveDomainJson.Encode(new ArchiveCharacterLoadRequest(account, character.Id, token, 9)) };
            different = different with { CanonicalPayloadHash = ArchivePersistenceCallIdentity.Hash(different) };
            Expect<ArchiveProtocolException>(() => Call(different));
            var loaded = ArchiveDomainJson.Decode<ArchiveCharacterLoadResponse>(committed.Result);
            var snapshot = ArchiveDomainJson.Decode<CharacterAssetLoad>(loaded.Snapshot);
            Require(snapshot.InstanceIds.Count == 8 && snapshot.GroundIds.Count == 8, "Cold load did not preserve its one fixed ID allocation.");
            var confirmation = Call(load with { Mode = ArchivePersistenceCallMode.Confirm });
            Require(confirmation.Status == ArchivePersistenceCallStatus.Confirmed && confirmation.Result.EnumerateObject().Count() == 0
                && Call(load).Status == ArchivePersistenceCallStatus.Confirmed, "Confirm failed to compact or allowed consumed cold load re-execution.");
            var owner = new ArchiveOwnerIdentity(account, character.Id, token, loaded.OwnerEpoch);
            var ids = Fixed(ArchivePersistenceCallKind.ReserveIdentifiers, new ArchiveReserveIdentifiersRequest(owner, 4, 3));
            var allocated = Call(ids); var recovered = Call(ids with { Mode = ArchivePersistenceCallMode.Resolve });
            var range = ArchiveDomainJson.Decode<ArchiveReserveIdentifiersResponse>(allocated.Result);
            Require(range.ItemIds.Length == 4 && range.GroundIds.Length == 3
                && ArchiveJson.Canonicalize(allocated.Result).AsSpan().SequenceEqual(ArchiveJson.Canonicalize(recovered.Result)),
                "Lost ID allocation ACK created another range or recomputed its result.");
            Call(ids with { Mode = ArchivePersistenceCallMode.Confirm });
            Require(Call(ids).Status == ArchivePersistenceCallStatus.Confirmed, "Consumed ID root allocated another range.");
            using (var db = BusinessDatabase.Open(target, readOnly: true))
            using (var command = db.CreateCommand())
            {
                command.CommandText = "SELECT count(*),max(octet_length(result_json::text)) FROM archive_business_operations WHERE operation_id=ANY(@ids::uuid[]) AND confirmed_utc_ms IS NOT NULL;";
                command.Parameters.AddWithValue("@ids", new[] { load.OperationId, ids.OperationId }); using var rows = command.ExecuteReader();
                Require(rows.Read() && rows.GetInt64(0) == 2 && rows.GetInt32(1) < 1024, "Actual confirmation did not keep compact bounded root tombstones.");
            }
            var release = Fixed(ArchivePersistenceCallKind.ReleaseOwner,
                new ArchiveOwnerRequest(ArchiveOwnerAction.Release, owner, loaded.AssetVersion, loaded.LastSavedSequence));
            var releaseResult = Call(release);
            var released = ArchiveDomainJson.Decode<ArchiveOwnerReceipt>(releaseResult.Result);
            Require(released.Status == ArchiveOwnerStatus.Released, "Exact test owner could not retire after confirmed cold results.");
            Require(!FiveServiceLiveProtocolTests.HasConfirmedArchiveRelease(fixture.Target, character),
                "Owner NULL was mistaken for the actual fixed ReleaseOwner confirmation.");
            // Reproduce the former native-fixture cleanup race against this
            // one genuinely released owner. The exact durable receipt must
            // remain resolvable after all of its gameplay rows are gone.
            await using var receiptPool = BusinessDatabaseTarget.Postgres(fixture.Options, fixture.Schema);
            var receiptTarget = receiptPool.ForArchiveExecution();
            executor = Activator.CreateInstance(type, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic,
                null, [receiptTarget, 24L * 60 * 60 * 1000], null)!;
            await fixture.DisposeAsync(); fixtureDisposed = true;
            Require(!FiveServiceLiveProtocolTests.HasConfirmedArchiveRelease(receiptTarget, character),
                "A deleted fixture character was mistaken for an actually confirmed release.");
            var recoveredRelease = Call(release with { Mode = ArchivePersistenceCallMode.Resolve });
            Require(recoveredRelease.Status == ArchivePersistenceCallStatus.Committed
                && ArchiveJson.Canonicalize(releaseResult.Result).AsSpan().SequenceEqual(ArchiveJson.Canonicalize(recoveredRelease.Result)),
                "A discarded release reply lost the actual Released evidence after owner_token became NULL.");
            Call(release with { Mode = ArchivePersistenceCallMode.Confirm });
            Require(Call(release).Status == ArchivePersistenceCallStatus.Confirmed,
                "An already consumed fixed release could execute against a later owner.");
            Require(Call(load).Status == ArchivePersistenceCallStatus.Confirmed
                && Call(ids with { Mode = ArchivePersistenceCallMode.Confirm }).Status == ArchivePersistenceCallStatus.Confirmed,
                "Deleting the character erased an already consumed Load/Reserve root fence.");
            Expect<ArchiveProtocolException>(() => Call(different));
            var foreignGame = Guid.NewGuid();
            var foreign = release with { ProducerGameInstanceId = foreignGame };
            foreign = foreign with { CanonicalPayloadHash = ArchivePersistenceCallIdentity.Hash(foreign) };
            Expect<ArchiveProtocolException>(() => Call(foreign, foreignGame));
            var absent = Fixed(ArchivePersistenceCallKind.CharacterLoad,
                new ArchiveCharacterLoadRequest(account, character.Id, token, 8));
            Require(Call(absent with { Mode = ArchivePersistenceCallMode.Resolve }).Status == ArchivePersistenceCallStatus.NotStarted
                && Call(absent with { Mode = ArchivePersistenceCallMode.Confirm }).Status == ArchivePersistenceCallStatus.NotStarted,
                "An absent root fabricated committed or confirmed evidence after character deletion.");
            Expect<InvalidDataException>(() => Call(absent));
            clean = true;
            Console.WriteLine("Archive cold receipts PG: real atomic Load/Reserve/Release, original Execute/Resolve ordering, exact replay/Confirm after fixture deletion, body conflicts, fresh missing-character refusal and cleanup confirmation fence passed.");
        }
        catch (Exception error)
        { PrintSafeArchiveFailure(error); throw new InvalidOperationException("Archive exact cold receipt PG regression failed; original fixture retained."); }
        finally
        {
            if (clean && !fixtureDisposed) await fixture.DisposeAsync();
            else if (!clean) Console.Error.WriteLine(fixtureDisposed
                ? $"Archive cold receipt evidence retained after its actual owner release and fixture deletion: prefix={fixture.Prefix}."
                : $"Archive cold receipt fixture retained: prefix={fixture.Prefix}; no uncertain original owner was cleared.");
        }
    }
}
