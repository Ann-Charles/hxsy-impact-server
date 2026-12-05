#if HXSY_SQLITE_COMPATIBILITY
using Microsoft.Data.Sqlite;
#endif

namespace Impact.Server.Persistence.ClientData;

// Evidence for the current Impact tables, never a V15 layout or a guessed enum.
internal static class ClientQuestRelatedFieldEvidence
{
    private sealed record Source(string Hash, string Table, int Columns, string Reader);
    private static readonly IReadOnlyDictionary<string, Source> Sources = new Dictionary<string, Source>(StringComparer.Ordinal)
    {
        ["C_MissionList.ini"] = new("ba19d649972dc743e19ac2c375c27077e72e00fc58bf2a4267d6f69503fbd819", "data_mission_list", 33,
            "loader14120DA60 -> row14120D830; key+0, NPC+4, thirty DWORDs vector+8 and reverse mission-to-list index141FBFC78; original33 skipped"),
        ["C_PartnerMission.ini"] = new("bdcdcca6a9bc21b2d9082f5d5b9d0f230d9e847becaf3f83c832f995f47cfc97", "data_partner_mission", 20,
            "loader14125B000 -> row14125A8C0; original1..6 DWORD+0..20, four pairs of semicolon vectors and scalar values, original15 DWORD+64, original16..19 vector+72, original20 WORD+96"),
        ["C_EudemonBattleMission.ini"] = new("9142a37d911baf744f313b5987c9ff8bfc77a79372c6554255634e0b03d481af", "data_eudemon_battle_mission", 13,
            "loader141272780 -> row141272190; localized strings+8/+40, WORD+72, string+80, DWORDs+112..124, four item/quantity pairs in list+128"),
        ["C_SeasonPassMission.ini"] = new("9dd4a83d3df657024a4cde59792cd9f0351862ef8bd141c006c890b299772ee7", "data_season_pass_mission", 16,
            "loader141280380 -> row14127FA20; original11/12 skipped, original13 string+152; RewardCmds split #/: ->141295AA0 ->141294C20"),
        ["C_Dialogue.ini"] = new("1ccf6f35e5a06dfe7b9377696c6ff879fde8f50fdc5e46a29f4209230f02999c", "data_dialogue", 2,
            "loader14123F040 -> row14123EE50; localized original2 string+8; getter1411DA270 map+1840 returns string+8;140E3E460 passes it to dialogue typesetter140E36230"),
        ["T_Dialogue_cn.ini"] = new("674a9988a4236695e094e53437ca2527944d7bbf0c08b056d35dd359820dc3b5", "text_dialogue_cn", 2,
            "C_Dialogue localized original2 uses translation holder1411E47C0/1411E4780; paired current translation source has one text column; dialogue markup retained"),
        ["T_Mission_cn.ini"] = new("e79e8a7252b9ac8c22c6fd255f6bfa6e88fa09bfccef019022437315b2dc2a6c", "text_mission_cn", 4,
            "loader141214C60 -> translation141216510; original2 -> raw+48, original3 -> raw+104 -> runtime+88, original4 -> raw+376"),
        ["T_EudemonBattleMission_cn.ini"] = new("80593231b9bb980b5d8f85b50ba3ea27a01617ac9ab93cb2ecebaa6215b9576e", "text_eudemon_battle_mission_cn", 3,
            "paired current expedition translation; row141272190 localizes the heading name/prefix strings; individual translation-source ordinal writeback still requires a qualified native consumer")
    };

