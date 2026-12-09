using System.Collections.ObjectModel;
using System.Security.Cryptography;
using Impact.Server.Domain;

namespace Impact.Server.Persistence;

// Typed append-only evidence travels with the owner's immutable asset batch.
// The common batch receipt controls replay; this writer never invents a new ID.
public sealed record StrengtheningAssetReceipt(long EquipmentInstanceId, uint MaterialTemplateId,
    long ConfigurationRevision, byte BeforeLevel, byte AfterLevel, ushort AfterPotential,
    int Attempts, int Promotions, long GoldSpent);

public sealed partial class StrengtheningStore
{
    private sealed record StrengtheningPlan(StrengtheningResult Result, InventoryItem Material,
        StrengtheningAssetReceipt Audit);

    internal CharacterAssetMutation<StrengtheningResult> Preview(CharacterAssetSnapshot state, long characterId,
        Func<InventorySnapshot, (InventorySlot Equipment, InventorySlot Material)> resolve,
        int quantity, int targetLevel, PlayerWeaponResourceStore? attributes,
        WeaponAttributePercentages? active, uint liveHp,
        Func<CharacterInitialProfile, uint>? healthProjection = null)
        => PlanMemory(state, characterId, resolve, quantity, targetLevel, attributes, active, liveHp, healthProjection);

    // The modern Game entrance freezes RNG with the original business root.
    // Compatibility callers retain the same algorithm and configured source.
    public CharacterAssetMutation<StrengtheningResult> PlanMemory(CharacterAssetSnapshot state, long characterId,
        Func<InventorySnapshot, (InventorySlot Equipment, InventorySlot Material)> resolve,
        int quantity, int targetLevel, PlayerWeaponResourceStore? attributes,
        WeaponAttributePercentages? active, uint liveHp,
        Func<CharacterInitialProfile, uint>? healthProjection = null, Func<int>? fixedRollBasisPoints = null)
    {
        RequireAttributesTarget(attributes);
        if (liveHp == 0) Reject(StrengtheningError.InvalidProfile);
        // Temporary Buff HP can exceed the persistent baseline maximum. It is
        // not a malformed durable profile and is projected by the scene scope.
        var plan = Calculate(characterId, state.Inventory,
            state.Profile with { CurrentHp = Math.Min(liveHp, state.Profile.MaxHp) },
            resolve, quantity, targetLevel, fixedRollBasisPoints);
        var result = plan.Result;
        var durable = result.Profile;
        if (attributes is not null)
        {
            // Online callers supply the owning scene-memory scope's projection;
            // it already owns the scene gate and performs no external wait or I/O.
            var projected = attributes.RecalculateSnapshot(result.Profile, result.Before, result.After,
                active, healthProjection ?? (proposed => Math.Min(liveHp, proposed.MaxHp)));
            durable = projected.PersistentProfile;
            result = result with { Profile = projected.Receipt.Profile, EquipmentReceipt = projected.Receipt };
        }
        return new(result.After, durable, result) { StrengtheningOperations = [plan.Audit] };
    }

    private void RequireAttributesTarget(PlayerWeaponResourceStore? attributes)
    {
        if (attributes is not null && !databasePath.SameDatabase(attributes.DatabasePath))
            throw new InvalidDataException("Strengthening and attributes must share the business transaction.");
    }

