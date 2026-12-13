using System.Text.Json;
using System.Text.Json.Nodes;
using Impact.Server.Domain;
using Impact.Server.Domain.Quests;

namespace Impact.Server.Persistence;

// The DTO JSON is a hydration boundary. Core facts are stored only in typed columns/rows.
internal static class CharacterProfilePersistence
{
    internal static readonly string[] CoreFields = ["ClassMask", "Level", "Experience", "CurrentHp", "MaxHp",
        "ActorFlags", "SecondaryClassMask", "SecondaryClassUnlocked", "CharacterStateFlags",
        "WeaponClassChangeReadyUtcMs", "PacketField176", "SurvivalGhostMode", "HudPanelId", "StatPoints",
        "AdventureRoadNodes", "QuestDisabledMissions", "QuestRevivePoint", "ExtendedProperties", "GuildMemberCurrency", "FashionAbilities"];

    internal static string? ReadJson(BusinessConnection db, BusinessTransaction? tx, long characterId)
    {
        using var command = db.CreateCommand(); command.Transaction = tx;
        command.CommandText = "SELECT profile_json FROM character_profile_snapshots WHERE character_id=@id;";
        command.Parameters.AddWithValue("@id", characterId);
        return command.ExecuteScalar() as string;
    }

    // Business qualification combines durable attributes with the current leased
    // character's HP. ReadJson remains an explicit raw checkpoint/migration read.
    internal static CharacterInitialProfile? Read(BusinessConnection db, BusinessTransaction? tx, long characterId)
    {
        var json = ReadJson(db, tx, characterId);
        if (json is null) return null;
        var profile = JsonSerializer.Deserialize<CharacterInitialProfile>(json)
            ?? throw new InvalidDataException("Invalid persisted character profile.");
        return ProjectCurrentHp(db, characterId, profile);
    }

    internal static CharacterInitialProfile ProjectCurrentHp(BusinessConnection db, long characterId,
        CharacterInitialProfile profile)
    {
        if (db.Target?.RuntimeHealth is not { } health) return profile;
        if (health.TryRead(characterId, out var current))
            return profile with { CurrentHp = Math.Min(current.CurrentHp, profile.MaxHp) };
        if (health.IsTracked(characterId))
            throw new InvalidDataException($"runtime-health-observation-unavailable: character={characterId}");
        return profile;
    }

    internal static void Insert(BusinessConnection db, BusinessTransaction tx, long characterId, CharacterInitialProfile profile)
        => Insert(db, tx, characterId, profile, JsonSerializer.SerializeToNode(profile)!.AsObject());

    internal static void Insert(BusinessConnection db, BusinessTransaction tx, long characterId,
        CharacterInitialProfile profile, JsonObject original)
    {
        if (db.Target?.RuntimeHealth.IsTracked(characterId) == true)
            throw new InvalidDataException("An online character cannot recreate its durable profile.");
        Validate(characterId, profile);
        RequireClass(db, tx, characterId, profile.ClassMask);
        var residual = (JsonObject)original.DeepClone();
        foreach (var key in CoreFields) residual.Remove(key);
        using var command = db.CreateCommand(); command.Transaction = tx;
        command.CommandText = """
            INSERT INTO character_progress(character_id,profile_json,level,experience_low,experience_high,
                secondary_class_mask,secondary_class_unlocked,character_state_flags,weapon_class_change_ready_utc_ms,eudemon_stage,hud_panel_id)
            VALUES(@id,@json,@level,@low,@high,@secondary,@unlocked,@state,@ready,@stage,@hud);
            INSERT INTO character_vitals(character_id,current_hp,max_hp,actor_flags,survival_ghost_mode)
            VALUES(@id,@hp,@max,@actor,@ghost);
            """;
        command.Parameters.AddWithValue("@id", characterId); command.Parameters.AddJson("@json", residual.ToJsonString());
        command.Parameters.AddWithValue("@level", (long)profile.Level);
        command.Parameters.AddWithValue("@low", (long)(uint)profile.Experience);
        command.Parameters.AddWithValue("@high", (long)(profile.Experience >> 32));
        command.Parameters.AddWithValue("@secondary", (long)profile.SecondaryClassMask);
        command.Parameters.AddWithValue("@unlocked", profile.SecondaryClassUnlocked ? 1L : 0L);
        command.Parameters.AddNullableInt64("@state", profile.CharacterStateFlags);
        command.Parameters.AddWithValue("@ready", profile.WeaponClassChangeReadyUtcMs);
        command.Parameters.AddWithValue("@stage", (long)profile.EudemonStage);
        command.Parameters.AddWithValue("@hud", (long)profile.HudPanelId);
        command.Parameters.AddWithValue("@hp", (long)profile.CurrentHp); command.Parameters.AddWithValue("@max", (long)profile.MaxHp);
        command.Parameters.AddWithValue("@actor", (long)profile.ActorFlags); command.Parameters.AddWithValue("@ghost", (long)profile.SurvivalGhostMode);
        command.ExecuteNonQuery();
        WriteStatPoints(db, tx, characterId, profile.StatPoints, insert: true);
        WriteList(db, tx, characterId, "character_adventure_road_nodes", "node_id", profile.AdventureRoadNodes);
        WriteList(db, tx, characterId, "character_quest_disabled_missions", "mission_id", profile.QuestDisabledMissions);
        WriteRevive(db, tx, characterId, profile.QuestRevivePoint);
        FashionAbilityPersistence.Write(db, tx, characterId, profile.FashionAbilities);
        EidolonQuestRewardPersistence.Write(db, tx, characterId, profile.QuestEidolonRewards, profile.QuestEidolonMinimumLevel);
    }

