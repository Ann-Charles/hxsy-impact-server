using System.Globalization;
using System.Text.Json;
using Impact.Server.Domain;
using Impact.Server.Persistence.ClientData;

internal static partial class FiveServiceLiveProtocolTests
{
    internal static async Task PlanTenProfessionBossLoadouts()
    {
        var resources = Resources();
        var scenes = new ClientSceneCatalog(resources.DatabasePath, resources.GameSha256, resources.PackageIndexSha256);
        var monsterSkills = new ClientMonsterSkillCatalog(resources);
        var bossRows = new List<object>();
        var definitions = resources.GetAll("C_Biology.ini").Where(r => r.ClientId is > 0 && r.Fields.Length == 71
            && r.Fields[10] == "5" && r.Fields[6] is "4" or "11"
            && uint.TryParse(r.Fields[8], out var level) && level is >= 40 and <= 85
            && uint.TryParse(r.Fields[20], out var hp) && hp is >= 1000000 and <= 100000000)
            .GroupBy(r => uint.Parse(r.Fields[8], CultureInfo.InvariantCulture))
            .OrderByDescending(g => g.Key).SelectMany(g => g.OrderBy(r => uint.Parse(r.Fields[20], CultureInfo.InvariantCulture)).Take(12)).ToArray();
        foreach (var row in definitions)
        {
            try
            {
                var biology = scenes.GetBiologyDefinition(row.ClientId!.Value);
                var ai = monsterSkills.Get(biology);
                var phases = ai?.Phases.Select(p => new { p.HpThreshold, p.BattleChance, p.BattleSkillId,
                    p.TimingSeconds, p.TimedSkills, p.StageEffectId, p.StageEffectQualified }).ToArray();
                bossRows.Add(new { biology.ClientId, biology.DisplayName, biology.TemplateLevel, biology.TemplateMaxHp,
                    biology.TemplateAiClientId, Phases = phases, Actions = ai?.Actions.Select(p => new {
                        Skill = p.Key, p.Value.Definition.TargetMode, p.Value.Definition.EffectIds,
                        p.Value.Definition.Damage.Attribute,
                        p.Value.Hits, p.Value.Cooldown, p.Value.EffectGaps }).ToArray(),
                    Gaps = ai?.Gaps, HasActualSkillPlan = ai?.Actions.Count > 0,
                    HasHpStages = ai?.Phases.Select(p => p.HpThreshold).Distinct().Count() > 1,
                    Boundary = "Static runtime-plan qualification only; Boss AI, HP transitions and battle outcomes remain untested." });
            }
            catch (Exception error) when (error is InvalidDataException or FormatException or OverflowException)
            { bossRows.Add(new { row.ClientId, Error = error.Message }); }
        }
        var items = new ClientItemCatalog(new(resources.DatabasePath, resources.GameSha256, resources.PackageIndexSha256), resources);
        var strengthening = new ClientStrengtheningAttributeCatalog(resources, items.GetItem, new(resources));
        var grants = new ClientGmItemGrantCatalog(items, resources);
        var sets = new ClientEquipmentSetCatalog(resources);
        var setRows = new List<object>();
        foreach (var set in sets.GetDefinitions())
        {
            var chosen = new List<ItemDefinition>();
            var gaps = new List<string>();
            foreach (var group in set.MemberGroups.Where(g => g.Count > 0))
            {
                foreach (var id in group)
                {
                    try
                    {
                        var item = items.GetItem(id);
                        if (item is not { RequiredLevel: <= 85, EquipmentGroup: 0, EquipmentSlot: not null }
                            || item.EquipmentSlot == 5 || chosen.Any(i => i.EquipmentSlot == item.EquipmentSlot)) continue;
                        var row = resources.GetByClientId("C_Item.ini", id).Single();
                        _ = grants.Resolve("C_Item.ini", row.ClientKey, id);
                        _ = strengthening.GetDefinition(id);
                        chosen.Add(item);
                        break;
                    }
                    catch (Exception error) when (error is InvalidDataException or FormatException or OverflowException or InvalidOperationException)
                    { gaps.Add(id + ":" + error.Message); }
                }
            }
            if (chosen.Count < 2 || !set.Rewards.Any(r => chosen.Count >= r.RequiredPieces)) continue;
            setRows.Add(new { set.Id, set.Name, Items = chosen.Select(i => new { i.Id, i.RequiredLevel, i.EquipmentSlot }),
                ActiveRewardCandidates = set.Rewards.Where(r => chosen.Count >= r.RequiredPieces), Gaps = gaps,
                Boundary = "Canonical item/grant/strengthening definitions qualified; character restrictions and complete set-effect projection still required before equipping." });
        }
        var destination = Path.GetFullPath(Environment.GetEnvironmentVariable("HXSY_BOSS_PLAN_EVIDENCE")
            ?? "work/exports/20261018/ten-profession-boss-loadout-plan.json");
        Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
        await File.WriteAllTextAsync(destination, JsonSerializer.Serialize(new { resources.GameSha256, resources.PackageIndexSha256,
            Sources = new[] { "C_Biology.ini", "C_Ai.ini", "C_Spell.ini", "C_EquipSet.ini", "C_Item.ini" }.Select(resources.GetSourceInfo),
            Bosses = bossRows, Sets = setRows }, new JsonSerializerOptions { WriteIndented = true }));
        Console.WriteLine("BOSS/LOADOUT canonical candidates: bosses=" + bossRows.Count + "; sets=" + setRows.Count + "; " + destination);
    }
}
