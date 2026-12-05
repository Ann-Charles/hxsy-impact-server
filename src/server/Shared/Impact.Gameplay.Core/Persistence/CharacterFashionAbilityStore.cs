using Impact.Server.Domain;
using Impact.Server.Persistence.Archive;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Protocol;

namespace Impact.Server.Persistence;

public sealed record FashionAbilityCommit(InventorySnapshot Before, InventorySnapshot After, CharacterInitialProfile Profile,
    PlayerWeaponResourceReceipt Equipment, uint Operation, FashionAbility? Ability, ulong? GoldAfter);

public sealed class CharacterFashionAbilityStore(BusinessDatabaseTarget database, ClientFashionAbilityCatalog catalog,
    PlayerWeaponResourceStore weapons)
{
    public FashionAbilityCommit Execute(Character character, uint operation, FashionWashRequest? wash, FashionChoiceRequest? choice,
        ushort preset, long now, WeaponAttributePercentages active, Action<FashionAbilityCommit, Action> owner)
    {
        if (database.IsArchive && (database.Assets is null || database.Assets.Commands.CurrentExecution is null))
            return ArchiveMemoryOperation.Run(database, character.AccountId, character.Id,
                () => Execute(character, operation, wash, choice, preset, now, active, owner));
        if (database.Assets is { } assets)
        {
            FashionAbilityCommit? prepared = null;
            return assets.Mutate(character.AccountId, character.Id, source =>
            {
                var proposal = PlanMemory(source, character, operation, wash, choice, preset, now, active); prepared = proposal.Result; return proposal;
            }, commitMemory: accept => owner(prepared!, accept));
        }
        using var db = BusinessDatabase.OpenForCharacter(database, character.Id); using var tx = db.BeginTransaction();
        BusinessDatabase.RequireOwner(db, tx, character.AccountId, character.Id); tx.LockCharacter(character.Id);
        var before = InventoryStore.ReadSnapshot(db, tx, character.Id);
        var profile = CharacterProfilePersistence.Read(db, tx, character.Id)
            ?? throw new InvalidDataException("fashion-profile-missing");
        var planned = PlanState(character, before, profile, operation, wash, choice, preset, now);
        var state = planned.State; var changed = planned.Ability;
        ulong? gold = planned.Fee is { } cost ? CharacterCurrencyStore.Debit(db, tx, character.Id, 1, cost) : null;
        foreach (var consumption in planned.Consumption)
            InventoryConsumptionStore.ConsumeInstance(db, tx, character.Id, consumption.Before, consumption.Consumed);
        CharacterProfilePersistence.Patch(db, tx, character.Id,
            new Dictionary<string, object?> { [nameof(CharacterInitialProfile.FashionAbilities)] = state.Freeze() });
        var equipment = weapons.RecalculateInTransaction(db, tx, character.AccountId, character.Id, active);
        var result = new FashionAbilityCommit(before, InventoryStore.ReadSnapshot(db, tx, character.Id), equipment.Profile,
            equipment, operation, changed, gold);
        bool committed = false;
        owner(result, () => { if (committed) throw new InvalidOperationException("fashion-double-commit"); tx.Commit(); committed = true; });
        if (!committed) throw new InvalidOperationException("fashion-owner-did-not-commit");
        return result;
    }
    private static FashionAbilityState Replace(FashionAbilityState state, FashionAbility changed) => state with
    {
        Entries = state.Entries.Where(e => (e.Preset, e.Part, e.Tier) != (changed.Preset, changed.Part, changed.Tier)).Append(changed).ToArray()
    };
    internal CharacterAssetMutation<FashionAbilityCommit> PlanMemory(CharacterAssetMutationContext source, Character character,
        uint operation, FashionWashRequest? wash, FashionChoiceRequest? choice, ushort preset, long now, WeaponAttributePercentages active)
    {
        var before = source.State.Inventory; var profile = source.State.Profile;
        if (profile.ClassMask != character.ClassId) throw new InvalidDataException("fashion-character-class-mismatch");
        var planned = PlanState(character, before, profile, operation, wash, choice, preset, now);
        var consumptions = planned.Consumption.ToDictionary(c => c.Before.InstanceId);
        var after = new InventorySnapshot(before.Containers, before.Items.Where(item =>
                !consumptions.TryGetValue(item.InstanceId, out var consumed) || consumed.Remaining != 0)
            .Select(item => consumptions.TryGetValue(item.InstanceId, out var consumed) ? item with { Quantity = consumed.Remaining } : item).ToArray());
        var durable = profile with { FashionAbilities = planned.State };
        ulong? gold = null;
        if (planned.Fee is { } cost)
        {
            var balances = profile.ExtendedProperties.ToDictionary();
            gold = CharacterCurrencyStore.PreviewDebit(balances.GetValueOrDefault((ushort)1), cost); balances[1] = gold.Value;
            durable = durable with { ExtendedProperties = balances };
        }
        durable = weapons.ProjectSnapshot(durable, after).Profile;
        var equipment = weapons.ProjectSnapshot(durable, after, active) with
            { Before = before, After = after, AttributesChanged = true, PersistentAttributesChanged = durable != profile };
        return new(after, durable, new(before, after, equipment.Profile, equipment, operation, planned.Ability, gold));
    }

    private (FashionAbilityState State, FashionAbility? Ability, ulong? Fee, IReadOnlyList<InventoryConsumption> Consumption) PlanState(
        Character character, InventorySnapshot before, CharacterInitialProfile profile, uint operation,
        FashionWashRequest? wash, FashionChoiceRequest? choice, ushort preset, long now)
    {
        var state = profile.FashionAbilities.Freeze();
        FashionAbility? changed = null; ulong? fee = null;
        var consumptions = new List<InventoryConsumption>();
        if (operation == 15 && wash is not null)
        {
            if (state.Entries.Any(e => e.PendingComboId != 0)) throw new InvalidDataException("fashion-pending-choice-required");
            InventoryItem Resolve(ushort slot, ushort group)
            {
                var bag = before.Containers.SingleOrDefault(c => c.Kind == InventoryContainerKind.Bag && c.GroupId == group)
                    ?? throw new InvalidDataException("fashion-material-bag-unavailable");
                return before.Items.SingleOrDefault(i => i.ContainerId == bag.Id && i.Slot == slot)
                    ?? throw new InvalidDataException("fashion-material-instance-missing");
            }
            var pattern = Resolve(wash.PatternSlot, wash.PatternGroup); var potion = Resolve(wash.PotionSlot, wash.PotionGroup);
            if (pattern.InstanceId == potion.InstanceId) throw new InvalidDataException("fashion-material-instances-overlap");
            var part = catalog.PatternPart(pattern.TemplateId); var policy = catalog.Wash(potion.TemplateId, part, pattern.TemplateId);
            // Validate both expected counts before consuming either instance.
            if (pattern.Quantity < policy.PatternCount || potion.Quantity < policy.PotionCount)
                throw new InvalidDataException("fashion-material-quantity-insufficient");
            changed = state.Entries.SingleOrDefault(e => e.Preset == state.SelectedPreset && e.Part == part && e.Tier == policy.Tier)
                ?? new(state.SelectedPreset, part, policy.Tier);
            changed = changed with { PendingComboId = catalog.Draw(policy) };
            fee = policy.Gold;
            consumptions.Add(InventoryConsumptionStore.PlanInstance(character.Id, pattern, policy.PatternCount));
            consumptions.Add(InventoryConsumptionStore.PlanInstance(character.Id, potion, policy.PotionCount));
            state = Replace(state, changed);
        }
        else if (operation == 17 && choice is not null)
        {
            changed = state.Entries.SingleOrDefault(e => e.Preset == state.SelectedPreset && e.Part == choice.Part && e.Tier == choice.Tier);
            if (changed is not { PendingComboId: > 0 }) throw new InvalidDataException("fashion-choice-no-current-candidate");
            changed = changed with { ComboId = choice.Accept ? changed.PendingComboId : changed.ComboId, PendingComboId = 0 };
            state = Replace(state, changed);
        }
        else if (operation == 26)
        {
            if (preset > 4 || now < state.SwitchReadyUtcMs || state.Entries.Any(e => e.PendingComboId != 0))
                throw new InvalidDataException("fashion-switch-invalid-busy-or-cooldown");
            state = state with { SelectedPreset = preset, SwitchReadyUtcMs = checked(now + 1000) };
        }
        else throw new InvalidDataException("fashion-operation-unmapped");
        return (state.Freeze(), changed, fee, consumptions);
    }

}
