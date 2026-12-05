using System.Collections.Frozen;
namespace Impact.Server.Domain;

public sealed record NewbieBenefitLogin(int LastDay, uint TotalDays, uint ConsecutiveDays);
// Per-character development policy: Asia/Shanghai calendar days, counted after eligibility.
public sealed record NewbieBenefitState
{
    public IReadOnlyDictionary<ushort, NewbieBenefitLogin> Groups { get; init; } = new Dictionary<ushort, NewbieBenefitLogin>();
    public IReadOnlyList<uint> Claimed { get; init; } = [];
    public NewbieBenefitState Freeze()
    {
        if (Claimed.Any(id => id == 0) || Claimed.Distinct().Count() != Claimed.Count
            || Groups.Any(p => p.Key == 0 || p.Value.LastDay <= 0 || p.Value.TotalDays == 0
                || p.Value.ConsecutiveDays == 0 || p.Value.ConsecutiveDays > p.Value.TotalDays))
            throw new InvalidDataException("newbie-benefit-persisted-state-invalid");
        return this with { Groups = Groups.ToFrozenDictionary(), Claimed = Array.AsReadOnly(Claimed.ToArray()) };
    }
}
