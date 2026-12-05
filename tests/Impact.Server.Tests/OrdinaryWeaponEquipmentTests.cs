using Impact.Server.Domain;
using Impact.Server.Persistence;
using Impact.Server.Persistence.ClientData;

internal static class OrdinaryWeaponEquipmentTests
{
    internal static Task Run()
    {
        const string game = "21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2";
        const string index = "0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388";
        var canonical = Path.Combine("work", "runtime", "sqlite", "impact_client_18_0_1_58.db");
        if (!File.Exists(canonical)) return Task.CompletedTask;
        var resources = new ClientResourceCatalog(canonical, game, index);
        var catalog = new ClientItemCatalog(new ClientDataCatalog(canonical, game, index), resources);
        var path = Path.Combine("work", "tmp", "tests", "all-weapon-equipment-" + Guid.NewGuid().ToString("N"), "business.db");
        var characters = new CharacterStore(path);
        characters.Initialize();
        var rows = resources.GetAll("C_Item.ini");
        // Select original IDs from the current catalog, including the live failing
        // template110196. Shop ordering/IDs are not a weapon-family mapping.
        for (var type = 7; type <= 27; type++)
        {
            var mask = 1u << (type - 7);
            var id = rows.Where(row => row.ClientId is not null && row.Fields[8] == type.ToString() &&
                row.Fields[9] == "9" && row.Fields[13] is "" or "0" or "1" && row.Fields[68] == mask.ToString() &&
                row.Fields[15] is "" or "0" && row.Fields[16] is "" or "0")
                .OrderByDescending(row => row.ClientId == 110196).ThenBy(row => row.ClientId)
                .First().ClientId!.Value;
            var definition = catalog.GetItem(id)!;
            Require(definition is { EquipmentGroup: 0, EquipmentSlot: 5, RequiredLevel: <= 1 } &&
                definition.ItemType == type && definition.ClassMask == mask,
                $"Current weapon {id} did not map its original type/class to the main slot.");
            var account = characters.GetOrCreateLocalAccount("weapon-family-" + type);
            var character = characters.Create(account, 0, "武器" + type, checked((int)mask), new byte[32]);
            var inventory = new InventoryStore(path, catalog.GetItem);
            var initial = inventory.EnsureInitial(account, character.Id, "all-weapon-fixture",
                [new(0, 4), new(1, 32, InventoryContainerKind.Equipment)],
                [new(0, 0, id, 1), new(0, 1, id, 1)]);
            var first = initial.Items.Single(item => item.Slot == 0);
            var second = initial.Items.Single(item => item.Slot == 1);
            var equipped = inventory.MoveResolved(account, character.Id, new InventorySlot(0, 0), new(1, ushort.MaxValue));
            Require(equipped.Target == new InventorySlot(1, 5) &&
                equipped.Snapshot.Items.Contains(first with { ContainerId = 1, Slot = 5 }),
                $"Weapon {id} auto-equip lost the main slot or instance state.");
            var swapped = inventory.MoveResolved(account, character.Id, new InventorySlot(0, 1), new(1, 5));
            Require(swapped.Snapshot.Items.Contains(second with { ContainerId = 1, Slot = 5 }) &&
                swapped.Snapshot.Items.Contains(first with { Slot = 1 }),
                $"Weapon {id} explicit occupied-slot swap lost an instance.");
            Require(new InventoryStore(path, catalog.GetItem).Get(account, character.Id).Items
                .SequenceEqual(swapped.Snapshot.Items), $"Weapon {id} swap was not durable.");
            var unequipped = inventory.MoveToAnyBag(account, character.Id, new(1, 5));
            Require(unequipped.Target == new InventorySlot(0, 0) &&
                unequipped.Snapshot.Items.Contains(second with { Slot = 0 }),
                $"Weapon {id} automatic unequip did not preserve instance state.");

            var subAccount = characters.GetOrCreateLocalAccount("secondary-weapon-family-" + type);
            var subMain = type == 9 ? 1 : 4;
            var subCharacter = characters.Create(subAccount, 0, "副武器" + type, subMain, new byte[32]);
            var subInventory = new InventoryStore(path, catalog.GetItem);
            var subInitial = subInventory.EnsureInitial(subAccount, subCharacter.Id, "secondary-family-fixture",
                [new(0, 4), new(1, 32, InventoryContainerKind.Equipment)], [new(0, 0, id, 1), new(0, 1, id, 1)]);
            var subProgress = new CharacterProgressStore(path);
            subProgress.GetOrCreate(subCharacter);
            subProgress.SetSecondaryClass(subCharacter, mask, subInventory);
            var subMove = subInventory.MoveResolved(subAccount, subCharacter.Id, new InventorySlot(0, 0), new(1, ushort.MaxValue));
            Require(subMove.Target == new InventorySlot(1, 6) && subMove.Snapshot.Items.Contains(
                subInitial.Items.Single(item => item.Slot == 0) with { ContainerId = 1, Slot = 6 }),
                $"Weapon family {type} did not use the persisted secondary class and slot6.");
            var subSwap = subInventory.MoveResolved(subAccount, subCharacter.Id, new InventorySlot(0, 1), new(1, 6));
            Require(subSwap.Snapshot.Items.Contains(subInitial.Items.Single(item => item.Slot == 1) with { ContainerId = 1, Slot = 6 }) &&
                new InventoryStore(path, catalog.GetItem).Get(subAccount, subCharacter.Id).Items.SequenceEqual(subSwap.Snapshot.Items),
                $"Weapon family {type} secondary swap lost durable instance state.");
            subInventory.MoveToAnyBag(subAccount, subCharacter.Id, new(1, 6));
            Require(subProgress.SetSecondaryClass(subCharacter, 0, subInventory).SecondaryClassMask == 0,
                "Clearing a secondary class after unequipping failed.");

            // Exercise the native family check even when the template's separate
            // column69 restriction is empty. No live character or inventory is changed.
            var wrongInventory = new InventoryStore(path, value => catalog.GetItem(value) is { } item
                ? item with { ClassMask = 0 } : null);
            var wrongAccount = characters.GetOrCreateLocalAccount("wrong-weapon-family-" + type);
            var wrongClass = type == 27 ? 1 : checked((int)(mask << 1));
            var wrongCharacter = characters.Create(wrongAccount, 0, "异武器" + type, wrongClass, new byte[32]);
            var before = wrongInventory.EnsureInitial(wrongAccount, wrongCharacter.Id, "wrong-family-fixture",
                [new(0, 4), new(1, 32, InventoryContainerKind.Equipment)], [new(0, 0, id, 1)]);
            try
            {
                wrongInventory.MoveResolved(wrongAccount, wrongCharacter.Id, new InventorySlot(0, 0), new(1, ushort.MaxValue));
                throw new InvalidOperationException($"Weapon family {type} accepted another profession's weapon.");
            }
            catch (InventoryOperationException error) when (error.Error == InventoryError.RequirementNotMet)
            {
                Require(wrongInventory.Get(wrongAccount, wrongCharacter.Id).Items.SequenceEqual(before.Items),
                    "Rejected weapon family mutated inventory.");
            }
        }
        return Task.CompletedTask;
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