    internal static IReadOnlyCollection<string> AuditedSources { get; } = Sources.Keys.ToArray();
    internal static IReadOnlyList<ConfirmedResourceFieldName> Names { get; } = Array.AsReadOnly(BuildNames());
    private static ConfirmedResourceFieldName[] BuildNames()
    {
        var result = new List<ConfirmedResourceFieldName>();
        void Add(string source, int column, string name) => result.Add(new(source, Sources[source].Hash, column, name));
        Add("C_MissionList.ini", 2, "accept_npc_id_raw");
        for (var slot = 1; slot <= 30; slot++) Add("C_MissionList.ini", slot + 2, $"mission_{slot}_id_raw");
        Add("C_PartnerMission.ini", 5, "message_text_id_raw");
        Add("C_PartnerMission.ini", 4, "panel_label_text_id_raw");
        Add("C_PartnerMission.ini", 6, "additional_message_text_id_raw");
        for (var slot = 1; slot <= 4; slot++)
        {
            Add("C_PartnerMission.ini", 5 + slot * 2, $"required_item_{slot}_options_raw");
            Add("C_PartnerMission.ini", 6 + slot * 2, $"required_item_{slot}_quantity_raw");
            Add("C_PartnerMission.ini", 15 + slot, $"required_item_{slot}_tooltip_id_raw");
        }
        Add("C_PartnerMission.ini", 20, "configured_item_required_quantity_raw");
        Add("C_EudemonBattleMission.ini", 2, "heading_name_base_raw");
        Add("C_EudemonBattleMission.ini", 3, "heading_prefix_base_raw");
        Add("C_EudemonBattleMission.ini", 5, "portrait_reference_raw");
        Add("C_EudemonBattleMission.ini", 6, "initial_dialogue_id_raw");
        for (var slot = 1; slot <= 4; slot++) Add("C_EudemonBattleMission.ini", slot + 9, $"reward_item_{slot}_id_quantity_raw");
        Add("C_SeasonPassMission.ini", 13, "reward_command_script_raw");
        Add("C_SeasonPassMission.ini", 3, "display_order_raw");
        Add("C_SeasonPassMission.ini", 4, "objective_text_id_raw");
        Add("C_SeasonPassMission.ini", 5, "tab_category_raw");
        Add("C_SeasonPassMission.ini", 6, "objective_kind_raw");
        Add("C_SeasonPassMission.ini", 7, "icon_reference_raw");
        Add("C_SeasonPassMission.ini", 8, "objective_target_ids_raw");
        Add("C_SeasonPassMission.ini", 9, "objective_required_count_raw");
        Add("C_SeasonPassMission.ini", 14, "reward_activity_points_raw");
        Add("C_SeasonPassMission.ini", 16, "auto_teleport_destination_raw");
        Add("C_Dialogue.ini", 2, "dialogue_markup_base_raw");
        Add("T_Dialogue_cn.ini", 2, "dialogue_markup_raw");
        Add("T_Mission_cn.ini", 3, "journal_group_raw");
        Add("T_Mission_cn.ini", 4, "description_raw");
        return result.ToArray();
    }

    internal static bool IsAudited(string source) => Sources.ContainsKey(source);
    internal static IEnumerable<ConfirmedResourceFieldName> ValidationSources(IEnumerable<string> sources)
        => sources.Where(IsAudited).Distinct().Select(source => new ConfirmedResourceFieldName(source, Sources[source].Hash, 1, "client_key"));

