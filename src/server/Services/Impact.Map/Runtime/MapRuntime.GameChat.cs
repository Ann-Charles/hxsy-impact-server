using Impact.Server.Domain;
using Impact.Service.Contracts;

namespace Impact.Map.Runtime;

public sealed partial class MapRuntime
{
    public IReadOnlyList<MapBusinessPresence> CaptureBusinessPresence() => actors.Values
        .Where(actor => actor.Active && actor.Ready && !actor.Retiring && actor.BusinessBinding is not null)
        .Select(actor => actor.Scene.Definition.World.TryReadGmPlayer(actor.Lease, out var value) && value is not null
            ? new MapBusinessPresence(actor.BusinessBinding!, actor.Seed.CharacterName,
                checked((int)actor.AssetView.Profile.ClassMask), value.Position, teams.GetTeam(actor.Seed.Owner.Key.CharacterId),
                actor.Scene.Definition.RuntimePolicy.SpawnRadius) : null)
        .OfType<MapBusinessPresence>().ToArray();

    public bool EnqueueBusinessPublication(MapBusinessPublicationRequest request)
    {
        if (request.MessageId == Guid.Empty || request.Frames.Length is < 1 or > 16
            || request.Frames.Sum(frame => frame.Length) > 65536)
            throw new InvalidDataException("Business publication exceeds its fixed plaintext budget.");
        var actor = RequireActor(request.Recipient.Actor);
        if (!actor.Active || actor.Retiring || actor.BusinessBinding != request.Recipient
            || actor.Output is not { IsClosed: false } || actor.Output is not IMapPublicationContext output
            || actor.Completion is null) return false;
        if (request.Channel is { } channel)
        {
            if (request.Sender is not { } binding || !actors.TryGetValue(binding.Actor, out var sender)
                || !sender.Active || sender.Retiring || sender.BusinessBinding != binding
                || !sender.Scene.Definition.World.TryReadGmPlayer(sender.Lease, out var origin) || origin is null
                || !actor.Scene.Definition.World.TryReadGmPlayer(actor.Lease, out var recipient) || recipient is null) return false;
            if (channel is 0 or 4 or 6 && sender.Admission.Actor.Scene != actor.Admission.Actor.Scene) return false;
            if (channel == 0 && LocalScenePatrolPosition.DistanceSquared(origin.Position, recipient.Position)
                > Math.Pow(actor.Scene.Definition.RuntimePolicy.SpawnRadius, 2)) return false;
            if (channel == 8 && sender.AssetView.Profile.ClassMask != actor.AssetView.Profile.ClassMask) return false;
        }
        output.EnqueueCommonResult(0, actor.Completion, request.Frames);
        return true;
    }
}
