#if HXSY_SQLITE_COMPATIBILITY
using Microsoft.Data.Sqlite;
#endif

namespace Impact.Server.Persistence.ClientData;

// Impact .58 only. A parsed layout without a qualified consumer remains unverified.
internal static class ClientMissionFieldEvidence
{
    internal const string SourceSha256 = "b20a33d3a5b643a2b898df8bbc043613b7198ae984be3b1803edff62277ef6ab";
    internal static IReadOnlyList<ConfirmedResourceFieldName> Names { get; } = Array.AsReadOnly(new[]
    {
        Name(2, "icon_reference_raw"), Name(4, "mission_level_raw"), Name(5, "mission_kind_raw"), Name(6, "mission_flags_raw"),
        Name(9, "journal_group_base_raw"), Name(11, "accept_item_id_raw"), Name(18, "turn_in_item_id_raw"),
        Name(10, "accept_npc_id_raw"), Name(12, "accept_condition_script_raw"),
        Name(13, "accept_dialogue_id_raw"), Name(15, "accept_command_script_raw"),
        Name(16, "finish_condition_script_raw"), Name(17, "turn_in_npc_id_raw"),
        Name(19, "ongoing_dialogue_id_raw"), Name(20, "reward_command_script_raw"),
        Name(21, "completed_dialogue_id_raw"), Name(24, "default_dialogue_id_raw"),
        Name(26, "description_base_raw"), Name(28, "journal_rank_points_raw")
    });
    private static ConfirmedResourceFieldName Name(int column, string name) => new("C_Mission.ini", SourceSha256, column, name);

