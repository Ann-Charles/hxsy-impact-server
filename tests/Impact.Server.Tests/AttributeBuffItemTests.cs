using System.Globalization;
using System.Text;
using Impact.Server.Domain;
using Impact.Server.Persistence.ClientData;

// Registered for the user's concentrated test phase; not executed on delivery.
internal static class AttributeBuffItemTests
{
    public static Task Run()
    {
        using var directory = new SqliteTestDirectory("attribute-buff-items");
        var path = Path.Combine(directory.Path, "reference.db");
        string[] Item(uint id, string effects = "810001", string flags = "1",
            string unit = "1", string duration = "60", string target = "2")
        {
            var f = Fields(69, id); f[8] = "57"; f[10] = flags; f[11] = target;
            f[19] = "1"; f[20] = "10"; f[21] = "2"; f[22] = effects;
            f[23] = unit; f[24] = duration; f[27] = "999"; return f;
        }
        string[] Effect(uint id, string kind = "2081", string attack = "50")
        {
            var f = Fields(63, id); f[7] = "1"; f[9] = kind; f[10] = attack;
            f[38] = "14"; f[39] = "1"; return f;
        }
        var attribute = Effect(810001);
        var mixed = Effect(810002); mixed[16] = "999999";
        var empty = Effect(810003, "0", "");
        var root = Effect(810004, "1081", "100"); root[11] = "810001"; root[12] = "600";
        var zeroAttribute = Effect(810005, attack: "");
        var recovery = Effect(810006, "3024", "5"); recovery[11] = "5"; recovery[37] = "10";
        var mixedRecovery = recovery.ToArray(); mixedRecovery[0] = "810007"; mixedRecovery[16] = "999999";
        var attackRecovery = Effect(810008, "3001", "5"); attackRecovery[11] = "5"; attackRecovery[37] = "10";
        var controlled = Item(920011); controlled[33] = "12";
        var invalidCooldown = Item(920012); invalidCooldown[19] = "6";
        var expiry = Item(920014); expiry[25] = "1"; expiry[26] = "10";
        var score = Item(920015); score[15] = "2"; score[16] = "100";
        var ownCooldown = Item(920016); ownCooldown[21] = "0";
        var dataset = new ClientResourceDataset("attribute-buff-synthetic", new string('a', 64),
            new string('b', 64), "{}",
            [Source("C_Item.ini", 69,
                [Item(920001), Item(920002, flags: "3"), Item(920003, unit: "2", duration: "15"),
                 Item(920004, unit: "3", duration: "2"), Item(920005, unit: "4", duration: "1"),
                 Item(920006, unit: "5", duration: ""), Item(920007, unit: "9"),
                 Item(920008, effects: "810002"), Item(920009, effects: "810001;810001"),
                 Item(920010, effects: "810003"), controlled, invalidCooldown,
                 Item(920013, target: "1"), expiry, score, ownCooldown,
                 Item(920017, duration: ""), Item(920018, effects: "810004"),
                 Item(920019, effects: "899999"), Item(920021, effects: "810005"),
                 Item(920022, effects: "810006", duration: "5"),
                 Item(920023, effects: "810006", duration: "", unit: "5"),
                 Item(920024, effects: "810007", duration: "5"),
                 Item(920025, effects: "810008", duration: "5")], 1),
             Source("C_Enchant.ini", 63, [attribute, mixed, empty, root, zeroAttribute, recovery, mixedRecovery, attackRecovery], 2),
             Source("C_ItemMall.ini", 69, [Item(920020)], 3),
             Source("C_ItemMallEnchant.ini", 63, [Effect(810001, attack: "80")], 4)], []);
        ClientResourceImporter.Publish(path, dataset);
        var uses = new ClientItemUseCatalog(new(path, dataset.GameSha256, dataset.PackageIndexSha256));
        var basic = RequireBuff(920001);
        Require(!basic.RequiresSceneEvents && basic.EffectDurationTenths == 600
            && basic.CooldownMilliseconds == 1000 && basic.CooldownKey == 2
            && basic.Consumption == ItemUseConsumption.ConsumeOne,
            "Ordinary attribute buff acquired a scene dependency or conflated effect lifetime and CD.");
        Require(RequireBuff(920002).Consumption == ItemUseConsumption.ReusableCandidate
            && RequireBuff(920002).CooldownKey == basic.CooldownKey, "Reusable item lost its shared cooldown.");
        Require(RequireBuff(920003).EffectDurationTenths == 9000, "Minutes unit changed.");
        Require(RequireBuff(920004).EffectDurationTenths == 72000, "Hours unit changed.");
        Require(RequireBuff(920005).EffectDurationTenths == 864000, "Current DWORD duration was narrowed.");
        Require(RequireBuff(920006).EffectDurationTenths == -2, "Permanent effect candidate changed.");
        Require(RequireBuff(920013).EffectIds.Single() == 810001, "Native self mode1 was rejected.");
        Require(RequireBuff(920016).CooldownKey == (0x80000000u | 920016u), "Item-specific CD collided with native groups.");
        Require(RequireBuff(920018).EffectIds.Single() == 810004, "Complete persistent attribute child was rejected.");
        Require(RequireBuff(920022).EffectDurationTenths == 50,
            "Percentage potion confused its five-second item duration with its one-second effect period.");
        var health = new CurrentSkillEffectCatalog(new(path, dataset.GameSha256, dataset.PackageIndexSha256))
            .Programs.Get(810006).Program!;
        Require(health.Gaps.Count == 0 && health.Definition.CandidatePeriodTenths == 10
            && health.PeriodicHealth.Single() is { UsesTargetMaxHp: true, MinimumRate: 5, MaximumRate: 5 },
            "Percentage potion did not retain the common maximum-HP periodic command.");
        foreach (var id in new uint[] { 920007, 920008, 920009, 920010, 920011, 920012,
                     920014, 920015, 920017, 920019, 920020, 920021, 920023, 920024, 920025 })
            Require(!uses.Plan(id, ItemUseRequestKind.Normal).Supported,
                $"Incomplete, empty, direct or conflicting-source graph was admitted: {id}.");
        Require(!uses.Plan(920001, ItemUseRequestKind.Batch).Supported,
            "Batch quantity multiplied a timed attribute buff.");
        directory.Complete();
        return Task.CompletedTask;

        SelfEventItemDefinition RequireBuff(uint id)
        {
            var plan = uses.Plan(id, ItemUseRequestKind.Normal);
            Require(plan.Route == ItemUseRoute.SelfBuff && plan.SelfEvent is not null,
                $"Attribute item={id} unavailable: {plan.Diagnostic}");
            return plan.SelfEvent!;
        }
    }

    private static string[] Fields(int count, uint id)
    {
        var fields = Enumerable.Repeat("", count).ToArray();
        fields[0] = id.ToString(CultureInfo.InvariantCulture); return fields;
    }

    private static ClientResourceSource Source(string name, int count, IReadOnlyList<string[]> rows, int hash)
    {
        var bytes = Encoding.UTF8.GetBytes("V.1|" + count + "|" + string.Join('|', rows.SelectMany(r => r)) + "|");
        return new(name, "data", "data/db/" + name, hash.ToString("x16"), ClientDatasetLoader.Hash(bytes),
            "utf-8-sig", null, bytes, ClientResourceDatasetLoader.Parse(name, "data", bytes));
    }

    private static void Require(bool value, string message)
    { if (!value) throw new InvalidOperationException(message); }
}