    // Both the online proposal and the compatibility transaction use exactly
    // this resolver, validation and RNG. Saving an accepted proposal never calls it.
    private StrengtheningPlan Calculate(long characterId, InventorySnapshot before, CharacterInitialProfile profile,
        Func<InventorySnapshot, (InventorySlot Equipment, InventorySlot Material)> resolve,
        int quantity, int targetLevel, Func<int>? fixedRollBasisPoints = null)
    {
        var policy = configuration.Current;
        if (!policy.Enabled) Reject(StrengtheningError.Disabled);
        if (quantity < 1 || quantity > policy.MaximumBatch || targetLevel < 0)
            Reject(StrengtheningError.InvalidRequest);
        var (equipmentSlot, materialSlot) = resolve(before);
        if (equipmentSlot == materialSlot) Reject(StrengtheningError.InvalidRequest);
        var equipment = Find(before, equipmentSlot, false);
        var material = Find(before, materialSlot, true);
        if (equipment.CharacterId != characterId || material.CharacterId != characterId)
            Reject(StrengtheningError.InvalidEquipmentState);
        var definition = equipmentDefinitions(equipment.TemplateId)
            ?? throw new StrengtheningOperationException(StrengtheningError.UnsupportedEquipment);
        var scroll = materialDefinitions(material.TemplateId)
            ?? throw new StrengtheningOperationException(StrengtheningError.UnsupportedMaterial);
        if (definition.ItemId != equipment.TemplateId || scroll.ItemId != material.TemplateId ||
            scroll.Kind == StrengthMaterialKind.Potential)
            Reject(StrengtheningError.UnsupportedMaterial);
        var item = inventory.GetDefinition(equipment.TemplateId);
        var scrollItem = inventory.GetDefinition(material.TemplateId);
        if (item is null || scrollItem is not { WireUsesDurability: false } ||
            equipment.Quantity != 1 || equipment.Field58 != (item.WireUsesDurability ? ItemDurability.InitialMaximum(item) : 1) ||
            (item.WireUsesDurability && (unchecked((short)equipment.Durability) <= 0 || equipment.Durability > item.InitialDurability)) ||
            equipment.StrengthLevel > 30 || equipment.StrengthPotential > 32767 ||
            !float.IsFinite(equipment.StrengthMultiplier) || equipment.StrengthMultiplier is < 1 or > 2.55f ||
            (equipment.StrengthLevel == 0 && equipment.StrengthMultiplier != 1f) ||
            material.Quantity < 1 || material.Quantity > scrollItem.MaxStack)
            Reject(StrengtheningError.InvalidEquipmentState);
        if (scroll.MinimumLevel < 0 || scroll.MaximumLevel < scroll.MinimumLevel || scroll.MaximumLevel > 39 ||
            scroll.EquipmentKind != definition.Kind ||
            (scroll.MinimumItemId != 0 && (equipment.TemplateId < scroll.MinimumItemId || equipment.TemplateId > scroll.MaximumItemId)))
            Reject(StrengtheningError.WrongMaterial);
        var maximum = Math.Min(policy.MaximumLevel, scroll.MaximumLevel + 1);
        if (equipment.StrengthLevel < scroll.MinimumLevel || equipment.StrengthLevel >= maximum)
            Reject(StrengtheningError.LevelLimit);
        var effectiveTarget = 0;
        if (scroll.Kind == StrengthMaterialKind.Ordinary)
        {
            if (targetLevel != 0)
            {
                if (targetLevel > policy.MaximumLevel || targetLevel <= equipment.StrengthLevel)
                    Reject(StrengtheningError.InvalidRequest);
                // Client StrengtheningWnd initializes +0x2d2 (targetLevel) to C_Parameter[827] (30).
                // Clamp to this scroll's maximum tier rather than rejecting lower-tier scrolls.
                effectiveTarget = Math.Min(targetLevel, maximum);
            }
        }
        else
        {
            if (scroll.GuaranteedLevel < 1 || scroll.GuaranteedLevel > maximum || scroll.GuaranteedLevel <= equipment.StrengthLevel)
                Reject(StrengtheningError.InvalidRequest);
        }
        if (profile.CurrentHp == 0 || profile.Level < item.RequiredLevel || profile.Level < scrollItem.RequiredLevel ||
            (item.ClassMask != 0 && (item.ClassMask & profile.ClassMask) == 0) ||
            (scrollItem.ClassMask != 0 && (scrollItem.ClassMask & profile.ClassMask) == 0))
            Reject(StrengtheningError.InvalidProfile);
        var goldRaw = profile.ExtendedProperties.GetValueOrDefault((ushort)1);
        if (goldRaw > int.MaxValue) Reject(StrengtheningError.InvalidProfile);
        var gold = (long)goldRaw;
        long spent = 0;
        var attempts = 0;
        var promotions = 0;
        var updated = equipment;
        while (attempts < quantity && updated.StrengthLevel < maximum &&
            (effectiveTarget == 0 || updated.StrengthLevel < effectiveTarget))
        {
            if (attempts >= material.Quantity) break;
            var nextLevel = scroll.Kind == StrengthMaterialKind.Ordinary ? updated.StrengthLevel + 1 : scroll.GuaranteedLevel;
            var rule = policy.Levels[nextLevel];
            if (gold < rule.GoldCost) break;
            var roll = scroll.Kind == StrengthMaterialKind.Ordinary
                ? ((fixedRollBasisPoints ?? rollBasisPoints)?.Invoke() ?? RandomNumberGenerator.GetInt32(10000)) : 0;
            if (roll is < 0 or >= 10000) throw new InvalidDataException("Strengthening random source returned an invalid value.");
            var potential = Math.Min(32767, updated.StrengthPotential + rule.PotentialGain);
            var promoted = scroll.Kind != StrengthMaterialKind.Ordinary || roll < rule.SuccessBasisPoints || potential >= rule.PotentialThreshold;
            updated = updated with
            {
                StrengthLevel = promoted ? checked((byte)nextLevel) : updated.StrengthLevel,
                StrengthPotential = promoted ? (ushort)0 : checked((ushort)potential),
                StrengthMultiplier = promoted ? rule.MultiplierBasisPoints / 10000f : updated.StrengthMultiplier,
                BindFlags = (byte)(updated.BindFlags | policy.BindFlag)
            };
            gold -= rule.GoldCost;
            spent += rule.GoldCost;
            attempts++;
            if (promoted) promotions++;
            if (scroll.Kind != StrengthMaterialKind.Ordinary) break;
        }
        if (attempts == 0) Reject(material.Quantity < 1 ? StrengtheningError.NotEnoughMaterial : StrengtheningError.NotEnoughGold);
        var consumption = InventoryConsumptionStore.PlanInstance(characterId, material, attempts);
        var after = new InventorySnapshot(before.Containers, before.Items
            .Where(value => value.InstanceId != material.InstanceId || consumption.Remaining != 0)
            .Select(value => value.InstanceId == material.InstanceId ? value with { Quantity = consumption.Remaining }
                : value.InstanceId == equipment.InstanceId ? updated : value).ToArray());
        var balances = new Dictionary<ushort, ulong>(profile.ExtendedProperties)
            { [1] = CharacterCurrencyStore.PreviewDebit(goldRaw, checked((ulong)spent)) };
        profile = profile with { ExtendedProperties = new ReadOnlyDictionary<ushort, ulong>(balances) };
        var result = new StrengtheningResult(before, after, profile, updated, attempts, promotions, spent, policy.Revision);
        return new(result, material, new(equipment.InstanceId, material.TemplateId, policy.Revision,
            equipment.StrengthLevel, updated.StrengthLevel, updated.StrengthPotential, attempts, promotions, spent));
    }

