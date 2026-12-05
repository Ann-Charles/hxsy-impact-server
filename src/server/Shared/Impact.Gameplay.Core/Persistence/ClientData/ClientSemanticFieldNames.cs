using System.Text.RegularExpressions;
#if HXSY_SQLITE_COMPATIBILITY
using Microsoft.Data.Sqlite;
#endif

namespace Impact.Server.Persistence.ClientData;

public sealed record ConfirmedResourceFieldName(string Source, string SourceSha256, int SourceColumn, string Name);

// Existing current-client evidence only. Original ordinals and bytes remain in the
// dictionary and source_payloads; a semantic rename never changes source values.
public static class ClientSemanticFieldNames
{
    private const string TextSpellSha256 = "89dacb23d8f57643f693fe19b9a474abc005d1937bf22b3e7af33ff444bfc07d";
    public static IReadOnlyList<ConfirmedResourceFieldName> Current { get; } = Array.AsReadOnly(new[]
    {
        Level(2, "normal_experience_threshold_raw"), Level(4, "base_damage_raw"),
        Level(5, "base_critical_raw"), Level(6, "base_speed_raw"), Level(7, "base_max_hp_raw"),
        Level(8, "base_defence_raw"), Level(9, "base_dodge_raw"),
        Level(10, "attack_point_progress_raw"), Level(11, "defence_point_progress_raw"),
        Level(66, "stat_point_rating_demand_divisor_raw"),
        Level(80, "weapon_infusion_slot_expert_level_requirement_raw"),
        Level(81, "weapon_gem_slot_expert_level_requirement_raw"),
        Spell(4, "skill_action_id_raw"), Spell(29, "skill_kind_raw"), Spell(31, "skill_flags_raw"), Spell(34, "weapon_class_mask_raw"),
        Spell(38, "base_cooldown_tenths_raw"), Spell(40, "base_max_cast_distance_raw"),
        Spell(56, "attack_coefficient_percent_raw"), Spell(59, "formula_coefficient_percent_raw"),
        Spell(63, "root_effect_ids_raw"),
        Spell(65, "effect_duration_tenths_raw"), Spell(70, "main_required_level_raw"),
        Spell(71, "sub_required_level_raw"), Spell(73, "registration_ceiling_raw"),
        Spell(75, "spell_group_key_raw"),
        new ConfirmedResourceFieldName("T_Spell_cn.ini", TextSpellSha256, 2, "name")
    }.Concat(ClientSpellFieldEvidence.Names).Concat(ClientItemFieldEvidence.Names).Concat(ClientBiologyFieldEvidence.Names).Concat(ClientAiFieldEvidence.Names)
        .Concat(ClientAdventureRoadFieldEvidence.Names).Concat(ClientTreasureIndexFieldEvidence.Names)
        .Concat(ClientMissionFieldEvidence.Names).Concat(ClientQuestRelatedFieldEvidence.Names).Concat(ClientEquipmentLevelCatalog.Names)
        .Concat(ClientEquipmentSetCatalog.Names).Concat(ClientWeaponExpertFieldEvidence.Names).Concat(ClientNodeFieldEvidence.Names).Concat(ClientNewbieBenefitFieldEvidence.Names)
        .Concat(ClientEidolonGrowthFieldEvidence.Names).Concat(ClientEidolonComboFieldEvidence.Names).ToArray());
    private static ConfirmedResourceFieldName Level(int column, string name) => new("C_Level.ini", ClientLevelFieldEvidence.SourceSha256, column, name);
    private static ConfirmedResourceFieldName Spell(int column, string name) => new("C_Spell.ini", ClientSpellRootFieldEvidence.SourceSha256, column, name);

#if HXSY_SQLITE_COMPATIBILITY
    internal static void Apply(ClientResourceSource source, ClientResourceDataset dataset, string[] fields)
    {
        if (dataset.GameSha256 != ClientLevelFieldEvidence.GameSha256 || dataset.PackageIndexSha256 != ClientLevelFieldEvidence.PackageIndexSha256) return;
        foreach (var field in Current.Where(f => f.Source == source.Name && f.SourceSha256 == source.Sha256))
        {
            if (field.SourceColumn > fields.Length) throw new InvalidDataException("Semantic field exceeds source layout.");
            fields[field.SourceColumn - 1] = field.Name;
        }
    }

