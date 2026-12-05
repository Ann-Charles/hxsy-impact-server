using System.Text.Json;
using Impact.Server.Domain;
using Impact.Server.Persistence;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Protocol;
using Impact.Server.Hosting;

internal static partial class FiveServiceLiveProtocolTests
{
    // Read the retained owner's actual progression/inventory. This pure
    // projection does not connect, acquire an owner or alter business data.
    internal static async Task RetainedSkillLevelProjection()
    {
        var resources = Resources(); var skills = new ClientSkillCatalog(resources);
        (string Name, string Key)[] requested = [("剑盾", "shield"), ("小竖琴", "harp"), ("双手杖", "staff"),
            ("法书", "book"), ("魔枪", "lance"), ("圣剑", "holy")];
        var professions = requested.Select(r => (Mask: skills.Classes.Single(c => c.Name == r.Name).ClassMask,
            r.Key, Name: "组测" + r.Name)).ToArray();
        await using var roster = new PersistentCombatRoster(Directory.GetCurrentDirectory(), 1, professions,
            "six-profession-party-experts60", readExistingOnly: true);
        var member = roster.LoadExisting().Single(m => m.Character.Id == 2962);
        var items = new ClientItemCatalog(new(resources.DatabasePath, resources.GameSha256, resources.PackageIndexSha256), resources);
        var strengthening = new ClientStrengtheningAttributeCatalog(resources, items.GetItem, new(resources));
        var persisted = new CharacterProgressStore(roster.Target).GetOrCreate(member.Character);
        var inventory = new InventoryStore(roster.Target, items.GetItem).Get(member.Character.AccountId, member.Character.Id);
        var intended = new ClientAdventureRoadCatalog(resources, new(resources)).Get(2).ValidateSelection(persisted.Level,
            [40,31,22,13,4,5,30,29,28,27,41,42,43,44,49,58,67,76]);
        var rows = new List<object>();
        foreach (var selection in new[] { persisted.AdventureRoadNodes.ToArray(), intended.ToArray() })
        {
            var profile = strengthening.Rebuild(persisted with { AdventureRoadNodes = selection }, inventory).Profile;
            var attributes = profile.AttributeBuildPlan!.CreateFactory(checked((uint)member.Character.Id))
                .ReadSnapshot(DateTimeOffset.UtcNow);
            Require(attributes.CanCalculateCombat, "Actual retained profile cannot calculate combat.");
            var registered = skills.GetLevelAbilities(profile).ToDictionary(a => a.SkillId, a => (ushort)a.RawValue);
            registered = GameWeaponExpertBusiness.PrepareSkills(skills, new(resources), profile, profile, registered, [])
                .Skills.ToDictionary();
            Console.WriteLine(JsonSerializer.Serialize(new { member.Character.Id, Selection = selection,
                attributes.Skills.GroupLevels, CommonSources = registered.Where(p => skills.GetByClientId(p.Key)?.ClassMask is null or 0)
                    .Select(p => new { Skill = p.Key, Base = p.Value, Kind = skills.GetByClientId(p.Key)?.Kind,
                        Mask = skills.GetByClientId(p.Key)?.ClassMask, Group = skills.GetByClientId(p.Key)?.SpellGroup }) }));
            var values = PlayerSkillLevelPackets.Values(attributes, registered,
                id => skills.GetByClientId(id)?.ClassMask ?? 0, id => skills.GetByClientId(id)?.SpellGroup);
            var common = registered.Where(p => skills.GetByClientId(p.Key)?.ClassMask is null or 0).ToArray();
            Require(common.Length > 0 && common.All(p => values[p.Key] == p.Value),
                "Weapon-group contributions altered a retained common registration.");
            Require(values.Count == registered.Count, "Projection lost a retained registration.");
            if (selection.SequenceEqual(intended))
                Require(attributes.Skills.GroupLevels.Count > 0, "Road4 must exercise the actual group-level branch.");
            rows.Add(new { member.Character.Id, Selection = selection, attributes.Skills.GroupLevels,
                Common = common.Select(p => new { Skill = p.Key, Base = p.Value,
                    Group = skills.GetByClientId(p.Key)?.SpellGroup, Effective = values[p.Key] }), Values = values });
        }
        var evidence = Path.GetFullPath(Environment.GetEnvironmentVariable("HXSY_RETAINED_SKILL_LEVEL_EVIDENCE")
            ?? "work/exports/20261018/retained-shield-skill-level-projection.json");
        Directory.CreateDirectory(Path.GetDirectoryName(evidence)!);
        await File.WriteAllTextAsync(evidence, JsonSerializer.Serialize(new { Passed = true, ReadOnly = true, Retained = true,
            ActualOwner = roster.ReadOwner(member.Character), Rows = rows,
            Boundary = "Actual retained PG profile/inventory and current validated Road4 plan. Pure attribute/wire values only; no new account, actor, fixture or business mutation. Native committed release still requires a live rerun." },
            new JsonSerializerOptions { WriteIndented = true }));
        Console.WriteLine("Retained shield common/group skill-level projection passed; business data unchanged.");
    }
}
