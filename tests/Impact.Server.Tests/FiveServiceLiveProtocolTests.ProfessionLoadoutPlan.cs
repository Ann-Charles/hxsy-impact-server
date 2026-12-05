using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Impact.Server.Domain;
using Impact.Server.Persistence.ClientData;

internal static partial class FiveServiceLiveProtocolTests
{
    private sealed record ProfessionLoadoutSelection(int GlobalIndex, uint ClassMask, string Profession, string Key, string? Team);
    private sealed record ProfessionLoadoutRejection(string Family, uint ClientId, string Stage, string Reason);
    private sealed record ProfessionLoadoutItem(uint Id, string Name, byte RequiredLevel, ushort? Slot,
        uint ClassMask, string Source, string ClientKey, IReadOnlyList<uint> BaseEffects,
        IReadOnlyList<uint> MilestoneEffects, IReadOnlyList<uint> QualityEffects);
    private sealed record ProfessionSetMemberPool(int GroupIndex, IReadOnlyList<ProfessionLoadoutItem> LegalItems);
    private sealed record ProfessionLoadoutReward(int RequiredPieces, uint ItemId, string Source, IReadOnlyList<uint> Effects);
    private sealed record ProfessionLoadoutSet(uint Id, string Name, IReadOnlyList<ProfessionLoadoutItem> Items,
        IReadOnlyList<ProfessionSetMemberPool> MemberPools, IReadOnlyList<ProfessionLoadoutReward> ActiveRewards);
    private sealed record ProfessionWeaponPool(uint ClassMask, IReadOnlyList<ProfessionLoadoutItem> Items);
    private sealed record ProfessionLoadoutPartner(EidolonKeyDefinition Key, string Name, uint PictureId,
        uint MaximumHp, ushort ReferenceLevel, byte ReferenceStar, IReadOnlyList<ushort> BaseSkills,
        EidolonGrowthDefinition Growth)
    {
        public IReadOnlyList<EidolonKeyDefinition> AlternativeKeys { get; init; } = [];
    }
    private sealed record ProfessionLoadoutAssignment(ProfessionLoadoutSelection Selection,
        IReadOnlyList<ProfessionLoadoutSet> Sets, ProfessionLoadoutItem? Weapon,
        ProfessionLoadoutPartner? Eidolon, IReadOnlyList<string> Gaps);
    private sealed record ProfessionLoadoutPlan(string GameSha256, string PackageIndexSha256,
        IReadOnlyList<ClientResourceSourceInfo?> Sources, IReadOnlyList<ProfessionLoadoutSet> SetPool,
        IReadOnlyList<ProfessionWeaponPool> WeaponPools, IReadOnlyList<ProfessionLoadoutPartner> EidolonPool,
        IReadOnlyList<ProfessionLoadoutRejection> Rejections, IReadOnlyList<ProfessionLoadoutAssignment> Assignments,
        IReadOnlyList<string> Gaps)
    {
        public string PlanId { get; init; } = "";
        public bool Qualified => Gaps.Count == 0 && Assignments.Count > 0 && Assignments.All(row => row.Gaps.Count == 0);
        public string Policy => "Canonical level70..85/group0 equipment usable at85; first fully qualified member in each "
            + "original set group; set pools ordered by minimum level descending then ID; weapons by level descending then ID. "
            + "All global indices fixed before any preparation filter. Set and legal Eidolon pools use global-index modulo; "
            + "Eidolons need diversity, not global uniqueness. No item prototypes, RNG or account state are created.";
        public string Boundary => "Pure Catalog plan, not actual ownership, equipped instances or battle acceptance. "
            + "Grant/generation/strengthening definitions, all possible quality and milestone effect graphs, active reward graphs "
            + "and full Eidolon combat appearance are qualified. Actual random qualities, character requirements, cumulative "
            + "attributes and existing higher Eidolon level/star still require the retained-role public preparation/Rebuild.";
    }

