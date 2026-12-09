using System.Text.Json;
using Impact.Persistence.Contracts;
using Impact.Server.Domain;
using Impact.Server.Domain.Quests;
using Impact.Server.Protocol;

namespace Impact.Server.Persistence.Archive;

// Archive-local semantic operations reuse the existing Stores/UOW. Factories
// are configured from this host's current immutable Catalog, never from IPC.
public static class ArchiveCharacterOperations
{
    private static Func<uint, ItemDefinition?>? itemDefinitions;
    private static Func<BusinessDatabaseTarget, NativeQuestStore>? nativeQuests;
    public static void Configure(Func<uint, ItemDefinition?> definitions,
        Func<BusinessDatabaseTarget, NativeQuestStore>? questFactory = null)
    {
        if (Interlocked.CompareExchange(ref itemDefinitions, definitions, null) is not null)
            throw new InvalidOperationException("Archive character resources were already configured.");
        nativeQuests = questFactory;
    }
    internal static InventoryStore Inventory(BusinessDatabaseTarget target)
        => new(target, itemDefinitions ?? throw new InvalidDataException("Archive current item definitions are unavailable."));
    private static NativeQuestStore Quests(BusinessDatabaseTarget target)
        => (nativeQuests ?? throw new InvalidDataException("Archive current task facts catalog is unavailable."))(target);
    private static T Read<T>(JsonElement args, string name) => ArchiveDomainJson.Decode<T>(args.GetProperty(name));
    private static Character OwnedCharacter(BusinessDatabaseTarget target, long account, long character)
        => new CharacterStore(target).List(account).SingleOrDefault(c => c.Id == character)
            ?? throw new InvalidDataException("Archive character does not belong to the requested account.");

