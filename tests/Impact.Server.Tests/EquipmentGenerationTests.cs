using Impact.Server.Domain;
using Impact.Server.Persistence.ClientData;

internal static class EquipmentGenerationTests
{
    private const string Path = "work/runtime/sqlite/impact_client_18_0_1_58.db";
    private const string Game = "21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2";
    private const string Index = "0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388";

    internal static Task Run()
    {
        var resources = new ClientResourceCatalog(Path, Game, Index);
        var catalog = new ClientEquipmentGenerationCatalog(resources);
        var items = new ClientItemCatalog(new(Path, Game, Index), resources);
        foreach (var (id, quality, minimum, maximum, count1) in new (uint, ushort, byte, byte, byte)[]
        {
            (10008, 0, 100, 110, 2), (10159, 2, 100, 120, 0),
            (11192, 4, 110, 120, 3), (11254, 5, 100, 120, 0)
        })
        {
            var definition = catalog.GetDefinition(id);
            Require(ReferenceEquals(definition, catalog.GetDefinition(id)), "Equipment definitions were rebuilt.");
            var policy = definition.Policy;
            Require(policy.QualityCode == quality && policy.Attack == new EquipmentQualityRange(minimum, maximum)
                && policy.Defence == policy.Attack && policy.Category0DrawCount == 1 && policy.Category1DrawCount == count1,
                $"Current template {id}: wrong ordinary quality rule.");
            var lower = InventoryItemFactory.CreateEquipment(items.GetItem(id)!, definition, 123, _ => 0);
            Require(lower.CharacterId == 123 && lower.Quantity == 1 && lower.QualityCode == quality
                && lower.AttributeQuality == new ItemAttributeQuality(minimum, minimum, minimum, minimum, minimum, minimum),
                "Shared factory lost base state or inclusive lower bounds.");
            var slots = Slots(lower);
            Require(slots.Count(slot => policy.Category0.Any(candidate => candidate.ReferenceId == slot.ReferenceId) && slot.Ratio == 0) == 1
                && slots.Count(s => s.ReferenceId != 0) <= count1 + 1,
                $"Template {id}: prefix ratio or native unique-key dedup differs; slots={string.Join(',', slots)}.");
            if (count1 == 0)
            {
                var upper = InventoryItemFactory.CreateEquipment(items.GetItem(id)!, definition, randomBelow: n => n - 1);
                Require(upper.AttributeQuality == new ItemAttributeQuality(maximum, maximum, maximum, maximum, maximum, maximum)
                    && Slots(upper).Skip(1).All(slot => slot == default), "Green/purple generated extra slots or lost inclusive upper bounds.");
            }
            Require(definition.FixedEffectIds.Count > 0 && definition.FixedEffectIds.SequenceEqual(items.GetItem(id)!.EffectIds),
                "Template fixed effects were replaced by random affixes.");
        }
        // Gold's principal stat uses current 985/986; other axes use current988.
        foreach (var (id, attack, defence) in new (uint, byte, byte)[]
            { (10391, 140, 120), (10421, 120, 140), (10426, 120, 120), (10427, 120, 120), (10428, 120, 120) })
        {
            var definition = catalog.GetDefinition(id);
            Require(definition.Policy.QualityCode == 6 && definition.FixedEffectIds.Count > 0, "Gold template/effects were lost.");
            var generated = InventoryItemFactory.CreateEquipment(items.GetItem(id)!, definition, randomBelow: n => n - 1);
            Require(generated.AttributeQuality == new ItemAttributeQuality(attack, 120, 120, 120, defence, 120),
                "Gold main-stat parameter routing applied its upper bound to every axis.");
            Require(Slots(generated).Skip(1).All(slot => slot == default), "Gold generated a category1 affix.");
        }
        var combos = new ClientItemQualityCatalog(resources);
        var parameters = new ClientParameterCatalog(resources);
        var fields = resources.GetByClientId("C_Item.ini", 10391).Single().Fields.ToArray();
        foreach (var quality in new[] { "2", "6" })
        {
            fields[8] = "39"; fields[17] = quality;
            var trophy = ClientEquipmentGenerationCatalog.BuildPolicy(fields, combos, parameters);
            Require(trophy.Category0DrawCount == 0 && trophy.Category1DrawCount == 0 && trophy.Category0.Count == 0,
                "Green/gold trophies ignored the native zero-count branch.");
        }
        fields[8] = "9"; fields[17] = "6"; fields[10] = "0";
        var disabled = ClientEquipmentGenerationCatalog.BuildPolicy(fields, combos, parameters);
        Require(disabled.Category0.Count == 0 && disabled.Category1.Count == 0 && disabled.Category0DrawCount == 0,
            "Quality alone bypassed the combo flag gate.");
        fields[17] = "3";
        Reject(() => ClientEquipmentGenerationCatalog.BuildPolicy(fields, combos, parameters), "crafting");
        fields[17] = "1";
        Reject(() => ClientEquipmentGenerationCatalog.BuildPolicy(fields, combos, parameters), "not mapped");
        fields[8] = "71"; fields[17] = "6";
        Reject(() => ClientEquipmentGenerationCatalog.BuildPolicy(fields, combos, parameters), "family");
        Reject(() => parameters.GetNumericValue(uint.MaxValue), "client_key=4294967295");
        var gold = catalog.GetDefinition(10391);
        Reject(() => InventoryItemFactory.CreateEquipment(items.GetItem(10421)!, gold), "differs");
        Reject(() => InventoryItemFactory.CreateEquipment(items.GetItem(10391)!, gold, randomBelow: n => n), "out-of-range");
        VerifyNativeDrawOrder();
        return Task.CompletedTask;
    }

    private static void VerifyNativeDrawOrder()
    {
        var range = new EquipmentQualityRange(110, 120);
        var policy = new EquipmentGenerationPolicy(4, range, range, range, range, range, range,
            new[] { new ItemQualityComboCandidate(50, 8, 10) },
            new[] { new ItemQualityComboCandidate(10, 2, 10), new ItemQualityComboCandidate(11, 2, 10),
                new ItemQualityComboCandidate(12, 3, 10) }, 1, 3, 110, 120);
        // Six axes, prefix, category1: remove the high key, retry a roll beyond
        // the remaining tail, then consume the duplicated key without success.
        // Ratios follow key3 then key2, independently of selection order.
        var rolls = new Queue<int>(new[] { 10, 0, 0, 0, 0, 0, 0, 20, 20, 10, 0, 2, 7 });
        var result = CandidateEquipmentGeneration.Create(new(0, 0, 0, 0, 1, 1), policy, _ => rolls.Dequeue());
        Require(rolls.Count == 0 && result.AttributeQuality!.Value.Attack == 120
            && Slots(result).SequenceEqual(new[] { new ItemQualityCombo(50, 0), new ItemQualityCombo(12, 112),
                new ItemQualityCombo(11, 117), default }), "Native deletion/dedup, output order or exclusive ratio range differs.");
    }

    private static ItemQualityCombo[] Slots(InventoryItem item)
    {
        var slots = item.QualityCombos!.Value;
        return new[] { slots.Slot0, slots.Slot1, slots.Slot2, slots.Slot3 };
    }

    private static void Reject(Action action, string text)
    {
        try { action(); }
        catch (InvalidDataException error) when (error.Message.Contains(text, StringComparison.Ordinal)) { return; }
        throw new InvalidOperationException("Expected equipment diagnostic: " + text);
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
