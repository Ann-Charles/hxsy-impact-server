using System.Text;
using Impact.Server.Domain;
using Impact.Server.Persistence.ClientData;

internal static class ClientSkillCatalogTests
{
    public static ClientSkillCatalog Create(string directory, Action<List<string[]>>? configureSpells = null)
    {
        Directory.CreateDirectory(directory);
        var spells = new List<string[]>();
        void Spell(ushort id, uint mask, int level, int kind = 2, ulong flags = 0)
        {
            var f = Fields(87, id);
            f[26] = "Skill " + id;
            f[28] = kind.ToString(); f[30] = flags.ToString(); f[33] = mask.ToString();
            f[69] = level.ToString(); f[70] = "40"; f[71] = "1"; f[72] = "200";
            spells.Add(f);
        }
        Spell(9100, 4, 1); Spell(9101, 4, 1);
        Spell(9102, 4, 4); Spell(9103, 4, 1, 18); Spell(9104, 4, 1, flags: 32);
        Spell(9105, 1, 1, flags: 0x20000000000);
        Spell(9106, 1, 1, flags: 0x20000000020);
        Spell(9107, 1, 1, flags: 0x2000000000);
        Spell(9108, 1, 0); Spell(62009, 0, 0); Spell(62029, 0, 0);
        Spell(9109, 1, 4);
        var unrelated = Fields(87, 9000); unrelated[28] = "6"; unrelated[33] = "0"; unrelated[69] = ".";
        spells.Add(unrelated);
        configureSpells?.Invoke(spells);
        var weapon = Fields(45, 3); weapon[1] = "4";
        var otherWeapon = Fields(45, 1); otherWeapon[1] = "1";
        var dataset = new ClientResourceDataset("synthetic-skill-family", new string('a', 64), new string('b', 64),
            "{}", [Source("C_Spell.ini", 87, spells, 1),
                Source("C_WeaponSkill.ini", 45, [weapon, otherWeapon], 2),
                Source("T_Spell_cn.ini", 6, [Text(6, 9100, "Synthetic axe skill")], 3),
                Source("T_TextIndex_cn.ini", 2, [Text(2, 1164, "Synthetic axe"), Text(2, 1162, "Synthetic blades")], 4)], []);
        var path = Path.Combine(directory, "reference.db");
        ClientResourceImporter.Publish(path, dataset);
        return new(new ClientResourceCatalog(path, dataset.GameSha256, dataset.PackageIndexSha256));
    }

