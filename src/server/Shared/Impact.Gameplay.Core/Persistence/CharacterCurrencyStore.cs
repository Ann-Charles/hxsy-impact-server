using System.Text.Json;
using Impact.Persistence.Contracts;
using System.Text.Json.Nodes;
using Impact.Server.Domain;

namespace Impact.Server.Persistence;

// The profile's currency fields are transport snapshots. Transaction-owned ledger rows are authoritative.
public sealed partial class CharacterCurrencyStore(BusinessDatabaseTarget databasePath)
{
    public ulong GetBalance(long accountId, long characterId, ushort key)
    {
        if (databasePath.Assets?.TryRead(accountId, characterId, out var memory) == true)
            return memory!.Profile.ExtendedProperties.GetValueOrDefault(key);
        if (databasePath.Archive is { } archive)
            return archive.Invoke<ulong>(ArchiveBusinessOperation.CurrencyRead, new { key }, accountId, characterId);
        using var db = BusinessDatabase.Open(databasePath);
        using var tx = db.BeginTransaction(deferred: true, readOnly: true);
        BusinessDatabase.RequireOwner(db, tx, accountId, characterId);
        return Read(db, tx, characterId, key);
    }

    // Explicit local-management entry; gameplay callers use the transaction methods below.
    public void SetBalance(long accountId, long characterId, ushort key, ulong balance)
    {
        if (databasePath.Archive is { } archive)
        { archive.Invoke(ArchiveBusinessOperation.CurrencySet, new { key, balance }, accountId, characterId); return; }
        using var db = BusinessDatabase.OpenForCharacter(databasePath, characterId);
        using var tx = db.BeginTransaction(deferred: false);
        BusinessDatabase.RequireOwner(db, tx, accountId, characterId);
        Set(db, tx, characterId, key, balance);
        tx.Commit();
    }

    public void SetGuildMemberSnapshot(long accountId, long characterId, ulong? balance)
    {
        if (databasePath.Archive is { } archive)
        { archive.Invoke(ArchiveBusinessOperation.GuildCurrencySnapshot, new { balance }, accountId, characterId); return; }
        using var db = BusinessDatabase.OpenForCharacter(databasePath, characterId);
        using var tx = db.BeginTransaction(deferred: false);
        BusinessDatabase.RequireOwner(db, tx, accountId, characterId);
        if (balance is { } value) Write(db, tx, characterId, 5, value, 1);
        else
        {
            using var command = Command(db, tx, characterId, "DELETE FROM character_currency_balances WHERE character_id=@character AND ledger_kind=1 AND currency_key=5;");
            command.ExecuteNonQuery();
        }
        tx.Commit();
    }

    public static ulong Read(BusinessConnection db, BusinessTransaction tx, long character, ushort key)
        => ReadNullable(db, tx, character, key, 0) ?? 0;

    public static void Set(BusinessConnection db, BusinessTransaction tx, long character, ushort key, ulong balance)
        => Write(db, tx, character, key, balance, 0);

    public static ulong Credit(BusinessConnection db, BusinessTransaction tx, long character, ushort key, ulong amount, ulong maximum)
    {
        var previous = Read(db, tx, character, key);
        var after = PreviewCredit(previous, amount, maximum);
        Set(db, tx, character, key, after);
        return after;
    }

    // Pure preflight for a whole reward list. Credit rechecks the actual ledger
    // in the caller's transaction; this preview is never a durable balance source.
    public static ulong PreviewCredit(ulong previous, ulong amount, ulong maximum)
    {
        if (previous > maximum || amount > maximum - previous) throw new InvalidDataException("Currency limit exceeded.");
        return previous + amount;
    }

    public static ulong Debit(BusinessConnection db, BusinessTransaction tx, long character, ushort key, ulong amount)
    {
        var previous = Read(db, tx, character, key);
        var after = PreviewDebit(previous, amount);
        Set(db, tx, character, key, after);
        return after;
    }

    internal static ulong PreviewDebit(ulong previous, ulong amount)
    {
        if (previous < amount) throw new InvalidDataException("Insufficient currency balance.");
        return previous - amount;
    }

