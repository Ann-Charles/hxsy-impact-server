using Impact.Server.Domain;

namespace Impact.Server.Persistence;

internal static class EidolonQuestRewardPersistence
{
    internal static void WriteGrowth(BusinessConnection db, BusinessTransaction tx, long character,
        IReadOnlyDictionary<uint, EidolonGrowthReward> before, IReadOnlyDictionary<uint, EidolonGrowthReward> after)
    {
        foreach (var (partner, growth) in after)
        {
            if (before.GetValueOrDefault(partner) == growth) continue;
            var prior = before.GetValueOrDefault(partner);
            var expected = prior?.OwnerEpoch == growth.OwnerEpoch ? prior.Version : growth.BaseVersion;
            if (partner == 0 || growth.Level is 0 or > 100 || growth.OwnerEpoch <= 0 || growth.Version <= expected)
                throw new InvalidDataException("Invalid fixed Eidolon growth source/version.");
            using var cmd = db.CreateCommand(); cmd.Transaction = tx;
            cmd.CommandText = """
                UPDATE account_eidolons SET level=@level,experience=@xp,growth_version=@version
                WHERE account_id=(SELECT account_id FROM characters WHERE id=@character)
                    AND partner_client_id=@partner AND growth_version=@expected;
                """;
            cmd.Parameters.AddWithValue("@character", character); cmd.Parameters.AddWithValue("@partner", (long)partner);
            cmd.Parameters.AddWithValue("@level", (int)growth.Level); cmd.Parameters.AddWithValue("@xp", (long)growth.Experience);
            cmd.Parameters.AddWithValue("@version", growth.Version); cmd.Parameters.AddWithValue("@expected", expected);
            if (cmd.ExecuteNonQuery() != 1) throw new InvalidDataException("Fixed Eidolon growth changed its original account version.");
        }
    }
    internal static void Write(BusinessConnection db, BusinessTransaction tx, long character,
        IReadOnlyList<uint>? rewards, ushort? minimum)
    {
        if (rewards is null && minimum is null) return;
        if (rewards?.Any(p => p == 0) == true || rewards?.Distinct().Count() != rewards?.Count || minimum > 100)
            throw new InvalidDataException("Invalid quest Eidolon source.");
        using var cmd = db.CreateCommand(); cmd.Transaction = tx;
        cmd.CommandText = "SELECT account_id FROM characters WHERE id=@character;";
        cmd.Parameters.AddWithValue("@character", character);
        var account = Convert.ToInt64(cmd.ExecuteScalar() ?? throw new InvalidDataException("Missing quest reward owner."));
        foreach (var partner in rewards ?? [])
        {
            cmd.Parameters.Clear();
            cmd.CommandText = """
                INSERT INTO account_eidolons(account_id,partner_client_id,level,star,source_key_id)
                VALUES(@account,@partner,1,1,0) ON CONFLICT(account_id,partner_client_id) DO NOTHING;
                INSERT INTO character_eidolon_team(account_id,character_id,slot,partner_client_id)
                SELECT @account,@character,s.slot,@partner FROM
                    (SELECT 0 AS slot UNION ALL SELECT 1 UNION ALL SELECT 2 UNION ALL SELECT 3) s
                WHERE NOT EXISTS(SELECT 1 FROM character_eidolon_team t WHERE t.character_id=@character AND t.slot=s.slot)
                  AND NOT EXISTS(SELECT 1 FROM character_eidolon_team t WHERE t.character_id=@character AND t.partner_client_id=@partner)
                ORDER BY s.slot LIMIT 1 ON CONFLICT DO NOTHING;
                """;
            cmd.Parameters.AddWithValue("@account", account); cmd.Parameters.AddWithValue("@character", character);
            cmd.Parameters.AddWithValue("@partner", (long)partner); cmd.ExecuteNonQuery();
        }
        if (minimum is > 0)
        {
            cmd.Parameters.Clear();
            cmd.CommandText = "UPDATE account_eidolons SET level=@level WHERE account_id=@account AND level<@level;";
            cmd.Parameters.AddWithValue("@level", (int)minimum.Value); cmd.Parameters.AddWithValue("@account", account); cmd.ExecuteNonQuery();
        }
    }
}
