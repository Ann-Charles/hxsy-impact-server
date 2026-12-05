using System.Buffers.Binary;
using Impact.Server.Domain;
using Impact.Server.Persistence;
using Microsoft.Data.Sqlite;

internal static class CostumeRequirementTests
{
    internal static Task Run()
    {
        for (var index = 0; index < 4; index++) TestBodyType(index);
        TestLevelBounds();
        TestClassMasks();
        TestWeaponCostumeDisplayMask();
        TestReverseSwapRequirements();
        return Task.CompletedTask;
    }

    private static void TestBodyType(int index)
    {
        var fixture = new Fixture("body-" + index, index,
            [Definition(5101) with { BodyTypeMask = checked((ushort)(1 << index)) },
                Definition(5102) with { BodyTypeMask = checked((ushort)(1 << ((index + 1) % 4))) },
                Definition(5103) with { BodyTypeMask = ushort.MaxValue },
                Definition(5104) with { BodyTypeMask = 0 },
                Definition(5105)],
            [new(0, 0, 5101, 1, 0x18, 11),
                new(0, 1, 5102, 1, 0x10, 12),
                new(0, 2, 5103, 1, 0x08, 13),
                new(0, 3, 5104, 1, 0x04, 14),
                new(0, 4, 5105, 1, 0x02, 15)]);
        Require(new CharacterProgressStore(fixture.Path).GetOrCreate(fixture.Character).Level == 1,
            "Costume requirement fixture did not use durable initial level1");
        fixture.RejectRequirement(() => fixture.Equip(1), "Body-type mismatch was accepted");
        fixture.RejectRequirement(() => fixture.Equip(3), "Zero body-type mask allowed a body type");
        var matched = fixture.Equip(0);
        Require(matched.Target == new InventorySlot(2, 0) &&
            matched.Snapshot.Items.Single(i => i.TemplateId == 5101).ContainerId == 2,
            "Matching body-type bit did not allow costume equipment");
        var allBodies = fixture.Equip(2);
        Require(allBodies.Snapshot.Items.Single(i => i.TemplateId == 5103).ContainerId == 2,
            "FFFF body mask did not include body type " + index);
        var unrestricted = fixture.Equip(4);
        Require(unrestricted.Snapshot.Items.Single(i => i.TemplateId == 5105).ContainerId == 2,
            "Absent body requirement was treated as an empty mask");
        fixture.AssertInstancesPreserved();
    }

    private static void TestLevelBounds()
    {
        var fixture = new Fixture("level-bounds", 0,
            [Definition(5201) with { RequiredLevel = 5, MaximumLevel = 5 },
                Definition(5202) with { MaximumLevel = 4 },
                Definition(5203) with { RequiredLevel = 6 },
                Definition(5204)],
            [new(0, 0, 5201, 1), new(0, 1, 5202, 1), new(0, 2, 5203, 1), new(0, 3, 5204, 1)]);
        fixture.SetLevel(5);
        fixture.RejectRequirement(() => fixture.Equip(1), "Costume upper-level boundary was ignored");
        fixture.RejectRequirement(() => fixture.Equip(2), "Costume lower-level boundary was ignored");
        Require(fixture.Equip(0).Snapshot.Items.Single(i => i.TemplateId == 5201).ContainerId == 2,
            "Inclusive minimum/maximum level5 boundary rejected level5");
        fixture.SetLevel(200);
        Require(fixture.Equip(3).Snapshot.Items.Single(i => i.TemplateId == 5204).ContainerId == 2,
            "MaximumLevel zero was interpreted as an upper bound");
        fixture.AssertInstancesPreserved();
    }

