using System.Diagnostics.CodeAnalysis;

namespace Impact.Server.Domain;

public sealed partial class CandidateCombatEffectRuntime
{
    // The owning scene already controls the read turn. Retain both owner
    // incarnation and exact instance identity; observation changes no state.
    internal bool TryReadEffectInstance(CombatEffectEntity owner, Guid instanceId,
        [NotNullWhen(true)] out CandidateCombatEffectInstance? instance)
    {
        instance = null;
        return owners.TryGetValue(owner, out var state) && state.Effects.TryGetInstance(instanceId, out instance);
    }
}
