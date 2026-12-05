using System.Text.Json;
using Impact.Persistence.Contracts;
using Impact.Server.Domain;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Protocol;
using Impact.Server.Persistence.Archive;

namespace Impact.Server.Persistence;

public sealed class CharacterProgressStore(BusinessDatabaseTarget databasePath)
{
    internal BusinessDatabaseTarget DatabasePath => databasePath;

    public CharacterInitialProfile GetOrCreate(Character character)
    {
        if (databasePath.Assets?.TryRead(character.AccountId, character.Id, out var memory) == true)
            return databasePath.RuntimeHealth.TryRead(character.Id, out var health)
                ? memory!.Profile with { CurrentHp = Math.Min(health.CurrentHp, memory.Profile.MaxHp) } : memory!.Profile;
        if (databasePath.Archive is { } archive)
            return archive.Invoke<CharacterInitialProfile>(ArchiveBusinessOperation.ProfileLoad, new { character }, character.AccountId, character.Id);
        using var connection = BusinessDatabase.OpenForCharacter(databasePath, character.Id);
        using var transaction = connection.BeginTransaction();
        BusinessDatabase.RequireOwner(connection, transaction, character.AccountId, character.Id);
        var profile = GetOrCreate(connection, transaction, character);
        transaction.Commit();
        return profile;
    }

    internal CharacterInitialProfile GetOrCreate(BusinessConnection connection, BusinessTransaction transaction, Character character)
    {
        var json = CharacterProfilePersistence.ReadJson(connection, transaction, character.Id);
        if (json is null)
        {
            var profile = CharacterInitialProfile.Create(checked((uint)character.ClassId));
            CharacterProfilePersistence.Insert(connection, transaction, character.Id, profile);
            CharacterCurrencyStore.Initialize(connection, transaction, character.Id, profile);
            profile = CharacterCurrencyStore.Hydrate(connection, transaction, character.Id, profile);
            return profile;
        }
        return ReadExisting(connection, transaction, character, json);
    }

    internal static CharacterInitialProfile ReadExisting(BusinessConnection connection, BusinessTransaction transaction,
        Character character, string json)
    {
        var existing = JsonSerializer.Deserialize<CharacterInitialProfile>(json)
            ?? throw new InvalidDataException("Invalid persisted character profile.");
        if (existing.ClassMask != character.ClassId) throw new InvalidDataException("Character profile class differs.");
        CharacterClassRules.ValidateSecondary(existing.ClassMask, existing.SecondaryClassMask);
        existing = CharacterProfilePersistence.ProjectCurrentHp(connection, character.Id, existing);
        existing = CharacterCurrencyStore.Hydrate(connection, transaction, character.Id, existing);
        return existing;
    }

    public uint ReadSecondaryClass(Character character) => ReadListProgress(character).SecondaryClassMask;

