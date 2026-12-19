using Impact.Server.Domain;
using Impact.Persistence.Contracts;

namespace Impact.Server.Persistence;

public sealed partial class InventoryStore(BusinessDatabaseTarget databasePath, Func<uint, ItemDefinition?> definitions,
    ClientData.ClientEquipmentScoreCatalog? scoreCatalog = null)
{
    internal BusinessDatabaseTarget DatabasePath => databasePath;
    public ItemDefinition? GetDefinition(uint templateId) => definitions(templateId);

    public InventorySnapshot EnsureInitial(long accountId, long characterId, string profileKey,
        IReadOnlyList<InventoryContainer> containers, IReadOnlyList<InitialInventoryItem> items)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(profileKey);
        if (databasePath.Archive is { } archive)
            return archive.Invoke<InventorySnapshot>(ArchiveBusinessOperation.InventoryInitialize,
                new { profileKey, containers, items }, accountId, characterId);
        using var connection = BusinessDatabase.OpenForCharacter(databasePath, characterId);
        using var transaction = connection.BeginTransaction();
        BusinessDatabase.RequireOwner(connection, transaction, accountId, characterId);
        var result = EnsureInitial(connection, transaction, characterId, profileKey, containers, items, []);
        transaction.Commit();
        return result;
    }

    internal InventorySnapshot EnsureInitial(BusinessConnection connection, BusinessTransaction transaction, long characterId,
        string profileKey, IReadOnlyList<InventoryContainer> containers, IReadOnlyList<InitialInventoryItem> items,
        IReadOnlyList<InventoryContainer> additionalContainers)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(profileKey);
        using var initialized = Command(connection, transaction,
            "SELECT EXISTS(SELECT 1 FROM inventory_initialization WHERE character_id=@character);", characterId);
        if ((long)initialized.ExecuteScalar()! == 0)
        {
            if (containers.Count == 0 || containers.Select(c => c.Id).Distinct().Count() != containers.Count)
                throw new InvalidDataException("Invalid initial inventory containers.");
            foreach (var container in containers)
            {
                if (container.Capacity == 0) throw new InvalidDataException("Inventory capacity must be positive.");
                using var insert = Command(connection, transaction,
                    "INSERT INTO inventory_containers VALUES(@character,@container,@capacity,@kind,@group);", characterId);
                insert.Parameters.AddWithValue("@container", container.Id);
                insert.Parameters.AddWithValue("@capacity", container.Capacity);
                insert.Parameters.AddWithValue("@kind", (int)container.Kind);
                insert.Parameters.AddWithValue("@group", container.GroupId);
                insert.ExecuteNonQuery();
            }
            foreach (var item in items)
            {
                var container = containers.SingleOrDefault(c => c.Id == item.ContainerId);
                if (container is null || item.Slot >= container.Capacity)
                    throw new InvalidDataException("Initial inventory item has no valid slot.");
                var definition = Definition(item.TemplateId);
                if (item.Quantity < 1 || item.Quantity > definition.MaxStack || item.Quantity > ushort.MaxValue)
                    throw new InvalidDataException("Initial inventory quantity exceeds its definition.");
                Insert(connection, transaction, ItemLifetime.Acquire(InventoryItemFactory.CreateBase(definition, characterId),
                    definition, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()) with
                {
                    ContainerId = item.ContainerId, Slot = item.Slot, Quantity = item.Quantity,
                    BindFlags = item.BindFlags,
                    Field58 = definition.WireUsesDurability ? ItemDurability.InitialMaximum(definition) : item.Field58
                });
            }
            using var mark = Command(connection, transaction,
                "INSERT INTO inventory_initialization(character_id,profile_key) VALUES(@character,@key);", characterId);
            mark.Parameters.AddWithValue("@key", profileKey);
            mark.ExecuteNonQuery();
        }
        RepairDurabilityMaxima(connection, transaction, characterId);
        var snapshot = Read(connection, transaction, characterId);
        var changed = false;
        foreach (var container in additionalContainers)
            changed |= EnsureContainer(connection, transaction, characterId, container, snapshot.Containers);
        return changed ? Read(connection, transaction, characterId) : snapshot;
    }

    public InventorySnapshot Get(long accountId, long characterId)
    {
        if (databasePath.Assets?.TryRead(accountId, characterId, out var memory) == true)
            return memory!.Inventory;
        if (databasePath.Archive is { } archive)
            return archive.Invoke<InventorySnapshot>(ArchiveBusinessOperation.InventoryLoad, new { }, accountId, characterId);
        using var connection = BusinessDatabase.Open(databasePath);
        using var transaction = connection.BeginTransaction(deferred: true, readOnly: true);
        BusinessDatabase.RequireOwner(connection, transaction, accountId, characterId);
        var result = Read(connection, transaction, characterId);
        transaction.Commit();
        return result;
    }

    // Repairs only structurally invalid maxima from the earlier local item creators.
    // Wear, qualities, combinations, bindings, slots and instance IDs are never rerolled.
    public int RepairDurabilityMaxima(long accountId, long characterId)
    {
        if (databasePath.Archive is { } archive)
            return archive.Invoke<int>(ArchiveBusinessOperation.InventoryRepairDurability, new { }, accountId, characterId);
        using var connection = BusinessDatabase.OpenForCharacter(databasePath, characterId);
        using var transaction = connection.BeginTransaction();
        BusinessDatabase.RequireOwner(connection, transaction, accountId, characterId);
        var changed = RepairDurabilityMaxima(connection, transaction, characterId);
        transaction.Commit();
        return changed;
    }

    private int RepairDurabilityMaxima(BusinessConnection connection, BusinessTransaction transaction, long characterId)
    {
        var changed = 0;
        foreach (var item in Read(connection, transaction, characterId).Items)
        {
            if (!NeedsDurabilityRepair(item, out var maximum)) continue;
            using var update = Command(connection, transaction,
                "UPDATE inventory_items SET field58=@max WHERE character_id=@character AND instance_id=@instance;", characterId);
            update.Parameters.AddWithValue("@max", maximum);
            update.Parameters.AddWithValue("@instance", item.InstanceId);
            changed += update.ExecuteNonQuery();
        }
        return changed;
    }

    internal bool NeedsDurabilityRepair(InventorySnapshot snapshot) => snapshot.Items.Any(i => NeedsDurabilityRepair(i, out _));
    private bool NeedsDurabilityRepair(InventoryItem item, out int maximum)
    {
        maximum = 0;
        var definition = definitions(item.TemplateId);
        if (definition is not { WireUsesDurability: true }) return false;
        maximum = ItemDurability.InitialMaximum(definition);
        return maximum <= short.MaxValue && item.Durability <= maximum
            && !(item.Field58 > 0 && item.Field58 <= short.MaxValue && item.Durability <= item.Field58);
    }

    internal static bool NeedsContainers(BusinessConnection connection, BusinessTransaction transaction, long characterId,
        IReadOnlyList<InventoryContainer> containers, IReadOnlyList<InventoryContainer> existing)
    {
        var changed = false;
        foreach (var container in containers)
            changed |= EnsureContainer(connection, transaction, characterId, container, existing, preview: true);
        return changed;
    }

    // Add a server-declared container for existing characters without touching their
    // one-time starter mark, item instances or stored slots. Never remap a wire group.
    public InventorySnapshot EnsureContainer(long accountId, long characterId, InventoryContainer container)
    {
        if (databasePath.Archive is { } archive)
            return archive.Invoke<InventorySnapshot>(ArchiveBusinessOperation.InventoryEnsureContainer, new { container }, accountId, characterId);
        using var connection = BusinessDatabase.OpenForCharacter(databasePath, characterId);
        using var transaction = connection.BeginTransaction();
        BusinessDatabase.RequireOwner(connection, transaction, accountId, characterId);
        var existing = Read(connection, transaction, characterId).Containers;
        EnsureContainer(connection, transaction, characterId, container, existing);
        var result = Read(connection, transaction, characterId);
        transaction.Commit();
        return result;
    }

    private static bool EnsureContainer(BusinessConnection connection, BusinessTransaction transaction, long characterId,
        InventoryContainer container, IReadOnlyList<InventoryContainer> existing, bool preview = false)
    {
        if (container.Capacity == 0 || !Enum.IsDefined(container.Kind) ||
            container.Kind == InventoryContainerKind.Equipment && (container.Capacity > 32 || container.GroupId > sbyte.MaxValue))
            throw new InvalidDataException("Invalid declared inventory container.");
        var byId = existing.SingleOrDefault(value => value.Id == container.Id);
        var byGroup = existing.SingleOrDefault(value => value.Kind == container.Kind && value.GroupId == container.GroupId);
        if (byId is not null || byGroup is not null)
        {
            if (byId != container || byGroup != container)
                throw new InvalidDataException("Declared inventory container conflicts with its persisted ID or wire group.");
            return false;
        }
        else
        {
            if (preview) return true;
            using var insert = Command(connection, transaction,
                "INSERT INTO inventory_containers VALUES(@character,@container,@capacity,@kind,@group);", characterId);
            insert.Parameters.AddWithValue("@container", container.Id);
            insert.Parameters.AddWithValue("@capacity", container.Capacity);
            insert.Parameters.AddWithValue("@kind", (int)container.Kind);
            insert.Parameters.AddWithValue("@group", container.GroupId);
            insert.ExecuteNonQuery();
            return true;
        }
    }

    // Source and target are server slots. Quantity zero means the entire source stack.
    public InventorySnapshot Move(long accountId, long characterId, InventorySlot source, InventorySlot target, int quantity = 0) =>
        MoveResolved(accountId, characterId, source, target, quantity).Snapshot;

    // .58 automatic equipment requests use target slot 65535. Resolve only known equipment
    // definitions under this transaction; the acknowledgement must carry the resolved slot.
    public InventoryMoveResult MoveResolved(long accountId, long characterId, InventorySlot source, InventorySlot target,
        int quantity = 0) => MoveResolvedCore(accountId, characterId, source, target, quantity, false);

    // .58 0x1404BFCB0 emits kind0/groupFFFF/slotFFFF for right-click unequip.
    // Choose an empty bag slot in this same transaction; a full bag cannot delete equipment.
    public InventoryMoveResult MoveToAnyBag(long accountId, long characterId, InventorySlot source) =>
        MoveResolvedCore(accountId, characterId, source, default, 0, true);

    private InventoryMoveResult MoveResolvedCore(long accountId, long characterId, InventorySlot source,
        InventorySlot target, int quantity, bool automaticUnequip)
        => MoveResolved(accountId, characterId, _ => (source, target), automaticUnequip, quantity);

    internal InventoryMoveResult MoveResolved(long accountId, long characterId,
        Func<InventorySnapshot, (InventorySlot Source, InventorySlot Target)> resolve, bool automaticUnequip,
        int quantity = 0, PlayerWeaponResourceStore? attributes = null,
        Func<CharacterInitialProfile, uint>? healthProjection = null,
        WeaponAttributePercentages? activeAttributePercentages = null, bool requireEquipmentReceipt = false,
        Action<CharacterInitialProfile, Action>? commitMemory = null)
    {
        if (requireEquipmentReceipt && attributes is null) throw new ArgumentNullException(nameof(attributes));
        if (attributes is not null && !databasePath.SameDatabase(attributes.DatabasePath))
            throw new InvalidDataException("Equipment move and attributes must share the business transaction.");
        if (databasePath.Assets is { } assets)
            return MoveInMemory(assets, accountId, characterId, resolve, automaticUnequip, quantity, attributes,
                healthProjection, activeAttributePercentages, requireEquipmentReceipt, commitMemory);
        using var connection = BusinessDatabase.OpenForCharacter(databasePath, characterId);
        using var transaction = connection.BeginTransaction();
        var state = new CharacterAssetReadContext(connection, transaction, accountId, characterId);
        var before = state.Inventory;
        var (source, target) = resolve(before);
        var result = MoveInTransaction(connection, transaction, characterId, source, target, quantity, automaticUnequip, before);
        var changed = ChangesCombatEquipment(before, result.Snapshot);
        state.AfterInventoryWrite(result.Snapshot);
        var equipmentReceipt = changed || requireEquipmentReceipt
            ? attributes?.RecalculateInTransaction(state, activeAttributePercentages, healthProjection) : null;
        transaction.Commit();
        return result with { Before = before, EquipmentReceipt = equipmentReceipt };
    }

    private InventoryMoveResult MoveInTransaction(BusinessConnection connection, BusinessTransaction transaction,
        long characterId, InventorySlot source, InventorySlot target, int quantity, bool automaticUnequip,
        InventorySnapshot? current = null)
    {
        current ??= Read(connection, transaction, characterId);
        if (current.Containers.Any(c => c.Kind == InventoryContainerKind.BagExpansion
            && (c.Id == source.ContainerId || !automaticUnequip && c.Id == target.ContainerId)))
        {
            var personal = current.Containers.Any(c => c.Kind == InventoryContainerKind.BagExpansion && c.GroupId == 4
                && (c.Id == source.ContainerId || !automaticUnequip && c.Id == target.ContainerId));
            var result = BagExpansionInventory.Move(current, characterId, source, target, automaticUnequip, quantity, GetDefinition,
                personal ? InventoryContainerKind.Bank : InventoryContainerKind.Bag,
                InventoryContainerKind.BagExpansion, personal ? (ushort)4 : (ushort)0);
            ApplyAssetSnapshot(connection, transaction, characterId, current, result.Snapshot);
            return result;
        }
        return MoveCore(current, characterId, source, target, quantity, automaticUnequip,
            (container, slot, item) => ValidateEquipment(connection, transaction, container, slot, item),
            (container, snapshot, definition) => ResolveEquipmentSlot(connection, transaction, container, snapshot, definition, characterId),
            (item, destination) => Relocate(connection, transaction, item, destination),
            (item, amount) => SetQuantity(connection, transaction, item, amount),
            item => Insert(connection, transaction, item), () => Read(connection, transaction, characterId));
    }

    // SQL compatibility and online memory proposals share the exact same move,
    // split, merge, swap and automatic-slot algorithm. Adapters own publication.
    private InventoryMoveResult MoveCore(InventorySnapshot snapshot, long characterId,
        InventorySlot source, InventorySlot target, int quantity, bool automaticUnequip,
        Action<InventoryContainer, ushort, InventoryItem> validateEquipment,
        Func<InventoryContainer, InventorySnapshot, ItemDefinition, ushort> resolveEquipmentSlot,
        Action<InventoryItem, InventorySlot> relocate, Action<InventoryItem, int> setQuantity,
        Func<InventoryItem, InventoryItem> insert, Func<InventorySnapshot> readAfter)
    {
        var sourceContainer = ValidateSlot(snapshot, source);
        var item = snapshot.Items.SingleOrDefault(i => i.ContainerId == source.ContainerId && i.Slot == source.Slot)
            ?? throw new InventoryOperationException(InventoryError.EmptySource);
        if (item.CharacterId != characterId) throw new InvalidDataException("Inventory source owner differs.");
        if (automaticUnequip)
        {
            if (sourceContainer.Kind != InventoryContainerKind.Equipment || !Definition(item.TemplateId).AllowsEquipmentQuantity(item.Quantity))
                throw new InventoryOperationException(InventoryError.InvalidSlot);
            InventorySlot? empty = null;
            var occupied = snapshot.Items.Select(value => new InventorySlot(value.ContainerId, value.Slot)).ToHashSet();
            foreach (var bag in snapshot.Containers.Where(value => value.Kind == InventoryContainerKind.Bag)
                .OrderBy(value => value.GroupId).ThenBy(value => value.Id))
            {
                for (ushort slot = 0; slot < bag.Capacity; slot++)
                {
                    var candidate = new InventorySlot(bag.Id, slot);
                    if (occupied.Contains(candidate)) continue;
                    empty = candidate;
                    break;
                }
                if (empty is not null) break;
            }
            target = empty ?? throw new InventoryOperationException(InventoryError.StackFull);
        }
        if (target.Slot == ushort.MaxValue)
        {
            var automaticContainer = snapshot.Containers.SingleOrDefault(c => c.Id == target.ContainerId)
                ?? throw new InventoryOperationException(InventoryError.UnknownContainer);
            if (sourceContainer.Kind != InventoryContainerKind.Bag ||
                automaticContainer.Kind != InventoryContainerKind.Equipment || quantity != 0)
                throw new InventoryOperationException(InventoryError.InvalidSlot);
            var definition = Definition(item.TemplateId);
            var groupMatches = definition.EquipmentGroup == automaticContainer.GroupId
                || definition.EquipmentGroup == 0 && InventoryEquipmentScope.IsCombatEquipmentGroup(automaticContainer.GroupId);
            if (!groupMatches)
                throw new InventoryOperationException(InventoryError.EquipmentUnverified);
            var equipmentSlot = resolveEquipmentSlot(automaticContainer, snapshot, definition);
            target = target with { Slot = equipmentSlot };
        }
        var targetContainer = ValidateSlot(snapshot, target);
        var amount = quantity == 0 ? item.Quantity : quantity;
        if (amount < 1 || amount > item.Quantity) throw new InventoryOperationException(InventoryError.InvalidQuantity);
        if (source == target) return new(snapshot, source, target);
        var other = snapshot.Items.SingleOrDefault(i => i.ContainerId == target.ContainerId && i.Slot == target.Slot);
        if (other is not null && other.CharacterId != characterId) throw new InvalidDataException("Inventory target owner differs.");
        validateEquipment(targetContainer, target.Slot, item);
        if (other is not null) validateEquipment(sourceContainer, source.Slot, other);
        if (targetContainer.Kind == InventoryContainerKind.Equipment
            && InventoryEquipmentScope.IsCombatEquipmentPage(targetContainer.GroupId)
            && sourceContainer.GroupId != InventoryEquipmentScope.LockedEquipmentGroup)
        {
            var lockedContainer = snapshot.Containers.SingleOrDefault(c =>
                c.Kind == InventoryContainerKind.Equipment && c.GroupId == InventoryEquipmentScope.LockedEquipmentGroup);
            if (lockedContainer is not null && snapshot.Items.Any(i => i.ContainerId == lockedContainer.Id && i.Slot == target.Slot))
                throw new InventoryOperationException(InventoryError.InvalidSlot);
        }
        if (targetContainer.Kind == InventoryContainerKind.Equipment
            && targetContainer.GroupId == InventoryEquipmentScope.LockedEquipmentGroup)
        {
            var pageContainers = snapshot.Containers
                .Where(c => c.Kind == InventoryContainerKind.Equipment
                    && InventoryEquipmentScope.IsCombatEquipmentPage(c.GroupId)
                    && c.Id != sourceContainer.Id)
                .Select(c => c.Id).ToHashSet();
            var conflicts = snapshot.Items
                .Where(i => pageContainers.Contains(i.ContainerId) && i.Slot == target.Slot)
                .ToArray();
            if (conflicts.Length > 0)
            {
                var occupied = snapshot.Items.Select(value => new InventorySlot(value.ContainerId, value.Slot)).ToHashSet();
                occupied.Add(source);
                var bags = snapshot.Containers.Where(value => value.Kind == InventoryContainerKind.Bag)
                    .OrderBy(value => value.GroupId).ThenBy(value => value.Id).ToArray();
                var destinations = new List<(InventoryItem Conflict, InventorySlot Slot)>(conflicts.Length);
                foreach (var conflict in conflicts)
                {
                    InventorySlot? empty = null;
                    foreach (var bag in bags)
                    {
                        for (ushort slot = 0; slot < bag.Capacity; slot++)
                        {
                            var candidate = new InventorySlot(bag.Id, slot);
                            if (occupied.Contains(candidate)) continue;
                            empty = candidate;
                            occupied.Add(candidate);
                            break;
                        }
                        if (empty is not null) break;
                    }
                    if (empty is null) throw new InventoryOperationException(InventoryError.StackFull);
                    destinations.Add((conflict, empty.Value));
                }
                foreach (var (conflict, slot) in destinations) relocate(conflict, slot);
            }
        }
        if (other is null)
        {
            if (amount == item.Quantity) relocate(item, target);
            else
            {
                setQuantity(item, item.Quantity - amount);
                insert(item with
                {
                    InstanceId = 0,
                    ContainerId = target.ContainerId,
                    Slot = target.Slot,
                    Quantity = amount
                });
            }
        }
        else if (Compatible(item, other) && Definition(item.TemplateId).MaxStack > 1)
        {
            var limit = Math.Min(ushort.MaxValue, Definition(item.TemplateId).MaxStack);
            var available = limit - other.Quantity;
            if (available <= 0 || (quantity != 0 && amount > available))
                throw new InventoryOperationException(InventoryError.StackFull);
            if (quantity == 0) amount = Math.Min(amount, available);
            setQuantity(other, other.Quantity + amount);
            setQuantity(item, item.Quantity - amount);
        }
        else
        {
            if (amount != item.Quantity) throw new InventoryOperationException(InventoryError.IncompatibleItems);
            // 65535 is outside every legal capacity (legal slot < capacity). It exists only within this transaction.
            relocate(item, new InventorySlot(source.ContainerId, ushort.MaxValue));
            relocate(other, source);
            relocate(item, target);
        }
        var result = readAfter();
        return new(result, source, target);
    }

    // V15 Mission55E7F0 -> Zone8EFF80 -> EquipItemsFromInventory9EB4A0:
    // equip owned templates, never create a missing item. Share native move,
    // requirements, swap and slot resolution in one transaction for the list.
    public InventorySnapshot EquipOwnedTemplates(long account, long character, IReadOnlyList<uint> templates)
    {
        if (databasePath.Assets is not null)
            throw new InvalidOperationException("Online task equipment must use its atomic character/scene proposal.");
        using var db = BusinessDatabase.Open(databasePath); using var tx = db.BeginTransaction(deferred: false);
        var after = EquipOwnedTemplates(db, tx, account, character, templates);
        tx.Commit(); return after;
    }

    internal InventorySnapshot EquipOwnedTemplates(BusinessConnection db, BusinessTransaction tx,
        long account, long character, IReadOnlyList<uint> templates)
    {
        BusinessDatabase.RequireOwner(db, tx, account, character);
        return EquipOwnedTemplatesCore(Read(db, tx, character), templates,
            (current, source, target) => MoveInTransaction(db, tx, character, source, target, 0, false, current).Snapshot);
    }

    private InventorySnapshot EquipOwnedTemplatesCore(InventorySnapshot initial, IReadOnlyList<uint> templates,
        Func<InventorySnapshot, InventorySlot, InventorySlot, InventorySnapshot> move)
    {
        var current = initial;
        foreach (var id in templates.Distinct())
        {
            var equipped = current.Containers.Where(c => c.Kind == InventoryContainerKind.Equipment).Select(c => c.Id).ToHashSet();
            if (current.Items.Any(i => i.TemplateId == id && equipped.Contains(i.ContainerId))) continue;
            var bags = current.Containers.Where(c => c.Kind == InventoryContainerKind.Bag).Select(c => c.Id).ToHashSet();
            var item = current.Items.Where(i => i.TemplateId == id && bags.Contains(i.ContainerId)).OrderBy(i => i.Slot).FirstOrDefault();
            if (item is null) continue;
            var definition = Definition(id);
            var equipment = current.Containers.SingleOrDefault(c => c.Kind == InventoryContainerKind.Equipment && c.GroupId == definition.EquipmentGroup)
                ?? throw new InventoryOperationException(InventoryError.UnknownContainer);
            current = move(current, new(item.ContainerId, item.Slot), new(equipment.Id, ushort.MaxValue));
        }
        return current;
    }

    public InventorySnapshot Discard(long accountId, long characterId, InventorySlot source, int quantity)
    {
        if (databasePath.Assets is { } assets)
            return assets.Mutate<InventorySnapshot>(accountId, characterId, context =>
            {
                var after = PlanDiscard(context.State.Inventory, characterId, source, quantity);
                return new(after, context.State.Profile, after);
            });
        using var connection = BusinessDatabase.OpenForCharacter(databasePath, characterId);
        using var transaction = connection.BeginTransaction();
        BusinessDatabase.RequireOwner(connection, transaction, accountId, characterId);
        var snapshot = Read(connection, transaction, characterId);
        var result = PlanDiscard(snapshot, characterId, source, quantity);
        var item = snapshot.Items.Single(i => i.ContainerId == source.ContainerId && i.Slot == source.Slot);
        SetQuantity(connection, transaction, item, result.Items.SingleOrDefault(i => i.InstanceId == item.InstanceId)?.Quantity ?? 0);
        transaction.Commit();
        return result;
    }

    private ItemDefinition Definition(uint templateId) => definitions(templateId)
        ?? throw new InvalidDataException($"Unknown item definition {templateId}.");

    // Called inside the mall order's transaction: failure rolls back both partial stacks and claim state.
    internal InventorySnapshot AddItems(BusinessConnection connection, BusinessTransaction transaction,
        long characterId, uint templateId, int quantity)
    {
        var definition = Definition(templateId);
        return AddDelivery(connection, transaction, characterId, quantity,
            InventoryItemFactory.CreateBase(definition, characterId));
    }

    internal InventorySnapshot AddItems(BusinessConnection connection, BusinessTransaction transaction,
        long characterId, int quantity, InventoryItem prototype) =>
        AddDelivery(connection, transaction, characterId, quantity, prototype);

    internal InventorySnapshot AddItems(BusinessConnection connection, BusinessTransaction transaction,
        long characterId, int quantity, InventoryItem prototype, InventorySnapshot current) =>
        AddDelivery(connection, transaction, characterId, quantity, prototype, current);

    // Only for an owned, uninterrupted reward transaction. This snapshot never
    // escapes into a session cache; other inventory writers use the usual entry.
    internal RewardBatch BeginRewardBatch(BusinessConnection connection, BusinessTransaction transaction, long characterId)
        => new(this, connection, transaction, characterId);

    internal sealed class RewardBatch
    {
        private readonly InventoryStore store;
        private readonly BusinessConnection connection;
        private readonly BusinessTransaction transaction;
        private readonly long character;
        internal InventorySnapshot Snapshot { get; private set; }
        internal RewardBatch(InventoryStore store, BusinessConnection connection, BusinessTransaction transaction, long character)
        {
            this.store = store; this.connection = connection; this.transaction = transaction; this.character = character;
            Snapshot = ReadSnapshot(connection, transaction, character);
        }
        internal void AddItems(InventoryItem item)
        {
            transaction.RequireActive();
            // Assignment happens only on success. DeliverOrDrop rolls back a
            // failed partial merge before the batch continues with this snapshot.
            Snapshot = store.AddDelivery(connection, transaction, character, item.Quantity, item, Snapshot);
        }
    }

    private InventorySnapshot AddDelivery(BusinessConnection connection, BusinessTransaction transaction,
        long characterId, int quantity, InventoryItem prototype, InventorySnapshot? current = null)
    {
        var plan = InventoryDeliveryPlanner.Plan(current ?? ReadSnapshot(connection, transaction, characterId),
            Definition(prototype.TemplateId), quantity, prototype with { CharacterId = characterId }, definitions);
        var updated = plan.After.Items.ToList();
        foreach (var change in plan.Changes)
            if (change.Before is { } before) SetQuantity(connection, transaction, before, change.After.Quantity);
            else
            {
                var inserted = Insert(connection, transaction, change.After);
                updated[updated.FindIndex(i => i.ContainerId == change.After.ContainerId && i.Slot == change.After.Slot)] = inserted;
            }
        return new(plan.After.Containers, updated.ToArray());
    }

    internal static void ApplyDeferredDelivery(BusinessConnection connection, BusinessTransaction transaction,
        long character, InventorySnapshot before, InventorySnapshot after)
    {
        if (!before.Containers.SequenceEqual(after.Containers)) throw new InvalidDataException("Deferred delivery changed container definitions.");
        var original = before.Items.ToDictionary(i => i.InstanceId);
        foreach (var removed in before.Items.Where(i => !after.Items.Any(a => a.InstanceId == i.InstanceId)))
            InventoryConsumptionStore.ConsumeInstance(connection, transaction, character, removed, removed.Quantity);
        foreach (var item in after.Items)
        {
            if (item.CharacterId != character || item.InstanceId <= 0) throw new InvalidDataException("Deferred instance ownership/identity differs.");
            if (!original.TryGetValue(item.InstanceId, out var prior)) Insert(connection, transaction, item, explicitId: true);
            else if (prior != item)
            {
                if (prior with { Quantity = item.Quantity, Durability = item.Durability } != item
                    || item.Quantity <= 0 || item.Durability > prior.Durability)
                    throw new InvalidDataException("Deferred ordinary assets changed unsupported item fields.");
                var current = prior;
                if (item.Quantity < prior.Quantity)
                {
                    InventoryConsumptionStore.ConsumeInstance(connection, transaction, character, prior, prior.Quantity - item.Quantity);
                    current = prior with { Quantity = item.Quantity };
                }
                else if (item.Quantity != prior.Quantity)
                { SetQuantity(connection, transaction, prior, item.Quantity); current = prior with { Quantity = item.Quantity }; }
                if (item.Durability != prior.Durability)
                    PlayerWeaponResourceStore.SaveDurability(connection, transaction, character, current, item.Durability);
            }
        }
    }

    internal static InventorySnapshot ReadSnapshot(BusinessConnection connection, BusinessTransaction transaction,
        long characterId)
    {
        transaction.LockCharacter(characterId);
        return Read(connection, transaction, characterId);
    }

    // GM can inspect pre-strengthening business databases without migrating a running server's store.
    internal static InventorySnapshot ReadPersistedSnapshot(BusinessConnection connection, BusinessTransaction transaction,
        long characterId, bool strengthening)
    {
        using var schema = connection.CreateCommand();
        schema.Transaction = transaction;
        schema.CommandText = schema.IsPostgres ? "SELECT source_schema_version FROM runtime_migration WHERE singleton=1 AND status='ready';" : "PRAGMA user_version;";
        bool qualities = (long)schema.ExecuteScalar()! >= 9;
        schema.CommandText = schema.IsPostgres ? "SELECT CASE WHEN to_regclass('inventory_enchantments') IS NULL THEN 0 ELSE 1 END;"
            : "SELECT count(*) FROM sqlite_master WHERE type='table' AND name='inventory_enchantments';";
        bool enchantments = Convert.ToInt64(schema.ExecuteScalar()) != 0;
        schema.CommandText = schema.IsPostgres ? "SELECT CASE WHEN to_regclass('inventory_item_lifetimes') IS NULL THEN 0 ELSE 1 END;"
            : "SELECT count(*) FROM sqlite_master WHERE type='table' AND name='inventory_item_lifetimes';";
        bool lifetimes = Convert.ToInt64(schema.ExecuteScalar()) != 0;
        return Read(connection, transaction, characterId, strengthening, qualities, enchantments, lifetimes);
    }

    private void ValidateEquipment(BusinessConnection connection, BusinessTransaction transaction,
        InventoryContainer container, ushort slot, InventoryItem item)
    {
        if (container.Kind != InventoryContainerKind.Equipment) return;
        var definition = Definition(item.TemplateId);
        ValidateEquipmentDefinition(container, slot, item, definition);
        using var command = Command(connection, transaction, """
            SELECT class_id,coalesce(level,1),appearance,coalesce(secondary_class_mask,0)
            FROM characters LEFT JOIN character_progress ON character_id=characters.id WHERE characters.id=@character;
            """, item.CharacterId);
        using var reader = command.ExecuteReader();
        if (!reader.Read()) throw new InventoryOperationException(InventoryError.RequirementNotMet);
        var classMask = checked((uint)reader.GetInt32(0));
        var secondaryMask = checked((uint)reader.GetInt64(3));
        var level = reader.GetInt32(1);
        var bodyType = definition.BodyTypeMask is not null ? CharacterBodyType.Read(reader.GetFieldValue<byte[]>(2)) : (uint?)null;
        ValidateEquipmentRequirements(container, slot, definition, classMask, secondaryMask, level, bodyType);
        reader.Close();
        EquipmentQualificationStore.Validate(connection, transaction, definition, item.CharacterId, scoreCatalog);
    }

    private static void ValidateEquipmentDefinition(InventoryContainer container, ushort slot, InventoryItem item, ItemDefinition definition)
    {
        var groupMatches = definition.EquipmentGroup == container.GroupId
            || definition.EquipmentGroup == 0 && InventoryEquipmentScope.IsCombatEquipmentGroup(container.GroupId);
        if (!groupMatches || !definition.AllowsEquipmentSlot(slot) || !definition.AllowsEquipmentQuantity(item.Quantity))
            throw new InventoryOperationException(InventoryError.EquipmentUnverified,
                definition.EquipmentIssue ?? $"client_id={item.TemplateId}, group={container.GroupId}, slot={slot}, quantity={item.Quantity}.");
    }

    private static void ValidateEquipmentRequirements(InventoryContainer container, ushort slot, ItemDefinition definition,
        uint classMask, uint secondaryMask, int level, uint? bodyType)
    {
        CharacterClassRules.ValidateSecondary(classMask, secondaryMask);
        // Native 0x140346990 checks the weapon family independently of column69.
        // A zero/unrestricted template mask must not allow another main weapon family.
        if (InventoryEquipmentScope.IsCombatEquipmentGroup(container.GroupId) && definition.ItemType is >= 7 and <= 27 &&
            (slot == 5 ? classMask : slot == 6 ? secondaryMask : 0) != (1u << (definition.ItemType - 7)))
            throw new InventoryOperationException(InventoryError.RequirementNotMet, requirement: EquipmentRequirementFailure.WeaponClass);
        var allowedClasses = classMask | secondaryMask;
        if (level < definition.RequiredLevel || definition.MaximumLevel != 0 && level > definition.MaximumLevel)
            throw new InventoryOperationException(InventoryError.RequirementNotMet, requirement: EquipmentRequirementFailure.Level);
        if (definition.RequiredClassMask != 0 && (definition.RequiredClassMask & allowedClasses) == 0 ||
            definition.CostumeWeaponClassMask != 0 && (definition.CostumeWeaponClassMask & allowedClasses) == 0)
            throw new InventoryOperationException(InventoryError.RequirementNotMet, requirement: EquipmentRequirementFailure.Class);
        if (definition.BodyTypeMask is { } bodyMask)
        {
            if (bodyType is null or > 3)
                throw new InventoryOperationException(InventoryError.EquipmentUnverified, $"client_id={definition.Id}: body-type qualification snapshot unavailable.");
            if ((bodyMask & (1 << (int)bodyType.Value)) == 0)
                throw new InventoryOperationException(InventoryError.RequirementNotMet, requirement: EquipmentRequirementFailure.BodyType);
        }
    }

    private static ushort ResolveEquipmentSlot(BusinessConnection connection, BusinessTransaction transaction,
        InventoryContainer container, InventorySnapshot snapshot, ItemDefinition definition, long characterId)
    {
        if (container.GroupId == 0 && definition.ItemType is >= 7 and <= 27)
        {
            using var command = Command(connection, transaction, """
                SELECT class_id,coalesce(secondary_class_mask,0)
                FROM characters LEFT JOIN character_progress ON character_id=characters.id WHERE characters.id=@character;
                """, characterId);
            using var reader = command.ExecuteReader();
            if (!reader.Read()) throw new InventoryOperationException(InventoryError.RequirementNotMet);
            var main = checked((uint)reader.GetInt64(0)); var secondary = checked((uint)reader.GetInt64(1));
            return ResolveEquipmentSlot(container, snapshot, definition, main, secondary);
        }
        return ResolveEquipmentSlot(container, snapshot, definition, 0, 0);
    }

    private static ushort ResolveEquipmentSlot(InventoryContainer container, InventorySnapshot snapshot,
        ItemDefinition definition, uint main, uint secondary)
    {
        var slot = definition.EquipmentSlot ?? throw new InventoryOperationException(InventoryError.EquipmentUnverified, definition.EquipmentIssue);
        if (container.GroupId == 0 && definition.ItemType is >= 7 and <= 27)
        {
            CharacterClassRules.ValidateSecondary(main, secondary);
            var family = 1u << (definition.ItemType - 7);
            if (main == family) return slot;
            if (secondary == family && definition.AlternateEquipmentSlot is { } subSlot) return subSlot;
            throw new InventoryOperationException(InventoryError.RequirementNotMet, requirement: EquipmentRequirementFailure.WeaponClass);
        }
        if (definition.AlternateEquipmentSlot is { } alternate &&
            snapshot.Items.Any(i => i.ContainerId == container.Id && i.Slot == slot) &&
            !snapshot.Items.Any(i => i.ContainerId == container.Id && i.Slot == alternate)) return alternate;
        return slot;
    }

    internal void ValidateEquipmentSnapshot(BusinessConnection connection, BusinessTransaction transaction, long characterId)
    {
        var current = Read(connection, transaction, characterId);
        foreach (var group in current.Containers.Where(c => c.Kind == InventoryContainerKind.Equipment))
            foreach (var item in current.Items.Where(i => i.ContainerId == group.Id))
                ValidateEquipment(connection, transaction, group, item.Slot, item);
    }

    private bool Compatible(InventoryItem left, InventoryItem right) =>
        InventoryDeliveryPlanner.Compatible(left, right, definitions);

    private static InventoryContainer ValidateSlot(InventorySnapshot snapshot, InventorySlot slot)
    {
        var container = snapshot.Containers.SingleOrDefault(c => c.Id == slot.ContainerId)
            ?? throw new InventoryOperationException(InventoryError.UnknownContainer);
        if (slot.Slot >= container.Capacity) throw new InventoryOperationException(InventoryError.InvalidSlot);
        return container;
    }

    private static InventoryItem Insert(BusinessConnection connection, BusinessTransaction transaction, InventoryItem item, bool explicitId = false)
    {
        using var insert = Command(connection, transaction, """
            INSERT INTO inventory_items(character_id,container_id,slot,template_id,quantity,durability,bind_flags,field58,
                strength_level,strength_potential,strength_multiplier,quality_code,attribute_quality,
                quality_combo0,quality_combo1,quality_combo2,quality_combo3)
            VALUES(@character,@container,@slot,@template,@quantity,@durability,@flags,@field58,@level,@potential,@multiplier,
                @quality,@attributes,@combo0,@combo1,@combo2,@combo3) RETURNING instance_id;
            """, item.CharacterId);
        if (explicitId)
        {
            insert.CommandText = insert.CommandText.Replace("INSERT INTO inventory_items(", "INSERT INTO inventory_items(instance_id,", StringComparison.Ordinal)
                .Replace("VALUES(@character", "VALUES(@instance,@character", StringComparison.Ordinal);
            insert.Parameters.AddWithValue("@instance", item.InstanceId);
        }
        AddItemValues(insert, item);
        var created = item with { InstanceId = Convert.ToInt64(insert.ExecuteScalar()) };
        if (created.Enchantments is not null) ItemEnchantmentPersistence.Write(connection, transaction, created);
        if (created.ExpiresUtcSeconds != 0) ItemLifetimePersistence.Write(connection, transaction, created);
        return created;
    }

    private static void Relocate(BusinessConnection connection, BusinessTransaction transaction, InventoryItem item, InventorySlot target)
    {
        using var update = Command(connection, transaction,
            "UPDATE inventory_items SET container_id=@container,slot=@slot WHERE instance_id=@instance AND character_id=@character;", item.CharacterId);
        update.Parameters.AddWithValue("@container", target.ContainerId);
        update.Parameters.AddWithValue("@slot", target.Slot);
        update.Parameters.AddWithValue("@instance", item.InstanceId);
        if (update.ExecuteNonQuery() != 1) throw new InvalidDataException("Inventory instance disappeared.");
    }

    private static void SetQuantity(BusinessConnection connection, BusinessTransaction transaction, InventoryItem item, int quantity)
    {
        using var update = Command(connection, transaction, quantity == 0
            ? "DELETE FROM inventory_items WHERE instance_id=@instance AND character_id=@character;"
            : "UPDATE inventory_items SET quantity=@quantity WHERE instance_id=@instance AND character_id=@character;", item.CharacterId);
        update.Parameters.AddWithValue("@instance", item.InstanceId);
        update.Parameters.AddWithValue("@quantity", quantity);
        if (update.ExecuteNonQuery() != 1) throw new InvalidDataException("Inventory instance disappeared.");
    }

    private static BusinessCommand Command(BusinessConnection connection, BusinessTransaction transaction, string sql, long characterId)
    {
        var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = sql;
        command.Parameters.AddWithValue("@character", characterId);
        return command;
    }

    private static InventorySnapshot Read(BusinessConnection connection, BusinessTransaction transaction, long characterId,
        bool strengthening = true, bool qualities = true, bool enchantments = true, bool lifetimes = true)
    {
        var containers = new List<InventoryContainer>();
        using (var command = Command(connection, transaction,
            "SELECT container_id,capacity,kind,group_id FROM inventory_containers WHERE character_id=@character ORDER BY container_id;", characterId))
        using (var reader = command.ExecuteReader())
            while (reader.Read()) containers.Add(new InventoryContainer((ushort)reader.GetInt32(0),
                (ushort)reader.GetInt32(1), (InventoryContainerKind)reader.GetInt32(2), (ushort)reader.GetInt32(3)));
        var items = new List<InventoryItem>();
        using (var command = Command(connection, transaction,
            "SELECT instance_id,container_id,slot,template_id,quantity,durability,bind_flags,field58," +
            (strengthening ? "strength_level,strength_potential,strength_multiplier" : "0,0,1.0") +
            (qualities ? ",quality_code,attribute_quality,quality_combo0,quality_combo1,quality_combo2,quality_combo3" : ",NULL,NULL,NULL,NULL,NULL,NULL") +
            " FROM inventory_items WHERE character_id=@character ORDER BY container_id,slot;", characterId))
        using (var reader = command.ExecuteReader())
            while (reader.Read()) items.Add(new InventoryItem(reader.GetInt64(0), characterId,
                (ushort)reader.GetInt32(1), (ushort)reader.GetInt32(2), (uint)reader.GetInt64(3), reader.GetInt32(4),
                (ushort)reader.GetInt32(5), (byte)reader.GetInt32(6), (ushort)reader.GetInt32(7))
            {
                StrengthLevel = (byte)reader.GetInt32(8),
                StrengthPotential = (ushort)reader.GetInt32(9),
                StrengthMultiplier = (float)reader.GetDouble(10),
                QualityCode = reader.IsDBNull(11) ? null : (ushort)reader.GetInt32(11),
                AttributeQuality = reader.IsDBNull(12) ? null : ItemAttributeQuality.FromPacked((ulong)reader.GetInt64(12)),
                QualityCombos = reader.IsDBNull(13) ? null : new ItemQualityCombos(
                    ItemQualityCombo.FromPacked(reader.GetInt64(13)), ItemQualityCombo.FromPacked(reader.GetInt64(14)),
                    ItemQualityCombo.FromPacked(reader.GetInt64(15)), ItemQualityCombo.FromPacked(reader.GetInt64(16)))
            });
        var snapshot = new InventorySnapshot(containers, items);
        if (enchantments) snapshot = ItemEnchantmentPersistence.Hydrate(connection, transaction, characterId, snapshot);
        return lifetimes ? ItemLifetimePersistence.Hydrate(connection, transaction, characterId, snapshot) : snapshot;
    }
}
