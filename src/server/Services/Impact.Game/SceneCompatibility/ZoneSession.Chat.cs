using Impact.Server.Protocol;

namespace Impact.Server.Hosting;

public sealed partial class ZoneSession
{
    public Task<ChatPresence?> ObserveChatAsync(CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        return Task.FromResult(ChatPresence());
    }

    private ChatPresence? ChatPresence()
    {
        if (disposed || closing || !migrationSent || !sharedScene.TryReadChatPosition(sceneLease, out var position)) return null;
        var identity = Volatile.Read(ref character);
        return new(identity.Id, sceneLease.Token, identity.Name, identity.ClassId, sharedScene.Key,
            position, sceneDefinition.RuntimePolicy.SpawnRadius);
    }

    // Called by the peer's bounded worker. Only IGameConnection's single writer
    // serializes writes; no role, scene or World transaction gate is held for I/O.
    public Task<bool> DeliverChatAsync(ChatDelivery delivery, IGameConnection connection, CancellationToken token,
        Func<bool>? activeConnection = null)
    {
        bool Eligible()
        {
            var current = ChatPresence();
            return (activeConnection?.Invoke() ?? true) && current is not null
                && current.Generation == delivery.Recipient.Generation
                && current.CharacterId == delivery.Recipient.CharacterId && current.Scene == delivery.Recipient.Scene
                && (delivery.Channel != 0 || current.Position == delivery.Recipient.Position)
                && (delivery.Channel != 8 || current.ClassId == delivery.Recipient.ClassId);
        }
        return Eligible() ? connection.TrySendAsync(delivery.Packet, Eligible, token) : Task.FromResult(false);
    }
}