    // One read-only snapshot for selection. No progress means a new level-one character;
    // old profiles without SecondaryClassMask mean no secondary class. Invalid saved levels fail closed.
    public CharacterListProgress ReadListProgress(Character character)
    {
        if (databasePath.Archive is { } archive)
            return archive.Invoke<CharacterListProgress>(ArchiveBusinessOperation.CharacterListProgress, new { character }, character.AccountId, character.Id);
        using var connection = BusinessDatabase.Open(databasePath);
        using var transaction = connection.BeginTransaction(deferred: true, readOnly: true);
        BusinessDatabase.RequireOwner(connection, transaction, character.AccountId, character.Id);
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
            SELECT p.level,p.secondary_class_mask,c.class_id
            FROM character_progress p JOIN characters c ON c.id=p.character_id
            WHERE p.character_id=@id;
            """;
        command.Parameters.AddWithValue("@id", character.Id);
        var result = CharacterListProgress.Initial;
        using (var reader = command.ExecuteReader())
        {
            if (reader.Read())
            {
                if (reader.GetValue(0) is not long level || level is < 1 or > short.MaxValue)
                    throw new InvalidDataException($"Character {character.Id} selection level must be a positive client int16.");
                if (reader.GetValue(1) is not long secondary || secondary is < 0 or > uint.MaxValue)
                    throw new InvalidDataException($"Character {character.Id} secondary class must be a persisted integer mask.");
                if (reader.GetValue(2) is not long primary || primary != character.ClassId)
                    throw new InvalidDataException($"Character {character.Id} selection profile class differs.");
                CharacterClassRules.ValidateSecondary(checked((uint)character.ClassId), (uint)secondary);
                result = new((ushort)level, (uint)secondary);
            }
        }
        transaction.Commit();
        return result;
    }

    // GM and future native selection producers share this owner-checked transaction.
    // Reject a class change that would leave an equipped item ineligible; do not discard or move it.
    public CharacterInitialProfile SetSecondaryClass(Character character, uint secondary, InventoryStore inventory)
    {
        CharacterClassRules.ValidateSecondary(checked((uint)character.ClassId), secondary);
        if (!databasePath.SameDatabase(inventory.DatabasePath))
            throw new InvalidDataException("Secondary class and inventory must share the business database.");
        if (databasePath.Archive is { } archive)
            return archive.Invoke<CharacterInitialProfile>(ArchiveBusinessOperation.CharacterSecondaryClass,
                new { character, secondary }, character.AccountId, character.Id);
        using var connection = BusinessDatabase.OpenForCharacter(databasePath, character.Id);
        using var transaction = connection.BeginTransaction();
        BusinessDatabase.RequireOwner(connection, transaction, character.AccountId, character.Id);
        var before = CharacterProfilePersistence.Read(connection, transaction, character.Id)
            ?? throw new InvalidDataException("Secondary class requires initialized progress.");
        var after = PlanSecondaryClassProfile(before, character, secondary);
        var flags = after.EffectiveCharacterStateFlags;
        CharacterProfilePersistence.Patch(connection, transaction, character.Id, new Dictionary<string, object?>
        {
            [nameof(CharacterInitialProfile.SecondaryClassMask)] = secondary,
            [nameof(CharacterInitialProfile.CharacterStateFlags)] = flags,
            [nameof(CharacterInitialProfile.SecondaryClassUnlocked)] = (flags & 1) != 0
        });
        inventory.ValidateEquipmentSnapshot(connection, transaction, character.Id);
        after = CharacterCurrencyStore.Hydrate(connection, transaction, character.Id, after);
        transaction.Commit();
        return after;
    }

    internal static CharacterInitialProfile PlanSecondaryClassProfile(CharacterInitialProfile before, Character character, uint secondary)
    {
        CharacterClassRules.ValidateSecondary(checked((uint)character.ClassId), secondary);
        if (before.ClassMask != character.ClassId) throw new InvalidDataException("Character profile class differs.");
        uint flags = before.EffectiveCharacterStateFlags | (secondary == 0 ? 0u : 1u);
        return before with { SecondaryClassMask = secondary, CharacterStateFlags = flags, SecondaryClassUnlocked = (flags & 1) != 0 };
    }

    public WeaponClassCommit SelectWeaponClass(Character character, WeaponClassRequest request, InventoryStore inventory,
        ClientSkillCatalog catalog, long nowUtcMs, PlayerWeaponResourceStore? attributes = null,
        WeaponAttributePercentages? activeAttributePercentages = null, ClientAdventureRoadEffectCatalog? roads = null)
    {
        if (nowUtcMs < 0 || request.Mode > 1 || request.Mode == 0
            && (request.Index > 1 || !CharacterClassRules.IsClassMask(request.ClassMask)))
            throw new InvalidDataException("Invalid class selection operation/time.");
        RequireWeaponClassDatabase(inventory, attributes);
        if (databasePath.IsArchive)
            return ArchiveMemoryOperation.Run(databasePath, character.AccountId, character.Id, () =>
                databasePath.Assets!.Mutate(character.AccountId, character.Id, source =>
                    PlanWeaponClassMemory(source, character, request, inventory, catalog, nowUtcMs, attributes,
                        activeAttributePercentages, null, roads)));
        using var db = BusinessDatabase.OpenForCharacter(databasePath, character.Id); using var tx = db.BeginTransaction(deferred: false);
        var before = ReadWeaponClassProfile(db, tx, character);
        var policy = catalog.WeaponClassPolicy();
        if (before.CurrentHp == 0 || !before.HasQualifiedEudemonStage || before.SurvivalGhostMode != ushort.MaxValue
            || before.Level < policy.MinimumLevel || before.WeaponClassChangeReadyUtcMs > nowUtcMs)
            throw new InventoryOperationException(InventoryError.RequirementNotMet, "class-change-level/state/cooldown");
        if ((request.Mode == 1 || request.Index == 1) && (before.EffectiveCharacterStateFlags & 1) == 0)
            throw new InventoryOperationException(InventoryError.RequirementNotMet, "secondary-class-not-unlocked");
        if (request.Mode == 0 && request.Index == 1 && before.SecondaryClassMask != 0)
            throw new InventoryOperationException(InventoryError.RequirementNotMet, "secondary-reset-voucher-required");
        if (request.Mode == 0 && request.Index == 0 && (before.EffectiveCharacterStateFlags & 0x20) == 0)
            throw new InventoryOperationException(InventoryError.RequirementNotMet, "main-class-selection-not-unlocked");
        uint main = request.Mode == 1 ? before.SecondaryClassMask : request.Index == 0 ? request.ClassMask : before.ClassMask;
        uint sub = request.Mode == 1 ? before.ClassMask : request.Index == 1 ? request.ClassMask : before.SecondaryClassMask;
        CharacterClassRules.ValidateSecondary(main, sub);
        if (!catalog.Classes.Any(c => c.ClassMask == main) || sub != 0 && !catalog.Classes.Any(c => c.ClassMask == sub))
            throw new InvalidDataException("Class selection requires a current C_WeaponSkill definition.");
        if (main == before.ClassMask && sub == before.SecondaryClassMask)
            throw new InventoryOperationException(InventoryError.RequirementNotMet, "unchanged-class-selection");
        var result = ApplyWeaponClassInTransaction(db, tx, character, before, main, sub,
            checked(nowUtcMs + policy.CooldownMilliseconds), inventory, attributes, activeAttributePercentages, roads);
        tx.Commit();
        return result;
    }

    internal CharacterAssetMutation<WeaponClassCommit> PlanWeaponClassMemory(CharacterAssetMutationContext context,
        Character character, WeaponClassRequest request, InventoryStore inventory, ClientSkillCatalog catalog, long nowUtcMs,
        PlayerWeaponResourceStore? attributes, WeaponAttributePercentages? active,
        Func<CharacterInitialProfile, uint>? projectHp, ClientAdventureRoadEffectCatalog? roads = null,
        PlayerRuntimeHealth? health = null)
    {
        RequireWeaponClassDatabase(inventory, attributes);
        if (nowUtcMs < 0 || request.Mode > 1 || request.Mode == 0
            && (request.Index > 1 || !CharacterClassRules.IsClassMask(request.ClassMask)))
            throw new InvalidDataException("Invalid class selection operation/time.");
        var before = context.State.Profile;
        if (before.ClassMask != character.ClassId) throw new InvalidDataException("Stale class memory owner.");
        if (health is not null)
        {
            if (health.Level != before.Level || health.CommittedMaxHp != before.MaxHp)
                throw new CharacterAssetUnavailableException("Class selection awaits its current role projection.");
            before = before with { CurrentHp = Math.Min(health.CurrentHp, before.MaxHp) };
        }
        var policy = catalog.WeaponClassPolicy();
        if (before.CurrentHp == 0 || !before.HasQualifiedEudemonStage || before.SurvivalGhostMode != ushort.MaxValue
            || before.Level < policy.MinimumLevel || before.WeaponClassChangeReadyUtcMs > nowUtcMs)
            throw new InventoryOperationException(InventoryError.RequirementNotMet, "class-change-level/state/cooldown");
        if ((request.Mode == 1 || request.Index == 1) && (before.EffectiveCharacterStateFlags & 1) == 0)
            throw new InventoryOperationException(InventoryError.RequirementNotMet, "secondary-class-not-unlocked");
        if (request.Mode == 0 && request.Index == 1 && before.SecondaryClassMask != 0)
            throw new InventoryOperationException(InventoryError.RequirementNotMet, "secondary-reset-voucher-required");
        if (request.Mode == 0 && request.Index == 0 && (before.EffectiveCharacterStateFlags & 0x20) == 0)
            throw new InventoryOperationException(InventoryError.RequirementNotMet, "main-class-selection-not-unlocked");
        uint main = request.Mode == 1 ? before.SecondaryClassMask : request.Index == 0 ? request.ClassMask : before.ClassMask;
        uint sub = request.Mode == 1 ? before.ClassMask : request.Index == 1 ? request.ClassMask : before.SecondaryClassMask;
        CharacterClassRules.ValidateSecondary(main, sub);
        if (!catalog.Classes.Any(c => c.ClassMask == main) || sub != 0 && !catalog.Classes.Any(c => c.ClassMask == sub))
            throw new InvalidDataException("Class selection requires a current C_WeaponSkill definition.");
        if (main == before.ClassMask && sub == before.SecondaryClassMask)
            throw new InventoryOperationException(InventoryError.RequirementNotMet, "unchanged-class-selection");
        var changed = PlanWeaponClassProfile(context.State.Profile, main, sub,
            checked(nowUtcMs + policy.CooldownMilliseconds), roads);
        inventory.ValidateEquipmentSnapshot(context.State with { Profile = changed });
        if (attributes is null) throw new InvalidDataException("Class memory selection requires the common attribute projection.");
        var rebuilt = attributes.RecalculateSnapshot(changed, context.State.Inventory, context.State.Inventory, active, projectHp);
        var result = new WeaponClassCommit(character with { ClassId = checked((int)main) }, rebuilt.Receipt.Profile, rebuilt.Receipt);
        return new(context.State.Inventory, rebuilt.PersistentProfile, result);
    }

    internal void RequireWeaponClassDatabase(InventoryStore inventory, PlayerWeaponResourceStore? attributes)
    {
        if (!databasePath.SameDatabase(inventory.DatabasePath)
            || attributes is not null && !databasePath.SameDatabase(attributes.DatabasePath))
            throw new InvalidDataException("Class selection, inventory and attribute databases must match.");
    }

    internal static CharacterInitialProfile ReadWeaponClassProfile(BusinessConnection db, BusinessTransaction tx, Character character)
    {
        if (tx.Connection != db) throw new InvalidDataException("Class transaction differs.");
        BusinessDatabase.RequireOwner(db, tx, character.AccountId, character.Id);
        using var command = db.CreateCommand(); command.Transaction = tx;
        command.CommandText = "SELECT class_id,profile_json FROM characters JOIN character_profile_snapshots ON character_id=characters.id WHERE characters.id=@id;";
        command.Parameters.AddWithValue("@id", character.Id);
        using var reader = command.ExecuteReader();
        if (!reader.Read() || reader.GetInt64(0) != character.ClassId) throw new InvalidDataException("Stale class selection owner.");
        var profile = JsonSerializer.Deserialize<CharacterInitialProfile>(reader.GetString(1)) ?? throw new InvalidDataException("Invalid class profile.");
        if (profile.ClassMask != character.ClassId) throw new InvalidDataException("Class profile differs from character.");
        CharacterClassRules.ValidateSecondary(profile.ClassMask, profile.SecondaryClassMask);
        return CharacterProfilePersistence.ProjectCurrentHp(db, character.Id, profile);
    }

    // Native selection and item reset share mutations, equipment eligibility,
    // road ownership, currency hydration and attribute rebuild in the caller's transaction.
    internal static WeaponClassCommit ApplyWeaponClassInTransaction(BusinessConnection db, BusinessTransaction tx,
        Character character, CharacterInitialProfile before, uint main, uint sub, long readyUtcMs,
        InventoryStore inventory, PlayerWeaponResourceStore? attributes,
        WeaponAttributePercentages? activeAttributePercentages, ClientAdventureRoadEffectCatalog? roads)
    {
        if (tx.Connection != db || readyUtcMs < 0) throw new InvalidDataException("Invalid class transaction/time.");
        CharacterClassRules.ValidateSecondary(main, sub);
        using var command = db.CreateCommand(); command.Transaction = tx;
        command.Parameters.AddWithValue("@id", character.Id);
        var changed = PlanWeaponClassProfile(before, main, sub, readyUtcMs, roads);
        command.CommandText = "UPDATE characters SET class_id=@main WHERE id=@id;";
        command.Parameters.AddWithValue("@main", main);
        if (command.ExecuteNonQuery() != 1) throw new InvalidDataException("Class selection owner disappeared.");
        CharacterProfilePersistence.Patch(db, tx, character.Id, new Dictionary<string, object?>
        {
            [nameof(CharacterInitialProfile.SecondaryClassMask)] = sub,
            [nameof(CharacterInitialProfile.WeaponClassChangeReadyUtcMs)] = readyUtcMs,
            [nameof(CharacterInitialProfile.EquipmentAttributeBaseline)] = null,
            [nameof(CharacterInitialProfile.AdventureRoadNodes)] = changed.AdventureRoadNodes,
            [nameof(CharacterInitialProfile.Provenance)] = changed.Provenance
        });
        inventory.ValidateEquipmentSnapshot(db, tx, character.Id);
        var receipt = attributes?.RecalculateInTransaction(db, tx, character.AccountId, character.Id, activeAttributePercentages);
        var after = receipt?.Profile ?? CharacterProfilePersistence.Read(db, tx, character.Id)
            ?? throw new InvalidDataException("Class selection profile disappeared.");
        after = CharacterCurrencyStore.Hydrate(db, tx, character.Id, after);
        return new(character with { ClassId = checked((int)main) }, after, receipt);
    }

    internal static CharacterInitialProfile PlanWeaponClassProfile(CharacterInitialProfile before,
        uint main, uint sub, long readyUtcMs, ClientAdventureRoadEffectCatalog? roads)
    {
        if (readyUtcMs < 0) throw new InvalidDataException("Invalid class change time.");
        CharacterClassRules.ValidateSecondary(main, sub);
        string provenance = before.Level > 1 ? PlayerEquipmentAttributeBaseline.LevelGrowthProfileProvenance
            : main == 4 ? PlayerCombatCacheSnapshot.SupportedProfileProvenance : PlayerEquipmentAttributeBaseline.FallbackProfileProvenance;
        var changed = before with { ClassMask = main, SecondaryClassMask = sub, WeaponClassChangeReadyUtcMs = readyUtcMs,
            EquipmentAttributeBaseline = null, AdventureRoadNodes = main == before.ClassMask ? before.AdventureRoadNodes : [],
            Provenance = provenance };
        return roads is null ? changed : roads.Initialize(changed);
    }

    // Native task reward/GM producers use the caller's owner-checked transaction.
    // V15 9D0210 reference state machine; current task arguments and bit0/5 consumers are independently mapped.
    internal static void SetCharacterStateFlag(BusinessConnection db, BusinessTransaction tx, long characterId, int bit, bool active)
    {
        if (tx.Connection != db || bit is < 0 or > 5) throw new InvalidDataException("Unmapped character-state flag operation.");
        var profile = CharacterProfilePersistence.Read(db, tx, characterId)
            ?? throw new InvalidDataException("State-flag reward requires initialized progress.");
        uint mask = 1u << bit;
        uint flags = active ? profile.EffectiveCharacterStateFlags | mask : profile.EffectiveCharacterStateFlags & ~mask;
        if (flags > 0xFFFFFF) throw new InvalidDataException("State flags exceed the qualified notification range.");
        CharacterProfilePersistence.Patch(db, tx, characterId, new Dictionary<string, object?>
        {
            [nameof(CharacterInitialProfile.CharacterStateFlags)] = flags,
            [nameof(CharacterInitialProfile.SecondaryClassUnlocked)] = (flags & 1) != 0
        });
    }
}

public sealed record WeaponClassCommit(Character Character, CharacterInitialProfile Profile, PlayerWeaponResourceReceipt? Attributes);
