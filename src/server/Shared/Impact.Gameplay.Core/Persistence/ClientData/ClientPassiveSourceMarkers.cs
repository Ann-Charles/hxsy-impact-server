using Impact.Server.Domain;

namespace Impact.Server.Persistence.ClientData;

// Several independently qualified consumers can share one current passive
// definition. Their slot/kind provenance stays separate; presence aggregates
// through the same rule for event, grant and replacement capabilities.
internal static class ClientPassiveSourceMarkers
{
    internal static PlayerAttributeContribution Create(PlayerAttributeFactory factory, AttributeSource source,
        uint effectId, int slot = 0, uint? macroKind = null)
        => factory.Create(source, slot, $"effect.marker.{effectId}", 1, PlayerPassiveAttributeChannels.PresenceRule, effectId: effectId)
            with { MacroKind = macroKind };
}
