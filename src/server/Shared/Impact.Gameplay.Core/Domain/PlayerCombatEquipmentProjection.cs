using Impact.Server.Persistence.ClientData;

namespace Impact.Server.Domain;

// The projection is common gameplay calculation, not a character store or
// permission to consume assets. Both applications use the canonical catalog.
public static class PlayerCombatEquipmentProjection
{
    public sealed record QualifiedIdentity(InventoryItem? Weapon, MainWeaponDefinition? Definition, ushort AttackAttribute,
        IReadOnlyList<StrengthenedItemContribution> Contributions, IReadOnlyList<UnappliedEquipmentEffect> UnappliedEffects,
        string Provenance);

    // A transferred plan has already qualified permanent equipment, growth and
    // passives in Game. Map verifies the instance/definition identity; it does
    // not scan equipment effects and build those permanent sources again.
    public static QualifiedIdentity QualifyTransferredIdentity(ClientMainWeaponCatalog weapons,
        ClientEquipmentQualityComboCatalog combinations, CharacterInitialProfile profile, InventorySnapshot inventory,
        long characterId, PlayerAttributeBuildPlan plan)
    {
        var activeGroups = inventory.Containers.Where(value => value.Kind == InventoryContainerKind.Equipment
            && (value.GroupId == profile.ActiveEquipmentGroup || value.GroupId == InventoryEquipmentScope.LockedEquipmentGroup))
            .Select(value => value.Id).ToHashSet();
        var main = inventory.Items.SingleOrDefault(value => activeGroups.Contains(value.ContainerId) && value.Slot == 5);
        MainWeaponDefinition? definition = null;
        ushort attribute = 0;
        if (main is not null)
        {
            definition = weapons.GetDefinition(main.TemplateId)
                ?? throw new InvalidDataException("Main weapon definition is unavailable for its fixed equipped instance.");
            if (main.Quantity != 1 || main.CharacterId != characterId || definition.WeaponClassMask != profile.ClassMask
                || profile.Level < definition.RequiredLevel || definition.MaximumLevel != 0 && profile.Level > definition.MaximumLevel
                || definition.OrdinaryActionId <= 0 || unchecked((short)main.Durability) < 0)
                throw new InvalidDataException("Main weapon identity differs from the qualified permanent projection.");
            if (main.Durability != 0 && main.QualityCombos is { } values)
                foreach (var combo in new[] { values.Slot0, values.Slot1, values.Slot2, values.Slot3 })
                    if (combo.ReferenceId != 0 && combinations.GetDefinition(combo.ReferenceId).AttackAttribute is > 0 and var element)
                    {
                        if (element > 6) throw new InvalidDataException("Main weapon combo has an unmapped attack attribute.");
                        attribute = element;
                    }
        }
        // Missing consumers remain explicit, as on the native catalog path.
        // An authenticated contribution is not permission to drop its gaps.
        var pending = plan.Sources.SelectMany(source => (source.Diagnostics ?? []).Select(value => (Source: source.Source, Diagnostic: value)))
            .Select(value =>
            {
                var diagnostic = value.Diagnostic;
                if (diagnostic.EffectId is not { } effect || diagnostic.MacroKind is not { } macro)
                    throw new InvalidDataException("Transferred permanent attribute gap has no effect/macro identity: " + diagnostic.Code);
                var instance = value.Source.Kind == AttributeSourceKind.Equipment
                    && value.Source.Instance.StartsWith("equipped/", StringComparison.Ordinal)
                    && long.TryParse(value.Source.Instance[9..], System.Globalization.NumberStyles.None,
                        System.Globalization.CultureInfo.InvariantCulture, out var id) ? id : 0;
                return new UnappliedEquipmentEffect(instance, new(effect, checked((int)macro),
                    // An equipment macro diagnostic can carry the raw six-word
                    // tail with empty parameters (current 76519 slot3 2215 has
                    // P4/P5 empty). Native numeric fields treat an absent value
                    // as zero; the empty strings must not crash the whole
                    // permanent projection, while non-empty invalid text still
                    // remains an explicit refusal.
                    Array.AsReadOnly((diagnostic.RawParameters ?? []).Select((parameter, index) =>
                    {
                        var raw = string.IsNullOrWhiteSpace(parameter) ? "0" : parameter;
                        return float.TryParse(raw, System.Globalization.NumberStyles.Float,
                            System.Globalization.CultureInfo.InvariantCulture, out var numeric) && float.IsFinite(numeric)
                            ? numeric : throw new InvalidDataException($"Transferred permanent attribute parameter is not finite numeric data: "
                                + $"source={value.Source.Instance};effect={effect};macro={macro};slot={diagnostic.SourceSlot};parameter={index}.");
                    }).ToArray())));
            }).ToArray();
        return new(main, definition, attribute, [], Array.AsReadOnly(pending),
            "Game-qualified permanent attribute sources and current catalog instance identity");
    }