    internal static void Patch(BusinessConnection db, BusinessTransaction tx, long characterId,
        IReadOnlyDictionary<string, object?> values)
    {
        tx.RequireActive();
        // Validate every supplied value before writing anything, including nullable properties.
        var patch = new Dictionary<string, JsonNode?>(StringComparer.Ordinal);
        foreach (var (key, value) in values)
            patch.Add(key, value is JsonNode node ? node.DeepClone() : JsonSerializer.SerializeToNode(value));
        if (patch.TryGetValue(nameof(CharacterInitialProfile.CurrentHp), out var hp)
            && db.Target?.RuntimeHealth.CanWriteCurrentHp(characterId) == false)
        {
            _ = Read<uint>(hp, nameof(CharacterInitialProfile.CurrentHp));
            patch.Remove(nameof(CharacterInitialProfile.CurrentHp));
            if (patch.Count == 0) return;
        }
        tx.LockCharacter(characterId);
        CharacterInitialProfile? previousEidolonProfile = null;
        if (patch.ContainsKey(nameof(CharacterInitialProfile.EidolonGrowthRewards))
            || patch.ContainsKey(nameof(CharacterInitialProfile.QuestEidolonRewards)))
            previousEidolonProfile = Read(db, tx, characterId)
                ?? throw new InvalidDataException("Missing quest/growth reward owner profile.");
        var progress = new Dictionary<string, object?>(); var vitals = new Dictionary<string, object?>();
        var residual = new JsonObject(); PlayerStatPoints? points = null; FashionAbilityState? fashion = null;
        IReadOnlyList<uint>? road = null; IReadOnlyList<uint>? disabled = null; QuestRevivePoint? revive = null;
        uint? suppliedClass = null; uint? suppliedSecondary = null;
        foreach (var (key, node) in patch)
        {
            switch (key)
            {
                case "ClassMask": suppliedClass = Read<uint>(node, key); break;
                case "Level": progress.Add("level", Range(Read<ushort>(node, key), 1, ushort.MaxValue, key)); break;
                case "Experience":
                    var experience = Read<ulong>(node, key);
                    progress.Add("experience_low", (long)(uint)experience); progress.Add("experience_high", (long)(experience >> 32)); break;
                case "SecondaryClassMask": suppliedSecondary = Read<uint>(node, key); progress.Add("secondary_class_mask", (long)suppliedSecondary.Value); break;
                case "SecondaryClassUnlocked": progress.Add("secondary_class_unlocked", Read<bool>(node, key) ? 1L : 0L); break;
                case "CharacterStateFlags": progress.Add("character_state_flags", node is null ? null : (long)Read<uint>(node, key)); break;
                case "WeaponClassChangeReadyUtcMs": progress.Add("weapon_class_change_ready_utc_ms", Range(Read<long>(node, key), 0, long.MaxValue, key)); break;
                case "PacketField176":
                    var stage = unchecked((short)Read<ushort>(node, key)); progress.Add("eudemon_stage", Range(stage, -1, 4, key)); break;
                case "HudPanelId": progress.Add("hud_panel_id", (long)Read<ushort>(node, key)); break;
                case "CurrentHp": vitals.Add("current_hp", (long)Read<uint>(node, key)); break;
                case "MaxHp": vitals.Add("max_hp", (long)Read<uint>(node, key)); break;
                case "ActorFlags": vitals.Add("actor_flags", (long)Read<uint>(node, key)); break;
                case "SurvivalGhostMode": vitals.Add("survival_ghost_mode", (long)Read<ushort>(node, key)); break;
                case "StatPoints": points = Read<PlayerStatPoints>(node, key); points.Validate(); break;
                case "FashionAbilities": fashion = Read<FashionAbilityState>(node, key); fashion.Validate(); break;
                case "AdventureRoadNodes": road = Read<uint[]>(node, key); ValidateList(road, key); break;
                case "WeaponExpert":
                    var expert = Read<WeaponExpertState>(node, key); expert.Validate();
                    residual.Add(key, JsonSerializer.SerializeToNode(expert.Freeze())); break;
                case "WeaponInfusion":
                    var infusion = Read<WeaponInfusionState>(node, key); infusion.Validate();
                    residual.Add(key, JsonSerializer.SerializeToNode(infusion.Freeze())); break;
                case "UnlockedFeatures":
                    var features = Read<string[]>(node, key);
                    if (features.Distinct(StringComparer.Ordinal).Count() != features.Length
                        || features.Any(feature => !CharacterFeatures.Known(feature)))
                        throw new InvalidDataException("Character feature rewards are invalid or duplicated.");
                    residual.Add(key, JsonSerializer.SerializeToNode(features)); break;
                case "QuestEidolonRewards":
                    var partners = Read<uint[]>(node, key); ValidateList(partners, key);
                    if (partners.Length > 256 || partners.Any(p => p == 0)) throw new InvalidDataException("Invalid quest partner grants.");
                    residual.Add(key, JsonSerializer.SerializeToNode(partners)); break;
                case "QuestEidolonMinimumLevel":
                    Range(Read<ushort>(node, key), 0, 100, key); residual.Add(key, node!.DeepClone()); break;
                case "UtilityAbilities":
                    var utilities = Read<InitialPlayerAbility[]>(node, key);
                    if (utilities.Length > 512 || utilities.Any(a => a.SkillId == 0 || a.RawValue == 0)
                        || utilities.Select(a => a.SkillId).Distinct().Count() != utilities.Length)
                        throw new InvalidDataException("Invalid permanent utility skill grants.");
                    residual.Add(key, JsonSerializer.SerializeToNode(utilities)); break;
                case "EidolonGrowthRewards":
                    var growthRewards = Read<Dictionary<uint, EidolonGrowthReward>>(node, key);
                    if (growthRewards.Count > 256 || growthRewards.Any(p => p.Key == 0 || p.Value is null
                        || p.Value.Level is 0 or > 100 || p.Value.OwnerEpoch <= 0 || p.Value.BaseVersion < 0 || p.Value.Version <= p.Value.BaseVersion))
                        throw new InvalidDataException("Invalid partner growth ledger.");
                    residual.Add(key, JsonSerializer.SerializeToNode(growthRewards)); break;
                case "DivinePoints":
                    var divinePoints = Read<DivinePointProgress>(node, key); divinePoints.Validate();
                    residual.Add(key, JsonSerializer.SerializeToNode(divinePoints)); break;
                case "Mailbox":
                    var mailbox = Read<CharacterMailbox>(node, key); mailbox.RequireOwner(characterId);
                    residual.Add(key, JsonSerializer.SerializeToNode(mailbox.Freeze())); break;
                case "Achievements":
                    residual.Add(key, JsonSerializer.SerializeToNode(Read<CharacterAchievements>(node, key).Freeze())); break;
                case "Gathering":
                    var gathering = Read<GatheringProgress>(node, key);
                    if (gathering.Level == 0 || gathering.Experience > gathering.TotalExperience)
                        throw new InvalidDataException("Invalid gathering progress.");
                    residual.Add(key, JsonSerializer.SerializeToNode(gathering)); break;
                case "QuestDisabledMissions": disabled = Read<uint[]>(node, key); ValidateList(disabled, key); break;
                case "QuestRevivePoint": revive = node is null ? null : Read<QuestRevivePoint>(node, key); break;
                case "ExtendedProperties": case "GuildMemberCurrency":
                    throw new InvalidDataException($"{key} must use the character currency ledger.");
                default: residual.Add(key, node?.DeepClone()); break;
            }
        }
        if (suppliedClass is not null || suppliedSecondary is not null)
        {
            using var classes = db.CreateCommand(); classes.Transaction = tx;
            classes.CommandText = "SELECT c.class_id,p.secondary_class_mask FROM character_progress p JOIN characters c ON c.id=p.character_id WHERE p.character_id=@id;";
            classes.Parameters.AddWithValue("@id", characterId);
            using var reader = classes.ExecuteReader();
            if (!reader.Read()) throw new InvalidDataException($"Character profile {characterId} is missing.");
            var primary = checked((uint)reader.GetInt64(0));
            if (suppliedClass is not null && primary != suppliedClass.Value)
                throw new InvalidDataException($"Character {characterId} ClassMask differs from characters.class_id.");
            CharacterClassRules.ValidateSecondary(primary, suppliedSecondary ?? checked((uint)reader.GetInt64(1)));
        }
        else if (progress.Count == 0 && residual.Count == 0 && vitals.Count == 0 && points is null)
        {
            // Row updates below enforce their own affected-row checks. Collection-only and
            // empty patches still need to distinguish an absent profile from an empty set.
            using var exists = db.CreateCommand(); exists.Transaction = tx;
            exists.CommandText = "SELECT 1 FROM character_progress WHERE character_id=@id;";
            exists.Parameters.AddWithValue("@id", characterId);
            if (exists.ExecuteScalar() is null) throw new InvalidDataException($"Character profile {characterId} is missing.");
        }
        Update(db, tx, characterId, "character_progress", progress, residual);
        Update(db, tx, characterId, "character_vitals", vitals);
        if (points is not null) WriteStatPoints(db, tx, characterId, points, insert: false);
        if (fashion is not null) FashionAbilityPersistence.Write(db, tx, characterId, fashion);
        if (road is not null) WriteList(db, tx, characterId, "character_adventure_road_nodes", "node_id", road);
        if (disabled is not null) WriteList(db, tx, characterId, "character_quest_disabled_missions", "mission_id", disabled);
        if (patch.ContainsKey("QuestRevivePoint")) WriteRevive(db, tx, characterId, revive);
        EidolonQuestRewardPersistence.Write(db, tx, characterId,
            patch.TryGetValue(nameof(CharacterInitialProfile.QuestEidolonRewards), out var grants)
                ? Read<uint[]>(grants, nameof(grants)).Except(previousEidolonProfile!.QuestEidolonRewards).ToArray() : null,
            patch.TryGetValue(nameof(CharacterInitialProfile.QuestEidolonMinimumLevel), out var floor) ? Read<ushort>(floor, nameof(floor)) : null);
        if (patch.TryGetValue(nameof(CharacterInitialProfile.EidolonGrowthRewards), out var growth))
            EidolonQuestRewardPersistence.WriteGrowth(db, tx, characterId, previousEidolonProfile!.EidolonGrowthRewards, Read<Dictionary<uint, EidolonGrowthReward>>(growth, nameof(growth)));
    }