    internal static (string Status, string Evidence)? For(string source, string sourceHash, string gameHash, string indexHash, int ordinal)
    {
        if (source != "C_Mission.ini" || sourceHash != SourceSha256
            || gameHash != ClientLevelFieldEvidence.GameSha256 || indexHash != ClientLevelFieldEvidence.PackageIndexSha256
            || ordinal is < 0 or >= 30) return null;
        var column = ordinal + 1;
        var consumer = column switch
        {
            1 => "original client key, not SQLite id; runtime Mission+32",
            2 => "string+8 in raw row; raw getter virtual968 ->1411DBED0;140E45DD0 returns string+8;140E8D860@140E8DE21 formats it and sets journal Icon property at140E8D860:385; current missionNN resource references",
            3 => "localized source name+48 -> runtime+40; title140E38DD0 reads runtime+40",
            4 => "BYTE+80 -> runtime WORD+120;140E8D860@140E8DAA7 subtracts it from player level and applies quest title difficulty colors; display level, not an acceptance level requirement",
            5 => "DWORD+84 -> runtime+72;140E890D0@140E89229 switches mission kind to localized in-progress labels; enum values remain raw",
            6 => "DWORD+92 -> runtime+80;141215740 indexes mask0x08 missions separately and14120BEA0 gates compound fields with mask0x08; raw mission bitmask, individual bit meanings not all qualified",
            9 => "string+104 -> runtime+88;140E8BD80@140E8CCA2/140E8CD52 creates and selects the journal group tree using this string",
            10 => "DWORD+136 -> runtime WORD+128;140E3AD20 acceptance branch resolves Biology via virtual1520; parser indexes acceptance NPC",
            11 => "DWORD+140 -> runtime+132;140E3AD20 acceptance branch resolves item via virtual776 ->1411DBB60, map+648; current shared item loader1411E7D00 uses manager+592, map+56",
            12 => "string+144;14120BEA0 splits #/: into runtime+264; diagnostic AcceptCondition",
            13 => "DWORD+176 -> runtime+136;140E3E460 selects this dialogue for window state1 when runtime+132 is nonzero; C_Dialogue references cross-checked",
            15 => "string+184;14120BEA0 splits #/:, calls141294C20 into runtime+288; diagnostic AcceptCommand",
            16 => "string+216;14120BEA0 splits #/: into runtime+544; diagnostic FinishCondition; objective macro compilation141216B60/14120B9A0",
            17 => "DWORD+248 -> runtime WORD+432;140E3AD20 turn-in branch resolves Biology via virtual1520; parser indexes turn-in NPC",
            18 => "DWORD+252 -> runtime+436;140E3AD20 turn-in branch resolves item via virtual776 ->1411DBB60; item reference, not NPC location or automatic item deduction",
            19 => "DWORD+256 -> runtime+440;140E3E460 selects this dialogue for window states2/3 when runtime+132 is nonzero",
            20 => "string+264;14120BEA0 splits #/:, calls141294C20 into runtime+616; diagnostic RewardCommand/FinishRewardCommand",
            21 => "DWORD+296 -> runtime+444;140E3E460 selects this dialogue for window state4 when runtime+132 is nonzero",
            24 => "DWORD+408 -> runtime+140;140E3E460 selects this dialogue for all window phases when runtime+132 is zero; not necessarily journal-only text",
            26 => "localized string+376; raw getter virtual968 ->1411DBED0;1406A8830@1406A8C4A/1406A8C5B reads it and1406A8CE1 sends it to mission tooltip body1406B9360 before objectives and rewards",
            28 => "WORD+414 -> runtime WORD+1032;140E85450@140E85770 loads runtime+0x408, formats %d at140E8577E and sets RankPoint;140E8D860@140E8E3C9/140E8E3D8 shows the same journal points",
            _ => null
        };
        return (column == 1 ? "source_key" : consumer is null ? "unverified" : "confirmed",
            "docs/history/implementation/quests/quest-field-semantics-20261011.md; docs/history/implementation/quests/quest-field-semantics-continued-20261011.md; docs/history/implementation/quests/quest-field-consumers-20261011.md; MCP13336; game.bin SHA256=" + gameHash
            + "; packageindex SHA256=" + indexHash + "; source SHA256=" + sourceHash
            + "; parser VA0x141215740/RVA0x1215740 -> converter VA0x14120BEA0/RVA0x120BEA0; original"
            + column + " -> " + Layouts[ordinal] + "; " + (consumer ?? "GAP: " + Gaps[ordinal]));
    }

#if HXSY_SQLITE_COMPATIBILITY
    internal static void RefreshDictionary(SqliteConnection db, SqliteTransaction tx, string gameHash, string indexHash)
    {
        using var command = db.CreateCommand();
        command.Transaction = tx;
        command.CommandText = "SELECT source_column,sql_table,sql_column FROM field_dictionary WHERE source_table='C_Mission.ini' AND section_name='' ORDER BY source_column;";
        var mappings = new List<(int Column, string Name)>();
        using (var reader = command.ExecuteReader()) while (reader.Read())
        {
            var column = reader.GetInt32(0);
            if (column != mappings.Count + 1 || reader.GetString(1) != "data_mission") throw new InvalidDataException("Mission dictionary layout differs.");
            var name = reader.GetString(2);
            var expected = column switch { 1 => "client_key", 3 => "name_base", _ => Names.SingleOrDefault(f => f.SourceColumn == column)?.Name ?? $"field_{column:000}" };
            if (name != expected && name != $"field_{column:000}") throw new InvalidDataException($"Mission column mapping differs: {column}.");
            mappings.Add((column, name));
        }
        if (mappings.Count != 30) throw new InvalidDataException("Mission audit requires all 30 columns.");
        command.CommandText = "PRAGMA table_info(data_mission);";
        var physical = new HashSet<string>(StringComparer.Ordinal);
        using (var reader = command.ExecuteReader()) while (reader.Read()) physical.Add(reader.GetString(1));
        if (mappings.Any(mapping => !physical.Contains(mapping.Name))) throw new InvalidDataException("Mission physical columns differ from dictionary.");
        command.CommandText = "UPDATE field_dictionary SET meaning_status=$status,evidence=$evidence WHERE source_table='C_Mission.ini' AND section_name='' AND source_column=$column AND sql_column=$name AND (meaning_status<>$status OR evidence<>$evidence);";
        foreach (var mapping in mappings)
        {
            var field = For("C_Mission.ini", SourceSha256, gameHash, indexHash, mapping.Column - 1)!.Value;
            command.Parameters.Clear();
            command.Parameters.AddWithValue("$status", field.Status); command.Parameters.AddWithValue("$evidence", field.Evidence);
            command.Parameters.AddWithValue("$column", mapping.Column); command.Parameters.AddWithValue("$name", mapping.Name);
            if (command.ExecuteNonQuery() > 1) throw new InvalidDataException("Ambiguous Mission evidence update.");
        }
    }

#endif

    private static readonly string[] Layouts =
    [
        "DWORD+0", "string+8", "string+48", "BYTE+80", "DWORD+84", "DWORD+92", "BYTE+96/WORD+98", "DWORD+100",
        "string+104", "DWORD+136", "DWORD+140", "string+144", "DWORD+176", "DWORD+368", "string+184", "string+216",
        "DWORD+248", "DWORD+252", "DWORD+256", "string+264", "DWORD+296", "DWORD+372", "string+304", "DWORD+408",
        "DWORD+40", "string+376", "WORD+412", "WORD+414", "DWORD+416", "string+424"
    ];
    private static readonly string[] Gaps =
    [
        "", "icon/reference selection consumer not qualified", "", "category/level consumer unverified",
        "classification enum unverified; converter branches values5/6", "bitmask contract unverified; mask0x08 gates compound fields and UI",
        "compound schedule/repeat semantics unverified", "gated compound semantics unverified", "grouping consumer unverified", "",
        "virtual776 reference target and NPC association unverified", "", "", "UI/choice consumer unverified", "", "", "",
        "virtual776 reference target and NPC association unverified", "", "", "", "UI/choice consumer unverified",
        "no direct converter consumption; selectable reward meaning unverified", "", "runtime+1024 consumer unverified; all source values empty",
        "localized string display/trace consumer unverified", "WORD consumer unverified", "runtime+1032 consumer unverified",
        "141217130 tests mask with context+8 bit index; context meaning unverified; all source values0", "reference association consumer unverified"
    ];
}
