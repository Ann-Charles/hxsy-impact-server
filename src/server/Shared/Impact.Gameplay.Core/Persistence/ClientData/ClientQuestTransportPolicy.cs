using Impact.Server.Domain;
using Impact.Server.Domain.Quests;

namespace Impact.Server.Persistence.ClientData;

// Current Parameter1200..1204 and native MissionLog confirmation policy.
public sealed class ClientQuestTransportPolicy(ClientResourceCatalog resources)
{
    private readonly ClientParameterCatalog parameters = new(resources);
    private uint Value(uint id)
    {
        var value = parameters.GetNumericValue(id);
        return value is > 0 and <= uint.MaxValue && value == Math.Truncate(value)
            ? (uint)value : throw new InvalidDataException($"quest-transport-parameter/{id}");
    }
    public uint BenefitEffect => Value(1200);
    public uint FreeLevelLimit => Value(1201);
    public uint UnlockMission => Value(1204);
    public IReadOnlyList<uint> Stones => new[] { Value(1203), Value(1202) }; // native limited-first choice
    public bool Unlocked(IReadOnlyDictionary<uint, QuestProgress> progress)
        => progress.GetValueOrDefault(UnlockMission)?.Status == QuestStatus.Completed;
    // Local server rule: the novice benefit starts on character creation. The
    // native tutorial unlock controls its original UI, not the server benefit.
    public bool Eligible(ushort level, bool unlocked) => level > 0 && level < FreeLevelLimit;
    public bool IsFree(ushort level, SceneKnownEnchantState enchants)
        => level > 0 && level < FreeLevelLimit && enchants.IsComplete && enchants.Stacks.GetValueOrDefault(BenefitEffect) > 0;
}