    private static T Read<T>(JsonNode? value, string field)
    {
        try { return value is null ? throw new JsonException("Missing value")
            : value.Deserialize<T>() ?? throw new JsonException("Null value"); }
        catch (JsonException error) { throw new InvalidDataException($"Invalid character profile field {field}.", error); }
    }

    private static long Range(long value, long minimum, long maximum, string field)
        => value >= minimum && value <= maximum ? value : throw new InvalidDataException($"Invalid character profile field {field}.");

    internal static void Validate(long characterId, CharacterInitialProfile profile)
    {
        try
        {
            CharacterClassRules.ValidateSecondary(profile.ClassMask, profile.SecondaryClassMask);
            Range(profile.Level, 1, ushort.MaxValue, "Level"); Range(profile.WeaponClassChangeReadyUtcMs, 0, long.MaxValue, "WeaponClassChangeReadyUtcMs");
            Range(profile.EudemonStage, -1, 4, "PacketField176");
            if (profile.StatPoints is null) throw new InvalidDataException("StatPoints is null.");
            profile.StatPoints.Validate(); ValidateList(profile.AdventureRoadNodes, "AdventureRoadNodes");
            if (profile.WeaponExpert is null) throw new InvalidDataException("WeaponExpert is null.");
            profile.WeaponExpert.Validate();
            if (profile.WeaponInfusion is null) throw new InvalidDataException("WeaponInfusion is null.");
            profile.WeaponInfusion.Validate();
            if (profile.UnlockedFeatures is null || profile.UnlockedFeatures.Distinct(StringComparer.Ordinal).Count() != profile.UnlockedFeatures.Count
                || profile.UnlockedFeatures.Any(feature => !CharacterFeatures.Known(feature)))
                throw new InvalidDataException("Character feature rewards are invalid or duplicated.");
            if (profile.DivinePoints is null) throw new InvalidDataException("DivinePoints is null.");
            profile.DivinePoints.Validate();
            if (profile.Mailbox is null) throw new InvalidDataException("Mailbox is null.");
            profile.Mailbox.RequireOwner(characterId);
            _ = (profile.Achievements ?? throw new InvalidDataException("Achievements is null.")).Freeze();
            if (profile.Gathering is null || profile.Gathering.Level == 0 || profile.Gathering.Experience > profile.Gathering.TotalExperience)
                throw new InvalidDataException("Invalid gathering progress.");
            ValidateList(profile.QuestEidolonRewards, nameof(profile.QuestEidolonRewards));
            if (profile.QuestEidolonRewards.Count > 256 || profile.QuestEidolonRewards.Any(p => p == 0)
                || profile.QuestEidolonMinimumLevel > 100 || profile.UtilityAbilities is null
                || profile.UtilityAbilities.Count > 512 || profile.UtilityAbilities.Any(a => a.SkillId == 0 || a.RawValue == 0)
                || profile.UtilityAbilities.Select(a => a.SkillId).Distinct().Count() != profile.UtilityAbilities.Count
                || profile.EidolonGrowthRewards is null || profile.EidolonGrowthRewards.Count > 256
                || profile.EidolonGrowthRewards.Any(p => p.Key == 0 || p.Value is null || p.Value.Level is 0 or > 100
                    || p.Value.OwnerEpoch <= 0 || p.Value.BaseVersion < 0 || p.Value.Version <= p.Value.BaseVersion))
                throw new InvalidDataException("Invalid quest partner, learned utility or growth reward source.");
            profile.FashionAbilities.Validate();
            ValidateList(profile.QuestDisabledMissions, "QuestDisabledMissions");
        }
        catch (InvalidDataException error) { throw new InvalidDataException($"Character {characterId} profile validation failed: {error.Message}", error); }
    }

