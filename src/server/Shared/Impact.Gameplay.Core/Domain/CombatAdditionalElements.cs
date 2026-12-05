namespace Impact.Server.Domain;

// Current2162/2163 describe identities, not another damage amount. Each bit
// includes physical0; an empty set never substitutes for an unknown native code.
public readonly record struct CombatElementSet(byte Mask)
{
    public bool IsEmpty => Mask == 0;
    public bool Contains(int code) => code is >= 0 and <= 6 && (Mask & (1 << code)) != 0;
    public bool Intersects(CombatElementSet other) => (Mask & other.Mask) != 0;
    public CombatElementSet Union(CombatElementSet other) => new((byte)(Mask | other.Mask));
    public static CombatElementSet Single(int code) => code is >= 0 and <= 6
        ? new((byte)(1 << code)) : throw new InvalidDataException("additional-element-native-code-unavailable");
}

public sealed record CombatAdditionalElementSnapshot(CombatElementSet Recipient, CombatElementSet Outgoing)
{
    public const string Provenance = "Current2162 recipient/2163 outgoing identities; local membership-union-v1; one native damage cut";
    public static string Channel(bool outgoing, int code) => $"combat.additional-element.{(outgoing ? "outgoing" : "recipient")}.{code}";
    public static AttributeRule Membership { get; } = new(AttributeMerge.Maximum, Provenance);
    public static bool IsCompleteCommand(CurrentCombatEffectMacro macro)
        => macro.Kind is 2162 or 2163 && macro.Command is { Parameters.Count: 6 } command
            && command.Kind == macro.Kind && macro.RawParameters.Count == 6
            && !string.IsNullOrWhiteSpace(macro.RawParameters[0])
            && command.Parameters[0] == decimal.Truncate(command.Parameters[0])
            && command.Parameters[0] is >= 0 and <= 6 && command.Parameters.Skip(1).All(value => value == 0);
    public static IReadOnlyList<PlayerAttributeDefinition> Definitions { get; } = Array.AsReadOnly(
        new[] { false, true }.SelectMany(outgoing => Enumerable.Range(0, 7).Select(code =>
            new PlayerAttributeDefinition(Channel(outgoing, code), null, AttributeStage.Limit,
                AttributeUnit.Scalar, new(), true, Provenance))).ToArray());

    public static CombatAdditionalElementSnapshot Read(PlayerBattleAttributeSnapshot snapshot)
    {
        CombatElementSet ReadRole(bool outgoing)
        {
            byte mask = 0;
            for (var code = 0; code <= 6; code++)
            {
                if (!snapshot.Channels.TryGetValue(Channel(outgoing, code), out var total)) continue;
                if (total.Value != 1 || total.Rule.Merge != AttributeMerge.Maximum
                    || total.Definition.Stage != AttributeStage.Limit || total.Definition.Unit != AttributeUnit.Scalar
                    || total.Sources.Count == 0 || total.Sources.Any(source => source.Value != 1
                        || source.MacroKind != (outgoing ? 2163u : 2162u)))
                    throw new InvalidDataException("additional-element-source-unqualified/" + total.Definition.Id);
                mask |= (byte)(1 << code);
            }
            return new(mask);
        }
        return new(ReadRole(false), ReadRole(true));
    }
}

public sealed record CombatElementSelection(CombatElementSet Attacks, CombatElementSet ActualTarget,
    CombatElementSet AgainstTarget, CombatElementSet ResistanceTarget, string Provenance);