    public static Task Run()
    {
        var directory = Path.Combine("work", "tmp", "tests", "skills-" + Guid.NewGuid().ToString("N"));
        var catalog = Create(directory);
        var path = Path.Combine(directory, "reference.db");
        var before = ClientDatasetLoader.Hash(File.ReadAllBytes(path));
        Require(catalog.Classes.Count == 2 && catalog.Classes.Single(c => c.ClassMask == 4).Name == "Synthetic axe",
            "Weapon mask/label mapping differs.");
        Require(catalog.GetByClientId(9100) is
        {
            Name: "Synthetic axe skill", MainRequiredLevel: 1, SubRequiredLevel: 40,
            Field72: 1, MasteryValue: 200
        }, "Original source columns or text overlay differ.");
        var learned = catalog.GetInitialAbilities(CharacterInitialProfile.Create(4));
        Require(learned.Select(s => s.SkillId).SequenceEqual(new ushort[] { 9100, 9101, 62005, 62006, 62009, 62029 }) &&
            learned.All(s => s.RawValue == 1), "Initial registration mixed higher-level, special or foreign skills.");
        Require(catalog.GetInitialAbilities(CharacterInitialProfile.Create(1)).Select(s => s.SkillId)
            .SequenceEqual(new ushort[] { 9105, 62005, 62006, 62009, 62029 }),
            "Other profession lost its initial skill, or acquired hidden, special or zero-level definitions.");
        Require(catalog.GetInitialAbilities(CharacterInitialProfile.Create(4) with { Level = 40 })
            .All(s => s.SkillId != 9102), "Initial baseline invented level/rank progression.");
        Require(!catalog.GetLevelAbilities(CharacterInitialProfile.Create(4) with { Level = 3 })
                .Any(s => s.SkillId == 9102)
            && catalog.GetLevelAbilities(CharacterInitialProfile.Create(4) with { Level = 4 })
                .Select(s => s.SkillId).SequenceEqual(new ushort[] { 9100, 9101, 9102, 62005, 62006, 62009, 62029 })
            && catalog.GetLevelAbilities(CharacterInitialProfile.Create(1) with { Level = 4 })
                .Select(s => s.SkillId).SequenceEqual(new ushort[] { 9105, 9109, 62005, 62006, 62009, 62029 }),
            "Level registration missed the threshold or included foreign/special/hidden/zero-level skills.");
        Require(catalog.GetByClientId(9103)?.Kind == 18 && catalog.GetByClientId(9000) is null,
            "Special definitions disappeared or unrelated learning columns were interpreted.");
        Require(before == ClientDatasetLoader.Hash(File.ReadAllBytes(path)), "Read-only skill catalog changed the database.");
        foreach (var level in new ushort[] { 2, 4, 100 })
        {
            var abilities = catalog.GetLevelAbilities(CharacterInitialProfile.Create(4) with { Level = level });
            Require(abilities.Where(a => catalog.GetByClientId(a.SkillId)?.ClassMask == 4).All(a => a.RawValue == level)
                && abilities.Where(a => catalog.GetByClientId(a.SkillId)?.ClassMask == 0).All(a => a.RawValue == 1),
                "Ordinary base levels did not follow the character, or utility registrations were changed.");
        }
        Require(catalog.GetLevelAbilities(CharacterInitialProfile.Create(4), [9102]).Single(a => a.SkillId == 9102).RawValue == 1
            && !catalog.GetLevelAbilities(CharacterInitialProfile.Create(4)).Any(a => a.SkillId == 9102),
            "Downgrade value refresh incorrectly granted a locked unlearned skill.");
        var uninterpreted = Create(Path.Combine(directory, "field72"), rows =>
            rows.Single(row => row[0] == "9105")[71] = "0");
        Require(uninterpreted.GetInitialAbilities(CharacterInitialProfile.Create(1)).Any(s => s.SkillId == 9105),
            "Uninterpreted Field72 incorrectly gated the candidate initial registration.");
        // Starball base star-release rows carry bit37/flag0x2000000020 but are
        // the learned wheel bases referenced by expert2304 swaps; selector36
        // advanced variants must stay unregistered until a swap grants them.
        var wheel = Create(Path.Combine(directory, "wheel-release"), rows =>
        {
            string[] Release(ushort id, string selector, string flags)
            {
                var row = Fields(87, id);
                row[26] = "Wheel " + id; row[28] = "2"; row[30] = flags; row[31] = selector;
                row[33] = "1"; row[69] = "1"; row[70] = "40"; row[71] = "1"; row[72] = "200";
                return row;
            }
            rows.Add(Release(9110, "35", "2336462209024"));
            rows.Add(Release(9111, "36", "2336462209056"));
        });
        var wheelInitial = wheel.GetInitialAbilities(CharacterInitialProfile.Create(1)).Select(s => s.SkillId).ToHashSet();
        var wheelLevel = wheel.GetLevelAbilities(CharacterInitialProfile.Create(1) with { Level = 85 })
            .Select(a => a.SkillId).ToHashSet();
        Require(wheelInitial.Contains(9110) && !wheelInitial.Contains(9111)
            && wheelLevel.Contains(9110) && !wheelLevel.Contains(9111),
            "Base selector35 release registration required by the wheel/expert swap was filtered out, or a selector36 advanced variant was granted before its replacement.");
        LearningEligibility(catalog);
        TargetingInputs();
        return Task.CompletedTask;
    }