    // Old schema5 snapshots remain verifiable until explicitly migrated. This resolves only
    // registered name/ordinal pairs, never arbitrary alternate columns or guessed meanings.
    internal static ClientResourceLayout ResolveExisting(SqliteConnection db, ClientResourceLayout layout)
    {
        using var query = db.CreateCommand();
        query.CommandText = $"PRAGMA table_info({ClientResourceSchema.Quote(layout.Table)});";
        var columns = new HashSet<string>(StringComparer.Ordinal);
        using (var reader = query.ExecuteReader()) while (reader.Read()) columns.Add(reader.GetString(1));
        var fields = layout.Fields.ToArray();
        for (var i = 0; i < fields.Length; i++)
        {
            if (columns.Contains(fields[i])) continue;
            var previous = $"field_{i + 1:000}";
            var previousSemantic = layout.Table == "data_spell" ? Current
                .Where(f => f.SourceColumn == i + 1 && f.Name == fields[i])
                .Select(ClientSpellFieldEvidence.PreviousSemanticName).FirstOrDefault(name => name is not null) : null;
            if (previousSemantic is not null && columns.Contains(previousSemantic))
            {
                fields[i] = previousSemantic;
                continue;
            }
            if (!(Current.Any(f => f.SourceColumn == i + 1 && f.Name == fields[i])
                || ClientSceneCoreFieldEvidence.Names.Any(f => f.Table == layout.Table && f.Ordinal == i + 1 && f.Name == fields[i]))
                || !columns.Contains(previous))
                throw new InvalidDataException("Resource columns differ from the mapped layout.");
            fields[i] = previous;
        }
        return layout with { Fields = fields };
    }

    public static int Refresh(string path, string gameSha256, string packageIndexSha256)
        => Refresh(path, gameSha256, packageIndexSha256, Current);

    public static int RefreshSceneAndAi(string path, string gameSha256, string packageIndexSha256)
        => Refresh(path, gameSha256, packageIndexSha256,
            ClientAiFieldEvidence.Names.Concat(ClientBiologyFieldEvidence.Names).ToArray(),
            includeSceneCore: true);

    // Module migrations use the same identity, archived-source and atomic-DDL guards,
    // while leaving other modules' confirmed fields outside the write scope.
    public static int RefreshSources(string path, string gameSha256, string packageIndexSha256, IReadOnlyCollection<string> sources)
    {
        ArgumentNullException.ThrowIfNull(sources);
        if (sources.Count == 0 || sources.Any(source => !Current.Any(field => field.Source == source) && !ClientQuestRelatedFieldEvidence.IsAudited(source)))
            throw new InvalidDataException("Semantic rename requires registered source names.");
        return Refresh(path, gameSha256, packageIndexSha256, Current.Where(field => sources.Contains(field.Source)).ToArray(), sources);
    }