    // Shared by the native catalog adapter and the Map projection consumer.
    // Permanent inputs, explicit active percentages and final core rounding
    // retain their existing distinct calculation stages.
    public static PlayerWeaponResourceReceipt ComposeQualified(CharacterInitialProfile profile, InventorySnapshot inventory,
        PlayerAttributeBuildPlan plan, QualifiedIdentity identity, WeaponAttributePercentages? active,
        uint actorId, float defaultRange, StrengtheningAttributeProjection? permanentProjection = null,
        PlayerWeaponResourceReceipt? activeProjection = null)
    {
        active ??= new(0, 0, 0, 0, 0, 0);
        float[] rates = [active.Attack, active.Critical, active.Speed, active.MaxHp, active.Defence, active.Dodge];
        if (rates.Any(value => !float.IsFinite(value) || value is < 0 or > 100))
            throw new InvalidDataException("Combined equipment/actor percentages exceed the supported current scope.");
        CharacterInitialProfile calculated;
        PlayerOffensiveCacheSnapshot offense;
        PlayerCombatCacheSnapshot defense;
        PlayerSkillAttackComposition composition;
        var previousComposition = activeProjection?.Capability?.AttackComposition ?? activeProjection?.UnarmedCapability?.AttackComposition;
        if (activeProjection is { EquipmentProjection: { } previous } && previousComposition is not null
            && activeProjection.ActiveAttributePercentages == active && previous.Profile.AttributeBuildPlan?.Equals(plan) == true)
        {
            // A nonbreaking durability update changes the equipped instance,
            // not the permanent inputs or active percentage calculation.
            calculated = previous.Profile; offense = previous.OffensiveCache; defense = previous.DefensiveCache;
            composition = previousComposition;
        }
        else
        {
            var factory = new PlayerAttributeFactory(actorId,
                PlayerAttributeMacroFactory.QualifiedDefinitions.Concat(BuffAttributeProjection.Definitions));
            var source = new AttributeSource(AttributeSourceKind.Buff, "detached/active-rates");
            var update = new PlayerAttributeSourceUpdate(source, Array.AsReadOnly(rates.Select((value, index) =>
                factory.Create(source, index, PlayerAttributeMacroFactory.BasicRateIds[index], value,
                    PlayerAttributeMacroFactory.EquipmentAdd)).ToArray()));
            plan.Publish(factory, [update]);
            var frame = factory.ReadSnapshot(DateTimeOffset.MinValue);
            if (frame.Core?.PanelProfile is not { } panel || frame.Offensive is not { } offensive || frame.Defensive is not { } defensive)
                throw new InvalidDataException("Qualified permanent attribute core is unavailable.");
            if (frame.Diagnostics.Count != 0 && identity.UnappliedEffects.Count == 0)
                throw new InvalidDataException("Qualified permanent sources have unresolved attribute consumers: "
                    + string.Join(';', frame.Diagnostics.Select(value => value.Code + "/" + value.AttributeId)));
            calculated = panel; offense = offensive; defense = defensive;
            composition = plan.SkillComposition(frame.Totals);
        }
        MainWeaponCombatCapability? main = null;
        PlayerUnarmedCombatCapability? empty = null;
        if (identity.Weapon is { } weapon && identity.Definition is { } definition)
        {
            var attacker = new CandidatePlayerMeleeAttacker(checked((byte)calculated.Level), offense.WeaponDamage1,
                offense.Critical, checked((int)calculated.DerivedField48), checked((int)calculated.DerivedField52), 0, definition.EquipmentWave);
            main = new(weapon, definition, calculated, offense, attacker,
                weapon.Durability != 0 ? definition.OrdinaryActionId : 1020, offense.WeaponDamage1)
            {
                AttackAttribute = weapon.Durability != 0 ? identity.AttackAttribute : (ushort)0,
                EffectiveBaseRange = weapon.Durability != 0 ? definition.BaseRange : defaultRange,
                AttackComposition = composition, EquipmentContributions = identity.Contributions, UnappliedEffects = identity.UnappliedEffects
            };
        }
        else if (identity.Weapon is not null || identity.Definition is not null)
            throw new InvalidDataException("Qualified weapon identity requires both its actual instance and definition.");
        else if (identity.UnappliedEffects.Count == 0)
        {
            var attacker = new CandidatePlayerMeleeAttacker(checked((byte)calculated.Level), offense.WeaponDamage1,
                offense.Critical, checked((int)calculated.DerivedField48), checked((int)calculated.DerivedField52), 0, 0);
            empty = new(calculated, offense, defense, attacker, 1020, defaultRange, composition,
                identity.Contributions, identity.UnappliedEffects, identity.Provenance + "; explicitly empty main hand");
        }
        var projection = permanentProjection is { } original ? original with
        { Profile = calculated, OffensiveCache = offense, DefensiveCache = defense, MainWeapon = main,
            Provenance = identity.Provenance + "; explicit active percentages composed before final round" }
            : new StrengtheningAttributeProjection(calculated, offense, defense, main, identity.Contributions,
                identity.UnappliedEffects, identity.Provenance) { AttributeBaseline = profile.EquipmentAttributeBaseline,
                    EquipmentEvents = plan.EquipmentEvents };
        return new(inventory, inventory, calculated, main, false, false)
        { EquipmentProjection = projection, UnarmedCapability = empty, ActiveAttributePercentages = active };
    }