    private static void LearningEligibility(ClientSkillCatalog catalog)
    {
        var registered = new Dictionary<ushort, ushort> { [9100] = 1, [9102] = 1, [9103] = 1, [9105] = 0, [62009] = 1 };
        var context = new PlayerSkillLearningContext(1, 4, 0, registered);
        Require(catalog.AssessLearning(9100, context) is
        { MeetsKnownConditions: true, Seat: PlayerSkillWeaponSeat.Main, RequiredLevel: 1, RegisteredRawValue: 1 },
            "Registered main profession did not pass the known source/level conditions.");
        Require(catalog.AssessLearning(9101, context).Status == PlayerSkillLearningStatus.NotRegistered,
            "A static definition was promoted to learned state without an authoritative registration.");
        Require(catalog.AssessLearning(9102, context) is
        { Status: PlayerSkillLearningStatus.BelowRequiredLevel, RequiredLevel: 4 }
            && catalog.AssessLearning(9102, context with { Level = 4 }).MeetsKnownConditions,
            "Registered higher-level skills ignored the current source requirement.");
        Require(catalog.AssessLearning(9105, context).Status == PlayerSkillLearningStatus.OtherProfession
            && catalog.AssessLearning(9105, context with { SubWeaponMask = null }).Status
                == PlayerSkillLearningStatus.SubWeaponStateUnavailable,
            "Unknown secondary profession was confused with explicitly no secondary weapon.");
        Require(catalog.AssessLearning(9105, context with { SubWeaponMask = 1, Level = 39 }) is
        { Status: PlayerSkillLearningStatus.BelowRequiredLevel, Seat: PlayerSkillWeaponSeat.Sub, RequiredLevel: 40 }
            && catalog.AssessLearning(9105, context with { SubWeaponMask = 1, Level = 40 }) is
            { MeetsKnownConditions: true, RegisteredRawValue: 0 },
            "Secondary learning used the main level, or silently reinterpreted a registered zero raw value.");
        Require(catalog.AssessLearning(9100, context with { MainWeaponMask = 5 }).Status
                == PlayerSkillLearningStatus.InvalidWeaponMask
            && catalog.AssessLearning(9100, context with { SubWeaponMask = 5 }).Status
                == PlayerSkillLearningStatus.InvalidWeaponMask,
            "Combined weapon bits bypassed the current one-profession-per-seat identity.");
        Require(catalog.AssessLearning(9000, context).Status == PlayerSkillLearningStatus.UnknownDefinition,
            "An unrelated skill family was granted a profession-panel learning interpretation.");
        Require(catalog.AssessLearning(62009, context) is
        { MeetsKnownConditions: true, Seat: PlayerSkillWeaponSeat.Common }
            && catalog.AssessLearning(9103, context).Definition?.Kind == 18,
            "Common registrations or special definitions lost their independent catalog identity.");
        Require(catalog.Definitions.Count == 12 && catalog.Definitions.All(s => s.Source is
        { SourceTable: "C_Spell.ini", SourceVersion: "V.1", RawFields.Count: 87 })
            && catalog.GetByClientId(9100)!.Source!.ClientKey == "9100"
            && catalog.GetByClientId(9100)!.Source!.SourceRow == 0,
            "The full profession catalog lost original source identities or raw fields.");
    }