    private static void ValidateList(IReadOnlyList<uint>? values, string field)
    {
        if (values is null || values.Distinct().Count() != values.Count)
            throw new InvalidDataException($"Invalid character profile list {field}; null or duplicate entries.");
    }

    private static void RequireClass(BusinessConnection db, BusinessTransaction tx, long id, uint classMask)
    {
        using var command = db.CreateCommand(); command.Transaction = tx;
        command.CommandText = "SELECT class_id FROM characters WHERE id=@id;"; command.Parameters.AddWithValue("@id", id);
        var value = command.ExecuteScalar();
        if (value is null || Convert.ToInt64(value) != classMask)
            throw new InvalidDataException($"Character {id} ClassMask differs from characters.class_id.");
    }

    private static void Update(BusinessConnection db, BusinessTransaction tx, long id, string table,
        IReadOnlyDictionary<string, object?> columns, JsonObject? residual = null)
    {
        if (columns.Count == 0 && (residual is null || residual.Count == 0)) return;
        using var command = db.CreateCommand(); command.Transaction = tx;
        command.Parameters.AddWithValue("@id", id);
        var assignments = new List<string>(); var index = 0;
        foreach (var (column, value) in columns)
        {
            var parameter = "@p" + index++; assignments.Add(column + "=" + parameter);
            command.Parameters.AddNullableInt64(parameter, value is null ? null : Convert.ToInt64(value));
        }
        if (residual is { Count: > 0 })
        {
            if (db.IsPostgres)
            { assignments.Add("profile_json=profile_json || @patch"); command.Parameters.AddJson("@patch", residual.ToJsonString()); }
            else
            {
                var expression = "profile_json";
                foreach (var (key, value) in residual)
                {
                    var path = "@path" + index; var json = "@json" + index++;
                    expression = $"json_set({expression},{path},json({json}))";
                    command.Parameters.AddWithValue(path, "$." + JsonSerializer.Serialize(key));
                    command.Parameters.AddWithValue(json, value?.ToJsonString() ?? "null");
                }
                assignments.Add("profile_json=" + expression);
            }
        }
        command.CommandText = $"UPDATE {table} SET {string.Join(',', assignments)} WHERE character_id=@id;";
        if (command.ExecuteNonQuery() != 1) throw new InvalidDataException($"Character {id} {table} row is missing.");
    }

