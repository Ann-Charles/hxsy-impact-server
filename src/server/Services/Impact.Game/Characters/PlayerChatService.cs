using System.Collections.Concurrent;
using Impact.Server.Domain;
using Impact.Server.Protocol;

namespace Impact.Server.Hosting;

public sealed record ChatPresence(long CharacterId, Guid Generation, string Name, int ClassId,
    SceneInstanceKey Scene, ScenePoint Position, float NearbyRadius);

// Trusted server-side social authority. No member IDs are read from chat packets.
public sealed record ChatMembership(long? Team = null, long? Guild = null, long? Battlefield = null,
    int? Camp = null, bool Muted = false, IReadOnlySet<long>? Blocked = null);

public sealed record ChatDelivery(ChatPresence Recipient, byte Channel, byte[] Packet, bool Zone,
    ChatPresence? Sender = null, ChatPeer? SenderPeer = null);
public sealed class ChatPeer(Func<CancellationToken, Task<ChatPresence?>> observe,
    Func<ChatDelivery, CancellationToken, Task<bool>> deliver)
{
    public Func<CancellationToken, Task<ChatPresence?>> Observe { get; } = observe;
    public Func<ChatDelivery, CancellationToken, Task<bool>> Deliver { get; } = deliver;
}

// Single-realm local router. No offline replay and no implicit cross-realm broadcast.
public sealed class PlayerChatService(TimeProvider? clock = null, TimeSpan? minimumInterval = null)
{
    private readonly ConcurrentDictionary<long, ChatPeer> peers = new();
    private readonly ConcurrentDictionary<long, ChatMembership> memberships = new();
    public PlayerTeamMemberships Teams { get; } = new();
    private readonly ConcurrentDictionary<(ChatPeer, Guid), DateTimeOffset> lastSent = new();
    private readonly TimeProvider time = clock ?? TimeProvider.System;
    private readonly TimeSpan interval = minimumInterval ?? TimeSpan.FromSeconds(1);

    public void Register(long characterId, ChatPeer peer) => peers[characterId] = peer;
    public void Remove(long characterId, ChatPeer peer)
    {
        ((ICollection<KeyValuePair<long, ChatPeer>>)peers).Remove(new(characterId, peer));
        foreach (var key in lastSent.Keys.Where(key => ReferenceEquals(key.Item1, peer))) lastSent.TryRemove(key, out _);
    }
    public void SetMembership(long characterId, ChatMembership membership)
    {
        Teams.Set(characterId, membership.Team);
        memberships[characterId] = membership with { Blocked = membership.Blocked?.ToHashSet() };
    }
    private ChatMembership Membership(long id) => (memberships.GetValueOrDefault(id) ?? new())
        with { Team = Teams.GetTeam(id) };

    public async Task<string?> SendAsync(long characterId, ChatPeer senderPeer, PlayerChatRequest request, CancellationToken token)
    {
        if (!Current(characterId, senderPeer)) return "聊天会话已失效。";
        var sender = await senderPeer.Observe(token);
        if (sender is null) return "角色尚未进入场景或正在退出。";
        var channel = request.Channel == 17 ? (byte)5 : request.Channel;
        if (channel is not (0 or 1 or 2 or 3 or 4 or 5 or 6 or 7 or 8 or 11)) return "该频道不允许玩家发言。";
        if (Membership(characterId).Muted) return "当前角色已被禁言。";
        if (channel == 1 ? string.IsNullOrWhiteSpace(request.Target) : request.Target.Length != 0)
            return "密语需要目标名字，公共频道不能指定目标。";
        if (!Qualified(channel, Membership(characterId))) return "未加入该频道所需的队伍、公会或战场。";
        var key = (senderPeer, sender.Generation);
        var now = time.GetUtcNow();
        // Requests from the native Zone receive loop are sequential; TryUpdate also protects API callers.
        while (true)
        {
            if (lastSent.TryGetValue(key, out var previous))
            {
                if (now - previous < interval) return "发送过于频繁，请稍后再试。";
                if (lastSent.TryUpdate(key, now, previous)) break;
            }
            else if (lastSent.TryAdd(key, now)) break;
        }
        // Presence belongs to independent authenticated role/Map routes. A slow
        // observation must not postpone another recipient's observation work.
        async Task<(ChatPeer Peer, ChatPresence? State)> Observe(KeyValuePair<long, ChatPeer> pair)
        {
            var state = await pair.Value.Observe(token);
            return (pair.Value, Current(pair.Key, pair.Value) ? state : null);
        }
        var peerSnapshot = peers.ToArray();
        if (channel == 1)
        {
            var observed = await Task.WhenAll(peerSnapshot.Select(Observe));
            var candidates = observed.Where(value => value.State is not null)
                .Select(value => (value.Peer, State: value.State!)).ToArray();
            var matches = candidates.Where(value => string.Equals(value.State.Name, request.Target, StringComparison.Ordinal)).ToArray();
            if (matches.Length != 1) return matches.Length == 0 ? "密语目标不存在或不在线。" : "密语目标名字不唯一。";
            var target = matches[0];
            if (Blocked(sender.CharacterId, target.State.CharacterId)) return "无法向该角色发送密语。";
            var packet = PlayerChatPackets.Whisper(sender.Name, target.State.Name, request.Text);
            if (!await Deliver(target.Peer, target.State, sender, senderPeer, channel, packet, false, token))
                return "密语目标会话已变化或发送失败。";
            if (target.State.CharacterId != characterId)
                await Deliver(senderPeer, sender, sender, senderPeer, channel, packet, false, token);
            return null;
        }
        var zone = channel is 0 or 4 or 6;
        var publicPacket = PlayerChatPackets.Public(channel, sender.Name, request.Text, zone);
        async Task Publish(KeyValuePair<long, ChatPeer> pair)
        {
            var target = await Observe(pair);
            if (target.State is { } state && InScope(channel, sender, state))
                await Deliver(target.Peer, state, sender, senderPeer, channel, publicPacket, zone, token);
        }
        // Qualification and enqueue run independently, with no all-recipient
        // observation barrier before a healthy recipient can receive its frame.
        await Task.WhenAll(peerSnapshot.Select(Publish));
        return null;
    }

