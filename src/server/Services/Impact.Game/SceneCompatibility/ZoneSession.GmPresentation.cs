using Impact.Server.Persistence;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Protocol;

namespace Impact.Server.Hosting;

public sealed partial class ZoneSession
{
    private readonly ClientModelActionCatalog? gmModelActions;

    // Called by the native chat dispatcher while it owns operationGate.
    private async Task<bool> HandleGmPresentationAsync(string[] words, IGameConnection connection, CancellationToken token)
    {
        var command = words[1].ToLowerInvariant();
        if (command is not ("effect" or "sound" or "soundstop" or "action" or "actions")) return false;
        if (command == "actions")
        {
            EnsureGmPresentationReady(character.Id);
            await connection.SendBatchAsync(GameGmPresentationBusiness.PrepareChat(words, character, sceneLease.ActorId, gmModelActions), token);
            return true;
        }
        var request = GameGmPresentationBusiness.Parse(words, character.Id);
        var result = await ExecuteGmPresentationCoreAsync(request, connection, token);
        await connection.SendAsync(GmChatPackets.Reply("[GM] " + result.Message), token);
        return true;
    }

    public Task<LocalGmPresentationResult> ExecuteGmPresentationAsync(LocalGmPresentation request,
        IGameConnection connection, CancellationToken token)
        => RunRoleOperationAsync("gm-presentation", () => ExecuteGmPresentationScheduledAsync(request, connection, token), token,
            requestValue: request);

    private async Task<LocalGmPresentationResult> ExecuteGmPresentationScheduledAsync(LocalGmPresentation request,
        IGameConnection connection, CancellationToken token)
    {
        LocalGmPresentationValidation.Validate(request);
        await operationGate.WaitAsync(token);
        try { return await ExecuteGmPresentationCoreAsync(request, connection, token); }
        finally { operationGate.Release(); }
    }

    private void EnsureGmPresentationReady(long characterId)
    {
        if (disposed || closing || characterId != character.Id || !migrationSent
            || !sharedScene.TrySnapshot(sceneLease, out _)
            || !sharedScene.TryGetPlayerMenuExitState(sceneLease, out var state) || !state.IsAlive || state.InCombat)
            throw new LocalGmException("角色必须完成入场、存活并脱离战斗后才能测试表现。");
    }

    private async Task<LocalGmPresentationResult> ExecuteGmPresentationCoreAsync(LocalGmPresentation request,
        IGameConnection connection, CancellationToken token)
    {
        EnsureGmPresentationReady(request.CharacterId);
        var prepared = GameGmPresentationBusiness.Prepare(request, character, sceneLease.ActorId, gmModelActions);
        await connection.SendBatchAsync(prepared.Frames, token);
        Log($"GM presentation queued: actor={sceneLease.ActorId}, command={request.Kind}, effect={request.EffectId}, action={request.ActionId}, sound={request.SoundStem}");
        return prepared.Result;
    }

    private string? GmPlayerModelPath() => GmPlayerModelPath(character);

    private static string? GmPlayerModelPath(Character character) => GameGmPresentationBusiness.ModelPath(character);

}
