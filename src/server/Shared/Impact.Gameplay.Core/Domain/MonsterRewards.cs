namespace Impact.Server.Domain;

public sealed record MonsterDropEntry(uint TemplateId, int Quantity, long Weight, InventoryItem Prototype);
public sealed record MonsterRewardDefinition(uint BiologyId, ulong BaseExperience,
    IReadOnlyList<MonsterDropEntry> NormalDrops, IReadOnlyList<MonsterDropEntry> ExtraDrops)
{
    // A positively excluded foreign pool is not a broken monster reward. Keep
    // XP and death settlement independent, with the source diagnostic retained.
    public string? DropSourceDiagnostic { get; init; }
    public bool IsGathering { get; init; }
    public bool IsLifeGathering { get; init; }
    public IReadOnlyList<GatheringRank> GatheringRanks { get; init; } = [];
}

// Map's reserved, committed death and the later native corpse notification are
// distinct lifecycle stages. Qualification never fabricates notification time.
public enum MonsterRewardDeathReadiness { ClientNotificationReady, CommittedMapDeath }

// Current source values; V15 cumulative selection with an explicit local one-draw
// policy because current C_DropItem column7 is stripped. Column3 is never a count.
public static class CandidateMonsterRewards
{
    public const long NormalDenominator = CandidateWeightedRewards.NormalDenominator;
    public static IReadOnlyList<InventoryItem> Roll(MonsterRewardDefinition definition,
        Func<long, long>? randomBelow = null, double dropBonusPercent = 0)
    {
        randomBelow ??= upper => Random.Shared.NextInt64(upper);
        if (!double.IsFinite(dropBonusPercent) || dropBonusPercent < 0) throw new InvalidDataException("reward-drop-bonus-unqualified");
        var result = new List<InventoryItem>();
        Draw(definition.NormalDrops);
        // Collection's material and secondary reward are independent pools in
        // the current table. Never enable this extra draw for ordinary monsters.
        if (definition.IsLifeGathering) Draw(definition.ExtraDrops);
        return result;

        void Draw(IReadOnlyList<MonsterDropEntry> entries)
        {
            if (entries.Count == 0) return;
            foreach (var entry in entries)
            {
                if (entry.Weight <= 0 || entry.Quantity is < 1 or > ushort.MaxValue
                    || entry.TemplateId == 0 || entry.Prototype.TemplateId != entry.TemplateId)
                    throw new InvalidDataException("Invalid canonical monster drop candidate.");
            }
            var selected = CandidateWeightedRewards.Draw(entries.Select(e => checked((long)(e.Weight * (1 + dropBonusPercent / 100)))).ToArray(), randomBelow);
            if (selected is { } index)
                result.Add(entries[index].Prototype with { Quantity = entries[index].Quantity });
        }
    }
}

public sealed record GroundTreasure(uint ActorId, long OwnerCharacterId, SceneInstanceKey Scene,
    ScenePoint Position, InventoryItem Item, long ExpiresUtcMs);
