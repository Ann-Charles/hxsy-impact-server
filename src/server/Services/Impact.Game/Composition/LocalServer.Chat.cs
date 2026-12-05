using System.Collections.Concurrent;
using Impact.Server.Protocol;

namespace Impact.Server.Hosting;

public sealed partial class LocalServer
{
    public PlayerChatService Chat { get; } = new();
    private readonly ConcurrentDictionary<long, (ZoneSession Zone, ChatPeer Peer, ChatDeliveryQueue Queue)> chatPeers = new();

    private void RegisterChat(long characterId, ZoneSession zone, IGameConnection zoneConnection, GameWorldConnectionState world)
    {
        bool Active() => !world.Closed && world.SelectedCharacter == characterId && !zoneConnection.IsClosed
            && !world.Connection.IsClosed && activeZones.TryGetValue(characterId, out var active)
            && ReferenceEquals(active.Session, zone);
        ChatPeer? peer = null;
        var queue = new ChatDeliveryQueue(async (delivery, token) =>
        {
            if (peer is null || !Active() || !await Chat.IsCurrentDeliveryAsync(peer, delivery, token)) return false;
            return await zone.DeliverChatAsync(delivery, delivery.Zone ? zoneConnection : world.Connection, token, Active);
        });
        peer = new ChatPeer(token =>
        {
            token.ThrowIfCancellationRequested();
            return Active() ? zone.ObserveChatAsync(token) : Task.FromResult<ChatPresence?>(null);
        }, (delivery, token) =>
        {
            token.ThrowIfCancellationRequested();
            return Task.FromResult(Active() && queue.TryEnqueue(delivery));
        });
        if (chatPeers.TryGetValue(characterId, out var previous)) previous.Queue.Stop();
        chatPeers[characterId] = (zone, peer, queue);
        Chat.Register(characterId, peer);
    }

    private void RemoveChat(long characterId, ZoneSession? zone)
    {
        if (!chatPeers.TryGetValue(characterId, out var entry) || !ReferenceEquals(entry.Zone, zone)) return;
        if (((ICollection<KeyValuePair<long, (ZoneSession Zone, ChatPeer Peer, ChatDeliveryQueue Queue)>>)chatPeers).Remove(new(characterId, entry)))
        {
            Chat.Remove(characterId, entry.Peer);
            entry.Queue.Stop();
        }
    }

    private async Task HandlePlayerChatAsync(long characterId, ZoneSession zone, PacketReader reader,
        ushort message, IGameConnection connection, CancellationToken token)
    {
        string? error;
        try
        {
            var request = PlayerChatPackets.Parse(message, reader);
            error = chatPeers.TryGetValue(characterId, out var entry) && ReferenceEquals(entry.Zone, zone)
                ? await Chat.SendAsync(characterId, entry.Peer, request, token) : "聊天会话已失效。";
        }
        catch (InvalidDataException exception) { error = exception.Message; }
        if (error is not null) await connection.SendAsync(ChannelTextPackets.Literal(error, 10), token);
    }
}
