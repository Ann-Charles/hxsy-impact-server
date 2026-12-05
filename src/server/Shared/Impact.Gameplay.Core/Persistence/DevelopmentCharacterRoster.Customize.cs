using System.Buffers.Binary;
using System.Text.Json;
using Impact.Server.Domain;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Protocol;

namespace Impact.Server.Persistence;

public sealed record DevelopmentCharacterCustomization(IReadOnlyList<string> Accounts, IReadOnlyList<ushort> UtilitySkillIds);
public sealed record DevelopmentCustomizedCharacter(string Account, long CharacterId, string Name, uint Body,
    short EudemonStage, short ExpertBranch, int ExpertPoints, IReadOnlyList<InitialPlayerAbility> UtilityAbilities,
    IReadOnlyList<DevelopmentRosterItem> Costumes);
public sealed record DevelopmentCustomizationReport(string Schema, bool Applied, IReadOnlyList<DevelopmentCustomizedCharacter> Characters);

public sealed partial class DevelopmentCharacterRoster
{
    private sealed record CustomizationSource(string Login, Character Character, CharacterInitialProfile Profile, InventorySnapshot Inventory);
    private sealed record CustomizationPlan(CustomizationSource Before, byte[] Appearance, CharacterInitialProfile Profile, IReadOnlyList<PreparedItem> Costumes);