    // This method takes only canonical Catalog data and profession selections.
    // It must not construct/load a roster, inspect credentials or open business IO.
    private static ProfessionLoadoutPlan BuildProfessionLoadoutPlan(ClientResourceCatalog resources,
        IReadOnlyList<ProfessionLoadoutSelection> selections)
    {
        Require(selections.Count > 0 && selections.Select(row => row.ClassMask).Distinct().Count() == selections.Count
            && selections.Select(row => row.GlobalIndex).SequenceEqual(Enumerable.Range(0, selections.Count)),
            "Loadout plan needs a complete ordered distinct profession selection.");
        var items = new ClientItemCatalog(new(resources.DatabasePath, resources.GameSha256, resources.PackageIndexSha256), resources);
        var weapons = new ClientMainWeaponCatalog(resources);
        var strengthening = new ClientStrengtheningAttributeCatalog(resources, items.GetItem, weapons);
        var grants = new ClientGmItemGrantCatalog(items, resources);
        var generation = new ClientEquipmentGenerationCatalog(resources);
        var combos = new ClientEquipmentQualityComboCatalog(resources);
        var effects = new ClientCombatEffectCatalog(resources);
        var programs = new ClientCombatEffectProgramCatalog(effects, new(resources));
        var events = new ClientEquipmentEventCatalog(resources);
        var eidolons = new ClientEidolonCatalog(resources);
        var itemRows = resources.GetAll("C_Item.ini");
        var rejected = new List<ProfessionLoadoutRejection>();
        var qualifiedItems = new Dictionary<uint, ProfessionLoadoutItem?>();
        var qualifiedGraphs = new HashSet<uint>();
        var setPool = new List<ProfessionLoadoutSet>();
        foreach (var set in new ClientEquipmentSetCatalog(resources).GetDefinitions())
        {
            var memberPools = set.MemberGroups.Select((group, index) => new ProfessionSetMemberPool(index,
                group.Select(QualifySetMember).OfType<ProfessionLoadoutItem>().ToArray())).ToArray();
            var selected = memberPools.Where(group => group.LegalItems.Count > 0).Select(group => group.LegalItems[0]).ToArray();
            if (selected.Length < 2 || selected.Any(item => item.Slot is null)
                || selected.Select(item => item.Slot).Distinct().Count() != selected.Length
                || !set.Rewards.Any(reward => selected.Length >= reward.RequiredPieces))
            {
                Reject("set", set.Id, "shape", "not-two-distinct-usable-slots-with-an-active-reward");
                continue;
            }
            try
            {
                var rewards = set.Rewards.Where(reward => selected.Length >= reward.RequiredPieces).Select(reward =>
                {
                    var item = items.GetItem(reward.ItemId) ?? throw new InvalidDataException("reward-template-unavailable/" + reward.ItemId);
                    if (item.ItemType != 61) throw new InvalidDataException("reward-template-is-not-type61/" + reward.ItemId);
                    foreach (var effect in item.EffectIds)
                    {
                        QualifyGraph(effect);
                        if (effects.Get(effect).Definition!.PeriodTenths != 0)
                            throw new InvalidDataException("set-reward-periodic-source-needs-lifecycle-owner/" + effect);
                    }
                    return new ProfessionLoadoutReward(reward.RequiredPieces, reward.ItemId, item.SourceName, item.EffectIds);
                }).ToArray();
                setPool.Add(new(set.Id, set.Name, selected, memberPools, rewards));
            }
            catch (Exception error) when (LoadoutCatalogError(error)) { Reject("set", set.Id, "active-reward-graph", error.Message); }
        }
        var weaponCandidates = selections.ToDictionary(selection => selection.ClassMask, _ => new List<ProfessionLoadoutItem>());
        foreach (var row in itemRows.Where(row => row.ClientId is > 0 && row.Fields.Length == 69 && row.Fields[9] == "9"))
        {
            try
            {
                var item = items.GetItem(row.ClientId!.Value) ?? throw new InvalidDataException("weapon-item-definition-unavailable");
                var weapon = weapons.GetDefinition(item.Id) ?? throw new InvalidDataException("main-weapon-definition-unavailable");
                if (!weaponCandidates.TryGetValue(weapon.WeaponClassMask, out var candidates)) continue;
                if (QualifyEquipment(item.Id) is { Slot: 5 } candidate)
                {
                    if (candidate.ClassMask != 0 && (candidate.ClassMask & weapon.WeaponClassMask) == 0)
                        Reject("weapon", item.Id, "requirements", "item-class-restriction-does-not-match-the-weapon-family");
                    else candidates.Add(candidate);
                }
            }
            catch (Exception error) when (LoadoutCatalogError(error)) { Reject("weapon", row.ClientId!.Value, "definition", error.Message); }
        }
        var weaponPools = selections.Select(selection => new ProfessionWeaponPool(selection.ClassMask,
            weaponCandidates[selection.ClassMask].OrderByDescending(item => item.RequiredLevel).ThenBy(item => item.Id).ToArray())).ToArray();
        var partners = new List<ProfessionLoadoutPartner>();
        foreach (var row in itemRows.Where(row => row.ClientId is > 0
            && row.Fields.Length == 69 && row.Fields[8] == "70"))
        {
            uint? partner = null;
            try
            {
                var key = eidolons.GetKey(row.ClientId!.Value) ?? throw new InvalidDataException("key-definition-unqualified");
                partner = key.PartnerClientId;
                if (key.RequiredLevel > 85 || key.ClassMask != 0) throw new InvalidDataException("key-not-unrestricted-and-usable-at85");
                _ = grants.Resolve("C_Item.ini", row.ClientKey, key.ItemId);
                var appearance = eidolons.GetCombatAppearance(key.PartnerClientId, 80, 1);
                var growth = eidolons.GetGrowth(key.PartnerClientId, 80, 1);
                partners.Add(new(key, eidolons.GetEidolon(key.PartnerClientId)!.Name, appearance.PictureId,
                    appearance.TemplateHp, 80, 1, appearance.Combat!.Skills.Actions.Keys.Order().ToArray(), growth));
            }
            catch (Exception error) when (LoadoutCatalogError(error))
            {
                Reject("eidolon-key", row.ClientId!.Value, partner is { } known ? "partner/" + known : "key", error.Message);
            }
        }
        var orderedPartners = partners.GroupBy(candidate => candidate.Key.PartnerClientId)
            .Select(group => group.First() with { AlternativeKeys = group.Select(candidate => candidate.Key).ToArray() })
            .OrderBy(candidate => candidate.Key.PartnerClientId).ToArray();
        var gaps = new List<string>();
        if (orderedPartners.Length < 2) gaps.Add("fewer-than-two-complete-current-eidolon-combat-candidates");
        ushort[][] slotGroups = [[1, 2], [3, 7, 8], [4, 9, 10]];
        var assignments = selections.Select(selection =>
        {
            var rowGaps = new List<string>(); var selectedSets = new List<ProfessionLoadoutSet>();
            foreach (var slots in slotGroups)
            {
                var pool = setPool.Where(candidate => candidate.Items.Select(item => item.Slot!.Value).Order().SequenceEqual(slots.Order()))
                    .OrderByDescending(candidate => candidate.Items.Min(item => item.RequiredLevel)).ThenBy(candidate => candidate.Id).ToArray();
                if (pool.Length == 0) rowGaps.Add("no-qualified-set-for-slots/" + string.Join(',', slots));
                else selectedSets.Add(pool[selection.GlobalIndex % pool.Length]);
            }
            var weapon = weaponPools.Single(pool => pool.ClassMask == selection.ClassMask).Items.FirstOrDefault();
            if (weapon is null) rowGaps.Add("no-qualified-current-main-weapon");
            var partner = orderedPartners.Length == 0 ? null : orderedPartners[selection.GlobalIndex % orderedPartners.Length];
            if (partner is null) rowGaps.Add("no-qualified-current-eidolon");
            return new ProfessionLoadoutAssignment(selection, selectedSets, weapon, partner, rowGaps);
        }).ToArray();
        foreach (var group in assignments.Where(row => row.Selection.Team is not null).GroupBy(row => row.Selection.Team))
            if (group.Count() > 1 && (group.Select(row => string.Join(',', row.Sets.Select(set => set.Id))).Distinct().Count() < 2
                || group.Select(row => row.Eidolon?.Key.PartnerClientId).Distinct().Count() < 2))
                gaps.Add("team-loadout-or-eidolon-diversity-unavailable/" + group.Key);
        var plan = new ProfessionLoadoutPlan(resources.GameSha256, resources.PackageIndexSha256,
            new[] { "C_EquipSet.ini", "C_Item.ini", "C_ItemMall.ini", "C_StrengthEnchant.ini", "C_ItemCombo.ini",
                "C_Enchant.ini", "C_Spell.ini", "C_Partner.ini", "C_PartnerGrow.ini", "C_Parameter.ini" }.Select(resources.GetSourceInfo).ToArray(),
            setPool.OrderBy(set => set.Id).ToArray(), weaponPools, orderedPartners, rejected, assignments, gaps);
        return plan with { PlanId = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(plan)))).ToLowerInvariant() };

        void Reject(string family, uint id, string stage, string reason)
            => rejected.Add(new(family, id, stage, reason));
        ProfessionLoadoutItem? QualifySetMember(uint id)
        {
            var item = QualifyEquipment(id);
            if (item is { ClassMask: not 0 })
            { Reject("set-member", id, "shared-set", "class-restricted-member-not-in-the-shared-set-pool"); return null; }
            return item;
        }
        void QualifyGraph(uint id)
        {
            if (qualifiedGraphs.Contains(id)) return;
            var source = effects.Get(id).Definition ?? throw new InvalidDataException("effect-source-unavailable/" + id);
            // This shared Catalog graph walker covers Once/periodic/End,
            // conditional/activity children and spell-hit references as well.
            programs.CommandFactory.QualifyAttackTriggerGraph(source);
            if (source.EventMacroSlots.Count != 0 && events.Get(id) is null)
                throw new InvalidDataException("equipment-event-owner-unavailable/" + id);
            qualifiedGraphs.Add(id);
        }
        ProfessionLoadoutItem? QualifyEquipment(uint id)
        {
            if (qualifiedItems.TryGetValue(id, out var cached)) return cached;
            try
            {
                var item = items.GetItem(id) ?? throw new InvalidDataException("item-definition-unavailable");
                if (item.RequiredLevel is < 70 or > 85 || item.MaximumLevel is > 0 and < 85
                    || item.EquipmentGroup != 0 || item.EquipmentSlot is null)
                    throw new InvalidDataException("outside-level70..85-group0-equipment-scope");
                var row = resources.GetByClientId("C_Item.ini", id).Single();
                _ = grants.Resolve("C_Item.ini", row.ClientKey, id);
                var definition = strengthening.GetDefinition(id);
                var random = generation.GetDefinition(id);
                var quality = random.Policy.Category0.Concat(random.Policy.Category1).Select(candidate => combos.GetDefinition(candidate.ReferenceId)).ToArray();
                if (quality.Any(combo => combo.AdditionalAttributes.Count != 0 || combo.AttackAttribute > 6))
                    throw new InvalidDataException("random-quality-pool-has-unmapped-native-attributes");
                var baseEffects = definition.BaseEffects.Select(effect => effect.EffectId).Distinct().ToArray();
                var milestones = definition.Milestones.Select(milestone => milestone.Macro.EffectId).Distinct().ToArray();
                var qualityEffects = quality.Select(combo => combo.EffectId).Where(effect => effect != 0).Distinct().ToArray();
                foreach (var effect in baseEffects.Concat(milestones).Concat(qualityEffects).Distinct()) QualifyGraph(effect);
                return qualifiedItems[id] = new(item.Id, item.Name, item.RequiredLevel, item.EquipmentSlot, item.RequiredClassMask,
                    "C_Item.ini", row.ClientKey, baseEffects, milestones, qualityEffects);
            }
            catch (Exception error) when (LoadoutCatalogError(error))
            { Reject("equipment", id, "grant-strengthening-full-effect-graph", error.Message); qualifiedItems[id] = null; return null; }
        }
    }

    private static bool LoadoutCatalogError(Exception error)
        => error is InvalidDataException or IOException or FormatException or OverflowException or InvalidOperationException or ArgumentException;
}
