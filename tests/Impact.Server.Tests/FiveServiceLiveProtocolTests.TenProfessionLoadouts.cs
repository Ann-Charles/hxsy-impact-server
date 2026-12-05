using System.Text.Json;
using Impact.Server.Domain;
using Impact.Server.Persistence;
using Impact.Server.Persistence.ClientData;

internal static partial class FiveServiceLiveProtocolTests
{
    internal static async Task PrepareTenProfessionLoadouts()
    {
        var resources = Resources();
        var skills = new ClientSkillCatalog(resources);
        (string Name, string Key)[] names = [("剑盾", "shield"), ("小竖琴", "harp"), ("双手杖", "staff"),
            ("法书", "book"), ("魔枪", "lance"), ("圣剑", "holy")];
        var six = names.Select(n => (Mask: skills.Classes.Single(c => c.Name == n.Name).ClassMask, n.Key, Name: "组测" + n.Name)).ToArray();
        await using var oldRoster = new PersistentCombatRoster(Directory.GetCurrentDirectory(), 1);
        await using var newRoster = new PersistentCombatRoster(Directory.GetCurrentDirectory(), 1, six,
            "six-profession-party-experts60");
        var members = oldRoster.LoadExisting().Select(member => new BossRosterMember(oldRoster, member))
            .Concat(newRoster.LoadExisting().Select(member => new BossRosterMember(newRoster, member))).ToArray();
        await PrepareProfessionLoadouts(resources, members, "HXSY_TEN_LOADOUT_EVIDENCE",
            "work/logs/20261018/ten-profession-loadouts-");
    }

