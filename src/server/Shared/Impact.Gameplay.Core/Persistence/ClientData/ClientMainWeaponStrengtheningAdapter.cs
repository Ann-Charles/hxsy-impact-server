using System.Diagnostics.CodeAnalysis;
using Impact.Server.Domain;

namespace Impact.Server.Persistence.ClientData;

// Reuses the independently owned current strengthening catalog for instance,
// source, milestone and slot qualification. The combat adapter adds active
// percentages to those permanent effects before the one final rounding stage.
public sealed class ClientMainWeaponStrengtheningAdapter : IPlayerEquipmentContributionAdapter
{
    private readonly ClientStrengtheningAttributeCatalog equipment;
    private readonly ClientMainWeaponCatalog weaponDefinitions;

    public ClientMainWeaponStrengtheningAdapter(ClientResourceCatalog resources, Func<uint, ItemDefinition?> items,
        Func<CharacterInitialProfile, PlayerEquipmentAttributeBaseline?>? attributeBaselines = null)
    {
        ArgumentNullException.ThrowIfNull(resources);
        ArgumentNullException.ThrowIfNull(items);
        // Definition-only catalog has no adapter, avoiding a rebuild cycle.
        weaponDefinitions = new(resources);
        equipment = new(resources, items, weaponDefinitions, attributeBaselines);
    }

    public bool TryCreateContribution(MainWeaponDefinition definition, InventoryItem instance,
        out MainWeaponAttributeContribution? contribution, out string? reason)
    {
        ArgumentNullException.ThrowIfNull(definition);
        ArgumentNullException.ThrowIfNull(instance);
        contribution = null;
        try
        {
            if (definition.ItemId != instance.TemplateId)
                throw new InvalidDataException("Weapon definition and strengthened instance differ.");
            // This profile-less API describes a single qualified definition;
            // complete combat still validates the actual player's core/profile.
            var definitionProfile = CharacterInitialProfile.Create(definition.WeaponClassMask) with
            { Level = definition.RequiredLevel };
            var part = equipment.BuildItem(definitionProfile,
                new(instance.ContainerId, 18, InventoryContainerKind.Equipment), instance);
            var percentages = Percentages(part.Effects);
            contribution = new(part.Attributes.Attack, part.Attributes.Critical, part.Attributes.Speed,
                definition.EquipmentWave, definition.BaseRange, definition.AttackIntervalTenths,
                percentages, part.Definition.Provenance)
            {
                MaxHp = part.Attributes.MaxHp,
                Defence = part.Attributes.Defence,
                Dodge = part.Attributes.Dodge,
                AttackAttribute = part.AttackAttribute,
                HitRatePercent = part.Effects.Where(e => e.MacroId == 2091).Sum(e => e.Arguments[0]),
                Effects = part.Effects,
                UnappliedEffects = Array.AsReadOnly(part.Effects.Where(e => e.MacroId is not (2085 or 2091))
                    .Select(e => new UnappliedEquipmentEffect(instance.InstanceId, e)).ToArray())
            };
            reason = null;
            return true;
        }
        catch (Exception error) when (error is InvalidDataException or OverflowException or FormatException)
        { reason = error.Message; return false; }
    }

    public bool TryRebuild(CharacterInitialProfile profile, InventorySnapshot inventory,
        WeaponAttributePercentages? activeAttributePercentages,
        [NotNullWhen(true)] out StrengtheningAttributeProjection? projection, out string? reason)
        => TryRebuildCore(profile, inventory, activeAttributePercentages, out projection, out _, out reason);

    public bool TryCreateUnarmed(CharacterInitialProfile profile, InventorySnapshot inventory,
        WeaponAttributePercentages? activeAttributePercentages,
        [NotNullWhen(true)] out PlayerUnarmedCombatCapability? capability, out string? reason)
    {
        capability = null;
        if (!TryRebuildCore(profile, inventory, activeAttributePercentages, out var projection, out var receipt, out reason))
            return false;
        if (projection.MainWeapon is not null)
        { reason = "The current full equipment projection contains a main weapon instance."; return false; }
        if (projection.UnappliedEffects.Count > 0)
        { reason = ClientMainWeaponCatalog.DescribeUnappliedEffects(projection.UnappliedEffects); return false; }
        capability = receipt!.UnarmedCapability
            ?? throw new InvalidDataException("Qualified empty main hand projection is unavailable.");
        reason = null;
        return true;
    }

    private bool TryRebuildCore(CharacterInitialProfile profile, InventorySnapshot inventory,
        WeaponAttributePercentages? activeAttributePercentages,
        [NotNullWhen(true)] out StrengtheningAttributeProjection? projection,
        out PlayerWeaponResourceReceipt? receipt, out string? reason)
    {
        projection = null;
        receipt = null;
        try
        {
            var native = equipment.Rebuild(profile, inventory);
            var plan = native.Profile.AttributeBuildPlan
                ?? throw new InvalidDataException("equipment-attribute-contribution-plan-unavailable");
            var identity = new PlayerCombatEquipmentProjection.QualifiedIdentity(native.MainWeapon?.Weapon,
                native.MainWeapon?.Definition, native.MainWeapon?.AttackAttribute ?? 0, native.Contributions,
                native.UnappliedEffects, native.Provenance);
            receipt = PlayerCombatEquipmentProjection.ComposeQualified(native.Profile, inventory, plan, identity,
                activeAttributePercentages, 1, weaponDefinitions.GetDefaultOrdinaryRange(), native);
            projection = receipt.EquipmentProjection!;
            reason = null;
            return true;
        }
        catch (Exception error) when (error is InvalidDataException or OverflowException or FormatException)
        { reason = error.Message; return false; }
    }

    private static WeaponAttributePercentages Percentages(IEnumerable<EquipmentEffectMacro> effects)
    {
        var sum = new float[6];
        foreach (var effect in effects.Where(e => e.MacroId == 2085))
            for (var i = 0; i < sum.Length; i++) sum[i] += effect.Arguments[i];
        var result = new WeaponAttributePercentages(sum[0], sum[1], sum[2], sum[3], sum[4], sum[5]);
        Validate(result);
        return result;
    }
    private static void Validate(WeaponAttributePercentages values)
    {
        if (new[] { values.Attack, values.Critical, values.Speed, values.MaxHp, values.Defence, values.Dodge }
            .Any(value => !float.IsFinite(value) || value is < 0 or > 100))
            throw new InvalidDataException("Combined equipment/actor percentages exceed the supported current scope.");
    }
    private static int Round(float value) => checked((int)MathF.Round(value, MidpointRounding.AwayFromZero));
    private static int Percent(int value, float percentage) => Round(value * ((100f + percentage) / 100f));
}
