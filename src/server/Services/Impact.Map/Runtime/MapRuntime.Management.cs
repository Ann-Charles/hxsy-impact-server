using Impact.Persistence.Contracts;
using Impact.Server.Hosting;
using Impact.Server.Persistence.Archive;
using Impact.Service.Contracts;

namespace Impact.Map.Runtime;

public sealed partial class MapRuntime
{
    private readonly object managementGate = new();
    private readonly Dictionary<Guid, (string Hash, Task<ServiceManagementResult> Work)> management = new();

    public LocalGmState[] CaptureManagementOnline() => actors.Values
        .Where(actor => actor.Active && actor.Ready && !actor.Retiring && actor.BusinessBinding is not null)
        .Select(actor => actor.Scene.Definition.World.TryReadGmPlayer(actor.Lease, out var value) && value is not null
            ? new LocalGmState(actor.Seed.Owner.Key.CharacterId, actor.Seed.CharacterName, true,
                value.CurrentHp, value.MaxHp, value.Level, actor.Admission.Actor.Scene.MapKey,
                value.Position.X, value.Position.Y, Experience: actor.AssetView.Profile.Experience, GodMode: value.GmGodMode) : null)
        .OfType<LocalGmState>().OrderBy(value => value.CharacterId).ToArray();

    public Task<ServiceManagementResult> ManageAsync(ServiceManagementRequest request)
    {
        if (request.Operation == ServiceManagementOperation.Online)
            return Task.FromResult(new ServiceManagementResult(200, ArchiveJson.ToElement(new { characters = CaptureManagementOnline() })));
        if (request.Operation != ServiceManagementOperation.Presentation || request.RequestId == Guid.Empty)
            throw new InvalidDataException("Map only admits its closed online/presentation capabilities.");
        var value = ArchiveDomainJson.Decode<LocalGmPresentation>(request.Arguments);
        LocalGmPresentationValidation.Validate(value);
        var hash = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(ArchiveJson.Canonicalize(request.Arguments)));
        lock (managementGate)
        {
            if (management.TryGetValue(request.RequestId, out var prior))
            {
                if (hash != prior.Hash) throw new InvalidDataException("Original presentation body changed.");
                return prior.Work;
            }
            if (closed != 0 || management.Count >= 1024)
                throw new InvalidDataException("Map management admission is closed or its receipt budget is full.");
            var actor = actors.Values.SingleOrDefault(actor => actor.Active && actor.Ready && !actor.Retiring
                && actor.Seed.Owner.Key.CharacterId == value.CharacterId)
                ?? throw new LocalGmException("目标角色未在线或尚未进入场景。", 404);
            var work = PresentManagementAsync(actor, request.RequestId, value);
            management.Add(request.RequestId, (hash, work)); return work;
        }
    }
    private async Task<ServiceManagementResult> PresentManagementAsync(ActorEntry actor, Guid root, LocalGmPresentation presentation)
    {
        await Task.Yield();
        var result = await ExecuteGameBusinessAsync(actor, 0, [], MapGameBusinessSourceKind.ManagementPresentation,
            managementRoot: root, presentation: presentation).ConfigureAwait(false);
        return new(result?.Accepted == true ? 200 : 409, ArchiveJson.ToElement(new
        {
            status = result?.Accepted == true ? "queued" : "refused",
            characterId = presentation.CharacterId,
            actorId = actor.Admission.Actor.ActorId,
            message = result?.Diagnostic ?? "原在线角色已退出，未执行表现请求。"
        }));
    }
}
