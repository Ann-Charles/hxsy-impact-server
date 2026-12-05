using System.Globalization;
using Impact.Server.Domain;
#if HXSY_SQLITE_COMPATIBILITY
using Microsoft.Data.Sqlite;
#endif

namespace Impact.Server.Persistence.ClientData;

// These business meanings are reference-verified, not current-Impact confirmed.
// Keep ordinal SQL names and unverified status; archive the exact mapping in the canonical dictionary.
internal static class ClientAiRuntimeFieldEvidence
{
    private const string Basis = "CURRENT_LAYOUT_CONFIRMED; V15_REFERENCE_VERIFIED; CURRENT_BUSINESS_UNVERIFIED; "
        + "Impact58 SHA21b311448cd9; V15 Zone SHA363784bd6787, Mission SHAb0b92656a108; "
        + "docs/history/research/impact/ai-stage-spawn-runtime-20261016.md; ";

    internal static string? For(string source, string sourceHash, string game, string index, int at)
    {
        if (!ClientSceneCoreFieldEvidence.IsCurrent(game, index) || source != "C_Ai.ini"
            || sourceHash != ClientAiFieldEvidence.SourceSha256) return null;
        if (at == 4) return OuterBasis + "original5 BYTE16; V15 readerC548F0 BYTE12 -> DoSeekEnemy A79350, nonzero gate then signed chance>=draw0..99 on2-second scan; selection/qualification remains separate";
        if (at == 8) return OuterBasis + "original9 BYTE28; V15 readerC548F0 BYTE20 -> CheckKeepDistance A727B0, signed chance>draw0..99, strict integer now>last+3 with timestamp BEFORE roll, birth949977 initializes last=Timer; virtual736 GetAttackRange93C6C0 MAX output (not model size), near=(0.5*maxRange*0.95)^2; ASM A7294E/A72956 passes0.5*maxRange to SetOppositeEnemyGoalA72640, not squared distance; GetAwayAngleA72570 consumes second draw%7; DetermineAttackModeA767A0 requires no HP phase, CombatCheckBehaviorA80230 uses hp>=any phase threshold; shared XY/base-range collision-qualified candidate, docs/history/research/impact/ai-retreat-scene-events-20261016.md";
        if (at is < 10 or >= 40) return null;
        return ((at - 10) % 10) switch
        {
            0 => Basis + "AI original11+10*i -> BYTE32+64*i; V15 A72D50 signed HP-percent threshold, phase2 then1 then0; no matching threshold means phase-1",
            1 => GroupBasis + "AI original12+10*i -> DWORD36+64*i; V15 A75DC0 StageShout reads group+4, ordinary monster once per phase/incarnation; A750F0 -> GameData QueryDialogue C24B60",
            2 => GroupBasis + "AI original13+10*i -> DWORD40+64*i; V15 A72470 StageExtraBuff reads group+8, positive C_Enchant effect not spell; self EffectToLife duration-2, skip active enchant, once per phase/incarnation",
            3 => Basis + "AI original14+10*i -> BYTE44+64*i; V15 A76180 signed chance, one roll0..99 reused descending phases, strict roll<chance",
            5 => GroupBasis + "AI original16+10*i -> DWORD80+64*i; V15 A76180 group+104 -> selected text+208; A76AA0/A76FB4 MonsterSay after cast admission, chosen fallback group not HP group",
            6 => Basis + "AI original17+10*i -> integer helper140201E08 then low WORD52+64*i (source86400 narrows20864); V15 A763A0 signed16 seconds, strict nowSeconds>last[phase]+interval; shared pending queue, clock changes after valid head selection",
            8 => GroupBasis + "AI original19+10*i -> DWORD84+64*i; V15 A763A0 group+108 MonsterSay only on timed queue refill with valid head definition; queued subsequent heads do not shout",
            _ => null
        };
    }

    private const string OuterBasis = "CURRENT_LAYOUT_CONFIRMED; V15_REFERENCE_VERIFIED; CURRENT_BUSINESS_UNVERIFIED; "
        + "Impact58 SHA21b311448cd9 parser141238660; V15 Zone SHA363784bd6787; "
        + "docs/history/research/impact/ai-scene-outer-fields-20261016.md; ";

    private const string GroupBasis = "CURRENT_LAYOUT_CONFIRMED; V15_REFERENCE_VERIFIED; CURRENT_BUSINESS_UNVERIFIED; "
        + "Impact58 SHA21b311448cd9 parser141238660 groups32+64*i; V15 Zone SHA363784bd6787 groups24+112*i; "
        + "docs/history/research/impact/ai-group-runtime-20261016.md; ";

