using System.Text;
using Impact.Server.Domain;
using Impact.Server.Persistence.ClientData;

internal static class PlayerAttributeFactoryTests
{
    internal static Task Run()
    {
        using var directory = new SqliteTestDirectory("attribute-factory-tests");
        string path = Path.Combine(directory.Path, "reference.db");
        // A complete canonical translation fixture, not a production name map.
        var ids = new uint[] { 5661, 5662, 5663, 5664, 5665, 5666, 4435, 4436, 4437, 11532,
            5667, 5668, 5669, 11533, 5670, 5671, 5672, 11534, 5673, 5674, 5675, 11535, 4461,
            5676, 5677, 5678, 5679, 5680, 5681, 9599, 9600, 9601, 9602, 9603, 9604, 9605,
            11918, 11919, 11920, 6503, 11529, 11530, 9380, 9381, 4438, 4439, 4213,
            2409, 2410, 2411, 5682, 5683, 5684, 5685, 5686, 5687, 5688, 5689, 5690, 5691,
            5692, 5693, 5694, 5695, 5696, 9461, 9208, 9209, 9210, 9211, 9212, 9213,
            11921, 11922, 11923, 4441, 11537 }.Concat(Enumerable.Range(10403, 126).Select(i => (uint)i))
            .Concat(Enumerable.Range(10531, 63).Select(i => (uint)i)).Distinct().ToArray();
        var text = "V.1|2|1|3|" + string.Join("", ids.Select(id => $"{id}|测试属性{id}|"));
        var enchant = Enumerable.Repeat("", 63).ToArray();
        enchant[0] = "001"; enchant[9] = "2085"; enchant[10] = "15";
        enchant[16] = "987654"; enchant[17] = "opaque-resource-key";
        var sources = new[] { Source("T_TextIndex_cn.ini", text, 1),
            Source("C_Enchant.ini", "V.1|63|" + string.Join('|', enchant) + "|", 2) };
        ClientResourceImporter.Publish(path, new("synthetic-current-attribute-schema",
            ClientPlayerAttributeCatalog.CurrentGameSha256, ClientPlayerAttributeCatalog.CurrentPackageIndexSha256,
            "{}", sources, []));
        var resources = new ClientResourceCatalog(path, ClientPlayerAttributeCatalog.CurrentGameSha256,
            ClientPlayerAttributeCatalog.CurrentPackageIndexSha256);
        var catalog = new ClientPlayerAttributeCatalog(resources);
        Require(catalog.Definitions.Count == 308 + BuffAttributeProjection.Definitions.Count
            + CombatModifierAttributeChannels.Definitions.Count
            + PlayerPassiveAttributeChannels.Definitions.Count + PlayerConditionalAttributeChannels.Definitions.Count
            + PlayerAttributeBuildPlan.Definitions.Count && catalog.NativeSlots.Count == 298
            && catalog.Definitions.Count(d => d.TextId.HasValue && d.Name is not null) == 266,
            "Native slots, panel definitions and consumer channels were conflated.");
        Require(catalog.Definitions.Count(d => d.Id.StartsWith("native.float.", StringComparison.Ordinal)) == 27
            && catalog.NativeSlots.All(s => catalog.Definitions.Any(d => d.NativeKey == s.Key)),
            "A semantic mapping gap removed its original native slot from the factory.");
        Require(catalog.Issues.Single().Identity == "panel.10.46"
            && catalog.Definitions.Single(d => d.Id == "panel.10.46").NativeKey is null
            && catalog.Definitions.Single(d => d.Id == "panel.11.125").NativeKey == 1243
            && catalog.Definitions.Single(d => d.Id == "panel.11.0").NativeKey == 1118,
            "Computed display or a one-based UI index became an incorrect float binding.");
        Require(catalog.NativeSlots.Single(s => s.Key == 1115).ReceiveScale == 0.01f
            && catalog.NativeSlots.Single(s => s.Key == 1072).PlayerDataOffset == 512
            && catalog.NativeSlots.Single(s => s.Key == 1336).PlayerDataOffset == 1568
            && catalog.NativeSlots.Single(s => s.Key == 1337).PlayerDataOffset == 1624,
            "Native scale or range boundary changed.");
        Throws(() => new ClientPlayerAttributeCatalog(new(path, new string('f', 64),
            ClientPlayerAttributeCatalog.CurrentPackageIndexSha256)));
        var now = DateTimeOffset.UnixEpoch;
        var factory = catalog.CreateFactory(17);
        var a = new AttributeSource(AttributeSourceKind.Equipment, "instance-1");
        var b = new AttributeSource(AttributeSourceKind.Buff, "instance-2");
        var policy = new AttributeRule(AttributeMerge.Add, "Explicit local candidate test policy", Maximum: 50);
        var fireSkill = factory.Create(a, 1, "panel.10.31", 10, policy);
        var fireTarget = factory.Create(a, 1, "panel.10.24", 20, policy);
        var axe = factory.Create(a, 1, "panel.11.6", 30, policy);
        var staff = factory.Create(a, 1, "panel.11.9", 40, policy);
        var rows = new[] { fireSkill, fireTarget, axe, staff };
        factory.ReplaceSource(a, rows);
        rows[0] = staff; // The replacement owns a detached container.
        Require(factory.Snapshot(now, new(SkillElement: 2, WeaponType: 9)).Select(r => r.Definition.Id)
            .Order().SequenceEqual(new[] { "panel.10.31", "panel.11.6" }.Order()),
            "Fire skill, target attribute and weapon conditions were merged or missing data matched.");
        Require(factory.Snapshot(now, new(TargetAttribute: 2, WeaponType: 10)).Select(r => r.Definition.Id)
            .Order().SequenceEqual(new[] { "panel.10.24", "panel.11.9" }.Order()),
            "A target fire qualifier selected skill fire or an axe bonus selected a staff.");
        factory.ReplaceSource(b, [factory.Create(b, 1, "panel.10.31", 45, policy, now.AddSeconds(1))]);
        Require(factory.Snapshot(now).Single(r => r.Definition.Id == fireSkill.Definition.Id).Value == 50,
            "Per-channel upper bound failed.");
        Require(factory.Snapshot(now.AddSeconds(1)).Single(r => r.Definition.Id == fireSkill.Definition.Id).Value == 10
            && factory.Expire(now.AddSeconds(1)) == 1, "Expired contribution remained effective at its deadline.");
        Throws(() => factory.ReplaceSource(a, [axe, axe]));
        Throws(() => factory.ReplaceSource(a, [axe with { Value = float.NaN }]));
        Throws(() => catalog.CreateFactory(18).ReplaceSource(a, [axe]));
        Require(factory.Snapshot(now).Count == 4, "Failed replacement mutated the previous source.");
        var mismatched = new AttributeRule(AttributeMerge.Maximum, "Another explicit policy");
        Throws(() => factory.ReplaceSource(b, [factory.Create(b, 1, "panel.11.6", 99, mismatched)]));
        factory.RemoveSource(a);
        Require(factory.Snapshot(now).Count == 0, "One source did not remove its complete contribution set.");
        factory.ReplaceSource(a, [factory.Create(a, 1, "basic.rate.attack", 5, PlayerAttributeMacroFactory.EquipmentAdd)]);
        factory.ReplaceSource(a, [factory.Create(a, 1, "basic.rate.attack", 7, PlayerAttributeMacroFactory.EquipmentAdd)]);
        factory.ReplaceSource(b, [factory.Create(b, 1, "basic.rate.attack", 3, PlayerAttributeMacroFactory.EquipmentAdd)]);
        Require(factory.Snapshot(now).Single().Value == 10, "Refreshing an effect duplicated its source or removed another instance.");
        var effect = new ClientCombatEffectCatalog(resources).Get(1).Definition!;
        var projection = PlayerAttributeMacroFactory.Project(effect, a, factory);
        Require(!projection.Complete && projection.Contributions.Count == 6 && projection.Gaps.Single().MacroKind == 987654
            && projection.Gaps.Single().RawParameters[0] == "opaque-resource-key", "Unknown macro input was lost or accepted.");
        Throws(() => PlayerAttributeMacroFactory.ReplaceCompleteSource(factory, a, projection));
        Require(factory.Snapshot(now).Single().Value == 10, "Incomplete projection replaced a qualified source.");
        var qualified = effect with { Macros = Array.AsReadOnly(effect.Macros.Take(1).ToArray()) };
        PlayerAttributeMacroFactory.ReplaceCompleteSource(factory, a,
            PlayerAttributeMacroFactory.Project(qualified, a, factory));
        Require(factory.Snapshot(now).Single(r => r.Definition.Id == "basic.rate.attack").Value == 18,
            "Qualified macro did not retain another instance's contribution.");
        var mode = new CurrentCombatEffectMacro(1, 2043, Array.AsReadOnly(new[] { "5", "1", "", "", "", "" }),
            new(2043, Array.AsReadOnly(new decimal[] { 5, 1, 0, 0, 0, 0 })));
        var category = PlayerAttributeMacroFactory.Project(effect with { Macros = new[] { mode } }, a, factory);
        Require(category.Complete && category.Contributions.Single().Definition.Condition.TargetCategory == "elite"
            && category.Contributions.Single().Definition.Id == "combat.critical-damage.1",
            "Current2043 category selector became unconditional core critical damage.");
        Require(!PlayerAttributeMacroFactory.Project(qualified with { EventMacroSlots = new[] { 1 } }, a, factory).Complete,
            "An event macro became a permanent attribute.");
        Require(catalog.ReadEffectInventory().Macros.Count == 2, "Coverage lost an unsupported macro kind.");
        var latest = new AttributeRule(AttributeMerge.Latest, "Explicit replacement policy");
        factory.RemoveSource(a); factory.RemoveSource(b);
        factory.ReplaceSource(a, [factory.Create(a, 1, "core.hit", 8, latest)]);
        factory.ReplaceSource(b, [factory.Create(b, 1, "core.hit", 2, latest)]);
        Require(factory.Snapshot(now).Single().Value == 2, "Latest policy chose the largest contribution.");
        factory.RemoveSource(b);
        Require(factory.Snapshot(now).Single().Value == 8, "Removing an override did not restore its predecessor.");
        factory.ReplaceSource(b, [factory.Create(b, 1, "native.float.1059", 99, latest)]);
        Require(factory.Snapshot(now).Count == 2 && factory.Snapshot(now, new()).Count == 1,
            "An unknown selector became an unconditional combat-context contribution.");
        factory.RemoveSource(a); factory.RemoveSource(b);
        var maximum = new AttributeRule(AttributeMerge.Maximum, "Explicit maximum policy");
        factory.ReplaceSource(a, [factory.Create(a, 1, "core.hit", 8, maximum)]);
        factory.ReplaceSource(b, [factory.Create(b, 1, "core.hit", 2, maximum)]);
        Require(factory.Snapshot(now).Single().Value == 8, "Maximum policy added independent sources.");
        var otherEffect = factory.Create(a, 1, "core.hit", 4, maximum, effectId: 20);
        factory.ReplaceSource(a, [factory.Create(a, 1, "core.hit", 8, maximum, effectId: 10), otherEffect]);
        Require(factory.Snapshot(now).Single().Sources.Count == 3, "Multiple effects on one equipment source collided.");
        factory.RemoveSource(a); factory.RemoveSource(b);
        factory.ReplaceSource(a, [factory.Create(a, 1, "basic.flat.hp", 99999999, PlayerAttributeMacroFactory.EquipmentAdd)]);
        factory.ReplaceSource(b, [factory.Create(b, 1, "basic.flat.hp", 1, PlayerAttributeMacroFactory.EquipmentAdd)]);
        Require(factory.Snapshot(now).Single().Value == 100000000
            && factory.Snapshot(now).Single().Sources[0].Value == 99999999,
            "Flat attributes lost signed32 integer precision through float32.");
        Throws(() => factory.Create(a, 1, "basic.flat.hp", 0.5, PlayerAttributeMacroFactory.EquipmentAdd));
        Throws(() => factory.ReplaceSource(b,
            [factory.Create(b, 1, "basic.flat.hp", int.MaxValue, PlayerAttributeMacroFactory.EquipmentAdd)]));
        Require(factory.Snapshot(now).Single().Value == 100000000, "Overflowing replacement changed the previous source.");
        directory.Complete();
        return Task.CompletedTask;
    }

    private static ClientResourceSource Source(string name, string text, int hash)
    {
        var payload = Encoding.UTF8.GetBytes(text);
        return new(name, "data", "data/db/" + name, hash.ToString("x16"), ClientDatasetLoader.Hash(payload),
            "utf-8-sig", null, payload, ClientResourceDatasetLoader.Parse(name, "data", payload,
                translation: name.StartsWith("T_", StringComparison.Ordinal)));
    }
    private static void Require(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
    private static void Throws(Action action)
    {
        try { action(); } catch (InvalidDataException) { return; }
        throw new InvalidOperationException("Expected fail-closed attribute rejection.");
    }
}
