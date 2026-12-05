using Impact.Server.Domain;
using Impact.Server.Persistence;
using Impact.Server.Protocol;

internal static class InventoryAutoEquipTests
{
    internal static Task Run()
    {
        var directory = Path.Combine(Directory.GetCurrentDirectory(), "work", "tmp", "tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, "automatic-equipment.db");
        var characters = new CharacterStore(path);
        characters.Initialize();
        var account = characters.GetOrCreateLocalAccount("automatic-equipment-owner");
        var stranger = characters.GetOrCreateLocalAccount("automatic-equipment-stranger");
        var character = characters.Create(account, 0, "自动装备测试", 4, new byte[32]);
        ItemDefinition? Define(uint id) => id switch
        {
            2001 or 2002 => new(id, 1, 25, 7, null, "Synthetic known armor") { ClassMask = 4, RequiredLevel = 1 },
            2003 => new(id, 1, 25, null, null, "Synthetic unverified slot"),
            2004 => new(id, 1, 25, 2, null, "Synthetic other class") { ClassMask = 2 },
            2005 => new(id, 1, 25, 2, null, "Synthetic higher level") { RequiredLevel = 2 },
            2006 => new(id, 1, 25, 32, null, "Synthetic out of capacity"),
            _ => null
        };
        var inventory = new InventoryStore(path, Define);
        InventoryContainer[] containers = [new(0, 8),
            new(1, 32, InventoryContainerKind.Equipment),
            new(2, 32, InventoryContainerKind.Equipment, 1)];
        InitialInventoryItem[] items = [new(0, 0, 2001, 1, 0x18, 1),
            new(0, 1, 2002, 1, 0x10, 2),
            new(0, 2, 2003, 1),
            new(0, 3, 2004, 1),
            new(0, 4, 2005, 1),
            new(0, 5, 2006, 1)];
        var initial = inventory.EnsureInitial(account, character.Id, "automatic-equipment-fixture", containers, items);
        var armor = initial.Items.Single(i => i.TemplateId == 2001);
        var equipped = inventory.MoveResolved(account, character.Id, new InventorySlot(0, 0), new(1, ushort.MaxValue));
        Require(equipped.Source == new InventorySlot(0, 0) && equipped.Target == new InventorySlot(1, 7),
            "Automatic equipment did not resolve authoritative addresses");
        Require(equipped.Snapshot.Items.Single(i => i.TemplateId == 2001) == armor with { ContainerId = 1, Slot = 7 },
            "Automatic equipment changed instance properties");

        // The ACK address is the resolved slot, never the request's automatic-slot sentinel.
        var ackRequest = new InventoryMoveRequest(new(0, 0, equipped.Source.Slot), new(1, 0, equipped.Target.Slot));
        Require(Convert.ToHexString(InventoryPackets.MoveReply(ackRequest, true)) == "C3B000000000000001000700000001",
            "Automatic equipment ACK retained an unresolved address");

        var beforeSwap = equipped.Snapshot.Items.OrderBy(i => i.InstanceId).ToArray();
        var swapped = inventory.MoveResolved(account, character.Id, new InventorySlot(0, 1), new(1, ushort.MaxValue));
        Require(swapped.Target == new InventorySlot(1, 7) && swapped.Snapshot.Items.Single(i => i.TemplateId == 2001).Slot == 1 &&
            swapped.Snapshot.Items.Single(i => i.TemplateId == 2001).ContainerId == 0 &&
            swapped.Snapshot.Items.Single(i => i.TemplateId == 2002).ContainerId == 1,
            "Occupied automatic equipment target did not swap into the original bag slot");
        Require(swapped.Snapshot.Items.OrderBy(i => i.InstanceId).Select(i => i with { ContainerId = 0, Slot = 0 })
            .SequenceEqual(beforeSwap.Select(i => i with { ContainerId = 0, Slot = 0 })),
            "Automatic equipment swap lost quantity, identity or item state");

        void Reject(Action operation)
        {
            var before = inventory.Get(account, character.Id);
            try { operation(); }
            catch (InventoryOperationException)
            {
                Require(inventory.Get(account, character.Id).Items.SequenceEqual(before.Items), "Rejected auto-equipment changed slots");
                return;
            }
            throw new InvalidOperationException("Expected automatic equipment rejection");
        }
        Reject(() => inventory.MoveResolved(account, character.Id, new InventorySlot(0, 2), new(1, ushort.MaxValue)));
        Reject(() => inventory.MoveResolved(account, character.Id, new InventorySlot(0, 3), new(1, ushort.MaxValue)));
        Reject(() => inventory.MoveResolved(account, character.Id, new InventorySlot(0, 4), new(1, ushort.MaxValue)));
        Reject(() => inventory.MoveResolved(account, character.Id, new InventorySlot(0, 5), new(1, ushort.MaxValue)));
        Reject(() => inventory.MoveResolved(account, character.Id, new InventorySlot(0, 1), new(0, ushort.MaxValue)));
        Reject(() => inventory.MoveResolved(account, character.Id, new InventorySlot(0, 1), new(2, ushort.MaxValue)));
        Reject(() => inventory.MoveResolved(account, character.Id, new InventorySlot(1, 7), new(1, ushort.MaxValue)));
        Reject(() => inventory.MoveResolved(account, character.Id, new(0, 1), new(1, ushort.MaxValue), 1));
        Reject(() => inventory.MoveResolved(account, character.Id, new InventorySlot(0, 7), new(1, ushort.MaxValue)));
        var beforeOwnership = inventory.Get(account, character.Id);
        try { inventory.MoveResolved(stranger, character.Id, new InventorySlot(0, 1), new(1, ushort.MaxValue)); }
        catch (InvalidDataException)
        {
            Require(inventory.Get(account, character.Id).Items.SequenceEqual(beforeOwnership.Items), "Ownership rejection changed inventory");
            var reopened = new InventoryStore(path, Define);
            Require(reopened.Get(account, character.Id).Items.SequenceEqual(beforeOwnership.Items), "Automatic equipment did not persist");
            // Existing explicit-slot Move callers keep their snapshot-returning API.
            var explicitMove = reopened.Move(account, character.Id, new(1, 7), new(0, 6));
            Require(explicitMove.Items.Single(i => i.TemplateId == 2002).Slot == 6, "Explicit move behavior regressed");
            return Task.CompletedTask;
        }
        throw new InvalidOperationException("Automatic equipment bypassed character ownership");
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
