namespace Impact.Server.Persistence.ClientData;

internal static class ClientTreasureIndexFieldEvidence
{
    internal const string SourceSha256 = "085030692b5b8324445477dc1c5d59358bb0beef7c63252aa8c2f3f062bc5bb4";
    internal const string TextSha256 = "9631fa480d378e904f67b65900262e61f44ee9d19faa63ed29b58087406e0996";
    internal static IReadOnlyList<ConfirmedResourceFieldName> Names { get; } = Array.AsReadOnly(new[]
    {
        Field(3, "subcategory_id_raw"), Field(4, "search_min_level_raw"), Field(5, "search_max_level_raw"),
        Field(6, "preview_level_raw"), Field(8, "item_template_id_raw"), Field(9, "location_text_raw"),
        Field(11, "location_map_coordinates_raw"), Field(12, "acquisition_description_raw"),
        Field(13, "capability_1_threshold_raw"), Field(14, "currency_11_cost_raw"),
        Field(15, "exchange_material_item_id_raw"), Field(17, "exchange_material_quantity_raw"),
        Field(18, "exchange_enabled_raw"), Field(19, "exchange_output_quantity_raw"),
        Field(20, "availability_context_mask_raw"), Field(21, "currency_18_cost_raw"), Field(22, "currency_102_cost_raw"),
        new ConfirmedResourceFieldName("T_TreasureIndex_cn.ini", TextSha256, 2, "location_text_raw"),
        new ConfirmedResourceFieldName("T_TreasureIndex_cn.ini", TextSha256, 3, "acquisition_description_raw")
    });

    private static ConfirmedResourceFieldName Field(int column, string name) => new("C_TreasureIndex.ini", SourceSha256, column, name);

    internal static string? For(string source, string sourceSha256, string gameSha256, string packageIndexSha256, int ordinal)
    {
        if (gameSha256 != ClientLevelFieldEvidence.GameSha256 || packageIndexSha256 != ClientLevelFieldEvidence.PackageIndexSha256
            || !Names.Any(f => f.Source == source && f.SourceSha256 == sourceSha256 && f.SourceColumn == ordinal + 1)) return null;
        var description = source == "T_TreasureIndex_cn.ini"
            ? "translation original client ID -> TreasureIndex location/description; reader1412261A0 uses translated text only when original is nonempty"
            : (ordinal + 1) switch
            {
                3 => "row+6 subcategory; list140969A50 compares selected subcategory",
                4 => "row+8 minimum search level; list140969A50 rejects when greater than search maximum",
                5 => "row+10 maximum search level; list140969A50 rejects when below search minimum",
                6 => "row+12 preview level; tooltip140960890 uses it as item level context",
                8 => "row+20 item template ID; ResourceManager virtual+776 lookup in list140969A50",
                9 => "row+24 location text; selected detail1409679A0",
                11 => "map#x#y -> row+60/+64/+68; route140964AB0 resolves map then passes coordinates to1403C63E0",
                12 => "row+72 acquisition description; selected detail1409679A0",
                13 => "row+104 u16; list140969A50 and exchange1409647C0 require value <= global capability key1; not a proven player-level prerequisite",
                14 => "row+108 u32 currency11 unit cost; DKPExchangeWnd140E531C0 reads currency11 balance; source21 positive clears this native value",
                15 => "row+116 u32 material item template; exchange140E531C0 resolves item via virtual+776 and owned count via1404B3AB0",
                17 => "row+120 u16 material quantity; exchange140E531C0 stores required count at window+424",
                18 => "reader1412261A0 at141226816: row+122 true only for source18=1; exchange140E531C0 at140E53C9F requires it before enabling exchange",
                19 => "reader1412261A0 at14122682F: row+124 u16 output quantity per exchange;140E531C0 at140E534CB stores it at window+420 and140E53CD1 divides item max stack by it",
                20 => "row+128 u32 context mask;141227060 tests context bit,141227080 detects exclusive40000000 flag; exact context enumeration unresolved",
                21 => "row+112 u32 currency18 unit cost; exchange140E531C0 reads currency18 balance; list also requires capability66",
                22 => "row+132 u32 currency102 unit cost; exchange140E531C0 reads currency102 balance",
                _ => throw new InvalidDataException("Unregistered treasure-index field.")
            };
        return "docs/history/implementation/character/adventure-encyclopedia-data-20261011.md; reader1412261A0; " + description
            + "; MCP13336; game.bin SHA256=" + gameSha256 + "; base=0x140000000; original bytes and ordinals retained";
    }
}
