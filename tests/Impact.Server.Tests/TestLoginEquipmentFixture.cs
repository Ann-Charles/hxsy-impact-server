using Impact.Server.Domain;
using Impact.Server.Persistence;
using Impact.Server.Persistence.ClientData;

// TestLogin deliberately uses slot-only synthetic armor. Give that fixture
// zero equipment contributions through the real common plan, rather than
// qualifying its invented definition as current client combat data.
internal static class TestLoginEquipmentFixture
{
    internal static (ClientMainWeaponCatalog Catalog, PlayerWeaponResourceStore Store) Create(
        BusinessDatabaseTarget target, Func<uint, ItemDefinition?> definitions)
    {
        var resources = new ClientResourceCatalog("work/runtime/sqlite/impact_client_18_0_1_58.db",
            ClientPlayerAttributeCatalog.CurrentGameSha256, ClientPlayerAttributeCatalog.CurrentPackageIndexSha256);
        var catalog = new ClientMainWeaponCatalog(resources, new ZeroArmorAdapter(definitions));
        return (catalog, new(target, catalog));
    }

    private sealed class ZeroArmorAdapter(Func<uint, ItemDefinition?> definitions) : IPlayerEquipmentContributionAdapter
    {
        public bool TryCreateContribution(MainWeaponDefinition definition, InventoryItem instance,
            out MainWeaponAttributeContribution? contribution, out string? reason)
        { contribution = null; reason = "Synthetic TCP slot fixture supplies no weapon contribution."; return false; }

        public bool TryCreateUnarmed(CharacterInitialProfile profile, InventorySnapshot inventory,
            WeaponAttributePercentages? activeAttributePercentages,
            out PlayerUnarmedCombatCapability? capability, out string? reason)
        { capability = null; reason = "Synthetic TCP slot fixture supplies no unarmed combat capability."; return false; }

        public bool TryRebuild(CharacterInitialProfile profile, InventorySnapshot inventory,
            WeaponAttributePercentages? activeAttributePercentages,
            out StrengtheningAttributeProjection? projection, out string? reason)
        {
            projection = null;
            try
            {
                var baseline = new PlayerEquipmentAttributeBaseline(profile.ClassMask, profile.Level,
                    new(checked((int)profile.DerivedField72), checked((int)profile.DerivedField32),
                        checked((int)profile.DerivedField80), checked((int)profile.MaxHp),
                        checked((int)profile.DerivedField36), checked((int)profile.DerivedField40)),
                    checked((int)profile.DerivedField76), profile.DerivedField48, profile.DerivedField52,
                    profile.DerivedField56, profile.DerivedField60, profile.Provenance,
                    "Synthetic TCP zero-attribute armor fixture; captured profile baseline");
                baseline.ValidateFor(profile);
                var template = profile with { EquipmentAttributeBaseline = baseline };
                var factory = new PlayerAttributeFactory(1, PlayerAttributeMacroFactory.QualifiedDefinitions);
                PlayerAttributeSourceUpdate Values(AttributeSource source, params (string Key, double Value)[] values)
                    => new(source, Array.AsReadOnly(values.Select((value, ordinal) =>
                        factory.Create(source, ordinal, value.Key, value.Value, PlayerAttributeBuildPlan.Add)).ToArray()));
                var updates = new List<PlayerAttributeSourceUpdate>
                {
                    Values(PlayerAttributeBuildPlan.LevelSource,
                        ("baseline.attack", profile.DerivedField72), ("baseline.sub-attack", profile.DerivedField76),
                        ("baseline.critical", profile.DerivedField32), ("baseline.speed", profile.DerivedField80),
                        ("baseline.hp", profile.MaxHp), ("baseline.defence", profile.DerivedField36),
                        ("baseline.dodge", profile.DerivedField40), ("baseline.level", profile.Level),
                        ("baseline.class", profile.ClassMask), ("baseline.secondary-class", profile.SecondaryClassMask)),
                    Values(PlayerAttributeBuildPlan.DefaultsSource,
                        ("baseline.critical-damage", profile.DerivedField48), ("baseline.hit", profile.DerivedField52),
                        ("baseline.healing", profile.DerivedField56), ("baseline.clock", profile.DerivedField60),
                        ("baseline.movement", profile.DerivedField64 / 100f)),
                    Values(PlayerAttributeBuildPlan.PointsSource, ("points.damage-basis", 0), ("points.hp-basis", 0))
                };
                var groups = inventory.Containers.Where(group => group.Kind == InventoryContainerKind.Equipment)
                    .ToDictionary(group => group.Id);
                foreach (var item in inventory.Items.Where(item => groups.ContainsKey(item.ContainerId)))
                {
                    var definition = definitions(item.TemplateId);
                    var group = groups[item.ContainerId];
                    if (definition?.EquipmentSlot is null || !definition.AllowsEquipmentSlot(item.Slot)
                        || definition.EquipmentGroup != group.GroupId || item.Slot >= group.Capacity
                        || item.Quantity != 1 || item.Slot is 5 or 6)
                        throw new InvalidDataException("Synthetic slot fixture has an unknown or unqualified equipment instance.");
                    updates.Add(Values(new(AttributeSourceKind.Equipment, $"equipped/{item.InstanceId}"),
                        ("basic.flat.attack", 0), ("basic.flat.critical", 0), ("basic.flat.speed", 0),
                        ("basic.flat.hp", 0), ("basic.flat.defence", 0), ("basic.flat.dodge", 0)));
                }
                if (activeAttributePercentages is { } active)
                {
                    float[] values = [active.Attack, active.Critical, active.Speed, active.MaxHp, active.Defence, active.Dodge];
                    updates.Add(Values(new(AttributeSourceKind.Buff, "fixture/active-attributes"),
                        PlayerAttributeMacroFactory.BasicRateIds.Zip(values).Select(pair => (pair.First, (double)pair.Second)).ToArray()));
                }
                var plan = new PlayerAttributeBuildPlan(template, updates);
                var frame = plan.CreateFactory(1).ReadSnapshot(DateTimeOffset.MinValue);
                if (frame.Core?.PanelProfile is not { } calculated || frame.Offensive is null || frame.Defensive is null)
                    throw new InvalidDataException("Synthetic equipment fixture failed its common attribute core qualification.");
                projection = new(calculated, frame.Offensive, frame.Defensive, null, [], [],
                    "Synthetic zero-attribute TCP slot fixture") { AttributeBaseline = baseline };
                reason = null; return true;
            }
            catch (Exception error) when (error is InvalidDataException or OverflowException)
            { reason = error.Message; return false; }
        }
    }
}
