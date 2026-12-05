using System.Text.Json;
using Impact.Server.Domain;
using Impact.Server.Persistence.ClientData;

namespace Impact.Server.Persistence;

internal static partial class EquipmentQualificationStore
{
    internal static void Validate(BusinessConnection db, BusinessTransaction tx, ItemDefinition definition,
        long characterId, ClientEquipmentScoreCatalog? catalog)
    {
        if (definition.ScoreQualificationReference == 0 && definition.RequiredTotalEidolonScore <= 0) return;
        if (catalog is null)
            throw new InventoryOperationException(InventoryError.EquipmentUnverified, $"client_id={definition.Id}: score catalog unavailable.");
        using var command = db.CreateCommand(); command.Transaction = tx;
        command.CommandText = "SELECT account_id,profile_json FROM characters JOIN character_profile_snapshots ON character_id=characters.id WHERE characters.id=@character;";
        command.Parameters.AddWithValue("@character", characterId);
        long account; CharacterInitialProfile profile;
        using (var reader = command.ExecuteReader())
        {
            if (!reader.Read()) throw new InventoryOperationException(InventoryError.RequirementNotMet);
            account = reader.GetInt64(0);
            profile = JsonSerializer.Deserialize<CharacterInitialProfile>(reader.GetString(1))
                ?? throw new InvalidDataException("Invalid equipment qualification profile.");
        }
        var scores = new List<EquipmentEidolonScore>();
        if (definition.ScoreQualificationReference > 0 || definition.RequiredTotalEidolonScore > 0)
        {
            command.CommandText = "SELECT partner_client_id,level,star FROM account_eidolons WHERE account_id=@account;";
            command.Parameters.AddWithValue("@account", account);
            using var reader = command.ExecuteReader();
            while (reader.Read())
            {
                uint partner = checked((uint)reader.GetInt64(0));
                // The existing owned-state model has no feeding operations or fed fields:
                // its records are explicitly unfed, not inferred from template combat stats.
                uint score = EidolonScore.Calculate(checked((ushort)reader.GetInt32(1)), checked((byte)reader.GetInt32(2)), EquipmentAttributeValues.Zero);
                scores.Add(new(partner, score));
            }
        }
        ValidateScores(definition, catalog, () => catalog.Calculate(profile, InventoryStore.ReadSnapshot(db, tx, characterId)), scores);
    }

    private static void Require(uint actual, int needed, uint item, string kind)
    {
        if (needed > 0 && actual < needed)
            throw new InventoryOperationException(InventoryError.RequirementNotMet, $"client_id={item}: {kind}={actual}, required={needed}.");
    }
}
