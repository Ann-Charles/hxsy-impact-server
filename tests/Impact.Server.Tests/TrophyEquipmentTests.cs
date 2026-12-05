using Impact.Server.Domain;
using Impact.Server.Persistence.ClientData;

// Development delivery: registered for concentrated testing, not run per feature.
internal static class TrophyEquipmentTests
{
    internal static Task Run()
    {
        const string path = "work/runtime/sqlite/impact_client_18_0_1_58.db";
        const string game = PlayerCombatCacheSnapshot.ClientSha256;
        const string index = "0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388";
        var resources = new ClientResourceCatalog(path, game, index);
        var items = new ClientItemCatalog(new ClientDataCatalog(path, game, index), resources);
        var definitions = new ClientCombatEffectCatalog(resources);
        var events = new ClientEquipmentEventCatalog(resources);
        var weapons = new ClientMainWeaponCatalog(resources);
        var equipment = new ClientStrengtheningAttributeCatalog(resources, items.GetItem, weapons);
        var profile = equipment.InitializeStatPoints(CharacterInitialProfile.Create(4) with
        {
            Level = 85, Provenance = PlayerEquipmentAttributeBaseline.LevelGrowthProfileProvenance
        }, administrative: true);
        var trophies = resources.GetAll("C_Item.ini").Where(r => r.ClientId.HasValue && r.Fields[8] == "39"
            && r.Fields[13] == "85").Select(r => items.GetItem(r.ClientId!.Value)!).ToArray();
        Require(trophies.Length == 9, "Current hash-bound level85 trophy fixture differs.");
        foreach (var item in trophies)
        {
            Require(item.EquipmentGroup == 0 && item.AllowsEquipmentSlot(11) && item.AllowsEquipmentSlot(12), "Trophy lost one native slot.");
            var instance = InventoryItemFactory.CreateBase(item, 1) with { InstanceId = item.Id, ContainerId = 1, Slot = 11 };
            var projection = equipment.Rebuild(profile, Snapshot(instance));
            Require(projection.Contributions.Count == 1 && projection.UnappliedEffects.Count == 0,
                $"Trophy {item.Id} did not qualify its complete permanent/event graph.");
            foreach (var id in item.EffectIds)
            {
                var original = definitions.Get(id).Definition!;
                var capability = events.Get(id);
                if (original.EventMacroSlots.Count == 0) Require(capability is null, "Permanent trophy acquired a trigger.");
                else
                {
                    Require(capability is not null && capability.Program.Gaps.Count == 0
                        && capability.Program.Definition.EffectId == id && capability.Program.Definition.EventMacroSlots.Count == 0
                        && SameMacros(capability.Program.Definition.Macros, original.EventMacros),
                        $"Event {id} copied the parent's permanent commands or changed identity.");
                    Require(definitions.Get(id).Definition!.EventMacroSlots.SequenceEqual(original.EventMacroSlots), "Event compilation mutated the canonical parent.");
                }
            }
        }
        var first = InventoryItemFactory.CreateBase(trophies[0], 1) with { InstanceId = 1, ContainerId = 1, Slot = 11 };
        var second = InventoryItemFactory.CreateBase(trophies[1], 1) with { InstanceId = 2, ContainerId = 1, Slot = 12 };
        var dual = equipment.Rebuild(profile, Snapshot(first, second));
        Require(dual.Contributions.Count == 2 && dual.EquipmentEvents.Count == 2
            && dual.Profile.AttributeBuildPlan!.EquipmentEvents.Count == 2, "Dual slots did not share the same complete attribute/event plan.");
        var unarmed = equipment.Rebuild(profile, Snapshot());
        Require(unarmed.EquipmentEvents.Count == 0 && unarmed.Profile.AttributeBuildPlan!.EquipmentEvents.Count == 0,
            "Unequip retained future trigger producers.");
        var stack = events.Get(42938)!;
        Require(stack.Program.Definition.MaximumStack == 5 && stack.DurationTenths == 150, "Stack/lifetime inputs were lost.");
        var heal = events.Get(42940)!;
        Require(heal.CooldownTenths == 120 && heal.Program.Once.OfType<CandidateEffectPeriodicHealthAction>().Single().MinimumRate == 6,
            "HP percentage or event cooldown was mis-scaled.");
        var slow = events.Get(42941)!;
        Require(slow.Trigger == 2 && slow.Program.Definition.Kind == 2, "Target-side trophy became a self Buff.");
        var fixedHeal = events.Get(42619)!;
        Require(fixedHeal.Trigger == 3 && fixedHeal.Program.Once.Count == 0
            && fixedHeal.Program.Definition.CandidatePeriodTenths == 10
            && fixedHeal.Program.PeriodicCommands.OfType<CandidateEffectPeriodicHealthAction>().Single().FixedHealthAmount == 792,
            "Fixed HP equipment recovery became an attribute, percentage, or immediate heal.");
        return Task.CompletedTask;
    }

    private static InventorySnapshot Snapshot(params InventoryItem[] items) => new(
        [new(0, 30, InventoryContainerKind.Bag), new(1, 32, InventoryContainerKind.Equipment)], items);
    private static bool SameMacros(IEnumerable<CurrentCombatEffectMacro> actual, IEnumerable<CurrentCombatEffectMacro> expected)
    {
        var left = actual.ToArray(); var right = expected.ToArray();
        return left.Length == right.Length && left.Zip(right).All(pair =>
            pair.First.SourceSlot == pair.Second.SourceSlot && pair.First.Kind == pair.Second.Kind
            && pair.First.RawParameters.SequenceEqual(pair.Second.RawParameters)
            && (pair.First.Command is null && pair.Second.Command is null
                || pair.First.Command is { } a && pair.Second.Command is { } b
                    && a.Kind == b.Kind && a.Parameters.SequenceEqual(b.Parameters)));
    }
    private static void Require(bool value, string reason) { if (!value) throw new InvalidOperationException(reason); }
}