    private static void TargetingInputs()
    {
        var directory = Path.Combine("work", "tmp", "tests", "skill-targeting-" + Guid.NewGuid().ToString("N"));
        var catalog = Create(directory, spells =>
        {
            void Set(ushort id, string mode, string maximum, string shapeExtent)
            {
                var row = spells.Single(row => row[0] == id.ToString());
                row[32] = mode; row[39] = maximum; row[40] = shapeExtent;
                // Neighboring fields are decoys: source column39 must not supply the range.
                row[38] = "999";
            }
            Set(9100, "7", "6", "");
            Set(9101, "8", "2", "5");
            Set(9102, "4294967295", "3.402823466E38", "-5");
            Set(9103, "", "", "");
            Set(9104, "-1", "-1", "NaN");
            Set(9105, "4294967296", "1e100", "Infinity");
            Set(62009, ".", "bad", "-Infinity");
            Set(62029, "4", "0.001", "-0");
        });
        var path = Path.Combine(directory, "reference.db");
        var before = ClientDatasetLoader.Hash(File.ReadAllBytes(path));
        var targeting = catalog.GetByClientId(9100)!.Targeting!;
        Require(targeting is
        {
            SourceTargetMode: 7, TargetMode: 4, BaseMaximumRange: 6,
            BaseMaximumRangeWasEmpty: false, AreaShapeExtent: 0, AreaShapeExtentWasEmpty: true,
            ClientKey: "9100", SourceRow: 0, SourceTable: "C_Spell.ini", SourceVersion: "V.1"
        }
            && targeting.SourceSha256.Length == 64 && targeting.ResourceHash == "0000000000000001"
            && targeting.RawFields.Count == 87 && targeting.RawFields[38] == "999",
            "Targeting input mixed a neighboring column, normalized identity, native empty or source provenance.");
        Require(catalog.GetByClientId(9101)!.Targeting is
        { SourceTargetMode: 8, TargetMode: 5, BaseMaximumRange: 2, AreaShapeExtent: 5, AreaShapeExtentWasEmpty: false },
            "Current source target mode8 was not normalized to5, or AreaShapeExtent was conflated with maximum range.");
        Require(catalog.GetByClientId(9102)!.Targeting is
        { SourceTargetMode: uint.MaxValue, TargetMode: uint.MaxValue, BaseMaximumRange: float.MaxValue, AreaShapeExtent: -5 },
            "Native uint/float boundaries or the uninterpreted finite AreaShapeExtent were changed.");
        Require(catalog.GetByClientId(9103)!.Targeting is
        {
            SourceTargetMode: 0, TargetMode: 0, BaseMaximumRange: 0, BaseMaximumRangeWasEmpty: true,
            AreaShapeExtent: 0, AreaShapeExtentWasEmpty: true
        }, "Exact empty input did not retain native zero with provenance.");
        Require(catalog.GetByClientId(62029)!.Targeting is { TargetMode: 4, BaseMaximumRange: 0.001f, AreaShapeExtent: 0 },
            "Small finite range or negative-zero neutral field was rejected.");
        foreach (var id in new ushort[] { 9104, 9105, 62009 })
        {
            Require(catalog.GetByClientId(id) is { Targeting: null },
                "An invalid targeting input removed the learned definition or admitted unsafe typed data.");
            Require(catalog.GetByClientId(id)?.Source is { RawFields.Count: 87, SourceTable: "C_Spell.ini" },
                "Invalid targeting fields removed independent definition provenance.");
            Require(catalog.TargetingIssues.Where(issue => issue.SkillId == id)
                .Select(issue => issue.SourceColumn).SequenceEqual(new[] { 33, 40, 41 }),
                "Malformed targeting values were not individually diagnosed by original source ordinal.");
        }
        Require(catalog.TargetingIssues.Count == 9 && catalog.GetByClientId(9000) is null
            && catalog.GetObservedInitialAbilities(CharacterInitialProfile.Create(4))
                .Select(skill => skill.SkillId).SequenceEqual(new ushort[] { 9100, 9101, 62005, 62006, 62009, 62029 }),
            "Targeting preparation changed profession filtering or observed initial registration.");
        Require(before == ClientDatasetLoader.Hash(File.ReadAllBytes(path)),
            "Targeting inspection mutated its source database.");
    }

    private static string[] Fields(int count, ushort id)
    {
        var fields = Enumerable.Repeat("", count).ToArray(); fields[0] = id.ToString(); return fields;
    }
    private static string[] Text(int count, ushort id, string name)
    {
        var fields = Fields(count, id); fields[1] = name; return fields;
    }
    private static ClientResourceSource Source(string name, int count, IReadOnlyList<string[]> rows, int hash)
    {
        var translation = name.StartsWith("T_", StringComparison.Ordinal);
        var layout = translation ? string.Join('|', Enumerable.Range(1, count)) + "|" : "";
        var payload = Encoding.UTF8.GetBytes("V.1|" + count + "|" + layout + string.Join('|', rows.SelectMany(r => r)) + "|");
        return new(name, "data", "data/db/" + name, hash.ToString("x16"), ClientDatasetLoader.Hash(payload),
            "utf-8-sig", null, payload, ClientResourceDatasetLoader.Parse(name, "data", payload, translation: translation));
    }
    private static void Require(bool value, string message)
    {
        if (!value) throw new InvalidOperationException(message);
    }
}
