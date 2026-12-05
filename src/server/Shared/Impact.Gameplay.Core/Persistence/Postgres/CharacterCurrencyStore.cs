using Impact.Server.Persistence.Postgres;

namespace Impact.Server.Persistence;

public sealed partial class CharacterCurrencyStore
{
    public static async Task<ulong> ReadAsync(PostgresTransaction context, long character, ushort key)
    {
        context.RequireCharacter(character);
        using var command = context.Command("SELECT balance,balance_high FROM character_currency_balances WHERE character_id=$1 AND ledger_kind=0 AND currency_key=$2;");
        command.Parameters.AddWithValue(character);
        command.Parameters.AddWithValue((int)key);
        await using var reader = await command.ExecuteReaderAsync(context.CancellationToken);
        return await reader.ReadAsync(context.CancellationToken) ? Decode(reader.GetInt64(0), reader.GetInt64(1)) : 0;
    }

    public static async Task SetAsync(PostgresTransaction context, long character, ushort key, ulong balance)
    {
        context.RequireCharacter(character, true);
        using var command = context.Command("""
            INSERT INTO character_currency_balances(character_id,ledger_kind,currency_key,balance,balance_high)
            VALUES($1,0,$2,$3,$4) ON CONFLICT(character_id,ledger_kind,currency_key)
            DO UPDATE SET balance=excluded.balance,balance_high=excluded.balance_high;
            """, true);
        command.Parameters.AddWithValue(character);
        command.Parameters.AddWithValue((int)key);
        command.Parameters.AddWithValue((long)(uint)balance);
        command.Parameters.AddWithValue((long)(balance >> 32));
        await command.ExecuteNonQueryAsync(context.CancellationToken);
    }

    public static async Task<ulong> CreditAsync(PostgresTransaction context, long character, ushort key, ulong amount, ulong maximum)
    {
        context.RequireCharacter(character, true);
        var after = PreviewCredit(await ReadAsync(context, character, key), amount, maximum);
        await SetAsync(context, character, key, after);
        return after;
    }

    public static async Task<ulong> DebitAsync(PostgresTransaction context, long character, ushort key, ulong amount)
    {
        context.RequireCharacter(character, true);
        var after = PreviewDebit(await ReadAsync(context, character, key), amount);
        await SetAsync(context, character, key, after);
        return after;
    }
}