    private static async Task PrepareProfessionLoadouts(ClientResourceCatalog resources, IReadOnlyList<BossRosterMember> members,
        string evidenceEnvironment, string evidencePrefix, IReadOnlyDictionary<uint, string>? teams = null,
        ProfessionLoadoutPlan? qualifiedPlan = null, IReadOnlySet<uint>? selectedMasks = null)
    {
        Require(members.Count > 0 && members.Select(binding => binding.Member.Character.Id).Distinct().Count() == members.Count
            && members.Select(binding => binding.Member.Character.AccountId).Distinct().Count() == members.Count,
            "Profession loadouts require distinct retained characters and accounts.");
        var items = new ClientItemCatalog(new(resources.DatabasePath, resources.GameSha256, resources.PackageIndexSha256), resources);
        var strengthening = new ClientStrengtheningAttributeCatalog(resources, items.GetItem, new(resources));
        var skills = new ClientSkillCatalog(resources);
        var plan = qualifiedPlan ?? BuildProfessionLoadoutPlan(resources, members.Select((binding, index) =>
            new ProfessionLoadoutSelection(index, checked((uint)binding.Member.Character.ClassId),
                skills.Classes.Single(current => current.ClassMask == binding.Member.Character.ClassId).Name,
                binding.Member.Character.ClassId.ToString(System.Globalization.CultureInfo.InvariantCulture),
                teams?.GetValueOrDefault(checked((uint)binding.Member.Character.ClassId)))).ToArray());
        Require(plan.Qualified, "Canonical loadout plan is incomplete: " + string.Join(';', plan.Gaps
            .Concat(plan.Assignments.SelectMany(row => row.Gaps.Select(gap => row.Selection.Profession + "/" + gap)))));
        Require(plan.Assignments.Select(row => row.Selection.ClassMask).ToHashSet()
            .SetEquals(members.Select(binding => checked((uint)binding.Member.Character.ClassId))),
            "The complete loadout plan differs from the retained roster; no identity was replaced.");
        var execution = plan.Assignments.Where(row => selectedMasks is null || selectedMasks.Contains(row.Selection.ClassMask))
            .OrderBy(row => row.Selection.GlobalIndex).ToArray();
        Require(execution.Length > 0, "Loadout preparation filter selected no retained profession.");
        var evidence = Path.GetFullPath(Environment.GetEnvironmentVariable(evidenceEnvironment)
            ?? evidencePrefix + DateTimeOffset.UtcNow.ToString("HHmmss"));
        Directory.CreateDirectory(evidence);
        var chosen = new Dictionary<uint, object>();
        var eidolons = new ClientEidolonCatalog(resources);
        try
        {
            var priorPath = Path.Combine(evidence, "prepared.json");
            if (File.Exists(priorPath))
            {
                using var prior = JsonDocument.Parse(await File.ReadAllTextAsync(priorPath));
                Require(prior.RootElement.TryGetProperty("PlanId", out var previousPlan) && previousPlan.GetString() == plan.PlanId,
                    "Existing preparation evidence has a different/unrecorded plan; retain it and use a new evidence directory.");
                foreach (var entry in prior.RootElement.GetProperty("Members").EnumerateArray())
                {
                    var mask = entry.GetProperty("ClassId").GetUInt32();
                    var binding = members.Single(binding => binding.Member.Character.ClassId == mask);
                    Require(entry.GetProperty("Id").GetInt64() == binding.Member.Character.Id
                        && entry.GetProperty("AccountId").GetInt64() == binding.Member.Character.AccountId
                        && entry.GetProperty("Account").GetString() == binding.Member.Account,
                        "Previous loadout evidence identity differs from the retained roster; nothing was replaced.");
                    chosen.Add(mask, entry.Clone());
                }
            }
            await Write("planned.json", new { plan.PlanId, Plan = plan,
                SelectedGlobalIndices = execution.Select(row => row.Selection.GlobalIndex),
                ActualIdentities = members.Select(binding => new { binding.Member.Character.Id,
                    binding.Member.Character.AccountId, binding.Member.Character.ClassId, binding.Member.Account }) });
            foreach (var assignment in execution)
            {
                var binding = members.Single(binding => binding.Member.Character.ClassId == assignment.Selection.ClassMask);
                var member = binding.Member;
                var roster = binding.Roster;
                await WaitReleased(roster.Target, member.Character);
                var selectedSets = assignment.Sets;
                var weapon = assignment.Weapon ?? throw new InvalidDataException("Qualified loadout lost its main weapon.");
                var templates = selectedSets.SelectMany(p => p.Items.Select(i => i.Id)).Append(weapon.Id).ToArray();
                var inventory = roster.PrepareEquipment(member.Character, templates, resources, items, strengthening);
                var partner = assignment.Eidolon ?? throw new InvalidDataException("Qualified loadout lost its Eidolon.");
                var partnerKey = partner.Key;
                var state = roster.PrepareEidolon(member.Character, partnerKey.ItemId, partnerKey.PartnerClientId, partner.ReferenceLevel,
                    resources, items, eidolons);
                var owned = state.Owned.Single(eidolon => eidolon.PartnerClientId == partnerKey.PartnerClientId);
                _ = eidolons.GetCombatAppearance(owned.PartnerClientId, owned.Level, owned.Star);
                chosen[assignment.Selection.ClassMask] = new { member.Account, member.Character.Id, member.Character.AccountId, member.Character.ClassId,
                    assignment.Selection.GlobalIndex, assignment.Selection.Team, JournalPath = roster.Path,
                    Sets = selectedSets.Select(p => new { p.Id, p.Name, Items = p.Items.Select(i => i.Id), p.ActiveRewards }), Weapon = weapon.Id,
                    Eidolon = partnerKey.PartnerClientId, owned.Level, owned.Star, ActualOwned = owned, ActualTeam = state.Team,
                    Equipment = inventory.Items.Where(i => inventory.Containers.Any(c => c.Id == i.ContainerId && c.Kind == InventoryContainerKind.Equipment)),
                    Retained = true, CombatTested = false };
                await Write("prepared.json", new { Complete = false, plan.PlanId, Members = Chosen() });
                Console.WriteLine("LOADOUT actual char=" + member.Character.Id + "; globalIndex=" + assignment.Selection.GlobalIndex
                    + "; sets=" + string.Join(',', selectedSets.Select(s => s.Id))
                    + "; weapon=" + weapon.Id + "; partner=" + partnerKey.PartnerClientId);
            }
            await Write("prepared.json", new { Complete = true, Retained = true, CombatTested = false, plan.PlanId, Members = Chosen(),
                PreparedWholePlan = chosen.Count == plan.Assignments.Count,
                SelectedGlobalIndices = execution.Select(row => row.Selection.GlobalIndex),
                TeamMembers = teams?.GroupBy(pair => pair.Value).Select(group => new { Team = group.Key, ExpectedMemberCount = group.Count(),
                    Classes = group.Select(pair => pair.Key).Order().ToArray() }).ToArray(),
                Preparation = members.Select(binding => binding.Roster).Distinct().SelectMany(roster => roster.Preparation),
                resources.GameSha256, resources.PackageIndexSha256,
                Boundary = "Actual retained equipment/ownership/formation setup, not battle acceptance or natural Eidolon progression." });
        }
        catch (Exception error) when (error is not OutOfMemoryException)
        {
            var failureName = File.Exists(Path.Combine(evidence, "failure.json"))
                ? "failure-" + DateTimeOffset.UtcNow.ToString("HHmmssfffffff") + ".json" : "failure.json";
            await Write(failureName, new { Error = error.ToString(), plan.PlanId, Members = Chosen(), Retained = true }); throw;
        }

        object[] Chosen() => plan.Assignments.Where(row => chosen.ContainsKey(row.Selection.ClassMask))
            .OrderBy(row => row.Selection.GlobalIndex).Select(row => chosen[row.Selection.ClassMask]).ToArray();
        Task Write(string name, object value) => File.WriteAllTextAsync(Path.Combine(evidence, name),
            JsonSerializer.Serialize(value, new JsonSerializerOptions { WriteIndented = true }));
    }
}
