namespace Impact.Server.Domain;

public enum CurrencyBalanceSource { PlayerMap, GuildMember, Experience }

// Keys, text IDs and maximum-parameter IDs: Impact .58 140534220 / 140533FF0.
// PlayerMap identifies the client snapshot, not account/guild ownership on the server.
public sealed record CurrentCurrencyDefinition(ushort Key, string FieldName, uint NameTextClientId,
    uint UiMaximumParameterClientId, CurrencyBalanceSource BalanceSource = CurrencyBalanceSource.PlayerMap)
{
    // Historical profile paths for schema14/15 migrations; live balances use SQLite rows.
    public string? JsonPath => BalanceSource switch
    {
        CurrencyBalanceSource.PlayerMap => $"$.ExtendedProperties.\"{Key}\"",
        CurrencyBalanceSource.GuildMember => "$.GuildMemberCurrency",
        _ => null
    };

    // Preserve the existing C5016 boundary; a named field does not enable a reward family.
    public bool SupportsImmediatePersonalAward => Key is 2 or 4 or 7 or 14;
    // Fixed item macro8006 uses the owned character coin map in the reference
    // flow. Guild/shared ledgers and XP are different producers. Keep the
    // existing quest producer boundary independent of this item capability.
    public bool SupportsFixedItemAward => BalanceSource == CurrencyBalanceSource.PlayerMap && Key != 201;
    // Quest gain_coins is a separate producer. Adventure coins are a current
    // character ledger; naming account/guild snapshots does not enable them.
    public bool SupportsQuestReward => SupportsImmediatePersonalAward || Key is 1 or 6;
}

public static class CurrentCurrencies
{
    // Names/amounts are read from the hash-matched reference catalog, never copied here.
    // 0 is the name alias of 1, not a second stored balance.
    public static IReadOnlyList<CurrentCurrencyDefinition> Definitions { get; } = Array.AsReadOnly<CurrentCurrencyDefinition>(
    [
        new(1, "currency_gold", 441, 1193),
        new(2, "currency_glory_war_coins", 442, 1044),
        new(3, "currency_loyalty_points", 443, 802),
        new(4, "currency_glory_medals", 444, 1061),
        new(5, "guild_member_currency", 445, 339, CurrencyBalanceSource.GuildMember),
        new(6, "currency_adventure_coins", 446, 88),
        new(7, "currency_guardian_emblems", 447, 727),
        new(8, "currency_archaeology", 1061, 340),
        new(9, "currency_fantasy_coins", 1700, 372),
        new(10, "currency_fantasy_fragments", 1701, 373),
        new(11, "currency_divine_points", 5786, 383),
        new(12, "currency_fishing", 2901, 502),
        new(13, "currency_cooking", 2902, 503),
        new(14, "currency_duel_coins", 5972, 473),
        new(15, "currency_loyalty_points2", 1598, 88),
        new(16, "currency_gathering", 1695, 547),
        new(17, "currency_epic_merits", 3006, 608),
        new(18, "currency_golden_divine_points", 7078, 784),
        new(19, "currency_housing", 7325, 793),
        new(20, "currency_eidolon_crystal_coins", 7428, 826),
        new(21, "currency_rainbow_coins", 1856, 846),
        new(22, "currency_divine_coins", 8102, 905),
        new(23, "currency_divine_fragments", 8103, 908),
        new(24, "currency_novice_coins", 10084, 88),
        new(25, "currency_rainbow_jade", 11253, 88),
        new(26, "currency_prismatic_coins", 12247, 905),
        new(27, "currency_prismatic_jade", 12222, 905),
        new(101, "currency_origin_fragments", 448, 823),
        new(102, "Experience", 7566, 88, CurrencyBalanceSource.Experience),
        new(201, "currency_shared_guild_snapshot", 1909, 856)
    ]);

    public static CurrentCurrencyDefinition? Get(ushort key) => Definitions.FirstOrDefault(item => item.Key == key);
}
