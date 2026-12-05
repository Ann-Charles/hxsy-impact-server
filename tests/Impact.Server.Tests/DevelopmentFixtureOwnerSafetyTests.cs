using System.Reflection;
using Impact.Persistence.Contracts;
using Impact.Server.Persistence;

internal static class DevelopmentFixtureOwnerSafetyTests
{
    // One exact development role, through the same Archive Load/Release
    // implementation as normal ownership. No synthetic token rows or clear SQL.
    internal static async Task Run()
    {
        var fixture = await DevelopmentDatabaseTestFixture.CreateAsync("fixture-owner-safety");
        await using var observer = BusinessRuntimeSettings.Load(Directory.GetCurrentDirectory());
        var target = observer.Business.ForArchiveExecution();
        var assembly = Assembly.LoadFrom(Path.Combine(Directory.GetCurrentDirectory(),
            "work/build/Impact.PersistenceHost/bin/Debug/net8.0/Impact.PersistenceHost.dll"));
        var type = assembly.GetType("Impact.PersistenceHost.ArchiveFixedAssetExecutor", throwOnError: true)!;
        var executor = Activator.CreateInstance(type, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic,
            binder: null, args: [target, 60000L], culture: null)!;
        var load = type.GetMethod("Load", BindingFlags.Instance | BindingFlags.NonPublic)!;
        var owners = type.GetMethod("Owner", BindingFlags.Instance | BindingFlags.NonPublic)!;
        var game = Guid.NewGuid();
        ArchiveOwnerIdentity? owner = null;
        ArchiveCharacterLoadResponse? loaded = null;
        var disposed = false; var released = false; var cleaned = false;
        try
        {
            var account = fixture.CreateAccount("native0");
            var character = fixture.CreateCharacter(account, 0, "fixture-owner-safety");
            _ = new CharacterProgressStore(fixture.Target).GetOrCreate(character);
            var token = Guid.NewGuid().ToString("N");
            loaded = (ArchiveCharacterLoadResponse)load.Invoke(executor,
                [game, new ArchiveCharacterLoadRequest(account, character.Id, token, 0)])!;
            owner = new(account, character.Id, token, loaded.OwnerEpoch);
            var before = Read();
            Require(before is not null && before.Epoch == loaded.OwnerEpoch && before.Token == token && before.Game == game,
                "Public Archive load did not acquire the exact role owner.");
            var refused = false;
            try { await fixture.DisposeAsync(); }
            catch (InvalidOperationException error) when (error.Message.StartsWith("Fixture cleanup retains still-owned characters", StringComparison.Ordinal))
            { refused = true; }
            finally { disposed = true; }
            Require(refused, "Fixture destructor accepted an active Archive writer.");
            Require(Read() == before, "Rejected cleanup changed its account, character, epoch, lease, owner or saved baseline.");
            Console.WriteLine($"Fixture owner guard: prefix={fixture.Prefix}; character={character.Id}; epoch={loaded.OwnerEpoch}; active destructor refused with exact rows/owner retained.");

            var receipt = Release();
            Require(receipt.Status == ArchiveOwnerStatus.Released && receipt.AssetVersion == loaded.AssetVersion
                && receipt.LastCommittedSequence == loaded.LastSavedSequence,
                "Original Archive owner did not release its unchanged durable baseline.");
            released = true;
            var after = Read();
            Require(after is not null && after.Epoch == before!.Epoch && after.Token is null && after.Until == 0
                && after.Version == before.Version && after.Saved == before.Saved,
                "Public Archive release changed or retained an unexpected owner baseline.");
            // Dispose closes the fixture's own pool even on refusal. The exact
            // recorded-run cleanup opens its own normal lifetime after Release.
            await DevelopmentDatabaseTestFixture.InspectRecordedRunAsync(fixture.Prefix, 1, cleanupReleased: true);
            using var db = BusinessDatabase.Open(target, readOnly: true);
            using var check = db.CreateCommand();
            check.CommandText = "SELECT (SELECT count(*) FROM accounts WHERE id=@account)+(SELECT count(*) FROM characters WHERE id=@character)+(SELECT count(*) FROM character_asset_state WHERE character_id=@character)";
            check.Parameters.AddWithValue("@account", account); check.Parameters.AddWithValue("@character", character.Id);
            Require(Convert.ToInt64(check.ExecuteScalar()) == 0, "Released fixture left its exact account/character/owner rows.");
            cleaned = true;
            Console.WriteLine("Fixture owner guard: original Archive Release followed by exact recorded-run cleanup passed.");
        }
        finally
        {
            if (owner is not null && loaded is not null && !released)
            {
                try { released = Release().Status == ArchiveOwnerStatus.Released; }
                catch (Exception error) { Console.Error.WriteLine($"Fixture owner guard retains original release: prefix={fixture.Prefix}; type={error.GetBaseException().GetType().Name}."); }
            }
            if (!disposed)
            {
                try { await fixture.DisposeAsync(); }
                catch (InvalidOperationException) { Console.Error.WriteLine($"Fixture owner guard retained: prefix={fixture.Prefix}; original owner was not cleared."); }
            }
            if (!cleaned) Console.Error.WriteLine($"Fixture owner safety reproduction incomplete: prefix={fixture.Prefix}; released={released}; no forced owner cleanup performed.");
        }
        ArchiveOwnerReceipt Release() => (ArchiveOwnerReceipt)owners.Invoke(executor,
            [game, new ArchiveOwnerRequest(ArchiveOwnerAction.Release, owner!, loaded!.AssetVersion, loaded.LastSavedSequence)])!;
        OwnerRow? Read()
        {
            using var db = BusinessDatabase.Open(target, readOnly: true); using var read = db.CreateCommand();
            read.CommandText = "SELECT s.owner_epoch,s.owner_token,s.owner_game_instance_id,s.asset_version,s.archive_saved_sequence,s.owner_lease_until_utc_ms FROM accounts a JOIN characters c ON c.account_id=a.id JOIN character_asset_state s ON s.character_id=c.id WHERE a.id=@account AND c.id=@character";
            read.Parameters.AddWithValue("@account", owner!.AccountId); read.Parameters.AddWithValue("@character", owner.CharacterId);
            using var rows = read.ExecuteReader();
            return rows.Read() ? new(rows.GetInt64(0), rows.IsDBNull(1) ? null : rows.GetString(1),
                rows.IsDBNull(2) ? null : rows.GetFieldValue<Guid>(2), rows.GetInt64(3), rows.GetInt64(4), rows.GetInt64(5)) : null;
        }
    }
    private sealed record OwnerRow(long Epoch, string? Token, Guid? Game, long Version, long Saved, long Until);
    private static void Require(bool value, string message)
    { if (!value) throw new InvalidOperationException(message); }
}
