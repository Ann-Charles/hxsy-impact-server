using Impact.Server.Domain;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Protocol;

namespace Impact.Server.Persistence;

public sealed record CostumeEnchantmentCommit(InventorySnapshot Before, InventorySnapshot After,
    CharacterInitialProfile Profile, PlayerWeaponResourceReceipt Equipment)
{
    public QuestEventCommit? QuestCredit { get; init; }
}

public sealed partial class CharacterCostumeEnchantmentStore(BusinessDatabaseTarget database, ClientCostumeEnchantmentCatalog catalog,
    PlayerWeaponResourceStore weapons)
{
    public CostumeEnchantmentCommit Execute(Character character, ItemUseRequest request, WeaponAttributePercentages active,
        Action<CostumeEnchantmentCommit, Action> owner)
    {
        using var db = BusinessDatabase.OpenForCharacter(database, character.Id); using var tx = db.BeginTransaction();
        BusinessDatabase.RequireOwner(db, tx, character.AccountId, character.Id); tx.LockCharacter(character.Id);
        var context = new CharacterAssetReadContext(db, tx, character.AccountId, character.Id);
        var before = context.Inventory;
        var (source, target, changed) = PlanEnchantment(before, context.Profile, request);
        ItemEnchantmentPersistence.Write(db, tx, changed);
        if (changed.QualityCode != target.QualityCode)
        {
            using var cmd = db.CreateCommand(); cmd.Transaction = tx;
            cmd.CommandText = "UPDATE inventory_items SET quality_code=@quality WHERE instance_id=@id AND character_id=@character;";
            cmd.Parameters.AddWithValue("@quality", (object?)changed.QualityCode ?? DBNull.Value); cmd.Parameters.AddWithValue("@id", target.InstanceId);
            cmd.Parameters.AddWithValue("@character", character.Id);
            if (cmd.ExecuteNonQuery() != 1) throw new InvalidDataException("costume-enchant-owned-target-disappeared");
        }
        InventoryConsumptionStore.ConsumeInstance(db, tx, character.Id, source, 1);
        var equipment = weapons.RecalculateInTransaction(db, tx, character.AccountId, character.Id, active);
        var result = new CostumeEnchantmentCommit(before, InventoryStore.ReadSnapshot(db, tx, character.Id), equipment.Profile, equipment);
        bool committed = false;
        owner(result, () => { if (committed) throw new InvalidOperationException("costume-enchant-double-commit"); tx.Commit(); committed = true; });
        if (!committed) throw new InvalidDataException("costume-enchant-owner-did-not-commit");
        return result;
    }

    private (InventoryItem Source, InventoryItem Target, InventoryItem Changed) PlanEnchantment(
        InventorySnapshot before, CharacterInitialProfile profile, ItemUseRequest request)
    {
        InventoryItem Resolve(InventoryAddress address)
        {
            var container = before.Containers.SingleOrDefault(c => (ushort)c.Kind == address.Kind && c.GroupId == address.Group)
                ?? throw new InvalidDataException("costume-enchant-container-missing");
            if (container.Kind is not (InventoryContainerKind.Bag or InventoryContainerKind.Equipment)
                || container.Kind == InventoryContainerKind.Bag && container.GroupId != 0
                || container.Kind == InventoryContainerKind.Equipment && container.GroupId != 1 || address.Slot >= container.Capacity)
                throw new InvalidDataException("costume-enchant-container-ineligible");
            return before.Items.SingleOrDefault(i => i.ContainerId == container.Id && i.Slot == address.Slot)
                ?? throw new InvalidDataException("costume-enchant-instance-missing");
        }
        if (request.Parameter.Length != 0 || request.TargetActorId != 0)
            throw new InvalidDataException("costume-enchant-context-invalid");
        var source = Resolve(request.Source);
        if (source.TemplateId != request.TemplateId || request.Source.Kind != (ushort)InventoryContainerKind.Bag)
            throw new InvalidDataException("costume-enchant-source-template-or-kind-mismatch");
        var target = Resolve(new(request.Field56, request.Field60, request.Field58));
        if (source.CharacterId != target.CharacterId || source.InstanceId <= 0 || target.InstanceId <= 0 || profile.CurrentHp == 0)
            throw new InvalidDataException("costume-enchant-owner-or-live-state-invalid");
        var changed = catalog.Apply(source, target, profile.Level);
        if (changed.Enchantments == target.Enchantments && changed.QualityCode == target.QualityCode)
            throw new InvalidDataException("costume-enchant-no-state-change");
        return (source, target, changed);
    }
}
