namespace Impact.Server.Domain;

public sealed record AttributeMacroGap(uint EffectId, int SourceSlot, uint MacroKind, string Reason,
    IReadOnlyList<string> RawParameters);
public sealed record AttributeMacroProjection(IReadOnlyList<PlayerAttributeContribution> Contributions,
    IReadOnlyList<AttributeMacroGap> Gaps)
{
    public bool Complete => Gaps.Count == 0;
}

// Reuses the existing qualified equipment macro consumers. Current IDs and
// source layout come from Impact; their equipment arithmetic remains the
// documented V15 candidate. Other macro kinds survive as explicit gaps.
public static class PlayerAttributeMacroFactory
{
    public const string PerceivedTargetAttributeChannel = "combat.perceived-target-attribute";
    public static IReadOnlyList<string> BasicRateIds { get; } = Array.AsReadOnly(new[]
    { "basic.rate.attack", "basic.rate.critical", "basic.rate.speed", "basic.rate.hp", "basic.rate.defence", "basic.rate.dodge" });
    public static AttributeRule EquipmentAdd { get; } = new(AttributeMerge.Add,
        "Existing qualified V15 candidate equipment percentage-point addition; Impact current macro identities");

    public static IReadOnlyList<PlayerAttributeDefinition> QualifiedDefinitions { get; } = Array.AsReadOnly(
        BasicRateIds.Select((id, i) => new PlayerAttributeDefinition(id, null, AttributeStage.BasePercentage,
            AttributeUnit.PercentagePoints, new(), true, "Current2085 six-axis mapping; existing candidate consumer",
            1337 + i)).Concat(BasicRateIds.Select(id => new PlayerAttributeDefinition(
                id.Replace(".rate.", ".flat.", StringComparison.Ordinal), null, AttributeStage.BaseFlat,
                AttributeUnit.Flat, new(), true, "Existing current six-axis equipment/baseline contribution consumer")))
        .Concat(new[]
        {
            new PlayerAttributeDefinition(PerceivedTargetAttributeChannel, null, AttributeStage.Limit,
                AttributeUnit.Scalar, new(), true,
                "Current2165 P1 target-as-attribute descriptions and current test rows0..6; local latest active source policy, public outgoing condition selection"),
            new PlayerAttributeDefinition("combat.dodge-rate-extra", null, AttributeStage.Limit,
                AttributeUnit.PercentagePoints, new(), true, "Current2086 p2 tenths; V15 AD0930 separate DodgeRateRate bucket"),
            new PlayerAttributeDefinition("combat.recovery-rate-extra", null, AttributeStage.Limit,
                AttributeUnit.Flat, new(), true, "Current2086 p1; V15 AD8AF0 separate RecoverRateRate bucket; Impact key1022 raw=10*channel, speed UI14053B0D0 reads native/100", 1022),
            new PlayerAttributeDefinition("combat.received-physical", null, AttributeStage.Limit,
                AttributeUnit.PercentagePoints, new(), true, "Current2059 selector0/p2 reduction descriptions; local physical received-percent candidate"),
            new PlayerAttributeDefinition("combat.attack-speed-effect", null, AttributeStage.Limit,
                AttributeUnit.PercentagePoints, new(), true, "Impact2052 signed short; V15 AC8600/981970/981A50 ordinary interval bucket"),
            new PlayerAttributeDefinition("movement.rate", null, AttributeStage.BasePercentage,
                AttributeUnit.PercentagePoints, new(), true, "V15 AttrMovement2051 p1; current Impact movement key2"),
            new PlayerAttributeDefinition("movement.total-rate", null, AttributeStage.BasePercentage,
                AttributeUnit.PercentagePoints, new(), true, "V15 AttrMovement2051 p3 and Movement97F9F0 total multiplier"),
            new PlayerAttributeDefinition("movement.fixed-rate", null, AttributeStage.Limit,
                AttributeUnit.PercentagePoints, new(), true, "Current2051 p2 fixed70 description; V15 AD6870/AD6E80/97F9F0 minimum active fixed percentage"),
            new PlayerAttributeDefinition("core.critical-damage", null, AttributeStage.Critical,
                AttributeUnit.PercentagePoints, new(), true, "Existing2043 mode0 candidate consumer; panel.10.8 key1080", 1080),
            new PlayerAttributeDefinition("core.hit", null, AttributeStage.Hit,
                AttributeUnit.PercentagePoints, new(), true, "Existing2091 candidate consumer"),
            new PlayerAttributeDefinition(CandidateHitRatePolicy.CapExtraChannel, null, AttributeStage.Limit,
                AttributeUnit.PercentagePoints, new(), true,
                "Current2103 selector1 same-row hit-cap descriptions; additive cap points on existing75 baseline, local shared-core policy"),
            new PlayerAttributeDefinition("core.healing-rate", null, AttributeStage.BasePercentage,
                AttributeUnit.PercentagePoints, new(), true,
                "Impact2039 P1 outgoing healing; V15 B0BA90 and97F760 additive percentage candidate"),
            new PlayerAttributeDefinition("core.received-healing-rate", null, AttributeStage.BasePercentage,
                AttributeUnit.PercentagePoints, new(), true,
                "Current Impact2039 P2 and same-row outgoing/received healing descriptions; local additive percentage candidate"),
            new PlayerAttributeDefinition("core.healing-flat", null, AttributeStage.BaseFlat,
                AttributeUnit.Flat, new(), true,
                "Current2038 P1 flat healing descriptions and current outgoing-axis test rows; local pre-rate additive candidate; panel.20.12 key1256", 1256),
            new PlayerAttributeDefinition("core.received-healing-flat", null, AttributeStage.BaseFlat,
                AttributeUnit.Flat, new(), true,
                "Current2038 P2 received-healing test rows and negative healing prohibition; local pre-recipient-rate additive candidate; panel.20.13 key1257", 1257)
        }).Concat(CombatAdditionalElementSnapshot.Definitions).Concat(CombatElementBonusTransfers.Definitions).Concat(EquipmentAttributeChannels.Definitions).Concat(PlayerPassiveAttributeChannels.Definitions).Concat(PlayerConditionalAttributeChannels.Definitions).Concat(PlayerExtendedCombatMacros.Definitions)
        .Concat(CombatModifierAttributeChannels.Definitions).Concat(PlayerAttributeBuildPlan.Definitions).ToArray());