    private bool Current(long id, ChatPeer peer) => peers.TryGetValue(id, out var current) && ReferenceEquals(current, peer);
    private bool Blocked(long sender, long target) => Membership(target).Blocked?.Contains(sender) == true;
    private static bool Qualified(byte channel, ChatMembership member) => channel switch
    {
        2 => member.Team is > 0, 3 => member.Guild is > 0,
        6 => member.Battlefield is > 0 && member.Camp is not null, _ => true
    };
    private bool InScope(byte channel, ChatPresence sender, ChatPresence target)
    {
        var source = Membership(sender.CharacterId); var recipient = Membership(target.CharacterId);
        if (!Qualified(channel, source) || source.Muted || Blocked(sender.CharacterId, target.CharacterId)) return false;
        return channel switch
        {
            0 => sender.Scene == target.Scene && (sender.CharacterId == target.CharacterId
                || Math.Pow(sender.Position.X - target.Position.X, 2) + Math.Pow(sender.Position.Y - target.Position.Y, 2)
                    <= Math.Pow(target.NearbyRadius, 2)),
            2 => Teams.SameTeam(sender.CharacterId, target.CharacterId),
            3 => source.Guild == recipient.Guild,
            4 => sender.Scene == target.Scene,
            6 => sender.Scene == target.Scene && source.Battlefield == recipient.Battlefield && source.Camp == recipient.Camp,
            8 => sender.ClassId == target.ClassId,
            _ => true
        };
    }
    private async Task<bool> Deliver(ChatPeer peer, ChatPresence expected, ChatPresence sender, ChatPeer senderPeer,
        byte channel, byte[] packet, bool zone, CancellationToken token)
    {
        var delivery = new ChatDelivery(expected, channel, packet, zone, sender, senderPeer);
        if (!await IsCurrentDeliveryAsync(peer, delivery, token)) return false;
        try { return await peer.Deliver(delivery, token); }
        catch (IOException) { return false; }
        catch (System.Net.Sockets.SocketException) { return false; }
    }

    // The queue worker repeats admission after any wait behind prior frames.
    // Successful enqueue means accepted for best-effort delivery, not a socket ACK.
    internal async Task<bool> IsCurrentDeliveryAsync(ChatPeer peer, ChatDelivery delivery, CancellationToken token)
    {
        if (delivery.Sender is not { } sender || delivery.SenderPeer is not { } senderPeer) return false;
        var expected = delivery.Recipient;
        if (!Current(sender.CharacterId, senderPeer) || !Current(expected.CharacterId, peer)) return false;
        var source = await senderPeer.Observe(token); var target = await peer.Observe(token);
        return source is not null && target is not null && source.Generation == sender.Generation
            && target.Generation == expected.Generation && source.Scene == sender.Scene && target.Scene == expected.Scene
            && InScope(delivery.Channel, source, target);
    }
}