    private static int Refresh(string path, string gameSha256, string packageIndexSha256, IReadOnlyList<ConfirmedResourceFieldName> names,
        IReadOnlyCollection<string>? auditedSources = null, bool includeSceneCore = false)
    {
        if (gameSha256 != ClientLevelFieldEvidence.GameSha256 || packageIndexSha256 != ClientLevelFieldEvidence.PackageIndexSha256)
            throw new InvalidDataException("Semantic names are bound to the mapped Impact .58 sample.");
        ClientResourceImporter.EnsureOffline(path);
        using var db = ClientDataImporter.Connect(path, SqliteOpenMode.ReadWrite);
        db.DefaultTimeout = 1;
        ClientDataImporter.ValidateIdentity(db, gameSha256, packageIndexSha256);
        using var tx = db.BeginTransaction(deferred: false);
        using var query = db.CreateCommand();
        query.Transaction = tx;
        query.CommandText = "PRAGMA user_version;";
        if (Convert.ToInt32(query.ExecuteScalar()) != ClientResourceSchema.Version)
            throw new InvalidDataException("Semantic renames require normalized schema5.");
        var questSources = (auditedSources ?? names.Select(field => field.Source).Distinct().ToArray()).Where(ClientQuestRelatedFieldEvidence.IsAudited).ToArray();
        ValidateSources(db, tx, names.Concat(ClientQuestRelatedFieldEvidence.ValidationSources(questSources)).ToArray());
        foreach (var field in ClientItemFieldEvidence.Names.Concat(ClientBiologyFieldEvidence.Names).Concat(ClientAiFieldEvidence.Names)
            .Concat(ClientAdventureRoadFieldEvidence.Names).Concat(ClientTreasureIndexFieldEvidence.Names)
            .Concat(ClientEquipmentLevelCatalog.Names)
            .Concat(ClientEquipmentSetCatalog.Names).Concat(ClientWeaponExpertFieldEvidence.Names).Concat(ClientNodeFieldEvidence.Names).Concat(ClientNewbieBenefitFieldEvidence.Names)
            .Concat(ClientEidolonGrowthFieldEvidence.Names).Concat(ClientEidolonComboFieldEvidence.Names)
            .Concat(names.Where(field => field.Source == "C_Level.ini" && ClientLevelFieldEvidence.For(field.Source,
                field.SourceSha256, gameSha256, packageIndexSha256, field.SourceColumn - 1) is not null))
            .Where(field => names.Contains(field)))
        {
            query.Parameters.Clear();
            query.CommandText = "UPDATE field_dictionary SET meaning_status='confirmed',evidence=$evidence WHERE source_table=$source AND section_name='' AND source_column=$ordinal AND (meaning_status<>'confirmed' OR evidence<>$evidence);";
            query.Parameters.AddWithValue("$source", field.Source);
            query.Parameters.AddWithValue("$ordinal", field.SourceColumn);
            query.Parameters.AddWithValue("$evidence", ClientItemFieldEvidence.For(field.Source, field.SourceSha256, gameSha256, packageIndexSha256, field.SourceColumn - 1)
                ?? ClientBiologyFieldEvidence.For(field.Source, field.SourceSha256, gameSha256, packageIndexSha256, field.SourceColumn - 1)
                ?? ClientAiFieldEvidence.For(field.Source, field.SourceSha256, gameSha256, packageIndexSha256, field.SourceColumn - 1)
                ?? ClientAdventureRoadFieldEvidence.For(field.Source, field.SourceSha256, gameSha256, packageIndexSha256, field.SourceColumn - 1)
                ?? ClientWeaponExpertFieldEvidence.For(field.Source, field.SourceSha256, gameSha256, packageIndexSha256, field.SourceColumn - 1)
                ?? ClientTreasureIndexFieldEvidence.For(field.Source, field.SourceSha256, gameSha256, packageIndexSha256, field.SourceColumn - 1)
                ?? ClientEquipmentLevelCatalog.Evidence(field.Source, field.SourceSha256, gameSha256, packageIndexSha256, field.SourceColumn - 1)
                ?? ClientEquipmentSetCatalog.Evidence(field.Source, field.SourceSha256, gameSha256, packageIndexSha256, field.SourceColumn - 1)
                ?? ClientLevelFieldEvidence.For(field.Source, field.SourceSha256, gameSha256, packageIndexSha256, field.SourceColumn - 1)
                ?? ClientSpellRootFieldEvidence.For(field.Source, field.SourceSha256, gameSha256, packageIndexSha256, field.SourceColumn - 1)?.Evidence
                ?? ClientNewbieBenefitFieldEvidence.For(field.Source, field.SourceSha256, gameSha256, packageIndexSha256, field.SourceColumn - 1)
                ?? ClientEidolonGrowthFieldEvidence.For(field.Source, field.SourceSha256, gameSha256, packageIndexSha256, field.SourceColumn - 1)
                ?? ClientEidolonComboFieldEvidence.For(field.Source, field.SourceSha256, gameSha256, packageIndexSha256, field.SourceColumn - 1)
                ?? ClientNodeFieldEvidence.For(field.Source, field.SourceSha256, gameSha256, packageIndexSha256, field.SourceColumn - 1)
                ?? throw new InvalidDataException("Missing source-bound semantic evidence."));
            // RenameConfirmed below also checks presence and uniqueness when no metadata changed.
            if (query.ExecuteNonQuery() > 1) throw new InvalidDataException("Item semantic dictionary differs.");
        }
        if (names.Any(field => field.Source == "C_Spell.ini"))
            ClientSpellFieldEvidence.RefreshDictionary(db, tx, gameSha256, packageIndexSha256);
        if (names.Any(field => field.Source == "C_Mission.ini"))
            ClientMissionFieldEvidence.RefreshDictionary(db, tx, gameSha256, packageIndexSha256);
        ClientQuestRelatedFieldEvidence.RefreshDictionary(db, tx, gameSha256, packageIndexSha256, questSources);
        var changed = RenameConfirmed(db, tx, names);
        if (includeSceneCore)
        {
            changed += ClientSceneCoreFieldEvidence.Refresh(db, tx, gameSha256, packageIndexSha256);
            ClientAiRuntimeFieldEvidence.Refresh(db, tx, gameSha256, packageIndexSha256);
        }
        tx.Commit();
        return changed;
    }