    public static bool TryExecute(ArchiveBusinessOperation operation, BusinessDatabaseTarget target,
        JsonElement arguments, long account, long character, out object? result)
    {
        if (target.IsArchive) throw new InvalidOperationException("Archive handlers require a local authorized storage target.");
        if (ArchiveSessionInitializationOperations.TryExecute(operation, target, arguments, account, character, out result)) return true;
        result = null;
        switch (operation)
        {
            case ArchiveBusinessOperation.LocalAccount:
                result = new CharacterStore(target).GetOrCreateLocalAccount(Read<string>(arguments, "login")); break;
            case ArchiveBusinessOperation.CharacterCreate:
                result = new CharacterStore(target).Create(account, Read<int>(arguments, "slot"), Read<string>(arguments, "name"),
                    Read<int>(arguments, "classId"), Read<byte[]>(arguments, "appearance")); break;
            case ArchiveBusinessOperation.CharacterDelete:
                result = new CharacterStore(target).Delete(account, character); break;
            case ArchiveBusinessOperation.CharacterList:
                result = new CharacterStore(target).List(account); break;
            case ArchiveBusinessOperation.CharacterNameExists:
                result = new CharacterStore(target).NameExists(Read<string>(arguments, "name")); break;
            case ArchiveBusinessOperation.ProfileLoad:
                result = new CharacterProgressStore(target).GetOrCreate(OwnedCharacter(target, account, character)); break;
            case ArchiveBusinessOperation.CharacterListProgress:
                result = new CharacterProgressStore(target).ReadListProgress(OwnedCharacter(target, account, character)); break;
            case ArchiveBusinessOperation.CharacterSecondaryClass:
                result = new CharacterProgressStore(target).SetSecondaryClass(OwnedCharacter(target, account, character),
                    Read<uint>(arguments, "secondary"), Inventory(target)); break;
            case ArchiveBusinessOperation.InventoryLoad:
                result = Inventory(target).Get(account, character); break;
            case ArchiveBusinessOperation.InventoryInitialize:
                result = Inventory(target).EnsureInitial(account, character, Read<string>(arguments, "profileKey"),
                    Read<InventoryContainer[]>(arguments, "containers"), Read<InitialInventoryItem[]>(arguments, "items")); break;
            case ArchiveBusinessOperation.InventoryEnsureContainer:
                result = Inventory(target).EnsureContainer(account, character, Read<InventoryContainer>(arguments, "container")); break;
            case ArchiveBusinessOperation.InventoryRepairDurability:
                result = Inventory(target).RepairDurabilityMaxima(account, character); break;
            case ArchiveBusinessOperation.LocationLoad:
                result = new CharacterLocationStore(target).Get(account, character); break;
            case ArchiveBusinessOperation.LocationSave:
                result = new CharacterLocationStore(target).Save(account, character, Read<CharacterLocation>(arguments, "location")); break;
            case ArchiveBusinessOperation.FinalHealthCheckpoint:
                result = SaveFinalHealth(target, account, character, Read<ArchiveFinalHealthValue>(arguments, "value")); break;
            case ArchiveBusinessOperation.HotbarRead:
                result = new HotbarStore(target).Get(account, character); break;
            case ArchiveBusinessOperation.HotbarSave:
                new HotbarStore(target).Save(account, character, Read<HotbarSlotRequest>(arguments, "request")); result = true; break;
            case ArchiveBusinessOperation.CurrencyRead:
                result = new CharacterCurrencyStore(target).GetBalance(account, character, Read<ushort>(arguments, "key")); break;
            case ArchiveBusinessOperation.CurrencySet:
                new CharacterCurrencyStore(target).SetBalance(account, character, Read<ushort>(arguments, "key"), Read<ulong>(arguments, "balance")); result = true; break;
            case ArchiveBusinessOperation.GuildCurrencySnapshot:
                new CharacterCurrencyStore(target).SetGuildMemberSnapshot(account, character, Read<ulong?>(arguments, "balance")); result = true; break;
            case ArchiveBusinessOperation.QuestRead:
                result = arguments.TryGetProperty("missionId", out var mission)
                    ? new QuestStore(target).Get(account, character, mission.GetUInt32())
                    : Quests(target).GetAll(account, character); break;
            case ArchiveBusinessOperation.QuestFactsRead:
                result = Quests(target).ReadClientSnapshot(account, character); break;
            case ArchiveBusinessOperation.QuestObjectivesRead:
                result = Quests(target).ReadObjectives(account, character, Read<uint>(arguments, "missionId")); break;
            case ArchiveBusinessOperation.QuestInventoryGoalsRead:
                result = Quests(target).ReadInventoryGoals(account, character); break;
            case ArchiveBusinessOperation.QuestItemTransfersRead:
                result = Quests(target).GetItemTransfers(account, character, Read<uint>(arguments, "npcId")); break;
            case ArchiveBusinessOperation.QuestEventRead:
                result = new QuestSceneEventStore(target).Pending(account, character); break;
            case ArchiveBusinessOperation.QuestEventComplete:
                new QuestSceneEventStore(target).Complete(account, character, Read<long>(arguments, "id")); result = true; break;
            case ArchiveBusinessOperation.GroundRead:
                result = MonsterRewardStore.ReadGroundLocal(target, Read<SceneInstanceKey>(arguments, "scene"), Read<long>(arguments, "nowUtcMs")); break;
            case ArchiveBusinessOperation.GroundExpiryCandidates:
                result = MonsterRewardStore.ReadExpiredGroundLocal(target, Read<SceneInstanceKey>(arguments, "scene"),
                    Read<long>(arguments, "nowUtcMs"), Read<int>(arguments, "limit")); break;
            case ArchiveBusinessOperation.GroundExpire:
                result = MonsterRewardStore.ExpireGroundLocal(target, Read<SceneInstanceKey>(arguments, "scene"),
                    Read<long>(arguments, "nowUtcMs"), Read<uint[]>(arguments, "actors")); break;
            case ArchiveBusinessOperation.SceneEffectsRead:
                result = new ItemUseStore(target, Inventory(target), _ => null).ReadSceneBuffs(account, character, Read<long>(arguments, "now")); break;
            case ArchiveBusinessOperation.SceneBuffSave:
            case ArchiveBusinessOperation.SceneEffectTransitions:
            case ArchiveBusinessOperation.PersistentItemEffectsSave:
                result = SaveFixedBuffs(target, account, character, Read<ArchiveSceneBuffValue[]>(arguments, "rows"),
                    operation == ArchiveBusinessOperation.PersistentItemEffectsSave); break;
            case ArchiveBusinessOperation.SceneBuffRemove:
                new ItemUseStore(target, Inventory(target), _ => null).RemoveSceneBuff(account, character, Read<uint>(arguments, "effect")); result = true; break;
            case ArchiveBusinessOperation.ProducedEventsRead:
                result = new ItemUseStore(target, Inventory(target), _ => null).PendingSceneEvents(account, character, Read<uint>(arguments, "map")); break;
            case ArchiveBusinessOperation.ProducedEventsSave:
                new ItemUseStore(target, Inventory(target), _ => null).SaveProducedSceneEvents(account, character,
                    Read<ItemSceneEventReference[]>(arguments, "roots")); result = true; break;
            case ArchiveBusinessOperation.ProducedEventComplete:
                new ItemUseStore(target, Inventory(target), _ => null).CompleteSceneEvent(account, character, Read<long>(arguments, "id")); result = true; break;
            default: return false;
        }
        return true;
    }

