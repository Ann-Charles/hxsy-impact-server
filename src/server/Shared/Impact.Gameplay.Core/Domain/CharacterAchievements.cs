namespace Impact.Server.Domain;

// Completed authoritative script awards. A client query never grants progress.
public sealed record CharacterAchievement(uint Id, uint CompletedUtcSeconds);
public sealed record CharacterAchievements(IReadOnlyList<CharacterAchievement> Completed, IReadOnlyList<uint> Titles)
{
    public static CharacterAchievements Empty { get; } = new([], []);
    public CharacterAchievements Freeze()
    {
        if (Completed.Count > 20000 || Titles.Count > 10000 || Completed.Any(a => a.Id == 0 || a.CompletedUtcSeconds == 0)
            || Completed.Select(a => a.Id).Distinct().Count() != Completed.Count || Titles.Any(id => id == 0)
            || Titles.Distinct().Count() != Titles.Count) throw new InvalidDataException("achievement-state-invalid");
        return new(Array.AsReadOnly(Completed.ToArray()), Array.AsReadOnly(Titles.ToArray()));
    }
}