    internal static void ValidateSources(SqliteConnection db, SqliteTransaction tx,
        IReadOnlyList<ConfirmedResourceFieldName> names)
    {
        using var query = db.CreateCommand();
        query.Transaction = tx;
        foreach (var group in names.GroupBy(f => f.Source))
        {
            query.Parameters.Clear();
            query.CommandText = "SELECT s.table_sha256,p.payload FROM source_tables s JOIN source_payloads p ON p.source_id=s.id WHERE s.table_name=$source;";
            query.Parameters.AddWithValue("$source", group.Key);
            using var reader = query.ExecuteReader();
            if (!reader.Read() || reader.GetString(0) != group.First().SourceSha256 ||
                ClientDatasetLoader.Hash((byte[])reader[1]) != group.First().SourceSha256 || reader.Read())
                throw new InvalidDataException($"Semantic rename source differs: {group.Key}.");
        }
    }

    // Caller supplies a transaction. All renames and dictionary updates must commit together.
    internal static int RenameConfirmed(SqliteConnection db, SqliteTransaction tx,
        IReadOnlyList<ConfirmedResourceFieldName> names)
    {
        if (tx.Connection != db) throw new ArgumentException("Semantic rename transaction differs.");
        var changed = 0;
        foreach (var field in names)
        {
            if (!Regex.IsMatch(field.Name, "^[a-z][a-z0-9_]*$") || field.Name.StartsWith("field_", StringComparison.Ordinal))
                throw new InvalidDataException("A confirmed field needs a semantic SQL name.");
            using var command = db.CreateCommand();
            command.Transaction = tx;
            command.CommandText = "SELECT sql_table,sql_column,meaning_status,evidence FROM field_dictionary WHERE source_table=$source AND section_name='' AND source_column=$ordinal;";
            command.Parameters.AddWithValue("$source", field.Source);
            command.Parameters.AddWithValue("$ordinal", field.SourceColumn);
            string table, previous;
            using (var reader = command.ExecuteReader())
            {
                if (!reader.Read() || reader.GetString(2) != "confirmed" || string.IsNullOrWhiteSpace(reader.GetString(3)))
                    throw new InvalidDataException($"Semantic name lacks confirmed evidence: {field.Source}/{field.SourceColumn}.");
                table = reader.GetString(0); previous = reader.GetString(1);
                if (reader.Read()) throw new InvalidDataException("Ambiguous semantic mapping.");
            }
            if (previous == field.Name) continue;
            if (previous != $"field_{field.SourceColumn:000}"
                && previous != ClientSpellFieldEvidence.PreviousSemanticName(field))
                throw new InvalidDataException("Conflicting semantic name.");
            command.CommandText = $"ALTER TABLE {ClientResourceSchema.Quote(table)} RENAME COLUMN {ClientResourceSchema.Quote(previous)} TO {ClientResourceSchema.Quote(field.Name)};";
            command.ExecuteNonQuery();
            command.CommandText = "UPDATE field_dictionary SET sql_column=$name WHERE source_table=$source AND section_name='' AND source_column=$ordinal AND sql_column=$previous;";
            command.Parameters.AddWithValue("$name", field.Name);
            command.Parameters.AddWithValue("$previous", previous);
            if (command.ExecuteNonQuery() != 1) throw new InvalidDataException("Semantic dictionary update lost its row.");
            changed++;
        }
        return changed;
    }
#endif
}