    private static bool SaveFinalHealth(BusinessDatabaseTarget target, long account, long character, ArchiveFinalHealthValue value)
    {
        if (value.Incarnation == Guid.Empty || value.OperationId == Guid.Empty || value.Revision < 0 || value.PersistenceEpoch < 0
            || value.Fingerprint.Length != 64 || !value.Fingerprint.All(Uri.IsHexDigit))
            throw new InvalidDataException("Final HP checkpoint identity is invalid.");
        using var db = BusinessDatabase.OpenForCharacter(target, character);
        using var tx = db.BeginTransaction();
        BusinessDatabase.RequireOwner(db, tx, account, character);
        if (CharacterHealthCheckpointReceiptStore.HasCommitted(db, tx, character, value)) return true;
        CharacterProfilePersistence.Patch(db, tx, character, new Dictionary<string, object?> { [nameof(CharacterInitialProfile.CurrentHp)] = value.CurrentHp });
        CharacterHealthCheckpointReceiptStore.Record(db, tx, character, value);
        tx.Commit(); return true;
    }

    private static bool SaveFixedBuffs(BusinessDatabaseTarget target, long account, long character,
        IReadOnlyList<ArchiveSceneBuffValue> rows, bool replaceRestored)
    {
        if (rows.Count > 4096 || rows.Any(row => row.EffectId == 0 || !row.Removed && (row.Stack == 0 || row.ExpiresUtcMs < 0)))
            throw new InvalidDataException("Fixed scene Buff rows are invalid or exceed the budget.");
        using var db = BusinessDatabase.OpenForCharacter(target, character);
        using var tx = db.BeginTransaction();
        BusinessDatabase.RequireOwner(db, tx, account, character);
        if (replaceRestored)
        {
            using var read = db.CreateCommand(); read.Transaction = tx;
            read.CommandText = "SELECT effect_id FROM character_scene_buffs WHERE character_id=@character AND restore_without_once=1;";
            read.Parameters.AddWithValue("@character", character);
            var missing = new List<uint>(); var desired = rows.Where(row => !row.Removed).Select(row => row.EffectId).ToHashSet();
            using (var values = read.ExecuteReader()) while (values.Read())
            {
                var id = checked((uint)values.GetInt64(0)); if (!desired.Contains(id)) missing.Add(id);
            }
            foreach (var id in missing) ItemUseStore.RemoveSceneBuff(db, tx, character, id);
        }
        foreach (var row in rows)
        {
            if (row.Removed) { ItemUseStore.RemoveSceneBuff(db, tx, character, row.EffectId); continue; }
            using var save = db.CreateCommand(); save.Transaction = tx;
            save.CommandText = """
                INSERT INTO character_scene_buffs(character_id,effect_id,level,expires_utc_ms,stack,restore_without_once)
                VALUES(@character,@effect,@level,@expires,@stack,@restore)
                ON CONFLICT(character_id,effect_id) DO UPDATE SET level=excluded.level,expires_utc_ms=excluded.expires_utc_ms,
                    stack=excluded.stack,restore_without_once=excluded.restore_without_once
                WHERE character_scene_buffs.level<>excluded.level OR character_scene_buffs.expires_utc_ms<>excluded.expires_utc_ms
                    OR character_scene_buffs.stack<>excluded.stack OR character_scene_buffs.restore_without_once<>excluded.restore_without_once;
                """;
            save.Parameters.AddWithValue("@character", character); save.Parameters.AddWithValue("@effect", (long)row.EffectId);
            save.Parameters.AddWithValue("@level", (int)row.Level); save.Parameters.AddWithValue("@stack", (int)row.Stack);
            save.Parameters.AddWithValue("@expires", row.ExpiresUtcMs); save.Parameters.AddWithValue("@restore", row.RestoreWithoutOnce ? 1 : 0);
            save.ExecuteNonQuery();
        }
        tx.Commit(); return true;
    }
}
