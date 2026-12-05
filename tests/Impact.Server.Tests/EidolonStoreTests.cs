using System.Text.Json;
using Impact.Server.Domain;
using Impact.Server.Persistence;
using Microsoft.Data.Sqlite;

internal static class EidolonStoreTests
{
    public static async Task Run()
    {
        using var f = new Fixture();
        var legacyItems = f.Inventory.Get(f.Account, f.A.Id).Items;
        using (var connection = f.Open())
        {
            MigrationTestSupport.RemoveModulesAfterVersion6(connection);
            using var command = connection.CreateCommand();
            command.CommandText = "PRAGMA user_version=6;";
            command.ExecuteNonQuery();
        }
        f.Characters.Initialize();
        Require(f.Inventory.Get(f.Account, f.A.Id).Items.SequenceEqual(legacyItems) &&
            f.Store.Get(f.Account, f.A.Id, 0).Owned.Count == 0, "Schema 6 upgrade changed saved inventory or seeded ownership.");
        var session = Guid.NewGuid();
        var otherSession = Guid.NewGuid();
        void Reject(EidolonError expected, Action action)
        {
            var before = f.State();
            try { action(); }
            catch (EidolonOperationException error)
            {
                Require(error.Error == expected, $"Expected {expected}, got {error.Error}.");
                Require(f.State() == before, "Rejected operation changed eidolons or inventory.");
                return;
            }
            throw new InvalidOperationException($"Expected eidolon error {expected}.");
        }
        Reject(EidolonError.InvalidItem, () => f.Acquire(new(1, 0)));
        Reject(EidolonError.InvalidItem, () => f.Acquire(new(0, 7)));
        Reject(EidolonError.InvalidItem, () => f.Store.Acquire(f.Account, f.A.Id, new(0, 1), 101, 1000));
        Reject(EidolonError.UnsupportedDefinition, () => f.Store.Acquire(f.Account, f.A.Id, new(0, 3), 104, 1000));
        f.KeyLevel = 2;
        Reject(EidolonError.RequirementNotMet, () => f.Acquire());
        f.KeyLevel = 0;
        Expect<InvalidDataException>(() => f.Store.Get(f.Stranger, f.A.Id, 1000));
        Reject(EidolonError.InvalidTime, () => f.Store.Get(f.Account, f.A.Id, -1));
        f.Sql("CREATE TRIGGER refuse_eidolon_item BEFORE UPDATE OF quantity ON inventory_items BEGIN SELECT RAISE(ABORT,'test-consumption-failure'); END;");
        var beforeFailedConsume = f.State();
        Expect<SqliteException>(() => f.Acquire());
        Require(f.State() == beforeFailedConsume, "Failed inventory write retained the inserted eidolon.");
        f.Sql("DROP TRIGGER refuse_eidolon_item;");
        var acquired = f.Acquire();
        Require(acquired.After.Items.Single(i => i.TemplateId == 101).Quantity == 2 &&
            acquired.State.Owned.Single().PartnerClientId == 2 && acquired.State.Owned.Single().Level == 1 &&
            acquired.State.Owned.Single().Star == 1, "Key acquisition was not atomic or lost the local baseline.");
        Reject(EidolonError.AlreadyOwned, () => f.Acquire());
        Require(f.Store.Get(f.Account, f.B.Id, 1000).Owned.Count == 1 &&
            f.Store.Get(f.Stranger, f.C.Id, 1000).Owned.Count == 0, "Account sharing leaked across accounts.");
        Reject(EidolonError.NotOwned, () => f.Store.SetTeam(f.Account, f.A.Id, 0, 999, 1000));
        Reject(EidolonError.InvalidSlot, () => f.Store.SetTeam(f.Account, f.A.Id, 4, 2, 1000));
        f.Store.SetTeam(f.Account, f.A.Id, 0, 2, 1000);
        Reject(EidolonError.DuplicateTeamMember, () => f.Store.SetTeam(f.Account, f.A.Id, 1, 2, 1000));
        Require(f.Store.Get(f.Account, f.B.Id, 1000).Team.Count == 0, "Character teams became account shared.");
        f.Store.SetTeam(f.Account, f.B.Id, 3, 2, 1000);
        Reject(EidolonError.EmptyTeamSlot, () => f.Store.Summon(f.Account, f.A.Id, 1, session, 1000));
        Reject(EidolonError.InvalidSession, () => f.Store.Summon(f.Account, f.A.Id, 0, Guid.Empty, 1000));
        Reject(EidolonError.InvalidTime, () => f.Store.Summon(f.Account, f.A.Id, 0, session, long.MaxValue));
        f.Store.Summon(f.Account, f.A.Id, 0, session, 1000);
        Reject(EidolonError.Busy, () => f.Store.Summon(f.Account, f.B.Id, 3, otherSession, 1000));
        Require(f.Store.Summon(f.Account, f.A.Id, 0, session, 1000).Active.Count == 1, "Repeated summon created two active rows.");
        f.Store.Recall(f.Account, f.A.Id, otherSession, 1000);
        Require(f.Store.Get(f.Account, f.A.Id, 1000).Active.Count == 1, "An old session recalled a live newer session.");
        f.Store.RenewSession(f.Account, f.A.Id, session, 60000);
        Reject(EidolonError.Busy, () => f.Store.Summon(f.Account, f.B.Id, 3, otherSession, 61000));
        f.Store.Recall(f.Account, f.A.Id, session, 61000);
        f.Store.Summon(f.Account, f.B.Id, 3, otherSession, 61000);
        f.Store.SetTeam(f.Account, f.B.Id, 3, 0, 61000);
        Require(f.Store.Get(f.Account, f.B.Id, 61000).Active.Count == 0, "Removing an active team member retained its summon.");

        // Default production resolver is absent; no scroll is consumed before evidence exists.
        var disabled = f.NewStore(null);
        Reject(EidolonError.UnsupportedGuardianPool, () => disabled.BeginWash(f.Account, f.A.Id, 2, new(0, 1), 102, session, 1000));
        Reject(EidolonError.InvalidStar, () => f.Store.BeginWash(f.Account, f.A.Id, 2, new(0, 2), 103, session, 1000));
        f.Roller.Candidate = 0;
        Reject(EidolonError.InvalidCandidate, () => f.Wash(session));
        f.Roller.Candidate = 900;
        f.Sql("CREATE TRIGGER refuse_eidolon_item BEFORE UPDATE OF quantity ON inventory_items BEGIN SELECT RAISE(ABORT,'test-consumption-failure'); END;");
        beforeFailedConsume = f.State();
        Expect<SqliteException>(() => f.Wash(session));
        Require(f.State() == beforeFailedConsume, "Failed inventory write retained a wash candidate.");
        f.Sql("DROP TRIGGER refuse_eidolon_item;");
        var rolled = f.Wash(session);
        var pending = rolled.State.Pending.Single();
        Require(rolled.After.Items.Single(i => i.TemplateId == 102).Quantity == 4 &&
            rolled.State.Owned.Single().Guardians.Count == 0, "Candidate applied immediately or did not consume one scroll.");
        Reject(EidolonError.PendingWash, () => f.Wash(session));
        Reject(EidolonError.StaleWash, () => f.Store.FinishWash(f.Account, f.B.Id, pending.OperationId, true, session, 1000));
        Reject(EidolonError.StaleWash, () => f.Store.FinishWash(f.Account, f.A.Id, pending.OperationId, true, otherSession, 1000));
        var accepted = f.NewStore(f.Roller).FinishWash(f.Account, f.A.Id, pending.OperationId, true, session, 1000);
        Require(accepted.Owned.Single().Guardians[1] == 900 && accepted.Pending.Count == 0, "Reopened store lost the candidate or failed to apply it.");
        Reject(EidolonError.StaleWash, () => f.Store.FinishWash(f.Account, f.A.Id, pending.OperationId, true, session, 1000));
        f.Roller.Candidate = 901;
        pending = f.Wash(session).State.Pending.Single();
        var cancelled = f.Store.FinishWash(f.Account, f.A.Id, pending.OperationId, false, session, 1000);
        Require(cancelled.Owned.Single().Guardians[1] == 900 && f.Quantity(102) == 3, "Cancel changed the old guardian or refunded the scroll.");
        pending = f.Wash(session).State.Pending.Single();
        f.Store.ReleaseSession(f.Account, f.A.Id, otherSession, 1000);
        Require(f.Store.Get(f.Account, f.A.Id, 1000).Pending.Count == 1, "Stale disconnect cancelled another session's pending wash.");
        f.Store.ReleaseSession(f.Account, f.A.Id, session, 1000);
        Require(f.Store.Get(f.Account, f.A.Id, 1000).Pending.Count == 0 && f.Quantity(102) == 2 &&
            f.Store.Get(f.Account, f.A.Id, 1000).Owned.Single().Guardians[1] == 900, "Disconnect refunded a scroll or changed the guardian.");
        pending = f.Wash(session).State.Pending.Single();
        Reject(EidolonError.StaleWash, () => f.Store.FinishWash(f.Account, f.A.Id, pending.OperationId, true, session, 61000));
        f.Store.RenewSession(f.Account, f.A.Id, session, 61000);
        Require(f.Store.Get(f.Account, f.A.Id, 61000).Pending.Count == 0, "Renew revived an expired candidate.");
        var replacement = f.Wash(otherSession, 61000).State.Pending.Single();
        Require(replacement.OperationId != pending.OperationId && f.Quantity(102) == 0, "Expired wash did not permit a new session or consumed wrong quantity.");
        f.Store.ReleaseSession(f.Account, f.A.Id, session, 61000);
        Require(f.Store.Get(f.Account, f.A.Id, 61000).Pending.Count == 1, "Old session cleanup deleted the replacement.");

        using var concurrent = new Fixture();
        var grants = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => Task.Run(() =>
        {
            try { concurrent.Acquire(); return true; }
            catch (EidolonOperationException error) when (error.Error == EidolonError.AlreadyOwned) { return false; }
        })));
        Require(grants.Count(value => value) == 1 && concurrent.Quantity(101) == 2, "Concurrent duplicate grants consumed more than one key.");
        concurrent.Store.SetTeam(concurrent.Account, concurrent.A.Id, 0, 2, 0);
        concurrent.Store.SetTeam(concurrent.Account, concurrent.B.Id, 0, 2, 0);
        var winners = await Task.WhenAll(new[] { concurrent.A, concurrent.B }.Select(character => Task.Run(() =>
        {
            try { concurrent.Store.Summon(concurrent.Account, character.Id, 0, Guid.NewGuid(), 0); return true; }
            catch (EidolonOperationException error) when (error.Error == EidolonError.Busy) { return false; }
        })));
        Require(winners.Count(value => value) == 1, "Concurrent characters both acquired the same partner.");
        Require(concurrent.Store.Get(concurrent.Account, concurrent.A.Id, 60000).Active.Count == 0, "Lease expiry is not exclusive at the boundary.");
        concurrent.Characters.Initialize();
        Require(concurrent.Quantity(101) == 2 && concurrent.Store.Get(concurrent.Account, concurrent.A.Id, 0).Owned.Count == 1,
            "Repeated initialization reset the inventory or account collection.");
    }

    private sealed class Roller : IEidolonGuardianRoller
    {
        internal uint Candidate = 900;
        public uint Roll(EidolonState eidolon, byte star) => Candidate;
    }

    private sealed class Fixture : IDisposable
    {
        internal readonly string Path = System.IO.Path.GetFullPath(System.IO.Path.Combine("work", "tmp", "tests", "eidolon-" + Guid.NewGuid().ToString("N"), "business.db"));
        internal readonly CharacterStore Characters;
        internal readonly long Account;
        internal readonly long Stranger;
        internal readonly Character A, B, C;
        internal readonly InventoryStore Inventory;
        internal readonly EidolonStore Store;
        internal readonly Roller Roller = new();
        internal ushort KeyLevel;
        internal Fixture()
        {
            Characters = new(Path);
            Characters.Initialize();
            Account = Characters.GetOrCreateLocalAccount("eidolon-owner");
            Stranger = Characters.GetOrCreateLocalAccount("eidolon-stranger");
            A = Characters.Create(Account, 0, "EidolonA", 4, []);
            B = Characters.Create(Account, 1, "EidolonB", 4, []);
            C = Characters.Create(Stranger, 0, "EidolonC", 4, []);
            var progress = new CharacterProgressStore(Path);
            foreach (var character in new[] { A, B, C }) progress.GetOrCreate(character);
            Inventory = new(Path, id => id is >= 101 and <= 104 ? new(id, 10, 0, null, true, "test") : null);
            Inventory.EnsureInitial(Account, A.Id, "eidolon-test", [new(0, 8), new(1, 8, InventoryContainerKind.Equipment)],
                [new(0, 0, 101, 3), new(0, 1, 102, 5), new(0, 2, 103, 2), new(0, 3, 104, 1)]);
            Store = NewStore(Roller);
        }
        internal EidolonStore NewStore(IEidolonGuardianRoller? roller) => new(Path, Inventory,
            id => id == 2 ? new(2, "test", "test") : null,
            id => id == 101 ? new(101, 2, KeyLevel, 0) : id == 104 ? new(104, 999, 0, 0) : null,
            id => id == 102 ? new(102, 1, 0, 0) : id == 103 ? new(103, 2, 0, 0) : null, roller);
        internal EidolonItemResult Acquire(InventorySlot? slot = null) => Store.Acquire(Account, A.Id, slot ?? new(0, 0), 101, 1000);
        internal EidolonItemResult Wash(Guid session, long now = 1000) => Store.BeginWash(Account, A.Id, 2, new(0, 1), 102, session, now);
        internal int Quantity(uint id) => Inventory.Get(Account, A.Id).Items.SingleOrDefault(i => i.TemplateId == id)?.Quantity ?? 0;
        internal string State() => JsonSerializer.Serialize(new { Inventory = Inventory.Get(Account, A.Id), Eidolons = Store.Get(Account, A.Id, 0) });
        internal SqliteConnection Open()
        {
            var connection = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = Path, ForeignKeys = true }.ToString());
            connection.Open();
            return connection;
        }
        internal void Sql(string sql)
        {
            using var connection = Open();
            using var command = connection.CreateCommand();
            command.CommandText = sql;
            command.ExecuteNonQuery();
        }
        public void Dispose() => SqliteConnection.ClearAllPools();
    }
    private static void Require(bool value, string message) { if (!value) throw new InvalidOperationException(message); }
    private static void Expect<T>(Action action) where T : Exception
    {
        try { action(); } catch (T) { return; }
        throw new InvalidOperationException($"Expected {typeof(T).Name}.");
    }
}
