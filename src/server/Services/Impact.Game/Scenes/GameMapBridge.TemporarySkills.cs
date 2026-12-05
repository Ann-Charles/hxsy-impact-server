using System.Collections.Concurrent;
using Impact.Server.Domain;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Protocol;
using Impact.Service.Contracts;

namespace Impact.Game;

internal sealed partial class GameMapBridge
{
    private readonly ConcurrentDictionary<CharacterOwnerIdentity, IReadOnlyDictionary<ushort, ushort>> temporarySkills = new();
    private ClientTemporarySkillCatalog? temporarySkillCatalog;
    private IReadOnlyDictionary<ushort, ushort> ReadTemporarySkills(SceneKnownEnchantState enchants,
        IReadOnlyDictionary<ushort, ushort> permanent)
        => (temporarySkillCatalog ??= new(server.BenefitResources)).Project(enchants, permanent);

    private IReadOnlyList<byte[]> PrepareTemporarySkillFrames(CharacterOwnerIdentity owner,
        IReadOnlyDictionary<ushort, ushort> permanent, IReadOnlyDictionary<ushort, ushort> next,
        IReadOnlyList<IReadOnlyList<ulong>> hotbars, bool permanentLearnedSetReplaced = false)
        => PrepareTemporarySkillPublication(temporarySkills.GetValueOrDefault(owner)
            ?? new Dictionary<ushort, ushort>(), permanent, next, hotbars, permanentLearnedSetReplaced);

    internal static IReadOnlyList<byte[]> PrepareTemporarySkillPublication(IReadOnlyDictionary<ushort, ushort> old,
        IReadOnlyDictionary<ushort, ushort> permanent, IReadOnlyDictionary<ushort, ushort> next,
        IReadOnlyList<IReadOnlyList<ulong>> hotbars, bool permanentLearnedSetReplaced = false)
    {
        var frames = new List<byte[]>();
        var combined = CandidateTemporarySkillOverlay.Apply(permanent, next);
        if (old.Keys.Any(id => !combined.ContainsKey(id))
            || next.Any(value => value.Value == 0 && permanent.GetValueOrDefault(value.Key) != 0)
            || permanentLearnedSetReplaced && next.Count != 0)
        {
            frames.Add(PlayerSkillRegistrationPackets.LearnedSet(combined, hotbars));
            if (combined.Count != 0) frames.Add(PlayerSkillRegistrationPackets.UpdateRegisteredStates(combined.OrderBy(p => p.Key).ToArray()));
        }
        else
            foreach (var (id, raw) in next.Where(p => p.Value != 0 && permanent.GetValueOrDefault(p.Key) < p.Value
                         && (old.GetValueOrDefault(p.Key) != p.Value || permanent.ContainsKey(p.Key))))
            {
                frames.Add(PlayerSkillRegistrationPackets.Register(id, raw));
                frames.Add(PlayerSkillRegistrationPackets.UpdateRegisteredStates([new(id, raw)]));
            }
        return frames;
    }
}
