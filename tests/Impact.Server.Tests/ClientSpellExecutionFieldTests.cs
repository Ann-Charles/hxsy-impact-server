using Impact.Server.Persistence.ClientData;
using Microsoft.Data.Sqlite;

internal static class ClientSpellExecutionFieldTests
{
    private const string Game = "21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2";
    private const string Index = "0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388";
    private static readonly int[] Columns = [2, 3, 4, 7, 9, 10, 11, 12, 13, 14, 15, 16, 17, 18, 20, 21, 22, 23, 25, 26, 27, 28, 29, 30, 31, 32, 33, 34, 35, 36, 37, 38, 39, 40, 41, 43, 44, 45, 46,
        54, 55, 56, 59, 63, 65, 69, 70, 71, 73, 75, 77, 78, 79, 80, 81, 82, 83, 85, 86, 87];

    internal static Task Run()
    {
        using var temporary = new SqliteTestDirectory("spell-execution-field-tests");
        var path = Path.Combine(temporary.Path, "reference.db");
        using var db = new SqliteConnection($"Data Source={path};Pooling=False");
        db.Open();
        using var sql = db.CreateCommand();
        sql.CommandText = "ATTACH DATABASE $path AS reference;";
        sql.Parameters.AddWithValue("$path", Path.GetFullPath("work/runtime/sqlite/impact_client_18_0_1_58.db"));
        sql.ExecuteNonQuery(); sql.Parameters.Clear();
        sql.CommandText = """
            CREATE TABLE dataset AS SELECT * FROM reference.dataset;
            CREATE TABLE source_tables AS SELECT * FROM reference.source_tables WHERE table_name IN ('C_Spell.ini','C_SpellFormula.ini');
            CREATE TABLE source_payloads AS SELECT * FROM reference.source_payloads WHERE source_id IN (SELECT id FROM source_tables);
            CREATE TABLE source_layouts AS SELECT * FROM reference.source_layouts WHERE source_id IN (SELECT id FROM source_tables);
            CREATE TABLE field_dictionary AS SELECT * FROM reference.field_dictionary WHERE source_id IN (SELECT id FROM source_tables);
            CREATE TABLE data_spell AS SELECT * FROM reference.data_spell WHERE client_id IN (51501,51502,52336);
            CREATE TABLE data_spell_formula AS SELECT * FROM reference.data_spell_formula;
            PRAGMA user_version=5;
            PRAGMA application_id=1213748036;
            DETACH DATABASE reference;
            """;
        sql.ExecuteNonQuery();
        var names = ClientSemanticFieldNames.Current.Where(f => f.Source == "C_Spell.ini" && Columns.Contains(f.SourceColumn)).ToArray();
        Require(names.Length == Columns.Length, "Complete confirmed spell mappings were not registered.");
        foreach (var field in names)
        {
            sql.CommandText = $"SELECT sql_column FROM field_dictionary WHERE source_table='C_Spell.ini' AND source_column={field.SourceColumn};";
            var existing = (string)sql.ExecuteScalar()!;
            if (existing != $"field_{field.SourceColumn:000}")
            {
                sql.CommandText = $"ALTER TABLE data_spell RENAME COLUMN {existing} TO field_{field.SourceColumn:000};";
                sql.ExecuteNonQuery();
            }
            sql.CommandText = $"UPDATE field_dictionary SET sql_column='field_{field.SourceColumn:000}',meaning_status='unverified',evidence='fixture old state' WHERE source_table='C_Spell.ini' AND source_column={field.SourceColumn};";
            sql.ExecuteNonQuery();
        }
        var resources = new ClientResourceCatalog(path, Game, Index);
        var before = resources.GetAll("C_Spell.ini").Select(r => (r.Id, r.ClientKey, r.SourceRow, Fields: string.Join('|', r.Fields))).ToArray();
        var spellsBefore = new ClientTargetedSkillCatalog(resources);
        var damageBefore = spellsBefore.Get(52336, 1)!;
        var variablesBefore = new ClientSpellVariableCatalog(resources).GetByClientId(51501)!;
        Require(ClientSemanticFieldNames.RefreshSources(path, Game, Index, ["C_Spell.ini"]) == Columns.Length,
            "Scoped migration did not rename the complete confirmed field set.");
        foreach (var field in names)
        {
            sql.CommandText = $"SELECT count(*) FROM field_dictionary WHERE source_table='C_Spell.ini' AND source_column={field.SourceColumn} AND sql_column='{field.Name}' AND meaning_status='confirmed' AND length(evidence)>0;";
            Require((long)sql.ExecuteScalar()! == 1, "Dictionary did not publish semantic evidence.");
            sql.CommandText = $"SELECT count(*) FROM pragma_table_info('data_spell') WHERE name='{field.Name}';";
            Require((long)sql.ExecuteScalar()! == 1, "Physical column was only aliased rather than renamed.");
        }
        var after = resources.GetAll("C_Spell.ini").Select(r => (r.Id, r.ClientKey, r.SourceRow, Fields: string.Join('|', r.Fields))).ToArray();
        Require(before.SequenceEqual(after), "Migration changed original resource order, IDs or values.");
        var damageAfter = new ClientTargetedSkillCatalog(resources).Get(52336, 1)!;
        var variablesAfter = new ClientSpellVariableCatalog(resources).GetByClientId(51501)!;
        Require(variablesAfter.DefinitionSelectorRaw == variablesBefore.DefinitionSelectorRaw
            && variablesAfter.TargetModeRaw == variablesBefore.TargetModeRaw
            && variablesAfter.SourceSha256 == variablesBefore.SourceSha256
            && variablesAfter.Variables.Count == variablesBefore.Variables.Count
            && variablesBefore.Variables.All(pair => variablesAfter.Variables.TryGetValue(pair.Key, out var values)
                && values.SequenceEqual(pair.Value)), "Special selector/parameter projection changed across semantic DDL.");
        Require(damageAfter.EffectIds.SequenceEqual([120685u])
            && damageAfter.AnimationSelector == damageBefore.AnimationSelector
            && damageAfter.Damage == damageBefore.Damage
            && damageAfter.NativePresentationFields == damageBefore.NativePresentationFields
            && damageAfter.ClientCastIntervalTenthsRaw == damageBefore.ClientCastIntervalTenthsRaw
            && damageAfter.CombatEffectCategory == damageBefore.CombatEffectCategory
            && damageAfter.ClientDependencySkillId == damageBefore.ClientDependencySkillId
            && damageAfter.SkillTextMacro12Raw == damageBefore.SkillTextMacro12Raw
            && damageAfter.CooldownTenths == damageBefore.CooldownTenths
            && damageAfter.MaximumRange == damageBefore.MaximumRange
            && damageAfter.TargetMode == damageBefore.TargetMode
            && damageAfter.AreaShapeExtent == damageBefore.AreaShapeExtent
            && damageAfter.AreaShapeMode == damageBefore.AreaShapeMode, "Typed combat inputs changed across DDL.");
        sql.CommandText = "SELECT count(*) FROM field_dictionary WHERE source_table='C_Spell.ini' AND source_column IN (42,47,48,49,50,51,52,53,57,58,60,61,62,64,72,76,84) AND meaning_status='unverified' AND sql_column GLOB 'field_*' AND length(evidence)>80;";
        Require((long)sql.ExecuteScalar()! == 17, "Layout-only and V15 candidate fields lost their unverified status or gap evidence.");
        sql.CommandText = "SELECT count(*) FROM field_dictionary WHERE source_table='C_Spell.ini' AND meaning_status='confirmed';";
        Require((long)sql.ExecuteScalar()! == Columns.Length, "Confirmed status and semantic field registration diverged.");
        db.Close(); SqliteConnection.ClearAllPools();
        var migrated = File.ReadAllBytes(path);
        Require(ClientSemanticFieldNames.RefreshSources(path, Game, Index, ["C_Spell.ini"]) == 0
            && migrated.SequenceEqual(File.ReadAllBytes(path)), "Repeated migration rewrote the database.");
        db.Open();

        // An earlier confirmed name is accepted only for this exact source and
        // ordinal. Both its physical DDL and dictionary advance together.
        sql.CommandText = """
            ALTER TABLE data_spell RENAME COLUMN client_dependency_skill_id_raw TO client_auto_use_replaced_skill_id_raw;
            UPDATE field_dictionary SET sql_column='client_auto_use_replaced_skill_id_raw'
            WHERE source_table='C_Spell.ini' AND source_column=69;
            """;
        sql.ExecuteNonQuery();
        Require(ClientSemanticFieldNames.RefreshSources(path, Game, Index, ["C_Spell.ini"]) == 1,
            "Expanded client dependency evidence did not migrate the prior semantic name.");
        sql.CommandText = "SELECT sql_column FROM field_dictionary WHERE source_table='C_Spell.ini' AND source_column=69;";
        Require((string)sql.ExecuteScalar()! == "client_dependency_skill_id_raw",
            "Dependency rename did not publish the new semantic name.");

        // Fresh imports use the same source-bound semantic layout.
        var table = new ClientResourceTable("data_spell", "", "V.16", 87, []);
        var source = new ClientResourceSource("C_Spell.ini", "data", "db/C_Spell.ini", "4de60e7808a82c91",
            names[0].SourceSha256, "utf-8-sig", null, [], [table]);
        var layout = ClientResourceSchema.Layouts(new("field-layout-fixture", Game, Index, "{}", [source], []))["data_spell"];
        Require(names.All(f => layout.Fields[f.SourceColumn - 1] == f.Name), "Fresh imports retained anonymous execution columns.");
        var allEvidence = Enumerable.Range(0, 87).Select(ordinal => ClientSpellFieldEvidence.For(source.Name,
            source.Sha256, Game, Index, ordinal)!.Value).ToArray();
        Require(allEvidence.Count(f => f.Status == "confirmed") == Columns.Length
            && allEvidence.Count(f => f.Status == "unverified") == 87 - Columns.Length - 1 && allEvidence[0].Status == "source_key",
            "Fresh import evidence does not cover the complete confirmed/unverified partition.");
        Require(allEvidence[86].Evidence.Contains("not hit count", StringComparison.Ordinal)
            && allEvidence[40].Evidence.Contains("not universal radius", StringComparison.Ordinal)
            && allEvidence[54].Evidence.Contains("code7", StringComparison.Ordinal),
            "Important limits of current consumer evidence were lost.");
        Require(allEvidence[34].Evidence.Contains("must intersect actorData+60", StringComparison.Ordinal)
            && allEvidence[35].Evidence.Contains("not consumption quantity", StringComparison.Ordinal)
            && allEvidence[45].Evidence.Contains("index/(repeatCount-1)*window", StringComparison.Ordinal),
            "Form eligibility, required item presence or repeat visual timing lost its native consumer boundary.");
        Require(allEvidence[11].Evidence.Contains("not cast gate or damage time", StringComparison.Ordinal)
            && allEvidence[20].Evidence.Contains("not proven a critical-hit visual", StringComparison.Ordinal)
            && allEvidence[24].Evidence.Contains("independent of original24", StringComparison.Ordinal),
            "Visual delay, secondary hit channel or color timing was promoted to an unrelated gameplay field.");
        Require(allEvidence[12].Evidence.Contains("source model+428", StringComparison.Ordinal)
            && allEvidence[17].Evidence.Contains("incoming action override is0", StringComparison.Ordinal)
            && allEvidence[17].Evidence.Contains("not direct playback", StringComparison.Ordinal)
            && allEvidence[25].Evidence.Contains("preparation action+32", StringComparison.Ordinal)
            && allEvidence[25].Evidence.Contains("not original24 enable flag", StringComparison.Ordinal),
            "Source visual, receiving action override or cutscene phase lost its qualified consumer boundary.");
        Require(allEvidence[9].Evidence.Contains("raw*0.1", StringComparison.Ordinal)
            && allEvidence[9].Evidence.Contains("zero uses parameter99", StringComparison.Ordinal)
            && allEvidence[9].Evidence.Contains("not skill cooldown", StringComparison.Ordinal),
            "Client cast-interval input was conflated with skill cooldown or its native zero fallback was lost.");
        Require(allEvidence[1].Evidence.Contains("second-item selection remains unqualified", StringComparison.Ordinal)
            && allEvidence[29].Evidence.Contains("not V15 generator", StringComparison.Ordinal)
            && allEvidence[68].Evidence.Contains("not confirmed server learning/cast prerequisite", StringComparison.Ordinal),
            "Icon variants, combat categories or client auto-use replacement were promoted beyond current evidence.");
        Require(allEvidence[53].Evidence.Contains("case12", StringComparison.Ordinal)
            && allEvidence[53].Evidence.Contains("not a proven boss cast-notice", StringComparison.Ordinal),
            "Text macro reference expansion was conflated with an active cast-warning publication channel.");
        Require(allEvidence[78].Evidence.Contains("ReviveMenuUI event1059", StringComparison.Ordinal)
            && allEvidence[78].Evidence.Contains("not a confirmed pre-cast warning or boss-only field", StringComparison.Ordinal),
            "Death advice field was conflated with pre-cast warnings or a boss-only restriction.");
        Require(allEvidence[79].Evidence.Contains("not always first", StringComparison.Ordinal)
            && allEvidence[82].Evidence.Contains("string getter1411EF780", StringComparison.Ordinal)
            && allEvidence[46].Evidence.Contains("pi/360", StringComparison.Ordinal)
            && allEvidence[61].Status == "unverified"
            && allEvidence[61].Evidence.Contains("V15 does not confirm Impact semantic", StringComparison.Ordinal),
            "Special parameters, shape-dependent angles or V15 critical candidates lost their evidence boundaries.");
        Require(ClientSpellFieldEvidence.For(source.Name, new string('0', 64), Game, Index, 86) is null
            && ClientSpellFieldEvidence.For(source.Name, source.Sha256, new string('0', 64), Index, 86) is null,
            "Spell field audit accepted another sample's semantic evidence.");

        sql.CommandText = """
            ALTER TABLE data_spell RENAME COLUMN root_effect_ids_raw TO field_063;
            UPDATE field_dictionary SET sql_column='field_063',meaning_status='unverified',evidence='old root state' WHERE source_table='C_Spell.ini' AND source_column=63;
            """;
        sql.ExecuteNonQuery();
        Require(ClientResourceImporter.RefreshSpellRootFieldEvidence(path, Game, Index) == 3,
            "Root evidence refresh did not include the complete ID vector.");
        sql.CommandText = "SELECT count(*) FROM field_dictionary WHERE source_table='C_Spell.ini' AND source_column=63 AND sql_column='root_effect_ids_raw' AND meaning_status='confirmed';";
        Require((long)sql.ExecuteScalar()! == 1 && new ClientTargetedSkillCatalog(resources).Get(52336, 1)!.EffectIds.SequenceEqual([120685u]),
            "Root evidence refresh did not atomically restore its semantic name and typed references.");

        // A physical collision at the last field fails after the earlier action
        // rename. Both metadata publication and that successful DDL must roll back.
        sql.CommandText = """
            ALTER TABLE data_spell RENAME COLUMN skill_action_id_raw TO field_004;
            ALTER TABLE data_spell RENAME COLUMN tooltip_tier_code_raw TO field_087;
            ALTER TABLE data_spell ADD COLUMN tooltip_tier_code_raw TEXT;
            UPDATE field_dictionary SET sql_column='field_004',meaning_status='unverified',evidence='physical rollback fixture' WHERE source_table='C_Spell.ini' AND source_column=4;
            UPDATE field_dictionary SET sql_column='field_087',meaning_status='unverified',evidence='physical rollback fixture' WHERE source_table='C_Spell.ini' AND source_column=87;
            """;
        sql.ExecuteNonQuery();
        try { ClientSemanticFieldNames.RefreshSources(path, Game, Index, ["C_Spell.ini"]); throw new Exception("Late physical collision was accepted."); }
        catch (SqliteException) { }
        sql.CommandText = "SELECT count(*) FROM field_dictionary WHERE source_table='C_Spell.ini' AND source_column IN (4,87) AND sql_column GLOB 'field_*' AND meaning_status='unverified' AND evidence='physical rollback fixture';";
        Require((long)sql.ExecuteScalar()! == 2, "Failed physical DDL published partial audit metadata.");
        sql.CommandText = "SELECT count(*) FROM pragma_table_info('data_spell') WHERE name='field_004';";
        Require((long)sql.ExecuteScalar()! == 1, "Late physical collision retained the earlier action rename.");
        sql.CommandText = """
            ALTER TABLE data_spell DROP COLUMN tooltip_tier_code_raw;
            ALTER TABLE data_spell RENAME COLUMN field_087 TO tooltip_tier_code_raw;
            ALTER TABLE data_spell RENAME COLUMN field_004 TO skill_action_id_raw;
            UPDATE field_dictionary SET sql_column='tooltip_tier_code_raw',meaning_status='confirmed' WHERE source_table='C_Spell.ini' AND source_column=87;
            UPDATE field_dictionary SET sql_column='skill_action_id_raw',meaning_status='confirmed' WHERE source_table='C_Spell.ini' AND source_column=4;
            """;
        sql.ExecuteNonQuery();

        // Conflicting dictionary names are rejected before any write.
        sql.CommandText = """
            ALTER TABLE data_spell RENAME COLUMN skill_action_id_raw TO field_004;
            UPDATE field_dictionary SET sql_column='field_004',meaning_status='unverified',evidence='rollback fixture' WHERE source_table='C_Spell.ini' AND source_column=4;
            UPDATE field_dictionary SET sql_column='conflicting_effect_ids' WHERE source_table='C_Spell.ini' AND source_column=63;
            """;
        sql.ExecuteNonQuery();
        try { ClientSemanticFieldNames.RefreshSources(path, Game, Index, ["C_Spell.ini"]); throw new Exception("Late conflict was accepted."); }
        catch (InvalidDataException) { }
        sql.CommandText = "SELECT count(*) FROM field_dictionary WHERE source_table='C_Spell.ini' AND source_column=4 AND sql_column='field_004' AND meaning_status='unverified' AND evidence='rollback fixture';";
        Require((long)sql.ExecuteScalar()! == 1, "Partial dictionary/DDL escaped the failed batch.");
        sql.CommandText = "SELECT count(*) FROM pragma_table_info('data_spell') WHERE name='field_004';";
        Require((long)sql.ExecuteScalar()! == 1, "Failed batch retained its earlier physical rename.");
        sql.CommandText = "UPDATE source_tables SET table_sha256=printf('%064d',0) WHERE table_name='C_Spell.ini';";
        sql.ExecuteNonQuery();
        try { ClientSemanticFieldNames.RefreshSources(path, Game, Index, ["C_Spell.ini"]); throw new Exception("Wrong archived source was accepted."); }
        catch (InvalidDataException) { }
        db.Close(); temporary.Complete();
        return Task.CompletedTask;
    }

    private static void Require(bool ok, string reason) { if (!ok) throw new InvalidOperationException(reason); }
}
