namespace Impact.Server.Domain;

public readonly record struct CombatElementBonusTransfer(byte SourceElement, int MaximumPoints, byte DestinationElement);

// Current2115 six business descriptions transfer an existing skill-damage
// bonus, not elemental identity or HP. Cap points, source order and dynamic
// frame recomputation are explicit local policies, not an official formula.
public static class CombatElementBonusTransfers
{
    public const string Prefix = "combat.element-bonus-transfer.1.";
    public const string Evidence = "Current2115 P4=1 elemental skill-bonus transfer descriptions; local cap-points/raw-donor-budget/source-order/frame-recompute-v1";
    public static AttributeRule Add { get; } = new(AttributeMerge.Add, Evidence);
    public static string Channel(int from, int to) => $"{Prefix}{from}.{to}";
    public static IReadOnlyList<PlayerAttributeDefinition> Definitions { get; } = Array.AsReadOnly(
        Enumerable.Range(0, 7).SelectMany(from => Enumerable.Range(0, 7).Select(to =>
            new PlayerAttributeDefinition(Channel(from, to), null, AttributeStage.Limit,
                AttributeUnit.Scalar, new(), true, Evidence))).ToArray());

    public static bool TryRead(CurrentCombatEffectMacro macro, out CombatElementBonusTransfer transfer, out string? reason)
    {
        transfer = default; reason = null;
        if (macro.Kind != 2115 || macro.SourceSlot is < 1 or > 4 || macro.RawParameters.Count != 6
            || macro.Command is not { Kind: 2115, Parameters.Count: 6 } command
            || command.Parameters.Any(value => value != decimal.Truncate(value)))
        { reason = "element-bonus-transfer-complete-command-unavailable"; return false; }
        var p = command.Parameters;
        if (p[3] != 1)
        { reason = "element-bonus-transfer-channel-selector-unqualified/" + p[3]; return false; }
        if (p[0] is < 0 or > 6 || p[2] is < 0 or > 6 || p[1] is < 0 or > short.MaxValue
            || p.Skip(4).Any(value => value != 0))
        { reason = "element-bonus-transfer-element-cap-or-extra-controls-unqualified"; return false; }
        transfer = new((byte)p[0], (int)p[1], (byte)p[2]); return true;
    }

    public static bool IsCompleteCommand(CurrentCombatEffectMacro macro) => TryRead(macro, out _, out _);

    // Recognize special pure attributes by their complete command. Other
    // basic families retain their existing compiler/capability qualification.
    internal static bool IsCompleteSpecialAttribute(CurrentCombatEffectMacro macro)
        => macro.Kind switch
        {
            2162 or 2163 => CombatAdditionalElementSnapshot.IsCompleteCommand(macro),
            2115 => IsCompleteCommand(macro),
            _ => false
        };

    internal static IReadOnlyList<PlayerAttributeTotal> Apply(IReadOnlyList<PlayerAttributeTotal> raw,
        IReadOnlyList<PlayerAttributeContribution> orderedRows, Func<PlayerAttributeContribution[], double> aggregate,
        Func<string, PlayerAttributeDefinition?> resolveDefinition)
    {
        var metadata = orderedRows.Select((row, index) => (Row: row, Index: index))
            .Where(item => item.Row.Definition.Id.StartsWith(Prefix, StringComparison.Ordinal))
            .GroupBy(item => item.Row.Source)
            .SelectMany(group => group.OrderBy(item => item.Row.SourceSlot).ThenBy(item => item.Index))
            .Select(item => item.Row).ToArray();
        if (metadata.Length == 0) return raw;
        var totals = raw.ToDictionary(total => total.Definition.Id, StringComparer.Ordinal);
        var budget = Enumerable.Range(0, 7).Select(element =>
            Math.Max(0, raw.SingleOrDefault(total => total.Definition.Id == Element(element))?.Value ?? 0)).ToArray();
        var derived = new Dictionary<string, List<PlayerAttributeContribution>>(StringComparer.Ordinal);
        foreach (var row in metadata)
        {
            var parts = row.Definition.Id[Prefix.Length..].Split('.');
            if (row.MacroKind != 2115 || row.Rule != Add || row.Definition.Stage != AttributeStage.Limit
                || row.Definition.Unit != AttributeUnit.Scalar || row.Definition.Condition != new AttributeCondition()
                || parts.Length != 2 || !byte.TryParse(parts[0], out var from) || from > 6
                || !byte.TryParse(parts[1], out var to) || to > 6 || row.Definition.Id != Channel(from, to)
                || !double.IsFinite(row.Value) || row.Value < 0 || row.Value != Math.Truncate(row.Value)
                || row.Value > int.MaxValue)
                throw new InvalidDataException("element-bonus-transfer-source-unqualified/" + row.Definition.Id);
            // Credits never replenish this raw budget: A->B->A cannot amplify
            // it. Equal source/destination is a complete, conserving no-op.
            var amount = from == to ? 0 : Math.Min(budget[from], row.Value);
            budget[from] -= amount;
            AddDerived(from, -amount); AddDerived(to, amount);
            void AddDerived(byte element, double value)
            {
                var id = Element(element);
                var definition = resolveDefinition(id);
                if (definition is null || definition != CombatModifierAttributeChannels.Definitions.Single(candidate => candidate.Id == id))
                    throw new InvalidDataException("element-bonus-transfer-native-pool-definition-unavailable/" + id);
                var rule = totals.GetValueOrDefault(id)?.Rule ?? CombatModifierAttributeChannels.Add;
                if (rule.Merge != AttributeMerge.Add || rule.Minimum is not null || rule.Maximum is not null)
                    throw new InvalidDataException("element-bonus-transfer-native-pool-rule-unqualified/" + id);
                if (!derived.TryGetValue(id, out var rows)) derived.Add(id, rows = []);
                // Same source, slot, effect, expiry and macro retain ownership
                // through ordinary preview/commit/expiry; no mutable ledger.
                rows.Add(row with { Definition = definition, Value = value, Rule = rule });
            }
        }
        foreach (var (id, changes) in derived)
        {
            var previous = totals.GetValueOrDefault(id);
            var sources = (previous?.Sources ?? []).Concat(changes).ToArray();
            totals[id] = new(changes[0].Definition, aggregate(sources), changes[0].Rule, Array.AsReadOnly(sources));
        }
        return Array.AsReadOnly(totals.Values.ToArray());
    }

    private static string Element(int element)
        => CombatModifierAttributeChannels.ElementId(CandidateEffectElementField.SelfSpellRate, (byte)element);
}