    internal static string? ForScene(string game, string index, string table, int count, int at)
    {
        if (!ClientSceneCoreFieldEvidence.IsCurrent(game, index) || table != "scene_biology" || count < 25) return null;
        return at switch
        {
            3 => Basis + "scene reader1411FE550 DWORD12; V15 Mission628E60/68F610 max population; mode3 bounded by free points, initial bulk then one per event",
            4 => Basis + "scene reader1411FE550 DWORD16; V15 Mission68FB10/69D950 respawn seconds from actual report processing, existing deadline retained; repeat69D800 zero becomes1s",
            12 when count is 29 or 30 => Basis + "scene reader1411FE550 DWORD52; V15 Zone spawn -> per-incarnation lifetime deadline, distinct from respawn and corpse retention",
            13 when count is 29 or 30 => Basis + "scene reader1411FE550 WORD56, current140CDB630 NPC list nonzero gate only; V15 Mission6292E2/4D26CF/68FFF2 initialRunning=(value!=0)",
            _ => null
        };
    }

    internal static SceneMonsterSkillPhase ReadPhase(IReadOnlyList<string> fields, int group)
    {
        var references = ClientAiFieldEvidence.ReadSkillReferences(fields, group);
        static uint Number(string raw) => raw.Length == 0 ? 0 : uint.Parse(raw, NumberStyles.None, CultureInfo.InvariantCulture);
        static byte U8(string raw) => unchecked((byte)Number(raw));
        static ushort U16(string raw) => unchecked((ushort)Number(raw));
        var at = 10 + group * 10;
        // Current parser converts uint32 then stores low BYTE/WORD. Canonical raw86400
        // is valid source text and must narrow to20864, not fail ushort.Parse or become86400s.
        // Signed interpretation of those stored bits is the explicit V15 candidate adapter.
        return new(unchecked((sbyte)U8(fields[at])), unchecked((sbyte)U8(fields[at + 3])),
            checked((ushort)references.Primary), unchecked((short)U16(fields[at + 6])), references.Skills)
            { WhiffSkillId = references.Whiff, StageDialogueId = Number(fields[at + 1]),
                StageEffectId = Number(fields[at + 2]), BattleDialogueId = Number(fields[at + 5]),
                TimedDialogueId = Number(fields[at + 8]) };
    }

#if HXSY_SQLITE_COMPATIBILITY
    internal static void Refresh(SqliteConnection db, SqliteTransaction tx, string game, string index)
    {
        if (!ClientSceneCoreFieldEvidence.IsCurrent(game, index)) throw new InvalidDataException("ai-runtime-reference-sample-unavailable");
        ClientSemanticFieldNames.ValidateSources(db, tx, ClientAiFieldEvidence.Names);
        using var q = db.CreateCommand(); q.Transaction = tx;
        for (var at = 0; at < 40; at++)
        {
            var evidence = For("C_Ai.ini", ClientAiFieldEvidence.SourceSha256, game, index, at);
            if (evidence is null) continue;
            q.Parameters.Clear();
            q.CommandText = "UPDATE field_dictionary SET evidence=$evidence WHERE source_table='C_Ai.ini' AND section_name='' AND source_column=$ordinal AND meaning_status='unverified' AND sql_column=$column;";
            q.Parameters.AddWithValue("$evidence", evidence); q.Parameters.AddWithValue("$ordinal", at + 1);
            q.Parameters.AddWithValue("$column", $"field_{at + 1:000}");
            if (q.ExecuteNonQuery() != 1) throw new InvalidDataException("ai-runtime-reference-dictionary-conflict");
        }
        q.Parameters.Clear();
        q.CommandText = """
            SELECT s.table_name,s.table_sha256,p.payload FROM source_tables s
            LEFT JOIN source_payloads p ON p.source_id=s.id
            WHERE EXISTS(SELECT 1 FROM source_layouts l WHERE l.source_id=s.id AND l.sql_table='scene_biology' AND l.column_count>=25);
            """;
        using (var r = q.ExecuteReader()) while (r.Read())
            if (r.IsDBNull(2) || ClientDatasetLoader.Hash((byte[])r[2]) != r.GetString(1))
                throw new InvalidDataException($"spawn-reference-source-differs: {r.GetString(0)}");
        var layouts = new List<(long Source, int Count)>();
        q.CommandText = "SELECT source_id,column_count FROM source_layouts WHERE sql_table='scene_biology' AND column_count>=25;";
        using (var r = q.ExecuteReader()) while (r.Read()) layouts.Add((r.GetInt64(0), r.GetInt32(1)));
        foreach (var (source, count) in layouts)
            foreach (var at in new[] { 3, 4, 12, 13 })
            {
                var evidence = ForScene(game, index, "scene_biology", count, at);
                if (evidence is null) continue;
                q.Parameters.Clear();
                q.CommandText = "UPDATE field_dictionary SET evidence=$evidence WHERE source_id=$source AND section_name='biology' AND source_column=$ordinal AND meaning_status='unverified' AND sql_column=$column;";
                q.Parameters.AddWithValue("$evidence", evidence); q.Parameters.AddWithValue("$source", source);
                q.Parameters.AddWithValue("$ordinal", at + 1); q.Parameters.AddWithValue("$column", $"field_{at + 1:000}");
                if (q.ExecuteNonQuery() != 1) throw new InvalidDataException($"spawn-reference-dictionary-conflict: {source}/{at + 1}");
            }
    }
#endif
}
