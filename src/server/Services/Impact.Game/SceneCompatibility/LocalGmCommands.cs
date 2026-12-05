using Impact.Server.Protocol;
using Impact.Server.Persistence;
using Impact.Server.Domain;

namespace Impact.Server.Hosting;

public sealed record LocalGmTarget(ZoneSession Session, IGameConnection Connection);

// Targets are captured from the server's authenticated Zone registry, not supplied sessions or SQL IDs.
public sealed class LocalGmCommands(Func<IReadOnlyList<LocalGmTarget>> targets, GmItemGrantStore? grants = null,
    Func<long, LocalGmTarget?>? findTarget = null)
{
    private LocalGmTarget? FindTarget(long characterId)
    {
        var target = findTarget is null
            ? targets().SingleOrDefault(item => item.Session.CharacterId == characterId)
            : findTarget(characterId);
        return target?.Session.CharacterId == characterId ? target : null;
    }

    public async Task<LocalGmPresentationResult> PresentAsync(LocalGmPresentation request, CancellationToken token)
    {
        LocalGmPresentationValidation.Validate(request);
        var target = FindTarget(request.CharacterId)
            ?? throw new LocalGmException("目标角色未在线，请先登录并进入场景。", 404);
        return await target.Session.ExecuteGmPresentationAsync(request, target.Connection, token);
    }

    public IReadOnlyList<GmItemGrantResult> GrantHistory() => grants?.History()
        ?? throw new LocalGmException("GM item delivery is not configured.", 503);

    public async Task<GmItemGrantResult> GrantAsync(GmItemGrantRequest request, CancellationToken token)
    {
        GmItemGrantStore.Validate(request);
        var store = grants ?? throw new LocalGmException("GM item delivery is not configured.", 503);
        // Durable receipt lookup remains available after disconnect or a response timeout.
        if (store.FindReplay(request) is { } replay) return replay;
        var target = FindTarget(request.CharacterId)
            ?? throw new LocalGmException("目标角色未在线，请先登录并进入场景。", 404);
        return await target.Session.GrantGmItemsAsync(store, request, target.Connection, token);
    }

    public static void Validate(LocalGmCommand request) => LocalGmCommandParser.Validate(request);

    public Task<IReadOnlyList<LocalGmState>> OnlineAsync(CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var states = new List<LocalGmState>();
        foreach (var target in targets())
        {
            token.ThrowIfCancellationRequested();
            if (target.Session.TryReadGmState(out var state)) states.Add(state!);
        }
        return Task.FromResult<IReadOnlyList<LocalGmState>>(states.OrderBy(state => state.CharacterId).ToArray());
    }

    public async Task<LocalGmResult> ExecuteAsync(LocalGmCommand request, CancellationToken token)
    {
        Validate(request);
        token.ThrowIfCancellationRequested();
        // Explicit targeting never observes another session. Keep this exact
        // registry capability through execution; a replacement login must not
        // silently receive a command selected against the previous session.
        LocalGmTarget target;
        if (request.CharacterId is { } id)
            target = FindTarget(id) ?? throw new LocalGmException("No matching online character. Enter the scene first.", 404);
        else
        {
            var matches = targets().Where(item => item.Session.TryReadGmState(out var state) && state!.Ready).ToArray();
            if (matches.Length == 0) throw new LocalGmException("No matching online character. Enter the scene first.", 404);
            if (matches.Length != 1) throw new LocalGmException("Several characters are online; pass characterId explicitly.");
            target = matches[0];
        }
        // Mutation admission still rechecks closing state and the owned scene
        // lease under this session's normal operation order.
        return await target.Session.ExecuteGmAsync(request with { CharacterId = target.Session.CharacterId }, target.Connection, token);
    }
}
