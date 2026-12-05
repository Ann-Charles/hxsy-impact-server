using Impact.Server.Domain;

namespace Impact.Server.Persistence;

internal static class CharacterCurrencySchema
{
    internal static void Create(BusinessConnection connection, BusinessTransaction transaction)
    {
        foreach (var currency in CurrentCurrencies.Definitions.Where(item => item.JsonPath is not null))
        {
            using var command = connection.CreateCommand();
            command.Transaction = transaction;
            // Read-only named projections of the existing JSON snapshots. -> preserves the exact
            // unsigned 64-bit decimal token; json_extract would round values above Int64.MaxValue.
            // No new ledger, no seed award, no rewriting existing/unknown profile fields.
            var expression = currency.BalanceSource == CurrencyBalanceSource.GuildMember
                ? $"nullif(profile_json -> '{currency.JsonPath}', 'null')"
                : $"coalesce(profile_json -> '{currency.JsonPath}', '0')";
            command.CommandText = $"""
                ALTER TABLE character_progress ADD COLUMN {currency.FieldName} TEXT
                GENERATED ALWAYS AS ({expression}) VIRTUAL;
                """;
            command.ExecuteNonQuery();
        }
    }
}
