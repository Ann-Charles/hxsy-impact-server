using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using Impact.Server.Domain;

namespace Impact.Server.Persistence.ClientData;

// Current normal type7..27/part9 main-hand identities. Definition/motion mapping
// does not grant an unqualified profile, instance or effect a combat capability.
public sealed class ClientMainWeaponCatalog(ClientResourceCatalog resources,
    IMainWeaponContributionAdapter? instanceContributions = null)
{
    private sealed record Lookup(MainWeaponDefinition? Definition, string? Reason);
    private readonly ConcurrentDictionary<uint, Lookup> definitions = new();
    private readonly Lazy<float> defaultRange = new(() => LoadDefaultRange(resources));

    public MainWeaponDefinition? GetDefinition(uint id) => LookupDefinition(id).Definition;

    public bool TryGetDefinition(uint id, [NotNullWhen(true)] out MainWeaponDefinition? definition,
        out string? reason)
    {
        var lookup = LookupDefinition(id);
        definition = lookup.Definition;
        reason = lookup.Reason;
        return definition is not null;
    }

    public bool RebuildsFullEquipment => instanceContributions is IPlayerEquipmentContributionAdapter;

    public float GetDefaultOrdinaryRange() => ReadDefaultRange();

    public bool TryCreateUnarmed(CharacterInitialProfile profile, InventorySnapshot inventory,
        WeaponAttributePercentages? activeAttributePercentages,
        [NotNullWhen(true)] out PlayerUnarmedCombatCapability? capability, out string? reason)
    {
        capability = null;
        if (instanceContributions is not IPlayerEquipmentContributionAdapter adapter)
        { reason = "The current complete equipment combat adapter is not configured."; return false; }
        return adapter.TryCreateUnarmed(profile, inventory, activeAttributePercentages, out capability, out reason)
            && capability is not null;
    }

    public bool TryRebuildEquipment(CharacterInitialProfile profile, InventorySnapshot inventory,
        WeaponAttributePercentages? activeAttributePercentages,
        [NotNullWhen(true)] out StrengtheningAttributeProjection? projection, out string? reason)
    {
        projection = null;
        if (instanceContributions is not IPlayerEquipmentContributionAdapter adapter)
        { reason = "The current full equipment contribution adapter is not configured."; return false; }
        if (!adapter.TryRebuild(profile, inventory, activeAttributePercentages, out projection, out reason)
            || projection is null) return false;
        return true;
    }

    public bool TryCreate(CharacterInitialProfile profile, InventorySnapshot inventory,
        [NotNullWhen(true)] out MainWeaponCombatCapability? capability, out string? reason)
        => TryCreate(profile, inventory, null, out capability, out reason);

    // Active actor effects are supplied by their lifecycle/resource adapter;
    // they are independent of the weapon's permanent instance contributions.
    public bool TryCreate(CharacterInitialProfile profile, InventorySnapshot inventory,
        WeaponAttributePercentages? activeAttributePercentages,
        [NotNullWhen(true)] out MainWeaponCombatCapability? capability, out string? reason)
    {
        capability = null;
        if (RebuildsFullEquipment)
        {
            if (!TryRebuildEquipment(profile, inventory, activeAttributePercentages, out var projection, out reason)) return false;
            capability = projection.MainWeapon;
            if (capability is null) { reason = "The complete current equipment projection has no main weapon instance."; return false; }
            if (!capability.CanResolveOutgoingCombat)
            {
                reason = DescribeUnappliedEffects(capability.UnappliedEffects);
                capability = null;
                return false;
            }
            reason = null;
            return true;
        }
        if (!TryRecalculateCore(profile, inventory, activeAttributePercentages,
            out var calculated, out var weapon, out var definition, out var composition, out reason)
            || weapon is null || definition is null) return false;
        if (!PlayerOffensiveCacheSnapshot.TryCreate(calculated, out var cache)
            || !Integral(calculated.DerivedField48, 100, 300, out var criticalDamage)
            || !Integral(calculated.DerivedField52, -50, CandidateHitRatePolicy.MaximumFinalHitRate, out var hitRate))
        {
            reason = "Current weapon profile has no qualified signed offensive cache.";
            return false;
        }
        var attacker = new CandidatePlayerMeleeAttacker(checked((byte)calculated.Level),
            checked((int)calculated.DerivedField72), checked((int)calculated.DerivedField32),
            criticalDamage, hitRate, 0, definition.EquipmentWave);
        // 1403558D0 -> 140356D40 and 1414CBCE0 map the actual current family.
        // MagicDamage is independently composed from EQAttack + selected weapon
        // attack (V15 982360). With one main weapon and no sub weapon the values coincide.
        var active = weapon.Durability > 0;
        capability = new(weapon, definition, calculated, cache, attacker, active ? definition.OrdinaryActionId : 1020,
            checked((int)calculated.DerivedField72))
        {
            EffectiveBaseRange = active ? definition.BaseRange : ReadDefaultRange(),
            AttackComposition = composition
        };
        reason = null;
        return true;
    }

    public bool TryRecalculate(CharacterInitialProfile profile, InventorySnapshot inventory,
        [NotNullWhen(true)] out CharacterInitialProfile? calculated,
        out InventoryItem? weapon, out MainWeaponDefinition? definition, out string? reason)
        => TryRecalculate(profile, inventory, null, out calculated, out weapon, out definition, out reason);

    public bool TryRecalculate(CharacterInitialProfile profile, InventorySnapshot inventory,
        WeaponAttributePercentages? activeAttributePercentages,
        [NotNullWhen(true)] out CharacterInitialProfile? calculated,
        out InventoryItem? weapon, out MainWeaponDefinition? definition, out string? reason)
        => TryRecalculateCore(profile, inventory, activeAttributePercentages,
            out calculated, out weapon, out definition, out _, out reason);

    public static bool TryComposeSkillSource(PlayerWeaponResourceReceipt equipment, CurrentTargetedSkillDefinition definition,
        [NotNullWhen(true)] out CandidatePlayerSkillAttacker? attacker,
        [NotNullWhen(true)] out PlayerOffensiveCacheSnapshot? cache)
    {
        attacker = null; cache = null;
        if (equipment.Capability is {} weapon)
        {
            if (!weapon.MeetsSkillWeapon(definition.WeaponMask, equipment.Profile.Level)) return false;
            attacker = ComposeSkillAttacker(weapon); cache = weapon.SourceCache; return true;
        }
        if (!definition.IsSelfMovementUtility || definition.RawFields.Count != 87
            || definition.RawFields[ClientSpellFieldEvidence.RequiredCastItemIndex] is not ("" or "0")
            || equipment.UnarmedCapability is not { CanResolveIncomingCombat: true } unarmed) return false;
        var current = unarmed.Attacker;
        attacker = new(current.Level, current.Level, current.FinalMeleeDamage, current.FinalCritical,
            current.FinalCriticalDamagePercent, current.FinalHitRatePercent, current.HitRateExtension);
        cache = unarmed.SourceCache; return true;
    }

    public static CandidatePlayerSkillAttacker ComposeSkillAttacker(MainWeaponCombatCapability capability,
        float extraAttackPercent = 0)
    {
        ArgumentNullException.ThrowIfNull(capability);
        if (!capability.CanResolveOutgoingCombat)
            throw new InvalidDataException(DescribeUnappliedEffects(capability.UnappliedEffects));
        var composition = capability.AttackComposition
            ?? throw new ArgumentException("A captured pre-percentage composition is required.", nameof(capability));
        var attackPercentage = composition.NativePercentages.Attack + composition.ActivePercentages.Attack + extraAttackPercent;
        if (!ValidPercent(extraAttackPercent) || !ValidPercent(attackPercentage))
            throw new ArgumentOutOfRangeException(nameof(extraAttackPercent));
        // Reuse pre-percentage contributions. Applying a new rate to an already
        // rounded final cache would stack percentages and introduce another round.
        return new(capability.Attacker.Level, capability.Attacker.Level,
            StatPointAttributeContribution.ComposeDamage(composition.MainAttackBeforePercentage, attackPercentage, composition.DamagePointBasisPoints),
            capability.Attacker.FinalCritical, capability.Attacker.FinalCriticalDamagePercent,
            capability.Attacker.FinalHitRatePercent, capability.Attacker.HitRateExtension);
    }

    // V15 MagicDamage selects a weapon by the skill's mask. This server has one
    // persisted main slot only; it must not use that weapon for an unrelated mask.
    public static bool TryComposeSkillAttacker(MainWeaponCombatCapability capability,
        uint requiredWeaponMask, ushort level, float extraAttackPercent,
        [NotNullWhen(true)] out CandidatePlayerSkillAttacker? attacker, out string? reason)
    {
        ArgumentNullException.ThrowIfNull(capability);
        attacker = null;
        if (level != capability.Profile.Level || !capability.MeetsSkillWeapon(requiredWeaponMask, level))
        {
            reason = "The skill mask/level does not select the qualified live main weapon.";
            return false;
        }
        if (!capability.CanResolveOutgoingCombat)
        {
            reason = DescribeUnappliedEffects(capability.UnappliedEffects);
            return false;
        }
        if (capability.AttackComposition is null || !ValidPercent(extraAttackPercent)
            || !ValidPercent(capability.AttackComposition.NativePercentages.Attack
                + capability.AttackComposition.ActivePercentages.Attack + extraAttackPercent))
        {
            reason = "The selected skill weapon requires an explicit pre-percentage composition.";
            return false;
        }
        attacker = ComposeSkillAttacker(capability, extraAttackPercent);
        reason = null;
        return true;
    }

    private bool TryRecalculateCore(CharacterInitialProfile profile, InventorySnapshot inventory,
        WeaponAttributePercentages? activeAttributePercentages,
        [NotNullWhen(true)] out CharacterInitialProfile? calculated,
        out InventoryItem? weapon, out MainWeaponDefinition? definition,
        out PlayerSkillAttackComposition? composition, out string? reason)
    {
        ArgumentNullException.ThrowIfNull(profile);
        ArgumentNullException.ThrowIfNull(inventory);
        calculated = null;
        composition = null;
        weapon = null;
        definition = null;
        if (RebuildsFullEquipment)
        {
            if (!TryRebuildEquipment(profile, inventory, activeAttributePercentages, out var projection, out reason)) return false;
            calculated = projection.Profile;
            weapon = projection.MainWeapon?.Weapon;
            definition = projection.MainWeapon?.Definition;
            composition = projection.MainWeapon?.AttackComposition;
            return true;
        }
        if (profile.StatPoints is null || profile.StatPoints.AttackUsed != 0 || profile.StatPoints.DefenceUsed != 0)
        {
            reason = "Allocated stat points require the complete equipment contribution adapter.";
            return false;
        }
        if (profile.ClassMask != 4 || profile.Level != 1
            || profile.Provenance != "Impact58ObservedLevelOneClass4"
            || !profile.HasQualifiedEudemonStage || profile.SurvivalGhostMode != ushort.MaxValue)
        {
            reason = "Weapon composition currently qualifies only the implemented normal class4/level1 baseline.";
            return false;
        }
        var equipment = inventory.Containers.Where(item => item.Kind == InventoryContainerKind.Equipment
            && item.GroupId == 0).ToArray();
        if (equipment.Length != 1 || equipment[0].Capacity <= 6)
        {
            reason = "A unique current equipment group0 with main/sub slots5/6 is required.";
            return false;
        }
        var equipped = inventory.Items.Where(item => item.ContainerId == equipment[0].Id).ToArray();
        var weapons = equipped.Where(item => item.Slot == 5).ToArray();
        if (weapons.Length > 1 || equipped.Any(item => item.Slot != 5
            && ((item.Slot, item.TemplateId) is not ((2, 10067) or (7, 10068) or (8, 10069))
                || item.Quantity != 1 || item.StrengthLevel != 0 || item.StrengthPotential != 0
                || item.StrengthMultiplier != 1f)))
        {
            reason = "Sub weapons and changed nonstarter normal equipment need additional attribute composition.";
            return false;
        }
        if (weapons.Length == 1)
        {
            weapon = weapons[0];
            var lookup = LookupDefinition(weapon.TemplateId);
            definition = lookup.Definition;
            if (definition is null) { reason = lookup.Reason; return false; }
            // The complete equipment adapter consumes all six axes and retained
            // macros. The legacy starter-only calculator cannot erase them.
            if (definition.BaseAttributes != new EquipmentAttributeValues(definition.Attack, 0, 0, 0, 0, 0)
                || definition.RequiresEffectLifecycle || definition.BaseHitRatePercent != 0
                || definition.BaseEffects.Any(e => e.MacroId != 2085))
            {
                reason = "Additional weapon attributes/effects require the complete equipment projection.";
                return false;
            }
            if (weapon.Quantity != 1 || weapon.Field58 != definition.MaximumDurability
                || weapon.Durability > definition.MaximumDurability
                || unchecked((short)weapon.Durability) < 0
                || profile.Level < definition.RequiredLevel
                || (definition.MaximumLevel != 0 && profile.Level > definition.MaximumLevel)
                || definition.WeaponClassMask != profile.ClassMask
                || definition.TemplateClassMask != 0 && (definition.TemplateClassMask & profile.ClassMask) == 0)
            {
                reason = "The weapon instance is not a qualified current plain main hand.";
                return false;
            }
        }
        // These are the existing server's explicit local baseline values. We add
        // current template inputs through the V15 normal no-conversion composition;
        // no official level-one base formula is claimed here.
        MainWeaponAttributeContribution? contribution = null;
        if (weapon is not null)
        {
            if (instanceContributions is not null)
            {
                if (!instanceContributions.TryCreateContribution(definition!, weapon, out contribution, out reason)
                    || contribution is null) return false;
            }
            else
            {
                if (weapon.StrengthLevel != 0 || weapon.StrengthPotential != 0 || weapon.StrengthMultiplier != 1f)
                { reason = "Strengthened weapon instances require the mapped clone contribution adapter."; return false; }
                contribution = new(definition!.Attack, 0, 0, definition.EquipmentWave, definition.BaseRange,
                    definition.AttackIntervalTenths, definition.Percentages, definition.Provenance);
            }
            if (contribution.Attack is < 0 or > 99999999 || contribution.Critical is < 0 or > 99999
                || contribution.Speed is < 0 or > 99999 || contribution.EquipmentWave != 0
                || contribution.MaxHp != 0 || contribution.Defence != 0 || contribution.Dodge != 0
                || contribution.AttackAttribute != 0 || contribution.HitRatePercent != 0
                || contribution.UnappliedEffects.Count != 0 || contribution.Effects.Any(effect => effect.MacroId != 2085)
                || contribution.BaseRange != definition!.BaseRange || contribution.AttackIntervalTenths != definition.AttackIntervalTenths
                || contribution.Percentages is null || contribution.Percentages.MaxHp != 0
                || contribution.Percentages.Defence != 0 || contribution.Percentages.Dodge != 0
                || !ValidPercent(contribution.Percentages.Attack) || !ValidPercent(contribution.Percentages.Critical)
                || !ValidPercent(contribution.Percentages.Speed))
            { reason = "Instance contributions exceed the current ordinary starter composition scope."; return false; }
        }
        var baseline = CharacterInitialProfile.Create(profile.ClassMask);
        var active = weapon is not null && weapon.Durability > 0;
        var percentages = active ? contribution!.Percentages : new WeaponAttributePercentages(0, 0, 0, 0, 0, 0);
        var nativePercentages = percentages;
        if (activeAttributePercentages is { } actorEffects)
        {
            if (!ValidPercent(actorEffects.Attack) || !ValidPercent(actorEffects.Critical) || !ValidPercent(actorEffects.Speed)
                || actorEffects.MaxHp != 0 || actorEffects.Defence != 0 || actorEffects.Dodge != 0)
            { reason = "Active actor attribute effects exceed the mapped offensive percentage scope."; return false; }
            percentages = percentages with
            {
                Attack = percentages.Attack + actorEffects.Attack,
                Critical = percentages.Critical + actorEffects.Critical,
                Speed = percentages.Speed + actorEffects.Speed
            };
            if (!ValidPercent(percentages.Attack) || !ValidPercent(percentages.Critical) || !ValidPercent(percentages.Speed))
            { reason = "Combined actor/weapon percentages exceed the mapped offensive scope."; return false; }
        }
        composition = new(checked((int)baseline.DerivedField72) + (active ? contribution!.Attack : 0),
            checked((int)baseline.DerivedField76), checked((int)baseline.DerivedField32) + (active ? contribution!.Critical : 0),
            checked((int)baseline.DerivedField80) + (active ? contribution!.Speed : 0), nativePercentages,
            activeAttributePercentages ?? new(0, 0, 0, 0, 0, 0),
            "Explicit existing starter baseline + current equipped clone contributions; local f32 percentage composition candidate");
        var damage1 = Percent(composition.MainAttackBeforePercentage, percentages.Attack);
        var damage2 = Percent(composition.SubAttackBeforePercentage, percentages.Attack);
        var critical = Percent(composition.CriticalBeforePercentage, percentages.Critical);
        var speed = Percent(composition.SpeedBeforePercentage, percentages.Speed);
        var interval = baseline.DerivedField60;
        if (active)
        {
            // V15 986F90, low-level Demand=(level²+30)/20, capped280.
            // RecoverRate is capped50 and is independent of the attack-clock cache.
            float demand = Math.Clamp(((float)profile.Level * profile.Level + 30f) / 20f, 0f, 280f);
            float recoverRate = Math.Clamp(speed / demand, 0f, 50f);
            float remaining = (100f - recoverRate) / 100f;
            interval = checked((ushort)Math.Max(5, Round(definition!.AttackIntervalTenths * remaining)));
        }
        calculated = profile with
        {
            DerivedField72 = checked((uint)damage1),
            DerivedField76 = checked((uint)damage2),
            DerivedField32 = checked((uint)critical),
            DerivedField80 = checked((uint)speed),
            DerivedField60 = interval
        };
        reason = null;
        return true;
    }

    private Lookup LookupDefinition(uint id) => definitions.GetOrAdd(id, ReadDefinition);

    internal static string DescribeUnappliedEffects(IReadOnlyList<UnappliedEquipmentEffect> effects) =>
        "Current equipment effect consumers are not qualified: " + string.Join(", ", effects.Select(e =>
            (e.SetId is { } setId ? $"set{setId}/pieces{e.RequiredPieces}/reward{e.RewardItemId}" : $"instance{e.InstanceId}")
            + $"/effect{e.Macro.EffectId}/macro{e.Macro.MacroId}"));

    private float ReadDefaultRange() => defaultRange.Value;

    private static float LoadDefaultRange(ClientResourceCatalog resources)
    {
        var rows = resources.GetByClientId("C_Parameter.ini", 85);
        if (rows.Count != 1 || rows[0].Fields.Length != 3)
            throw new InvalidDataException("Current key85 default weapon range is missing.");
        var result = checked((float)Number(rows[0].Fields[1]));
        if (!float.IsFinite(result) || result < 0) throw new InvalidDataException("Invalid current default weapon range.");
        return result;
    }

    private Lookup ReadDefinition(uint id)
    {
        try
        {
            var sourceName = "C_ItemMall.ini";
            var rows = resources.GetByClientId(sourceName, id);
            if (rows.Count == 0) { sourceName = "C_Item.ini"; rows = resources.GetByClientId(sourceName, id); }
            var source = resources.GetSourceInfo(sourceName);
            if (rows.Count != 1 || source is null || source.ColumnCount != 69 || source.Sha256.Length != 64
                || rows[0].Fields.Length != 69) return new(null, "A unique hash-checked current 69-column item is required.");
            var f = rows[0].Fields;
            var type = checked((int)Integer(f[8]));
            var mask = CurrentMainWeaponActions.ClassMask(type);
            var templateMask = checked((uint)Integer(f[68]));
            if (mask == 0 || Number(f[9]) != 9 || Number(f[27]) != 0
                || templateMask != 0 && (templateMask & mask) == 0
                || Number(f[37]) is < 0 or > int.MaxValue || Number(f[38]) < 0 || Number(f[39]) is < 5 or > short.MaxValue
                || Number(f[40]) is < 0 or > 99999999 || Number(f[53]) is < 1 or > short.MaxValue)
                return new(null, "Current weapon type/part/class/wave/range/interval/attack/durability does not qualify the ordinary main-hand definition.");
            // Clone 1404822C0 maps col38 wave,39 range*100,40 clock; 1404F95C0
            // maps col41..46 as six stats. Retain every axis for the complete
            // equipment projection; the legacy calculator separately refuses extras.
            var baseValues = Enumerable.Range(40, 6).Select(index => checked((int)Integer(f[index]))).ToArray();
            if (baseValues.Any(value => value < 0))
                return new(null, "Negative weapon base attributes require their native normalization branch.");
            var attributes = new EquipmentAttributeValues(baseValues[0], baseValues[1], baseValues[2],
                baseValues[3], baseValues[4], baseValues[5]);
            var percentages = new WeaponAttributePercentages(0, 0, 0, 0, 0, 0);
            var baseEffects = new List<EquipmentEffectMacro>();
            var lifecycle = false;
            float hitRate = 0;
            foreach (var raw in f[22].Split(';', StringSplitOptions.RemoveEmptyEntries))
            {
                var effectId = checked((uint)Integer(raw));
                if (effectId == 0) continue;
                var effect = ReadPercentEffect(effectId);
                baseEffects.AddRange(effect.Effects);
                lifecycle |= effect.Timed;
                hitRate += effect.HitRate;
                percentages = new(percentages.Attack + effect.Percentages.Attack,
                    percentages.Critical + effect.Percentages.Critical, percentages.Speed + effect.Percentages.Speed,
                    percentages.MaxHp + effect.Percentages.MaxHp, percentages.Defence + effect.Percentages.Defence,
                    percentages.Dodge + effect.Percentages.Dodge);
            }
            var (milestones, strengthFound) = ReadStrengthMilestones(id);
            return new(new(id, type, mask, checked((byte)Integer(f[13])), checked((byte)Integer(f[14])),
                checked((ushort)Integer(f[53])), checked((int)Integer(f[37])), checked((float)Number(f[38])), checked((ushort)Integer(f[39])),
                baseValues[0], percentages, milestones,
                $"Impact58 {sourceName}/{id}; SHA256={source.Sha256}; parser1411E6360, clone1404822C0; "
                + "current family140356D40/action1414CBCE0; V15 composition/durability candidate; all source macros retained")
            {
                TemplateClassMask = templateMask,
                BaseAttributes = attributes,
                BaseEffects = baseEffects.AsReadOnly(),
                BaseHitRatePercent = hitRate,
                RequiresEffectLifecycle = lifecycle,
                HasStrengtheningDefinition = strengthFound,
                NativeParameters = Array.AsReadOnly(f.Skip(33).Take(4).ToArray())
            }, null);
        }
        catch (Exception error) when (error is FormatException or OverflowException or InvalidDataException)
        { return new(null, error.Message); }
    }

    private (IReadOnlyList<WeaponStrengthMilestone> Milestones, bool Found) ReadStrengthMilestones(uint id)
    {
        // Current 1404BEF76 obtains C_StrengthEnchant by the original item ID;
        // 1404BEFC4..1404BF037 applies parameter-table thresholds. C_Item's
        // four generic parameters have different roles in later weapon families.
        var source = resources.GetSourceInfo("C_StrengthEnchant.ini");
        var rows = resources.GetByClientId("C_StrengthEnchant.ini", id);
        if (source is null || source.ColumnCount != 16 || source.Sha256.Length != 64 || rows.Count > 1)
            throw new InvalidDataException("Missing/ambiguous current strengthening source identity.");
        if (rows.Count == 0) return (Array.Empty<WeaponStrengthMilestone>(), false);
        if (rows[0].Fields.Length != 16) throw new InvalidDataException("Malformed current strengthening definition.");
        var count = checked((int)Parameter(832));
        if (count is < 0 or > 9) throw new InvalidDataException("Invalid current strengthening milestone count.");
        var milestones = new List<WeaponStrengthMilestone>();
        for (var i = 0; i < count; i++)
        {
            var key = checked((uint)(i < 4 ? 331 + i : i < 8 ? 824 + i : 827));
            var level = checked((byte)Parameter(key));
            if (level is < 1 or > 63) throw new InvalidDataException("Invalid current strengthening threshold.");
            var effectId = checked((uint)Integer(rows[0].Fields[2 + i]));
            if (effectId == 0) continue;
            var effect = ReadPercentEffect(effectId);
            milestones.Add(new(level, effectId, effect.Percentages, effect.HitRate)
            { Effects = effect.Effects, RequiresEffectLifecycle = effect.Timed });
        }
        return (milestones.AsReadOnly(), true);

        decimal Parameter(uint key)
        {
            var info = resources.GetSourceInfo("C_Parameter.ini");
            var values = resources.GetByClientId("C_Parameter.ini", key);
            if (info is null || info.ColumnCount != 3 || info.Sha256.Length != 64 || values.Count != 1
                || values[0].Fields.Length != 3)
                throw new InvalidDataException($"Missing/ambiguous current strengthening parameter {key}.");
            return Integer(values[0].Fields[1]);
        }
    }

    private (WeaponAttributePercentages Percentages, float HitRate,
        IReadOnlyList<EquipmentEffectMacro> Effects, bool Timed) ReadPercentEffect(uint id)
    {
        var rows = resources.GetByClientId("C_Enchant.ini", id);
        var source = resources.GetSourceInfo("C_Enchant.ini");
        if (id == 0 || rows.Count != 1 || source is null || source.ColumnCount != 63 || source.Sha256.Length != 64
            || rows[0].Fields.Length != 63) throw new InvalidDataException("Missing or ambiguous current weapon effect.");
        var f = rows[0].Fields;
        var sum = new float[6];
        float hit = 0;
        var effects = new List<EquipmentEffectMacro>();
        var timed = Number(f[37]) != 0;
        for (var macro = 0; macro < 4; macro++)
        {
            var offset = 9 + macro * 7;
            var kind = checked((int)Integer(f[offset]));
            var values = Enumerable.Range(offset + 1, 6).Select(index => checked((float)Number(f[index]))).ToArray();
            if (kind == 0 && values.All(value => value == 0)) continue;
            if (kind == 0 || values.Any(value => !float.IsFinite(value)))
                throw new InvalidDataException("Malformed current weapon effect macro.");
            effects.Add(new(id, kind, Array.AsReadOnly(values)));
            if (kind == 2085)
            {
                for (var i = 0; i < values.Length; i++) sum[i] += values[i];
            }
            else if (kind == 2091 && values.Skip(1).All(value => value == 0)) hit += values[0];
        }
        if (sum.Any(value => !float.IsFinite(value) || value < 0 || value > 100) || hit is < 0 or > 75)
            throw new InvalidDataException("Weapon percentages exceed the explicit mapped scope.");
        return (new(sum[0], sum[1], sum[2], sum[3], sum[4], sum[5]), hit, effects.AsReadOnly(), timed);
    }

    private static decimal Number(string raw) => string.IsNullOrWhiteSpace(raw) ? 0 :
        decimal.Parse(raw, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture);
    private static decimal Integer(string raw)
    {
        var value = Number(raw);
        return value == decimal.Truncate(value) ? value
            : throw new InvalidDataException("An integer weapon field contains a fractional source value.");
    }
    private static int Round(float value) => checked((int)MathF.Round(value, MidpointRounding.AwayFromZero));
    private static int Percent(int value, float percentage) => Math.Clamp(Round(value * ((100f + Math.Max(-100f, percentage)) / 100f)), 0, 99999999);
    private static bool ValidPercent(float value) => float.IsFinite(value);
    private static bool Integral(float value, int minimum, int maximum, out int result)
    {
        result = 0;
        if (!float.IsFinite(value) || value < minimum || value > maximum || MathF.Truncate(value) != value) return false;
        result = (int)value;
        return true;
    }
}