    private static void TestClassMasks()
    {
        var fixture = new Fixture("class-masks", 0,
            [Definition(5301) with { CostumeWeaponClassMask = 2 },
                Definition(5302) with { ClassMask = 2 },
                Definition(5303) with { ClassMask = 2, CostumeWeaponClassMask = 4 },
                Definition(5304) with { ClassMask = 4, CostumeWeaponClassMask = 2 },
                Definition(5305) with { ClassMask = 4, CostumeWeaponClassMask = 4 },
                Definition(5306) with { ClassMask = 6, CostumeWeaponClassMask = 6 },
                Definition(5307)],
            [new(0, 0, 5301, 1),
                new(0, 1, 5302, 1),
                new(0, 2, 5303, 1),
                new(0, 3, 5304, 1),
                new(0, 4, 5305, 1),
                new(0, 5, 5306, 1),
                new(0, 6, 5307, 1)]);
        foreach (ushort slot in new ushort[] { 0, 1, 2, 3 })
            fixture.RejectRequirement(() => fixture.Equip(slot), "Costume accepted incompatible class constraint at slot " + slot);
        Require(fixture.Equip(4).Snapshot.Items.Single(i => i.TemplateId == 5305).ContainerId == 2,
            "Matching weapon and general class4 masks were rejected");
        Require(fixture.Equip(5).Snapshot.Items.Single(i => i.TemplateId == 5306).ContainerId == 2,
            "A union mask including class4 was treated as one exact class value");
        Require(fixture.Equip(6).Snapshot.Items.Single(i => i.TemplateId == 5307).ContainerId == 2,
            "Zero weapon/general class masks were treated as constraints");
        fixture.AssertInstancesPreserved();
    }

    private static void TestWeaponCostumeDisplayMask()
    {
        var display = Definition(5501) with { ItemType = 31, WeaponCostumeMode = 1, ClassMask = 23564 };
        Require(display.RequiredClassMask == 0 && display.ClassMask == 23564,
            "Cross-class costume display mask was discarded or used as an equip requirement");
        var fixture = new Fixture("weapon-display-mask", 0,
            [display,
                Definition(5502) with { ItemType = 31, WeaponCostumeMode = 0, CostumeWeaponClassMask = 4 },
                Definition(5503) with { ItemType = 31, WeaponCostumeMode = 2, ClassMask = 4 },
                Definition(5504) with { ItemType = 31, WeaponCostumeMode = 1, ClassMask = 4, BodyTypeMask = 2 },
                Definition(5505) with { ItemType = 34, WeaponCostumeMode = 1, ClassMask = 4 }],
            [new(0, 0, 5501, 1), new(0, 1, 5502, 1), new(0, 2, 5503, 1), new(0, 3, 5504, 1), new(0, 4, 5505, 1)],
            classMask: 524288);
        Require(fixture.Equip(0).Snapshot.Items.Single(i => i.TemplateId == 5501).ContainerId == 2,
            "Starball could not wear a cross-class weapon costume outside its battle-display mask");
        fixture.RejectRequirement(() => fixture.Equip(1), "A restricted family was treated as display-only");
        Require(fixture.Equip(2).Snapshot.Items.Single(i => i.TemplateId == 5503).ContainerId == 2,
            "Nonzero mode2 failed the current nonzero bypass rule");
        fixture.RejectRequirement(() => fixture.Equip(3), "Display mode bypassed the body requirement");
        fixture.RejectRequirement(() => fixture.Equip(4), "Weapon display mode bypassed another costume family's requirement");
        fixture.AssertInstancesPreserved();
    }

    private static void TestReverseSwapRequirements()
    {
        var fixture = new Fixture("reverse-swap", 0,
            [Definition(5401) with { BodyTypeMask = 1 },
                Definition(5402) with { BodyTypeMask = 2 },
                Definition(5403) with { BodyTypeMask = ushort.MaxValue, CostumeWeaponClassMask = 2 },
                Definition(5404) with { BodyTypeMask = 1, ClassMask = 4 }],
            [new(2, 0, 5401, 1, 0x18, 31),
                new(0, 0, 5402, 1, 0x10, 32),
                new(0, 1, 5403, 1, 0x08, 33),
                new(0, 2, 5404, 1, 0x04, 34)]);
        // Moving the worn costume into an occupied bag slot also equips that bag
        // item in reverse. Requirements must be checked for both directions.
        fixture.RejectRequirement(() => fixture.Inventory.Move(fixture.Account, fixture.Character.Id, new(2, 0), new(0, 0)),
            "Reverse swap equipped a body-incompatible bag item");
        fixture.RejectRequirement(() => fixture.Inventory.Move(fixture.Account, fixture.Character.Id, new(2, 0), new(0, 1)),
            "Reverse swap equipped a weapon-class-incompatible bag item");
        var accepted = fixture.Inventory.Move(fixture.Account, fixture.Character.Id, new(2, 0), new(0, 2));
        Require(accepted.Items.Single(i => i.TemplateId == 5401) is { ContainerId: 0, Slot: 2 } &&
            accepted.Items.Single(i => i.TemplateId == 5404) is { ContainerId: 2, Slot: 0 },
            "Compatible reverse swap did not retain both costumes");
        fixture.AssertInstancesPreserved();
    }

