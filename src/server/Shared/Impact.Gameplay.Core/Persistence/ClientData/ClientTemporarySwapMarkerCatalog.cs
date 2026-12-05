using System.Collections.Frozen;
using Impact.Server.Domain;

namespace Impact.Server.Persistence.ClientData;

internal static class ClientTemporarySwapMarkerCatalog
{
    internal static CandidateExpertMarkerDefinitions Read(ClientResourceCatalog resources)
    {
        var expert = resources.GetSourceInfo("C_WeaponExpert.ini");
        var effects = resources.GetSourceInfo("C_Enchant.ini");
        if (expert is not { ColumnCount: 18, Sha256.Length: 64 }
            || effects is not { ColumnCount: 63, Sha256.Length: 64 })
            throw new InvalidDataException("temporary-swap-expert-marker-source-unavailable");
        var definitions = new ClientWeaponExpertCatalog(resources).Definitions.Values;
        var roots = definitions.SelectMany(definition => definition.Effects.SelectMany(lane => lane)
                .SelectMany(tier => tier.EffectIds).Append(definition.CommonEffectId))
            .Where(id => id != 0).ToFrozenSet();
        if (roots.Count == 0) throw new InvalidDataException("temporary-swap-expert-marker-catalog-empty");
        return new(expert.Sha256, expert.ResourceHash, effects.Sha256, effects.ResourceHash, roots);
    }
}