    public static bool IsConditionalFamily(uint kind) => kind is 2034 or 2054 or 2041 or 2042 or 2044 or 2167 or 2168 or 2169;

    public static IReadOnlyList<(int Axis, float Value)> ReadBasicRates(EquipmentEffectMacro macro)
    {
        if (macro.MacroId != 2085 || macro.Arguments.Count != 6 || macro.Arguments.Any(v => !float.IsFinite(v)))
            throw new InvalidDataException("Invalid six-axis2085 attribute macro.");
        return Array.AsReadOnly(macro.Arguments.Select((v, i) => (i, v)).ToArray());
    }

    public static AttributeMacroProjection Project(CurrentCombatEffectDefinition effect, AttributeSource source,
        PlayerAttributeFactory factory, DateTimeOffset? expiresAt = null, uint? mainWeaponMask = null,
        int? damageRateLimit = null, int? againstTargetRateLimit = null,
        IReadOnlyList<int>? levelAttributeBasis = null, Func<ushort, bool>? spellGroupExists = null, bool biologyOwner = false,
        Func<ushort, ushort?>? resolveSpellGroupSelector = null)
    {
        var values = new List<PlayerAttributeContribution>();
        var gaps = new List<AttributeMacroGap>();
        foreach (var macro in effect.Macros)
        {
            if (PlayerExtendedCombatMacros.Handles(macro.Kind))
            {
                try
                {
                    if (effect.EventMacroSlots.Contains(macro.SourceSlot))
                        throw new InvalidDataException("event-macro-requires-event-owner");
                    values.AddRange(PlayerExtendedCombatMacros.Project(effect, macro, source, factory, expiresAt, mainWeaponMask, biologyOwner, damageRateLimit));
                }
                catch (InvalidDataException error)
                { gaps.Add(new(effect.EffectId, macro.SourceSlot, macro.Kind, error.Message, macro.RawParameters)); }
                continue;
            }
            var arguments = macro.Command?.Parameters;
            string? reason = effect.EventMacroSlots.Contains(macro.SourceSlot) ? "event-macro-requires-event-owner"
                : arguments is null || arguments.Count != 6 ? "non-numeric-or-invalid-macro-input"
                : macro.Kind is not (2001 or 2002 or 2081 or 2082 or 2085 or 2086 or 2088 or 2089 or 2123 or 2043 or 2091 or 2103 or 2115 or 2051 or 2052 or 2059 or 2033 or 2038 or 2039 or 2048 or 2046 or 2062 or 2180 or 2185 or 2186 or 2114 or 2210 or 2057 or 2050 or 2142 or 2162 or 2163 or 2165 or 2202 or 2204 or 2205 or 2206 or 2208 or 2209 or 2216 or 2217)
                    && !IsConditionalFamily(macro.Kind) ? "attribute-macro-consumer-unmapped"
                : macro.Kind == 2081 && arguments.Any(v => v != decimal.Truncate(v) || v is < int.MinValue or > int.MaxValue)
                    ? "nonintegral-flat-attribute-input"
                : macro.Kind == 2082 && (levelAttributeBasis is not { Count: 6 }
                    || arguments.Any(v => v != decimal.Truncate(v) || v is < short.MinValue or > short.MaxValue))
                    ? "effect-level-formula-basis-or-coefficient-unavailable"
                : macro.Kind == 2091 && arguments.Skip(2).Any(v => v != 0) ? "unqualified-mode-or-selector"
                : macro.Kind == 2051 && (arguments[1] is < 0 or > 1000 || arguments.Skip(3).Any(v => v != 0)) ? "unqualified-fixed-movement-or-selector"
                : null;
            if (reason is not null)
            {
                gaps.Add(new(effect.EffectId, macro.SourceSlot, macro.Kind, reason,
                    Array.AsReadOnly(macro.RawParameters.ToArray())));
                continue;
            }
            if (macro.Kind == 2115)
            {
                if (!CombatElementBonusTransfers.TryRead(macro, out var transfer, out var transferReason))
                    gaps.Add(new(effect.EffectId, macro.SourceSlot, macro.Kind, transferReason!, macro.RawParameters));
                else values.Add(factory.Create(source, macro.SourceSlot,
                    CombatElementBonusTransfers.Channel(transfer.SourceElement, transfer.DestinationElement), transfer.MaximumPoints,
                    CombatElementBonusTransfers.Add, expiresAt, effect.EffectId) with { MacroKind = macro.Kind });
                continue;
            }
            if (macro.Kind is 2162 or 2163)
            {
                var p = arguments!;
                if (!CombatAdditionalElementSnapshot.IsCompleteCommand(macro))
                    gaps.Add(new(effect.EffectId, macro.SourceSlot, macro.Kind, "additional-element-controls-unqualified", macro.RawParameters));
                else values.Add(factory.Create(source, macro.SourceSlot,
                    CombatAdditionalElementSnapshot.Channel(macro.Kind == 2163, (int)p[0]), 1,
                    CombatAdditionalElementSnapshot.Membership, expiresAt, effect.EffectId) with { MacroKind = macro.Kind });
                continue;
            }
            if (macro.Kind == 2165)
            {
                var p = arguments!;
                if (p[0] != decimal.Truncate(p[0]) || p[0] is < 0 or > 6 || p.Skip(1).Any(value => value != 0))
                    gaps.Add(new(effect.EffectId, macro.SourceSlot, macro.Kind, "perceived-target-attribute-controls-unqualified", macro.RawParameters));
                else values.Add(factory.Create(source, macro.SourceSlot, PerceivedTargetAttributeChannel, (double)p[0],
                    new(AttributeMerge.Latest, "Current2165 current-source target-as-attribute; local latest accepted source wins"),
                    expiresAt, effect.EffectId) with { MacroKind = macro.Kind });
                continue;
            }
            if (macro.Kind == 2091)
            {
                // Current main-harp text identifies P2=25 as outgoing healing;
                // P1 remains the existing hit channel. Keep both in one source.
                var p = arguments!;
                if (p.Take(2).Any(v => v != decimal.Truncate(v) || v is < short.MinValue or > short.MaxValue))
                    gaps.Add(new(effect.EffectId, macro.SourceSlot, macro.Kind, "hit-healing-two-axis-unqualified", macro.RawParameters));
                else
                {
                    if (p[0] != 0) values.Add(factory.Create(source, macro.SourceSlot, "core.hit", (double)p[0],
                        EquipmentAdd, expiresAt, effect.EffectId) with { MacroKind = macro.Kind });
                    if (p[1] != 0) values.Add(factory.Create(source, macro.SourceSlot, "core.healing-rate", (double)p[1],
                        EquipmentAdd, expiresAt, effect.EffectId) with { MacroKind = macro.Kind });
                }
                continue;
            }
            if (macro.Kind == 2103)
            {
                var p = arguments!;
                // All current2103 rows use selector1 for a hit-ceiling bonus,
                // alongside the separate2091 hit value where both are granted.
                if (p[0] != 1 || p[1] != decimal.Truncate(p[1]) || p[1] is < short.MinValue or > short.MaxValue
                    || p.Skip(2).Any(value => value != 0))
                    gaps.Add(new(effect.EffectId, macro.SourceSlot, macro.Kind, "hit-cap-selector-or-extra-controls-unqualified", macro.RawParameters));
                else if (p[1] != 0) values.Add(factory.Create(source, macro.SourceSlot, CandidateHitRatePolicy.CapExtraChannel,
                    (double)p[1], EquipmentAdd, expiresAt, effect.EffectId) with { MacroKind = macro.Kind });
                continue;
            }
            if (macro.Kind is 2001 or 2002)
            {
                // Current2001 rows pair P1 with flat maximum-HP text; 2002
                // pairs it with percentage text. Both reuse the owned basic
                // HP contribution and its ordinary stack/expiry lifecycle.
                var p = arguments!;
                var minimum = macro.Kind == 2001 ? int.MinValue : short.MinValue;
                var maximum = macro.Kind == 2001 ? int.MaxValue : short.MaxValue;
                if (p[0] != decimal.Truncate(p[0]) || p[0] < minimum || p[0] > maximum
                    || p.Skip(1).Any(v => v != 0))
                    gaps.Add(new(effect.EffectId, macro.SourceSlot, macro.Kind,
                        macro.Kind == 2001 ? "hp-flat-extra-controls-unmapped" : "hp-rate-extra-controls-unmapped", macro.RawParameters));
                else if (p[0] != 0)
                    values.Add(factory.Create(source, macro.SourceSlot, macro.Kind == 2001 ? "basic.flat.hp" : BasicRateIds[3], (double)p[0],
                        EquipmentAdd, expiresAt, effect.EffectId) with { MacroKind = macro.Kind });
                continue;
            }
            if (macro.Kind is 2089 or 2123)
            {
                var conversionArguments = arguments!;
                var valid = macro.Kind == 2089 ? conversionArguments.Take(3).All(v => v is >= 0 and <= 100
                    && v == decimal.Truncate(v)) && conversionArguments.Skip(3).All(v => v == 0)
                    : conversionArguments[0] is >= -100 and <= short.MaxValue && conversionArguments.Skip(1).All(v => v == 0);
                if (!valid) gaps.Add(new(effect.EffectId, macro.SourceSlot, macro.Kind, "unmapped-conversion-or-threat-input", macro.RawParameters));
                else for (var i = 0; i < (macro.Kind == 2089 ? 3 : 1); i++)
                    values.Add(factory.Create(source, macro.SourceSlot, macro.Kind == 2089
                        ? EquipmentAttributeChannels.AttackConversions[i] : EquipmentAttributeChannels.ThreatRate,
                        (double)arguments![i], EquipmentAdd, expiresAt, effect.EffectId) with { MacroKind = macro.Kind });
                continue;
            }
            if (macro.Kind == 2088)
            {
                var tenthsArguments = arguments!;
                if (tenthsArguments.Any(p => p != decimal.Truncate(p) || p is < short.MinValue or > short.MaxValue))
                    gaps.Add(new(effect.EffectId, macro.SourceSlot, macro.Kind, "invalid-tenths-basic-rate", macro.RawParameters));
                else for (var axis = 0; axis < 6; axis++)
                    if (tenthsArguments[axis] != 0) values.Add(factory.Create(source, macro.SourceSlot, BasicRateIds[axis],
                        (double)tenthsArguments[axis] / 10, EquipmentAdd, expiresAt, effect.EffectId) with { MacroKind = macro.Kind });
                continue;
            }
            if (macro.Kind is 2052 or 2086 or 2059 or 2033 or 2038 or 2039 or 2043 or 2048 or 2046 or 2062 or 2180 or 2185 or 2186 or 2114 or 2210 or 2057 or 2050 or 2142
                or 2202 or 2204 or 2205 or 2206 or 2208 or 2209 or 2216 or 2217 || IsConditionalFamily(macro.Kind))
            {
                var additions = new List<PlayerAttributeContribution>();
                void Add(string id, decimal value, AttributeRule? rule = null)
                {
                    if (value != 0) additions.Add(factory.Create(source, macro.SourceSlot, id, (double)value,
                        rule ?? EquipmentAdd, expiresAt, effect.EffectId) with { MacroKind = macro.Kind });
                }
                var p = arguments!;
                bool integral = p.All(v => v == decimal.Truncate(v) && v is >= int.MinValue and <= int.MaxValue);
                bool supported = integral;
                if (supported)
                {
                    switch (macro.Kind)
                    {
                        case 2086:
                            supported = p.Skip(2).All(v => v == 0) && p.Take(2).All(v => v is >= short.MinValue and <= short.MaxValue);
                            if (supported)
                            {
                                Add("combat.recovery-rate-extra", p[0]);
                                Add("combat.dodge-rate-extra", p[1] / 10m);
                            }
                            break;
                        case 2052:
                            supported = p[0] is >= short.MinValue and <= short.MaxValue && p[0] != 0
                                && p.Skip(1).All(v => v == 0);
                            if (supported) Add("combat.attack-speed-effect", p[0]);
                            break;
                        case 2059:
                            // Current selector0 reduces physical received damage;
                            // elemental selectors use signed received-spell rates.
                            // Selector8 expands1..6 and does not include physical0.
                            supported = (p[0] is >= 0 and <= 6 or 8) && p.Skip(2).All(v => v == 0) && p[1] is >= short.MinValue and <= short.MaxValue;
                            if (supported && p[0] == 0) Add("combat.received-physical", -p[1]);
                            else if (supported)
                                foreach (var element in p[0] == 8 ? Enumerable.Range(1, 6) : [(int)p[0]])
                                    Add(CombatModifierAttributeChannels.ElementId(CandidateEffectElementField.ReceivedSpellRate, (byte)element), p[1], CombatModifierAttributeChannels.Add);
                            break;
                        case 2202 or 2204 or 2206 or 2208 or 2209 or 2216:
                            foreach (var group in p.Take(5).Where(v => v != 0))
                            {
                                // Current C tables need not contain every server selector.
                                // For2202 retain a legal raw key as an inert candidate even
                                // when it has no current C_Spell consumer; never guess a
                                // replacement ID or drop the other members of its vector.
                                supported = group is > 0 and <= ushort.MaxValue
                                    && (macro.Kind == 2202 || spellGroupExists is null || spellGroupExists((ushort)group));
                                if (!supported) break;
                                var kind = macro.Kind switch { 2202 => 1, 2204 => 10, 2206 => 9, 2209 => 11, 2216 => 17, _ => 12 };
                                Add(CombatModifierAttributeChannels.SpellModifierId(kind, (ushort)group), p[5]);
                            }
                            break;
                        case 2038:
                            supported = p.Skip(2).All(v => v == 0);
                            if (supported)
                            {
                                Add("core.healing-flat", p[0]);
                                Add("core.received-healing-flat", p[1]);
                            }
                            break;
                        case 2039:
                            supported = p[0] is >= short.MinValue and <= short.MaxValue
                                && p[1] is >= short.MinValue and <= short.MaxValue && p.Skip(2).All(v => v == 0);
                            if (supported)
                            {
                                Add("core.healing-rate", Math.Clamp(p[0], -100m, 500m));
                                Add("core.received-healing-rate", Math.Clamp(p[1], -100m, 500m));
                            }
                            break;
                        case 2205:
                            foreach (var group in p.Take(5).Where(v => v != 0))
                            {
                                supported = group is > 0 and <= ushort.MaxValue && p[5] is >= short.MinValue and <= short.MaxValue
                                    && (spellGroupExists is null || spellGroupExists((ushort)group));
                                if (!supported) break;
                                Add(CombatModifierAttributeChannels.SpellGroupCriticalId((ushort)group), p[5]);
                            }
                            break;
                        case 2048:
                            // Impact description establishes general received damage;
                            // local percent policy. V15 AEC320 itself is a no-op.
                            supported = p.Skip(1).All(v => v == 0);
                            if (supported) Add("combat.received-damage.0", p[0]);
                            break;
                        case 2050:
                            supported = p.All(v => v is >= short.MinValue and <= short.MaxValue);
                            if (supported && (effect.Flags & 0x80000) == 0)
                                for (byte element = 1; element <= 6; element++)
                                    Add(CombatModifierAttributeChannels.ElementId(CandidateEffectElementField.ReceivedSpellRate, element), p[element - 1], CombatModifierAttributeChannels.Add);
                            break;
                        case 2142:
                            supported = (p[0] is >= 0 and <= 6 or 8) && p.Skip(4).All(v => v == 0)
                                && p.Skip(1).Take(3).All(v => v is >= short.MinValue and <= short.MaxValue);
                            if (supported)
                            {
                                var fields = new[] { CandidateEffectElementField.SelfSpellRate, CandidateEffectElementField.CriticalRate,
                                    CandidateEffectElementField.CriticalDamage };
                                var elements = p[0] == 8 ? Enumerable.Range(1, 6) : [(int)p[0]];
                                foreach (var element in elements)
                                    for (int i = 0; i < fields.Length; i++) Add(CombatModifierAttributeChannels.ElementId(fields[i], (byte)element), p[i + 1], CombatModifierAttributeChannels.Add);
                            }
                            break;
                        case 2217:
                            var selectors = new List<(ushort Raw, ushort Group)>();
                            supported = spellGroupExists is not null || resolveSpellGroupSelector is not null;
                            if (!supported) break;
                            foreach (var selector in p.Take(5).Where(v => v != 0))
                            {
                                if (selector is < 1 or > ushort.MaxValue) { supported = false; break; }
                                var raw = (ushort)selector;
                                var resolved = resolveSpellGroupSelector is not null ? resolveSpellGroupSelector(raw)
                                    : spellGroupExists!(raw) ? raw : (ushort?)null;
                                if (resolved is not > 0) { supported = false; break; }
                                selectors.Add((raw, resolved.Value));
                            }
                            if (supported)
                                foreach (var group in selectors.GroupBy(v => v.Group))
                                {
                                    // Distinct skill aliases describe the same applicable
                                    // group once. Preserve explicitly repeated raw keys,
                                    // which are separate native vector contributions.
                                    var value = p[5] * group.GroupBy(v => v.Raw).Max(v => v.Count());
                                    if (value is < int.MinValue or > int.MaxValue) { supported = false; break; }
                                    Add(CombatModifierAttributeChannels.SpellGroupId(group.Key), value, CombatModifierAttributeChannels.Add);
                                }
                            break;
                        case 2033:
                            supported = p[2] is >= 0 and <= 3 && p.Skip(3).All(v => v == 0) && damageRateLimit is >= 0;
                            if (supported)
                            {
                                Add($"combat.damage.physical.{(int)p[2]}", p[0]);
                                Add($"combat.damage.skill.{(int)p[2]}", p[1]);
                                additions.Add(factory.Create(source, macro.SourceSlot, "combat.damage.rate-limit",
                                    damageRateLimit!.Value, new(AttributeMerge.Maximum, PlayerPassiveAttributeChannels.Evidence), expiresAt, effect.EffectId)
                                    with { MacroKind = macro.Kind });
                            }
                            break;
                        case 2054:
                            supported = p[0] is >= -1000 and <= 1000 && p[1] is >= 0 and <= 3
                                && p.Skip(2).All(v => v == 0);
                            if (supported) Add($"combat.received-dot-damage.{(int)p[1]}", p[0]);
                            break;
                        case 2034:
                            supported = p[2] is >= 0 and <= 3 && p.Skip(3).All(v => v == 0);
                            if (supported)
                            {
                                Add($"combat.received-damage.{(int)p[2]}", p[0]);
                                Add($"combat.received-periodic-damage.{(int)p[2]}", p[1]);
                            }
                            break;
                        case 2041 or 2042 or 2043 or 2044:
                            supported = p[1] is >= 0 and <= 3 && p.Skip(2).All(v => v == 0);
                            if (supported)
                            {
                                string id = macro.Kind switch
                                {
                                    2041 => $"combat.critical-chance.{(int)p[1]}",
                                    2042 => $"combat.received-critical-chance.{(int)p[1]}",
                                    2043 when p[1] == 0 => "core.critical-damage",
                                    2043 => $"combat.critical-damage.{(int)p[1]}",
                                    _ => $"combat.received-critical-damage.{(int)p[1]}"
                                };
                                Add(id, macro.Kind is 2041 or 2042 ? p[0] / 10m : p[0]);
                            }
                            break;
                        case 2167 or 2168 or 2169:
                            for (int i = 0; i < 6 && supported; i += 2)
                            {
                                if (p[i] == 0 && p[i + 1] == 0) continue;
                                supported = p[i] is >= 1 and <= 21;
                                if (supported) Add(PlayerConditionalAttributeChannels.WeaponId(macro.Kind switch
                                    { 2167 => "damage", 2168 => "critical-chance", _ => "critical-damage" }, (int)p[i] + 6),
                                    macro.Kind == 2168 ? p[i + 1] / 10m : p[i + 1]);
                            }
                            break;
                        case 2046 or 2062:
                            supported = againstTargetRateLimit is >= 0;
                            if (macro.Kind == 2062) supported &= p[0] is >= 0 and <= 6 or 8 && p.Skip(2).All(v => v == 0);
                            if (supported)
                            {
                                if (macro.Kind == 2062 && p[0] == 0) Add("combat.against-target-element.0", p[1]);
                                for (int i = 0; i < 6; i++) Add($"combat.against-target-element.{i + 1}",
                                    macro.Kind == 2046 ? p[i] : p[0] == 8 || p[0] == i + 1 ? p[1] : 0);
                                additions.Add(factory.Create(source, macro.SourceSlot, "combat.against-target-element.rate-limit",
                                    againstTargetRateLimit!.Value, new(AttributeMerge.Maximum, PlayerPassiveAttributeChannels.Evidence), expiresAt, effect.EffectId)
                                    with { MacroKind = macro.Kind });
                            }
                            break;
                        case 2185 or 2186:
                            supported = p[0] is >= 0 and <= 3 && p[1] is >= short.MinValue and <= short.MaxValue
                                && p.Skip(2).All(v => v == 0);
                            if (supported)
                                foreach (var aspect in p[0] == 0 ? Enumerable.Range(1, 3) : [(int)p[0]])
                                    Add(CombatModifierAttributeChannels.AspectId(macro.Kind == 2186, (byte)aspect), p[1] / 10m,
                                        new(AttributeMerge.Add, CombatModifierAttributeChannels.AspectEvidence));
                            break;
                        case 2180:
                            supported = p.Skip(1).All(v => v == 0) && p[0] >= 0;
                            if (supported) Add("combat.penetration.rating", p[0]);
                            break;
                        case 2057:
                            supported = p.All(v => v == 0);
                            if (supported) Add("combat.attack-clock.from-speed", 1,
                                new(AttributeMerge.Maximum, PlayerPassiveAttributeChannels.Evidence));
                            break;
                        case 2114:
                            for (int i = 0; i < 6 && supported; i += 2)
                            {
                                if (p[i] == 0 && p[i + 1] == 0) continue;
                                uint mask = p[i] is >= 1 and <= 21 ? 1u << ((int)p[i] - 1)
                                    : p[i] == 0 && source.Kind == AttributeSourceKind.Passive ? mainWeaponMask.GetValueOrDefault() : 0;
                                supported = mask != 0 && mask <= 0x100000 && System.Numerics.BitOperations.IsPow2(mask)
                                    && p[i + 1] is >= -999 and <= 999;
                                if (supported) Add(PlayerPassiveAttributeChannels.WeaponLevelId(mask), p[i + 1]);
                            }
                            break;
                        case 2210:
                            for (int i = 0; i < 6 && supported; i += 2)
                            {
                                if (p[i] == 0 && p[i + 1] == 0) continue;
                                supported = p[i] is > 0 and <= ushort.MaxValue && p[i + 1] > 0;
                                if (supported) Add(PlayerPassiveAttributeChannels.ReplacementId((ushort)p[i]), p[i + 1],
                                    new(AttributeMerge.Latest, PlayerPassiveAttributeChannels.Evidence));
                            }
                            break;
                    }
                }
                if (supported) values.AddRange(additions);
                else gaps.Add(new(effect.EffectId, macro.SourceSlot, macro.Kind, "unqualified-passive-macro-selector",
                    Array.AsReadOnly(macro.RawParameters.ToArray())));
                continue;
            }
            if (macro.Kind == 2051)
            {
                if (arguments![1] != 0) values.Add(factory.Create(source, macro.SourceSlot, "movement.fixed-rate",
                    (double)arguments[1], new(AttributeMerge.Minimum, "V15 active fixed movement minimum, common expiry rollback"),
                    expiresAt, effect.EffectId) with { MacroKind = macro.Kind });
                foreach (var (index, id) in new[] { (0, "movement.rate"), (2, "movement.total-rate") })
                    if (arguments![index] != 0) values.Add(factory.Create(source, macro.SourceSlot, id,
                        (double)arguments[index], EquipmentAdd, expiresAt, effect.EffectId) with { MacroKind = macro.Kind });
                continue;
            }
            var count = macro.Kind is 2081 or 2082 or 2085 ? 6 : 1;
            for (int i = 0; i < count; i++)
                values.Add(factory.Create(source, macro.SourceSlot,
                    macro.Kind is 2081 or 2082 ? BasicRateIds[i].Replace(".rate.", ".flat.", StringComparison.Ordinal)
                        : macro.Kind == 2085 ? BasicRateIds[i] : macro.Kind == 2051 ? "movement.rate"
                        : macro.Kind == 2043 ? "core.critical-damage" : "core.hit",
                    macro.Kind == 2082 ? CombatDamageMath.Round((float)levelAttributeBasis![i] * (float)arguments![i] / 100f)
                        : macro.Kind == 2081 ? (double)arguments![i] : (float)arguments![i], EquipmentAdd, expiresAt, effect.EffectId)
                    with { MacroKind = macro.Kind });
        }
        return new(values.AsReadOnly(), gaps.AsReadOnly());
    }

    public static void ReplaceCompleteSource(PlayerAttributeFactory factory, AttributeSource source,
        AttributeMacroProjection projection)
    {
        if (!projection.Complete) throw new InvalidDataException("Effect attribute projection has unresolved macro consumers.");
        factory.ReplaceSource(source, projection.Contributions);
    }

    // Retain a partial producer's raw gaps in the unified exit. Such a snapshot
    // cannot qualify for combat until those active gaps have been resolved.
    public static void ReplaceProjectedSource(PlayerAttributeFactory factory, AttributeSource source,
        AttributeMacroProjection projection, DateTimeOffset? expiresAt = null)
        => factory.ApplyBatch([CreateSourceUpdate(source, projection, expiresAt)]);

    public static PlayerAttributeSourceUpdate CreateSourceUpdate(AttributeSource source,
        AttributeMacroProjection projection, DateTimeOffset? expiresAt = null)
        => new(source, projection.Contributions, Array.AsReadOnly(projection.Gaps.Select(g =>
            new PlayerAttributeDiagnostic("attribute-macro-consumer-unmapped", null, g.Reason, source,
                g.EffectId, g.SourceSlot, g.RawParameters, expiresAt, g.MacroKind)).ToArray()));
}
