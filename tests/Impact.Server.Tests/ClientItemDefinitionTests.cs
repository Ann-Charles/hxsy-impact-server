using System.Globalization;
using System.Text;
using Impact.Server.Domain;
using Impact.Server.Persistence.ClientData;

internal static class ClientItemDefinitionTests
{
    public static Task Run()
    {
        var directory = Path.Combine("work", "tmp", "tests", "item-definition-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        var database = Path.Combine(directory, "reference.db");
        string[][] items =
        [
            Item(10067, "Armor", type: 2, stack: 1, durability: 0, level: 1),
            Item(10068, "Gloves", type: 4, stack: 1, durability: 0, level: 1),
            Item(10069, "Boots", type: 5, stack: 1, durability: 0, level: 1),
            Item(10002, "Axe", type: 9, stack: 0, durability: 100, level: 1, classMask: 4),
            Item(10534, "Potion", type: 57, stack: 999, durability: 0, level: 0),
            .. Enumerable.Range(7, 21).Select(type => Weapon((uint)(810000 + type), (uint)type)),
            Weapon(810100, 27, field408: "1"),
            Weapon(810101, 27, field412: "1"),
            Weapon(810102, 28),
            Weapon(810103, 6),
            Costume(800001, 32, 1, "-1"),
            Costume(800002, 33, 2, "4"),
            Costume(800003, 34, 4, "12", maximumLevel: "20"),
            Costume(800004, 35, 8, "1"),
            Costume(800005, 36, 9, "-1"),
            Costume(800006, 31, 9, "-1", parameter0: "9"),
            Costume(800007, 32, 4, "-1"),
            Costume(800008, 34, 1, "-1"),
            Costume(800009, 31, 9, "-1", parameter0: "9;10"),
            Costume(800010, 31, 9, "-1", parameter0: "6"),
            Costume(800011, 31, 9, "-1", parameter1: "1"),
            Costume(800012, 31, 9, "-1", parameter0: "9", parameter1: "0;1"),
            Costume(800013, 7001, 1, "-1"),
            Costume(800014, 31, 9, "-1"),
            Costume(800015, 35, 8, ""),
            Costume(800016, 34, 4, "-1", field408: "1"),
            Costume(800017, 32, 1, "-1", field412: "1"),
            Costume(800018, 31, 9, "-1", parameter0: "9;")
        ];
        var itemTable = ClientDatasetLoader.Parse("C_Item.ini", Encoding.UTF8.GetBytes(
            "V.10|69|" + string.Concat(items.Select(fields => string.Join('|', fields) + "|"))));
        var emptyBiology = ClientDatasetLoader.Parse("C_Biology.ini", Encoding.UTF8.GetBytes("V.11|71|"));
        var emptyItemText = ClientDatasetLoader.Parse("T_Item_cn.ini", Encoding.UTF8.GetBytes("V.10|3|"));
        var emptyBiologyText = ClientDatasetLoader.Parse("T_Biology_cn.ini", Encoding.UTF8.GetBytes("V.11|2|"));
        var dataset = new ClientDataset("synthetic-item-layout", new string('a', 64), new string('b', 64), "{}",
            [itemTable, emptyBiology, emptyItemText, emptyBiologyText]);
        ClientDataImporter.Create(database, dataset);
        var before = ClientDatasetLoader.Hash(File.ReadAllBytes(database));
        var catalog = new ClientItemCatalog(new ClientDataCatalog(database, dataset.GameSha256, dataset.PackageIndexSha256));
        var potion = catalog.GetItem(10534)!;
        Require(potion.MaxStack == 999 && !potion.WireUsesDurability && potion.InitialDurability == 0,
            "Stack or quantity semantics used an unrelated numeric column.");
        var axe = catalog.GetItem(10002)!;
        Require(axe.MaxStack == 1 && axe.WireUsesDurability && axe.InitialDurability == 100 && axe.ClassMask == 4,
            "Zero-stack equipment did not retain its separate durability semantics.");
        Require(axe.EquipmentSlot is null && axe.Usable is null, "Unknown slot/use policy was fabricated.");
        Require(axe.EffectIds.SequenceEqual(new uint[] { 40003, 40009 }), "Semicolon effect IDs changed.");
        Require(catalog.GetItem(999999) is null, "Undefined template was fabricated.");
        foreach (var type in Enumerable.Range(7, 21))
            Require(catalog.GetItem((uint)(810000 + type)) is
            { EquipmentGroup: 0, EquipmentSlot: 5, MaximumLevel: 20 },
                "A current ordinary weapon family failed to resolve the main slot or level bounds.");
        Require(catalog.GetItem(810100) is { EquipmentSlot: 5, ScoreQualificationReference: 1 }
            && catalog.GetItem(810101) is { EquipmentSlot: 5, RequiredQualificationScore: 1 },
            "Mapped score conditions were lost or confused with the equipment destination.");
        foreach (var id in new uint[] { 810102, 810103 })
            Require(catalog.GetItem(id)!.EquipmentSlot is null,
                "An unmapped weapon type acquired a weapon slot.");
        foreach (var (id, slot) in new (uint, ushort)[] { (800001, 1), (800002, 13), (800003, 2),
            (800004, 4), (800005, 5), (800006, 5), (800011, 5) })
        {
            var costume = catalog.GetItem(id)!;
            Require(costume.EquipmentGroup == 1 && costume.EquipmentSlot == slot && costume.MaxStack == 1,
                "Costume type/part did not resolve its native group and non-sequential slot.");
        }
        Require(catalog.GetItem(800001)!.BodyTypeMask == ushort.MaxValue &&
            catalog.GetItem(800002)!.BodyTypeMask == 4 && catalog.GetItem(800003)!.BodyTypeMask == 12 &&
            catalog.GetItem(800003)!.MaximumLevel == 20 && catalog.GetItem(800015)!.BodyTypeMask == 0,
            "Body mask signed sentinel or maximum level came from the wrong columns.");
        Require(catalog.GetItem(800006)!.CostumeWeaponClassMask == 4 &&
            catalog.GetItem(800011)!.CostumeWeaponClassMask == 0,
            "Deterministic weapon costume parameters lost their class restriction or bypass.");
        Require(catalog.GetItem(800013) is { EquipmentGroup: 2, EquipmentSlot: 1 },
            "Native fishing group/part mapping was restricted by an unrelated costume rule.");
        Require(catalog.GetItem(800016) is { EquipmentGroup: 1, EquipmentSlot: 2, ScoreQualificationReference: 1 }
            && catalog.GetItem(800017) is { EquipmentGroup: 1, EquipmentSlot: 1, RequiredQualificationScore: 1 },
            "Mapped costume score conditions were lost or rejected during definition parsing.");
        foreach (var id in new uint[] { 800007, 800008, 800009, 800010, 800012, 800014, 800018 })
            Require(catalog.GetItem(id)!.EquipmentSlot is null, "An unsupported costume part or parameter acquired a guessed equip slot.");
        foreach (var entry in StarterInventory.ForClass(4))
        {
            var definition = catalog.GetItem(entry.TemplateId)!;
            Require(entry.ContainerId == 1 && entry.Slot == definition.EquipmentSlot && entry.Quantity == 1 &&
                entry.Durability == 0 && entry.BindFlags == 0x18 && entry.Field58 == 1 &&
                definition.MaxStack == 1 && !definition.WireUsesDurability,
                "Observed armor was assigned a backpack slot, durability count, or incompatible initial state.");
        }
        Require(StarterInventory.ForClass(4).Count == 3 && StarterInventory.ForClass(1).Count == 0,
            "Unobserved starter items or professions were invented.");
        Require(before == ClientDatasetLoader.Hash(File.ReadAllBytes(database)), "Definition lookup wrote to the reference database.");
        return Task.CompletedTask;
    }

    private static string[] Item(uint id, string name, uint type, ushort stack, ushort durability,
        byte level, uint classMask = 0)
    {
        var fields = Enumerable.Repeat("", 69).ToArray();
        fields[0] = id.ToString(CultureInfo.InvariantCulture);
        fields[7] = name;
        fields[8] = type.ToString(CultureInfo.InvariantCulture);
        fields[9] = type switch { 2 => "4", 4 => "6", 5 => "7", _ => "" };
        fields[12] = "-1";
        fields[13] = level.ToString(CultureInfo.InvariantCulture);
        fields[19] = "7";
        fields[22] = "40003;0;40009";
        fields[27] = stack.ToString(CultureInfo.InvariantCulture);
        fields[53] = durability.ToString(CultureInfo.InvariantCulture);
        fields[68] = classMask.ToString(CultureInfo.InvariantCulture);
        return fields;
    }

    private static string[] Costume(uint id, uint type, ushort part, string bodyMask,
        string maximumLevel = "", string parameter0 = "", string parameter1 = "", string field408 = "", string field412 = "")
    {
        var fields = Item(id, "Synthetic costume", type, 0, 0, 1);
        fields[9] = part.ToString(CultureInfo.InvariantCulture);
        fields[12] = bodyMask;
        fields[14] = maximumLevel;
        fields[15] = field408;
        fields[16] = field412;
        fields[33] = parameter0;
        fields[34] = parameter1;
        return fields;
    }

    private static string[] Weapon(uint id, uint type, string field408 = "", string field412 = "")
    {
        var fields = Item(id, "Synthetic ordinary weapon", type, 0, 100, 1);
        fields[9] = "9";
        fields[14] = "20";
        fields[15] = field408;
        fields[16] = field412;
        return fields;
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
