using System.Text.Json.Nodes;
using Impact.Server.Domain;

namespace Impact.Server.Persistence;

internal static class CharacterCurrencyMigration
{
    internal static void Create(BusinessConnection db, BusinessTransaction tx)
    {
        using var command = db.CreateCommand(); command.Transaction = tx;
        command.CommandText = """
            CREATE TABLE character_currency_balances (
                character_id INTEGER NOT NULL REFERENCES characters(id) ON DELETE CASCADE,
                ledger_kind INTEGER NOT NULL CHECK(ledger_kind IN (0,1)),
                currency_key INTEGER NOT NULL CHECK(currency_key BETWEEN 0 AND 65535),
                balance INTEGER NOT NULL CHECK(balance BETWEEN 0 AND 4294967295),
                balance_high INTEGER NOT NULL DEFAULT 0 CHECK(balance_high BETWEEN 0 AND 4294967295),
                CHECK(ledger_kind=0 OR currency_key=5),
                PRIMARY KEY(character_id,ledger_kind,currency_key)
            );
            """;
        command.ExecuteNonQuery();
        command.CommandText = "SELECT character_id,profile_json FROM character_progress;";
        var profiles = new List<(long Id, JsonObject Profile)>();
        using (var reader = command.ExecuteReader())
            while (reader.Read()) profiles.Add((reader.GetInt64(0), JsonNode.Parse(reader.GetString(1))!.AsObject()));
        // Drop the former JSON-generated columns before removing their source fields.
        foreach (var mapping in CurrentCurrencies.Definitions.Where(item => item.JsonPath is not null))
        {
            command.CommandText = $"ALTER TABLE character_progress DROP COLUMN {mapping.FieldName};";
            command.ExecuteNonQuery();
        }
        foreach (var (id, profile) in profiles)
        {
            if (profile[nameof(CharacterInitialProfile.ExtendedProperties)] is { } legacy && legacy is not JsonObject)
                throw new InvalidDataException($"Invalid legacy currency map for character {id}.");
            if (profile[nameof(CharacterInitialProfile.ExtendedProperties)] is JsonObject balances)
                foreach (var (key, value) in balances)
                    CharacterCurrencyStore.Set(db, tx, id, ushort.Parse(key, System.Globalization.CultureInfo.InvariantCulture),
                        ReadAmount(value));
            if (profile[nameof(CharacterInitialProfile.GuildMemberCurrency)] is { } guild)
            {
                command.CommandText = """
                    INSERT INTO character_currency_balances VALUES(@id,1,5,@low,@high);
                    """;
                var balance = ReadAmount(guild);
                command.Parameters.AddWithValue("@id", id);
                command.Parameters.AddWithValue("@low", (long)(uint)(balance & uint.MaxValue));
                command.Parameters.AddWithValue("@high", (long)(balance >> 32));
                command.ExecuteNonQuery(); command.Parameters.Clear();
            }
            // json_remove preserves other fields and raw unsigned experience tokens.
            command.CommandText = "UPDATE character_progress SET profile_json=json_remove(profile_json,'$.ExtendedProperties','$.GuildMemberCurrency') WHERE character_id=@id;";
            command.Parameters.AddWithValue("@id", id); command.ExecuteNonQuery(); command.Parameters.Clear();
        }
        command.CommandText = "CREATE VIEW character_currency_summary AS SELECT p.character_id," +
            string.Join(',', CurrentCurrencies.Definitions.Where(item => item.JsonPath is not null).Select(item =>
                $"(SELECT CASE WHEN b.balance_high=0 THEN b.balance END FROM character_currency_balances b WHERE b.character_id=p.character_id AND b.ledger_kind={(item.BalanceSource == CurrencyBalanceSource.GuildMember ? 1 : 0)} AND b.currency_key={item.Key}) AS {item.FieldName}")) +
            " FROM character_progress p;";
        command.ExecuteNonQuery();
    }

    private static ulong ReadAmount(JsonNode? value) => value is JsonValue number && number.TryGetValue<ulong>(out var amount)
        ? amount : throw new InvalidDataException("Invalid legacy unsigned currency balance; migration was rolled back.");
}