    private static void WriteStatPoints(BusinessConnection db, BusinessTransaction tx, long id, PlayerStatPoints points, bool insert)
    {
        points.Validate();
        var values = new Dictionary<string, object?> { ["earned_attack"] = points.EarnedAttack, ["earned_defence"] = points.EarnedDefence,
            ["damage"] = points.Damage, ["critical"] = points.Critical, ["speed"] = points.Speed,
            ["hp"] = points.Hp, ["defence"] = points.Defence, ["dodge"] = points.Dodge };
        if (!insert) { Update(db, tx, id, "character_stat_points", values); return; }
        using var command = db.CreateCommand(); command.Transaction = tx;
        command.CommandText = $"INSERT INTO character_stat_points(character_id,{string.Join(',', values.Keys)}) VALUES(@id,{string.Join(',', values.Keys.Select(k => "@" + k))});";
        command.Parameters.AddWithValue("@id", id);
        foreach (var (key, value) in values) command.Parameters.AddWithValue("@" + key, Convert.ToInt64(value));
        command.ExecuteNonQuery();
    }

    private static void WriteList(BusinessConnection db, BusinessTransaction tx, long id, string table, string key, IReadOnlyList<uint> values)
    {
        ValidateList(values, key);
        using var command = db.CreateCommand(); command.Transaction = tx;
        command.Parameters.AddWithValue("@id", id);
        var rows = new List<string>();
        for (var ordinal = 0; ordinal < values.Count; ordinal++)
        {
            var parameter = "@value" + ordinal; command.Parameters.AddWithValue(parameter, (long)values[ordinal]);
            rows.Add($"(@id,{parameter},{ordinal})");
        }
        command.CommandText = $"DELETE FROM {table} WHERE character_id=@id;" + (rows.Count == 0 ? "" :
            $"INSERT INTO {table}(character_id,{key},ordinal) VALUES{string.Join(',', rows)};");
        command.ExecuteNonQuery();
    }

    private static void WriteRevive(BusinessConnection db, BusinessTransaction tx, long id, QuestRevivePoint? point)
    {
        using var command = db.CreateCommand(); command.Transaction = tx; command.Parameters.AddWithValue("@id", id);
        if (point is null) command.CommandText = "DELETE FROM character_quest_revive_points WHERE character_id=@id;";
        else
        {
            command.CommandText = """
                INSERT INTO character_quest_revive_points(character_id,map_client_id,node_id) VALUES(@id,@map,@node)
                ON CONFLICT(character_id) DO UPDATE SET map_client_id=excluded.map_client_id,node_id=excluded.node_id;
                """;
            command.Parameters.AddWithValue("@map", (long)point.MapClientId); command.Parameters.AddWithValue("@node", (long)point.NodeId);
        }
        command.ExecuteNonQuery();
    }
}
