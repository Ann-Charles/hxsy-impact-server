using System.Globalization;
using Impact.Server.Domain;
using Impact.Server.Domain.Quests;
namespace Impact.Server.Persistence.ClientData;

public sealed record NewbieBenefitReward(string Kind, uint Id, uint Amount);
public sealed record NewbieBenefitDefinition(uint Id, ushort Group, uint Sort, uint UnlockKindRaw,
    IReadOnlyList<uint> UnlockArgumentsRaw, uint PredecessorRaw, uint GoalKind, IReadOnlyList<uint> Goals,
    IReadOnlyList<NewbieBenefitReward> Rewards);

public sealed class ClientNewbieBenefitCatalog
{
    public const string SourceSha256 = "51b0f745c3a1d18420317ccd1f41eea9d3d8976bb12b6bfe0a3ae08b3531d142";
    private readonly Lazy<IReadOnlyDictionary<uint, NewbieBenefitDefinition>> definitions;
    private readonly Lazy<ushort> openingLevel;
    public ClientNewbieBenefitCatalog(ClientResourceCatalog resources)
    {
        definitions = new(() => Load(resources));
        openingLevel = new(() => checked((ushort)Number(resources.GetByClientId("C_Parameter.ini", 1467).Single().Fields[1])));
    }
    public IReadOnlyDictionary<uint, NewbieBenefitDefinition> Definitions => definitions.Value;
    public ushort OpeningLevel => openingLevel.Value;
    public NewbieBenefitDefinition Get(uint id) => Definitions.TryGetValue(id, out var row) ? row
        : throw new InvalidDataException($"newbie-benefit-definition-missing:{id}");
    private static IReadOnlyDictionary<uint, NewbieBenefitDefinition> Load(ClientResourceCatalog resources)
    {
        if (resources.GetSourceInfo("C_NewbieBenefit.ini") is not { ColumnCount: 15 } info || info.Sha256 != SourceSha256)
            throw new InvalidDataException("newbie-benefit-source-layout-or-hash-differs");
        var values = resources.GetAll("C_NewbieBenefit.ini").Select(row =>
        {
            var f = row.Fields;
            if (f.Length != 15 || row.ClientId != Number(f[0])) throw new InvalidDataException("newbie-benefit-row-invalid");
            var script = QuestDefinition.ParseScript(f[13], QuestPhase.RewardAction);
            if (script.Error is not null || script.Instructions.Count == 0) throw new InvalidDataException(script.Error ?? "newbie-benefit-empty-reward");
            var rewards = script.Instructions.Select(i =>
            {
                if (i.Name is not ("RewardItem" or "RewardBuff") || i.Arguments.Count != 2)
                    throw new InvalidDataException($"newbie-benefit-reward-unmapped:{row.ClientId}:{i.Name}");
                var reward = new NewbieBenefitReward(i.Name, Number(i.Arguments[0]), Number(i.Arguments[1]));
                if (reward.Id == 0 || reward.Amount == 0) throw new InvalidDataException("newbie-benefit-reward-zero");
                return reward;
            }).ToArray();
            return new NewbieBenefitDefinition(Number(f[0]), checked((ushort)Number(f[1])), Number(f[4]),
                Number(f[8]), Numbers(f[9]), Number(f[10]), Number(f[11]), Numbers(f[12]), rewards);
        }).ToDictionary(row => row.Id);
        foreach (var row in values.Values)
        {
            if (row.Id == 0 || row.Group == 0 || row.GoalKind is not (1 or 2 or 3 or 4 or 5)
                || row.GoalKind == 1 && row.Goals.Count == 0
                || row.GoalKind is 2 or 4 or 5 && row.Goals.Count != 1 || row.UnlockKindRaw != 1 || row.UnlockArgumentsRaw.Count == 0
                || row.PredecessorRaw != 0 && (!values.TryGetValue(row.PredecessorRaw, out var predecessor) || predecessor.Group != row.Group))
                throw new InvalidDataException($"newbie-benefit-policy-unmapped:{row.Id}");
            var seen = new HashSet<uint>(); var next = row;
            while (next.PredecessorRaw != 0)
            {
                if (!seen.Add(next.Id)) throw new InvalidDataException("newbie-benefit-predecessor-cycle");
                next = values[next.PredecessorRaw];
            }
        }
        return values;
    }
    private static uint Number(string text) => string.IsNullOrWhiteSpace(text) ? 0 : uint.Parse(text, CultureInfo.InvariantCulture);
    private static uint[] Numbers(string text) => text.Split(';', StringSplitOptions.RemoveEmptyEntries).Select(Number).ToArray();
    private static bool Completed(CharacterAssetSnapshot state, uint id) => state.Quests.Progress.GetValueOrDefault(id)?.Status == QuestStatus.Completed;
    public bool Eligible(CharacterAssetSnapshot state, NewbieBenefitDefinition row) => state.Profile.Level >= OpeningLevel
        && row.UnlockArgumentsRaw.Any(id => Completed(state, id));
    public ushort State(CharacterAssetSnapshot state, NewbieBenefitDefinition row) => state.Profile.NewbieBenefits.Claimed.Contains(row.Id) ? (ushort)3
        : !Eligible(state, row) || row.PredecessorRaw != 0 && !state.Profile.NewbieBenefits.Claimed.Contains(row.PredecessorRaw) ? (ushort)2 : (ushort)1;
    public bool Ready(CharacterAssetSnapshot state, NewbieBenefitDefinition row)
    {
        var login = state.Profile.NewbieBenefits.Groups.GetValueOrDefault(row.Group);
        return State(state, row) == 1 && (row.GoalKind switch
        {
            1 => row.Goals.Any(id => Completed(state, id)), 2 => state.Profile.Level >= row.Goals[0], 3 => true,
            4 => (login?.TotalDays ?? 0) >= row.Goals[0], 5 => (login?.ConsecutiveDays ?? 0) >= row.Goals[0], _ => false
        });
    }
    public CharacterInitialProfile ObserveDay(CharacterAssetSnapshot state, long utcMs)
    {
        var day = DateOnly.FromDateTime(DateTimeOffset.FromUnixTimeMilliseconds(utcMs).ToOffset(TimeSpan.FromHours(8)).DateTime).DayNumber;
        var current = state.Profile.NewbieBenefits; var groups = current.Groups.ToDictionary(); var changed = false;
        foreach (var group in Definitions.Values.Where(row => Eligible(state, row)).Select(row => row.Group).Distinct())
        {
            var old = groups.GetValueOrDefault(group);
            if (old is not null && day <= old.LastDay) continue;
            groups[group] = new(day, checked((old?.TotalDays ?? 0) + 1), old is not null && day == old.LastDay + 1 ? checked(old.ConsecutiveDays + 1) : 1);
            changed = true;
        }
        return changed ? state.Profile with { NewbieBenefits = current with { Groups = groups } } : state.Profile;
    }
}
