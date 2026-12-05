using Impact.Server.Domain;
using Impact.Server.Protocol;

namespace Impact.Server.Persistence.ClientData;

public sealed partial class ClientEidolonCatalog
{
    private readonly Lazy<CandidateEffectSummonCommand> prefaceFollower = new(() => ResolvePrefaceFollower(resources));
    public CandidateEffectSummonCommand GetPrefaceFollower() => prefaceFollower.Value;

    private static CandidateEffectSummonCommand ResolvePrefaceFollower(ClientResourceCatalog resources)
    {
        var scenes = new ClientSceneCatalog(resources);
        var model = LocalSceneAppearance.PictureId(scenes.GetBiologyDefinition(EidolonPackets.ActorTemplate));
        var candidates = new Dictionary<uint, SceneBiologyDefinition>();
        // Local stage0 policy: reuse the current passive Plus follower whose
        // model is the native unawakened partner template's default model.
        // Resolve the whole family once; missing/ambiguous resources fail visibly.
        foreach (var row in resources.GetAll("C_Enchant.ini"))
            for (var slot = 0; slot < 4; slot++)
            {
                var start = 9 + slot * 7; var f = row.Fields;
                if (f.Length != 63 || f[start] != "2072" || f[start + 2] != f[start + 3]
                    || f[start + 6] != "3" || !uint.TryParse(f[start + 2], out var id)) continue;
                if (resources.GetByClientId("C_Biology.ini", id).Count != 1) continue;
                var biology = scenes.GetBiologyDefinition(id);
                if (model is not null && LocalSceneAppearance.PictureId(biology) == model
                    && LocalSceneInteraction.FromDefinition(biology).Type == 5) candidates.TryAdd(id, biology);
            }
        if (candidates.Count != 1)
            throw new InvalidDataException($"Unawakened follower model/Plus source is missing or ambiguous: count={candidates.Count}.");
        var definition = candidates.Values.Single();
        return new(0, definition, 1, 0, true) { OwnedType = 6, PassiveFollower = true,
            ResolveOwnedDefinition = (_, _) => definition };
    }
}