    // Caller owns the transaction, owner/version fence and batch replay check.
    internal static void SaveReceipts(BusinessConnection connection, BusinessTransaction transaction,
        long characterId, IReadOnlyList<StrengtheningAssetReceipt> receipts)
    {
        if (transaction.Connection != connection)
            throw new ArgumentException("Strengthening transaction connection differs.", nameof(transaction));
        // Bound parameters for both PG and compatibility SQLite while avoiding
        // one round trip for every strengthening merged into the asset batch.
        foreach (var chunk in receipts.Chunk(64))
        {
            using var audit = Command(connection, transaction, "", characterId);
            var rows = new List<string>(chunk.Length);
            for (var index = 0; index < chunk.Length; index++)
            {
                var receipt = chunk[index];
                var prefix = "@s" + index;
                rows.Add($"(@character,{prefix}_instance,{prefix}_material,{prefix}_revision,{prefix}_before,{prefix}_after,{prefix}_potential,{prefix}_attempts,{prefix}_promotions,{prefix}_spent)");
                audit.Parameters.AddWithValue(prefix + "_instance", receipt.EquipmentInstanceId);
                audit.Parameters.AddWithValue(prefix + "_material", (long)receipt.MaterialTemplateId);
                audit.Parameters.AddWithValue(prefix + "_revision", receipt.ConfigurationRevision);
                audit.Parameters.AddWithValue(prefix + "_before", receipt.BeforeLevel);
                audit.Parameters.AddWithValue(prefix + "_after", receipt.AfterLevel);
                audit.Parameters.AddWithValue(prefix + "_potential", receipt.AfterPotential);
                audit.Parameters.AddWithValue(prefix + "_attempts", receipt.Attempts);
                audit.Parameters.AddWithValue(prefix + "_promotions", receipt.Promotions);
                audit.Parameters.AddWithValue(prefix + "_spent", receipt.GoldSpent);
            }
            audit.CommandText = """
                INSERT INTO strengthening_operations(character_id,equipment_instance_id,material_template_id,config_revision,
                    before_level,after_level,after_potential,attempts,promotions,gold_spent)
                VALUES
                """ + string.Join(',', rows) + ";";
            audit.ExecuteNonQuery();
        }
    }
}