    // Explicit offline administration of selected accounts. Existing characters,
    // ordinary gear, bags, currency, quests and credentials retain their owners/IDs.
    public async Task<DevelopmentCustomizationReport> CustomizeAsync(DevelopmentCharacterCustomization request, bool apply)
    {
        if (request.Accounts.Count == 0 || request.Accounts.Distinct(StringComparer.Ordinal).Count() != request.Accounts.Count)
            throw new InvalidDataException("Customization needs distinct existing login names.");
        if (apply) RequireOffline();
        await using var target = LoadTarget();
        using var db = BusinessDatabase.Open(target, readOnly: !apply);
        using var tx = db.BeginTransaction(readOnly: !apply);
        var sources = new List<CustomizationSource>();
        using var command = db.CreateCommand(); command.Transaction = tx;
        if (apply)
        {
            command.CommandText = "LOCK TABLE characters IN SHARE ROW EXCLUSIVE MODE;";
            command.ExecuteNonQuery();
        }
        foreach (var login in request.Accounts)
        {
            command.Parameters.Clear(); command.CommandText = "SELECT account_id FROM local_account_credentials WHERE login_name=@login;";
            command.Parameters.AddWithValue("@login", login);
            if (command.ExecuteScalar() is not long account) throw new InvalidDataException("Customization account not found: " + login);
            command.CommandText = "SELECT id,slot,name,class_id,appearance FROM characters WHERE account_id=@account ORDER BY slot;";
            command.Parameters.AddWithValue("@account", account);
            var characters = new List<Character>();
            using (var reader = command.ExecuteReader()) while (reader.Read())
                characters.Add(new(reader.GetInt64(0), account, reader.GetInt32(1), reader.GetString(2), reader.GetInt32(3), (byte[])reader[4]));
            if (characters.Count == 0) throw new InvalidDataException("Customization account has no characters: " + login);
            foreach (var character in characters)
            {
                var profile = CharacterProfilePersistence.Read(db, tx, character.Id) ?? throw new InvalidDataException("Customization profile missing.");
                sources.Add(new(login, character, profile, InventoryStore.ReadSnapshot(db, tx, character.Id)));
            }
        }
        var loli = sources.FirstOrDefault(source => source.Character.Appearance.Length == 32 && CharacterBodyType.Read(source.Character.Appearance) == 2)
            ?.Character.Appearance ?? throw new InvalidDataException("A valid current loli appearance is required for body conversion.");
        var fashion = resources.GetAll("C_ItemMall.ini").Where(row => row.ClientId is > 0 && row.Fields.Length == 69
            && uint.TryParse(row.Fields[8], out var type) && type is >= 31 and <= 36
            && uint.TryParse(row.Fields[17], out var quality) && quality >= 3).ToArray();
        var used = new HashSet<uint>();
        var experts = new ClientWeaponExpertCatalog(resources);
        var plans = new List<CustomizationPlan>();
        foreach (var source in sources)
        {
            var profile = source.Profile;
            var state = experts.Initialize(profile.Level, profile.ClassMask, profile.WeaponExpert).Freeze();
            var utilities = profile.UtilityAbilities.ToDictionary(a => a.SkillId);
            foreach (var id in request.UtilitySkillIds.Distinct())
            {
                var definition = skills.GetByClientId(id);
                if (definition is not { Kind: 13, ClassMask: 0 } || definition.MainRequiredLevel > profile.Level)
                    throw new InvalidDataException($"Requested utility registration is not qualified: {id}.");
                utilities[id] = new(id, 1);
            }
            profile = profile with { WeaponExpert = state, PacketField176 = checked((ushort)Math.Max(0, (int)profile.EudemonStage)),
                UtilityAbilities = utilities.Values.OrderBy(a => a.SkillId).ToArray() };
            _ = skills.GetLevelAbilities(profile); // Validate the same complete entry registration consumed by Game.
            var selected = new List<PreparedItem>();
            var currentlyWorn = source.Inventory.Items.Where(item => source.Inventory.Containers.Any(container =>
                container.Id == item.ContainerId && container.Kind == InventoryContainerKind.Equipment && container.GroupId == 1))
                .Select(item => item.TemplateId).ToHashSet();
            foreach (var slot in new ushort[] { 1, 13, 2, 4, 5 })
            {
                var existing = source.Inventory.Items.FirstOrDefault(item => currentlyWorn.Contains(item.TemplateId) && item.Slot == slot);
                if (CharacterBodyType.Read(source.Character.Appearance) == 2 && existing is not null && !used.Contains(existing.TemplateId)
                    && items.GetItem(existing.TemplateId) is { QualityCode: >= 3 } current && !ObsoleteCostume(current))
                {
                    var row = resources.GetByClientId("C_ItemMall.ini", existing.TemplateId).Single();
                    selected.Add(new(new("C_ItemMall.ini", row.ClientKey, existing.TemplateId, current.Name ?? row.ClientKey,
                        1, slot, current.RequiredLevel, current.QualityCode), existing));
                    used.Add(existing.TemplateId);
                    continue;
                }
                var item = SelectItem(fashion.Where(row => !used.Contains(row.ClientId!.Value) && !currentlyWorn.Contains(row.ClientId.Value)).ToArray(),
                    "C_ItemMall.ini", profile, 2, 1, slot, selected, plans.Count);
                used.Add(item.Description.ClientId); selected.Add(item);
            }
            var appearance = (CharacterBodyType.Read(source.Character.Appearance) == 2 ? source.Character.Appearance : loli).ToArray();
            var word = BinaryPrimitives.ReadUInt64LittleEndian(appearance.AsSpan(24));
            BinaryPrimitives.WriteUInt64LittleEndian(appearance.AsSpan(24), (word & ~(3UL << 36)) | (2UL << 36));
            plans.Add(new(source, appearance, profile, selected));
        }
        if (apply)
        {
            var inventory = new InventoryStore(target, items.GetItem, new ClientEquipmentScoreCatalog(resources, items.GetItem));
            var weaponDefinitions = new ClientMainWeaponCatalog(resources, new ClientMainWeaponStrengtheningAdapter(resources, items.GetItem));
            var weapons = new PlayerWeaponResourceStore(target, weaponDefinitions);
            foreach (var plan in plans)
            {
                var character = plan.Before.Character;
                command.Parameters.Clear(); command.CommandText = "UPDATE character_asset_state SET owner_token=NULL,owner_lease_until_utc_ms=0 WHERE character_id=@id;";
                command.Parameters.AddWithValue("@id", character.Id); command.ExecuteNonQuery();
                command.CommandText = "UPDATE characters SET appearance=@appearance WHERE id=@id AND account_id=@account;";
                command.Parameters.AddWithValue("@appearance", plan.Appearance); command.Parameters.AddWithValue("@account", character.AccountId);
                if (command.ExecuteNonQuery() != 1) throw new InvalidDataException("Customization character ownership changed.");
                CharacterProfilePersistence.Patch(db, tx, character.Id, new Dictionary<string, object?>
                {
                    [nameof(CharacterInitialProfile.PacketField176)] = plan.Profile.PacketField176,
                    [nameof(CharacterInitialProfile.WeaponExpert)] = plan.Profile.WeaponExpert,
                    [nameof(CharacterInitialProfile.UtilityAbilities)] = plan.Profile.UtilityAbilities
                });
                var snapshot = plan.Before.Inventory;
                foreach (var item in plan.Costumes.Where(item => item.Prototype.InstanceId == 0))
                    snapshot = inventory.AddItems(db, tx, character.Id, 1, item.Prototype with { CharacterId = character.Id }, snapshot);
                snapshot = inventory.EquipOwnedTemplates(db, tx, character.AccountId, character.Id, plan.Costumes.Select(item => item.Description.ClientId).ToArray());
                inventory.ValidateEquipmentSnapshot(db, tx, character.Id);
                _ = weapons.RecalculateInTransaction(db, tx, character.AccountId, character.Id);
                var saved = CharacterProfilePersistence.Read(db, tx, character.Id)!;
                if (saved.Level != plan.Before.Profile.Level || saved.EudemonStage < 0 || saved.WeaponExpert != plan.Profile.WeaponExpert
                    || !saved.UtilityAbilities.SequenceEqual(plan.Profile.UtilityAbilities)
                    || plan.Before.Inventory.Items.Any(old => !snapshot.Items.Any(now => now.InstanceId == old.InstanceId && now.TemplateId == old.TemplateId && now.Quantity == old.Quantity))
                    || plan.Costumes.Any(item => !snapshot.Items.Any(worn => worn.TemplateId == item.Description.ClientId
                        && snapshot.Containers.Any(container => container.Id == worn.ContainerId && container.Kind == InventoryContainerKind.Equipment && container.GroupId == 1))))
                    throw new InvalidDataException("Customization persisted facts or preserved items differ.");
                EnsureUtilityHotbars(db, tx, character.Id, request.UtilitySkillIds);
            }
        }
        tx.Commit();
        return new(target.Schema!, apply, plans.Select(plan => new DevelopmentCustomizedCharacter(plan.Before.Login,
            plan.Before.Character.Id, plan.Before.Character.Name, 2, plan.Profile.EudemonStage, plan.Profile.WeaponExpert.SelectedBranch,
            plan.Profile.WeaponExpert.Budget(plan.Profile.ClassMask), plan.Profile.UtilityAbilities, plan.Costumes.Select(item => item.Description).ToArray())).ToArray());
    }

    private static void EnsureUtilityHotbars(BusinessConnection db, BusinessTransaction tx, long character, IReadOnlyList<ushort> ids)
    {
        var bars = HotbarStore.Read(db, tx, character, fillEmpty: true).Select(bar => bar.ToArray()).ToArray();
        foreach (var id in ids.Distinct())
        {
            var value = (6UL << 56) | ((ulong)id << 28) | id;
            if (bars.SelectMany(bar => bar).Contains(value)) continue;
            var empty = Enumerable.Range(0, bars.Length).SelectMany(bar => Enumerable.Range(0, bars[bar].Length).Select(slot => (Bar: bar, Slot: slot)))
                .FirstOrDefault(position => bars[position.Bar][position.Slot] == HotbarPackets.EmptySlot, (Bar: -1, Slot: -1));
            if (empty.Bar < 0) throw new InvalidDataException("Utility hotbar has no empty slot; existing shortcuts are preserved.");
            HotbarStore.Save(db, tx, character, new(checked((ushort)empty.Bar), checked((ushort)empty.Slot), value));
            bars[empty.Bar][empty.Slot] = value;
        }
    }
}