    public static (CharacterInitialProfile Profile, MainWeaponCombatCapability? Capability,
        StrengtheningAttributeProjection? Projection) Calculate(ClientMainWeaponCatalog weapons,
        CharacterInitialProfile profile, InventorySnapshot inventory, WeaponAttributePercentages? active,
        Func<CharacterInitialProfile, uint>? healthProjection = null)
    {
        ArgumentNullException.ThrowIfNull(weapons);
        if (weapons.RebuildsFullEquipment)
        {
            if (!weapons.TryRebuildEquipment(profile, inventory, active, out var projection, out var detail))
                throw new InvalidDataException(detail);
            if (healthProjection is not null)
            {
                var current = projection.Profile with { CurrentHp = healthProjection(projection.Profile) };
                projection = projection with { Profile = current, MainWeapon = projection.MainWeapon is { } main
                    ? main with { Profile = current } : null };
            }
            return (projection.Profile, projection.MainWeapon, projection);
        }
        if (!weapons.TryRecalculate(profile, inventory, active, out var calculated, out var weapon,
            out _, out var reason)) throw new InvalidDataException(reason);
        if (weapon is null) return (calculated, null, null);
        if (!weapons.TryCreate(calculated, inventory, active, out var capability, out reason))
            throw new InvalidDataException(reason);
        return (calculated, capability, null);
    }
}