    // The caller has already hydrated this ledger under its character-owned
    // write transaction. Reuse that observation instead of a second SELECT.
    internal static ulong DebitKnownBalance(BusinessConnection db, BusinessTransaction tx, long character,
        ushort key, ulong previous, ulong amount)
    {
        tx.LockCharacter(character);
        var after = PreviewDebit(previous, amount);
        Set(db, tx, character, key, after); return after;
    }

    public static CharacterInitialProfile Hydrate(BusinessConnection db, BusinessTransaction tx, long character, CharacterInitialProfile profile)
    {
        using var command = Command(db, tx, character, """
            SELECT currency_key,balance,balance_high,ledger_kind FROM character_currency_balances
            WHERE character_id=@character AND (ledger_kind=0 OR (ledger_kind=1 AND currency_key=5))
            ORDER BY ledger_kind,currency_key;
            """);
        var balances = new Dictionary<ushort, ulong>();
        ulong? guild = null;
        using (var reader = command.ExecuteReader())
            while (reader.Read())
            {
                var value = Decode(reader.GetInt64(1), reader.GetInt64(2));
                if (reader.GetInt32(3) == 0) balances.Add(checked((ushort)reader.GetInt32(0)), value);
                else guild = value;
            }
        return profile with { ExtendedProperties = balances, GuildMemberCurrency = guild };
    }

    internal static void Initialize(BusinessConnection db, BusinessTransaction tx, long character, CharacterInitialProfile profile)
    {
        foreach (var (key, balance) in profile.ExtendedProperties) Write(db, tx, character, key, balance, 0, true);
        if (profile.GuildMemberCurrency is { } guild) Write(db, tx, character, 5, guild, 1, true);
    }

    internal static string SerializeProfile(CharacterInitialProfile profile)
    {
        var node = JsonSerializer.SerializeToNode(profile)!.AsObject();
        node.Remove(nameof(CharacterInitialProfile.ExtendedProperties));
        node.Remove(nameof(CharacterInitialProfile.GuildMemberCurrency));
        return node.ToJsonString();
    }

    private static ulong? ReadNullable(BusinessConnection db, BusinessTransaction tx, long character, ushort key, int ledger)
    {
        using var command = Command(db, tx, character, """
            SELECT balance,balance_high FROM character_currency_balances
            WHERE character_id=@character AND ledger_kind=@ledger AND currency_key=@key;
            """);
        command.Parameters.AddWithValue("@ledger", ledger);
        command.Parameters.AddWithValue("@key", key);
        using var reader = command.ExecuteReader();
        return reader.Read() ? Decode(reader.GetInt64(0), reader.GetInt64(1)) : null;
    }

    private static ulong Decode(long low, long high) => checked((uint)low) | ((ulong)checked((uint)high) << 32);

    private static void Write(BusinessConnection db, BusinessTransaction tx, long character, ushort key, ulong balance, int ledger, bool onlyIfMissing = false)
    {
        using var command = Command(db, tx, character, """
            INSERT INTO character_currency_balances(character_id,ledger_kind,currency_key,balance,balance_high)
            VALUES(@character,@ledger,@key,@low,@high)
            ON CONFLICT(character_id,ledger_kind,currency_key) DO UPDATE SET balance=excluded.balance,balance_high=excluded.balance_high;
            """);
        command.Parameters.AddWithValue("@ledger", ledger);
        if (onlyIfMissing)
            command.CommandText = command.CommandText.Replace("DO UPDATE SET balance=excluded.balance,balance_high=excluded.balance_high", "DO NOTHING", StringComparison.Ordinal);
        command.Parameters.AddWithValue("@key", key);
        command.Parameters.AddWithValue("@low", (long)(uint)(balance & uint.MaxValue));
        command.Parameters.AddWithValue("@high", (long)(balance >> 32));
        command.ExecuteNonQuery();
    }

    private static BusinessCommand Command(BusinessConnection db, BusinessTransaction tx, long character, string sql)
    {
        if (tx.Connection != db) throw new ArgumentException("Currency transaction connection differs.");
        tx.LockCharacter(character);
        var command = db.CreateCommand();
        command.Transaction = tx; command.CommandText = sql;
        command.Parameters.AddWithValue("@character", character);
        return command;
    }
}