    private static ItemDefinition Definition(uint id) => new(id, 1, 47, 0, null, "Synthetic costume requirement")
    {
        EquipmentGroup = 1
    };

    private static byte[] Appearance(int bodyType)
    {
        var bytes = Enumerable.Repeat((byte)0x5A, 32).ToArray();
        // Non-body bits and earlier qwords deliberately contain noise. Only native
        // appearance+24 bits36..37 identify the body type in these test characters.
        const ulong noise = 0x8000000012345678;
        BinaryPrimitives.WriteUInt64LittleEndian(bytes.AsSpan(24), noise | ((ulong)bodyType << 36));
        return bytes;
    }

    private sealed class Fixture
    {
        internal string Path { get; }
        internal long Account { get; }
        internal Character Character { get; }
        internal InventoryStore Inventory { get; }
        private readonly InventorySnapshot initial;

        internal Fixture(string label, int bodyType, ItemDefinition[] definitions, InitialInventoryItem[] items, uint classMask = 4)
        {
            var directory = System.IO.Path.Combine("work", "tmp", "tests", "costume-requirement-" + label + "-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(directory);
            Path = System.IO.Path.Combine(directory, "inventory.db");
            var characters = new CharacterStore(Path);
            characters.Initialize();
            Account = characters.GetOrCreateLocalAccount("costume-requirement-owner");
            Character = characters.Create(Account, 0, "时装条件测试", checked((int)classMask), Appearance(bodyType));
            new CharacterProgressStore(Path).GetOrCreate(Character);
            var byId = definitions.ToDictionary(d => d.Id);
            Inventory = new InventoryStore(Path, id => byId.GetValueOrDefault(id));
            initial = Inventory.EnsureInitial(Account, Character.Id, "costume-requirement-fixture",
                [new(0, 8), new(1, 32, InventoryContainerKind.Equipment), new(2, 32, InventoryContainerKind.Equipment, 1)], items);
        }

        internal InventoryMoveResult Equip(ushort bagSlot) =>
            Inventory.MoveResolved(Account, Character.Id, new InventorySlot(0, bagSlot), new(2, ushort.MaxValue));

        internal void SetLevel(ushort level)
        {
            using var connection = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = Path, Pooling = false }.ToString());
            connection.Open();
            using var command = connection.CreateCommand();
            command.CommandText = "UPDATE character_progress SET level=$level WHERE character_id=$character;";
            command.Parameters.AddWithValue("$level", (int)level);
            command.Parameters.AddWithValue("$character", Character.Id);
            Require(command.ExecuteNonQuery() == 1, "Fixture level was not persisted");
        }

        internal void RejectRequirement(Action operation, string reason)
        {
            var before = Inventory.Get(Account, Character.Id);
            var progress = ProgressJson();
            try { operation(); }
            catch (InventoryOperationException error) when (error.Error == InventoryError.RequirementNotMet)
            {
                var after = Inventory.Get(Account, Character.Id);
                Require(before.Containers.SequenceEqual(after.Containers) && before.Items.SequenceEqual(after.Items) &&
                    progress == ProgressJson(), reason + ": rejection changed inventory or profile");
                return;
            }
            throw new InvalidOperationException(reason);
        }

        internal void AssertInstancesPreserved()
        {
            var current = Inventory.Get(Account, Character.Id);
            Require(initial.Items.OrderBy(i => i.InstanceId).Select(i => i with { ContainerId = 0, Slot = 0 })
                .SequenceEqual(current.Items.OrderBy(i => i.InstanceId).Select(i => i with { ContainerId = 0, Slot = 0 })),
                "Costume requirement path changed instance state or quantity");
        }

        private string ProgressJson()
        {
            using var connection = new SqliteConnection(new SqliteConnectionStringBuilder
            {
                DataSource = Path,
                Mode = SqliteOpenMode.ReadOnly,
                Pooling = false
            }.ToString());
            connection.Open();
            using var command = connection.CreateCommand();
            command.CommandText = "SELECT profile_json FROM character_profile_snapshots WHERE character_id=$character;";
            command.Parameters.AddWithValue("$character", Character.Id);
            return (string)command.ExecuteScalar()!;
        }
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
