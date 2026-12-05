namespace Impact.Server.Domain;

public sealed record AdventureRoadNode(uint Position, IReadOnlyList<uint> DefinitionIds)
{
    public uint DisplaySkillId => DefinitionIds[0];
}

public sealed record AdventureRoadDefinition(uint ClassMask, IReadOnlyDictionary<uint, AdventureRoadNode> Nodes,
    int PointLevelCap, string Provenance)
{
    public const uint CenterPosition = 40;
    // V15 InitAdventureEnchants9E2AD0 learns the center above level2. The
    // current Impact UI independently confirms the three-level point interval.
    public const ushort OpeningLevel = 3;
    public int Budget(ushort level) => level < OpeningLevel ? 0 : Math.Min(level, PointLevelCap) / 3 + 1;

    public IReadOnlyList<uint> ValidateSelection(ushort level, IEnumerable<uint> positions)
    {
        var selected = positions.ToArray();
        if (selected.Length > Budget(level) || selected.Distinct().Count() != selected.Length
            || selected.Any(p => !Nodes.ContainsKey(p)) || selected.Length != 0 && !selected.Contains(CenterPosition))
            throw new InvalidDataException("adventure-road-selection-invalid-or-over-budget");
        if (selected.Length == 0) return Array.AsReadOnly(selected);
        var remaining = selected.ToHashSet();
        var frontier = new Queue<uint>();
        frontier.Enqueue(CenterPosition);
        remaining.Remove(CenterPosition);
        while (frontier.TryDequeue(out var current))
            foreach (var candidate in remaining.ToArray())
                if (Adjacent(current, candidate)) { remaining.Remove(candidate); frontier.Enqueue(candidate); }
        if (remaining.Count != 0) throw new InvalidDataException("adventure-road-selection-disconnected");
        return Array.AsReadOnly(selected);
    }

    public IReadOnlyList<uint> Add(ushort level, IReadOnlyList<uint> selected, IReadOnlyList<uint> requested)
    {
        ValidateSelection(level, selected);
        if (requested.Count is 0 or > 81 || requested.Distinct().Count() != requested.Count)
            throw new InvalidDataException("adventure-road-request-empty-or-duplicate");
        // Replaying an entirely committed batch is idempotent. A mixed old/new
        // request is invalid and cannot spend additional points by accident.
        if (requested.All(selected.Contains)) return selected;
        if (requested.Any(selected.Contains)) throw new InvalidDataException("adventure-road-request-partial-replay");
        if (selected.Count == 0) throw new InvalidDataException("adventure-road-not-open");
        return ValidateSelection(level, selected.Concat(requested));
    }

    private static bool Adjacent(uint a, uint b) => Math.Abs((int)(a / 9) - (int)(b / 9))
        + Math.Abs((int)(a % 9) - (int)(b % 9)) == 1;
}

public sealed record AdventureRoadState(uint ClassMask, ushort Level, IReadOnlyList<uint> Selected,
    int RemainingPoints, string Provenance);
