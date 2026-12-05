using Impact.Server.Domain;
using Impact.Service.Contracts;

namespace Impact.Map.Runtime;

public sealed record MapBusinessPresence(MapRouteBinding Binding, string Name, int ClassId,
    ScenePoint Position, long? TeamId, float NearbyRadius);
public sealed record MapBusinessPresenceRequest;
public sealed record MapBusinessPublicationRequest(Guid MessageId, MapRouteBinding Recipient, byte[][] Frames)
{
    public MapRouteBinding? Sender { get; init; }
    public byte? Channel { get; init; }
}