    internal static (string Status, string Evidence)? For(string source, string hash, string game, string index, int ordinal)
    {
        if (game != ClientLevelFieldEvidence.GameSha256 || index != ClientLevelFieldEvidence.PackageIndexSha256
            || !Sources.TryGetValue(source, out var spec) || hash != spec.Hash || ordinal < 0 || ordinal >= spec.Columns) return null;
        var column = ordinal + 1;
        var consumer = source switch
        {
            "C_MissionList.ini" when column == 2 => "140CDBEB0 resolves a mission through reverse index and virtual1000, reads list+4 and resolves Biology via virtual1520; same destination role as Mission+128",
            "C_MissionList.ini" when column is >= 3 and <= 32 => "row14120D830 indexes each task ID to its list key;140CDBEB0 queries that reverse index with the mission ID; slot " + (column - 2),
            "C_PartnerMission.ini" when column == 5 => "DWORD+16;1408370D0 retrieves PartnerMission via virtual1384 ->1411DC410 and resolves this value through text virtual896 before displaying it with140DFAF00; exact mission phase not assigned",
            "C_PartnerMission.ini" when column == 4 => "DWORD+12;140DFBD10@140DFBD5B gets PartnerMission via virtual1384;140DFBD74 resolves this text via virtual896 and displays it at panel control a1[156] via140F5A980; exact phase not assigned",
            "C_PartnerMission.ini" when column == 6 => "DWORD+20;140DDE6D0@140DDE77A resolves text via virtual896, joins original5 message and displays it with140DFAF00@140DDE8D3; exact phase not assigned",
            "C_PartnerMission.ini" when column is >= 7 and <= 14 => "row14125A8C0 groups four original7..14 pairs into slot-to-item-alternatives map+24 and required-count vector+40;140DFBD10 resolves alternatives via item virtual776 and displays quantity from the matching slot;140846E70 copies these containers for inventory selection; slot " + ((column - 7) / 2 + 1),
            "C_PartnerMission.ini" when column is >= 16 and <= 19 => "row14125A8C0 places four values in vector+72;140DFBD10 reads the value by item slot, converts it to text at140DFBF49 and sets Tip property via140F5AE90; tooltip reference namespace not further assigned; slot " + (column - 15),
            "C_PartnerMission.ini" when column == 20 => "WORD+96;140DFBD10@140DFC0D8 displays this quantity for the configured item reference from parameter virtual1048;140846E70@1408472B0 uses the same count to bound inventory selection; no fixed item ID introduced",
            "C_EudemonBattleMission.ini" when column is 2 or 3 => "strings+8/+40; virtual1800 ->1411DB150;140A1EF10@140A1F0A8 renders +40 as BlueMarkNormal heading prefix,140A1F3FD appends +8 as heading name;140A1F780@140A1F7EA/140A1F7FC ->140E5CB50@140E5CB9A displays the combined heading; no NPC/map ID semantics assigned",
            "C_EudemonBattleMission.ini" when column == 5 => "string+80;140A1F780 retrieves the expedition mission via virtual1800 ->1411DB150;140E611B0 stores it at UI+480;140E61270@140E61308 appends .dds and loads chroimage at140E6138C",
            "C_EudemonBattleMission.ini" when column == 6 => "DWORD+112;140E611B0@140E611F2 initializes the dialogue vector with this reference;140E61270@140E613BF resolves its content using dialogue virtual960 before rendering",
            "C_EudemonBattleMission.ini" when column is >= 10 and <= 13 => "row141272190 splits itemId;quantity, resolves item through virtual776, accepts nonzero quantity and appends the pair to reward list+128; preserve compound raw value",
            "C_SeasonPassMission.ini" when column == 13 => "original13 string+152 is diagnostic RewardCmds; row splits #/: and submits every nonempty macro to141295AA0 ->141294C20",
            "C_SeasonPassMission.ini" when column == 3 => "WORD+70;140AE8DA0@140AE8E8C uses it as ordered row key, adding100000 for the claimed state",
            "C_SeasonPassMission.ini" when column == 4 => "DWORD+72;140AE4FF0 retrieves via virtual2144 and passes row to140AE6C80; renderer resolves this objective format through global text virtual896",
            "C_SeasonPassMission.ini" when column == 5 => "DWORD+76;140AE3F50@140AE400B routes category1/2 to UI containers through140ADC700; enum labels not assigned",
            "C_SeasonPassMission.ini" when column == 6 => "DWORD+80;140AE6C80 switches on it to choose objective formatting and target catalog; enum remains raw",
            "C_SeasonPassMission.ini" when column == 7 => "string+88;140AE6C80 copies a2+11, formats resource using140576820 and sets Image property via140F66E80; no fixed image path introduced",
            "C_SeasonPassMission.ini" when column == 8 => "semicolon vector+120;140AE6C80 copies a2+15 then resolves each target using the catalog selected by objective kind; preserve heterogeneous IDs and original compound text",
            "C_SeasonPassMission.ini" when column == 9 => "WORD+144;140AE6C80 formats runtime progress and this count into text10024 (objective current/required) and displays via140F5A980(a1[39])",
            "C_SeasonPassMission.ini" when column == 14 => "DWORD+184;140AE6C80 formats it with140F80A50, appends global text200014 (activity points reward) and displays via140F5AB90(a1[48])",
            "C_SeasonPassMission.ini" when column == 16 => "row14127FA20 splits four-part destination to DWORD+48,float+52,float+56,DWORD+60;140AE2C90@140AE318A sends the tuple through1403A55D0 after auto-teleport confirmation text9938;140AE6C80 gates teleport button with +48/+60; preserve tuple without assigning every component namespace",
            "C_Dialogue.ini" or "T_Dialogue_cn.ini" when column == 2 => "dialogue content returned by1411DA270 and consumed by140E3E460 ->140E36230; original markup and translated text retained, not an executable server event script",
            "T_Mission_cn.ini" when column == 2 => "existing confirmed localized mission name; no change of SQL name",
            "T_Mission_cn.ini" when column == 3 => "141216510@141216930/141216962 writes translated original3 to raw+104 then141216A78..141216A97 copies it to runtime+88;140E8BD80 consumes it as journal group",
            "T_Mission_cn.ini" when column == 4 => "141216510@1412169CF/141216A02 writes translated original4 to raw+376;1406A8830@1406A8C5B ->1406B9360 consumes it as mission tooltip description",
            _ => null
        };
        return (column == 1 ? "source_key" : consumer is null ? "unverified" : "confirmed",
            "docs/history/implementation/quests/quest-field-semantics-continued-20261011.md; docs/history/implementation/quests/quest-field-consumers-20261011.md; MCP13336; game.bin SHA256=" + game
            + "; packageindex SHA256=" + index + "; source SHA256=" + hash + "; original" + column
            + "; current sample VA, RVA=VA-0x140000000; " + spec.Reader + "; "
            + (consumer ?? "GAP: parsed layout or paired translation alone does not qualify this column's business meaning"));
    }

#if HXSY_SQLITE_COMPATIBILITY
    internal static void RefreshDictionary(SqliteConnection db, SqliteTransaction tx, string game, string index, IEnumerable<string> sources)
    {
        using var command = db.CreateCommand();
        command.Transaction = tx;
        foreach (var source in sources.Where(IsAudited).Distinct())
        {
            var spec = Sources[source];
            command.Parameters.Clear();
            command.CommandText = "SELECT source_column,sql_table,sql_column FROM field_dictionary WHERE source_table=$source AND section_name='' ORDER BY source_column;";
            command.Parameters.AddWithValue("$source", source);
            var mappings = new List<(int Column, string Name)>();
            using (var reader = command.ExecuteReader()) while (reader.Read())
                {
                    var column = reader.GetInt32(0); var name = reader.GetString(2);
                    var expected = column == 1 ? "client_key" : source == "T_Mission_cn.ini" && column == 2 ? "name"
                        : Names.SingleOrDefault(field => field.Source == source && field.SourceColumn == column)?.Name ?? $"field_{column:000}";
                    if (column != mappings.Count + 1 || reader.GetString(1) != spec.Table || name != expected && name != $"field_{column:000}")
                        throw new InvalidDataException($"Quest-related dictionary layout differs: {source}/{column}.");
                    mappings.Add((column, name));
                }
            if (mappings.Count != spec.Columns) throw new InvalidDataException($"Quest-related column count differs: {source}.");
            command.CommandText = $"PRAGMA table_info({ClientResourceSchema.Quote(spec.Table)});";
            var physical = new HashSet<string>(StringComparer.Ordinal);
            using (var reader = command.ExecuteReader()) while (reader.Read()) physical.Add(reader.GetString(1));
            if (mappings.Any(mapping => !physical.Contains(mapping.Name))) throw new InvalidDataException("Quest-related physical columns differ.");
            command.CommandText = "UPDATE field_dictionary SET meaning_status=$status,evidence=$evidence WHERE source_table=$source AND section_name='' AND source_column=$column AND sql_column=$name AND (meaning_status<>$status OR evidence<>$evidence);";
            foreach (var mapping in mappings)
            {
                var field = For(source, spec.Hash, game, index, mapping.Column - 1)!.Value;
                command.Parameters.Clear();
                command.Parameters.AddWithValue("$source", source); command.Parameters.AddWithValue("$column", mapping.Column);
                command.Parameters.AddWithValue("$name", mapping.Name); command.Parameters.AddWithValue("$status", field.Status);
                command.Parameters.AddWithValue("$evidence", field.Evidence);
                if (command.ExecuteNonQuery() > 1) throw new InvalidDataException("Ambiguous quest-related evidence update.");
            }
        }
    }
#endif
}
