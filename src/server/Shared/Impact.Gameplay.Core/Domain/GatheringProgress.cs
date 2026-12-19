namespace Impact.Server.Domain;

public sealed record GatheringRank(ushort Level, ulong RequiredExperience);
// Local durable character-module progress, saved with the same reward inventory
// and death receipt. Account-wide rank sharing and rank buff grants are separate.
public sealed record GatheringProgress(ushort Level, ulong Experience, ulong TotalExperience)
{
    public static GatheringProgress Empty { get; } = new(1, 0, 0);
    public GatheringProgress Gain(uint amount, IReadOnlyList<GatheringRank> ranks)
    {
        if (Level == 0 || ranks.Count == 0) throw new InvalidDataException("Gather rank source is unavailable.");
        var level = Level; var value = checked(Experience + amount);
        while (ranks.SingleOrDefault(r => r.Level == level + 1) is { } next && value >= next.RequiredExperience)
        {
            if (next.RequiredExperience == 0) throw new InvalidDataException("Gather rank cost must be positive.");
            value -= next.RequiredExperience; level++;
        }
        return new(level, value, checked(TotalExperience + amount));
    }
}
