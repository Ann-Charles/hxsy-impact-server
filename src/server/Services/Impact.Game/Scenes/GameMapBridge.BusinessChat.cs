using System.Collections.Concurrent;
using Impact.Map.Runtime;
using Impact.Server.Domain;
using Impact.Server.Hosting;
using Impact.Server.Protocol;
using Impact.Service.Contracts;

namespace Impact.Game;

internal sealed partial class GameMapBridge
{
    private sealed record BusinessChatPeer(MapRouteBinding Binding, ChatPeer Peer, ChatDeliveryQueue Queue);
    private readonly ConcurrentDictionary<CharacterOwnerIdentity, Lazy<BusinessChatPeer>> businessChatPeers = new();
    private readonly ConcurrentDictionary<long, BusinessChatPeer> businessChatByCharacter = new();
    private readonly ConcurrentDictionary<long, ChatPresence> businessChatPresence = new();

    private async Task PublishBusinessChatAsync(MapGameBusinessRequest source, PlayerChatRequest chat, CommonCompletionProof proof)
    {
        var presence = await Call<MapBusinessPresenceRequest, MapBusinessPresence[]>(ServiceRpcOperation.MapBusinessPresence, new()).ConfigureAwait(false);
        foreach (var value in presence)
        {
            if (!routes.TryGetValue(value.Binding.Connection, out var route) || !route.Admission.IsCompletedSuccessfully
                || route.Admission.Result.Binding != value.Binding || route.Retirement is not null) continue;
            var owner = value.Binding.Owner;
            businessChatPresence[owner.Key.CharacterId] = new(owner.Key.CharacterId, value.Binding.Connection.ConnectionGeneration,
                value.Name, value.ClassId, new(value.Binding.Actor.Scene.MapKey, value.Binding.Actor.Scene.InstanceId), value.Position, value.NearbyRadius);
            _ = businessChatPeers.GetOrAdd(owner, _ => new(() => CreateBusinessChatPeer(value.Binding),
                LazyThreadSafetyMode.ExecutionAndPublication)).Value;
        }
        if (!businessChatPeers.TryGetValue(source.Binding.Owner, out var sender)) return;
        var error = await server.Chat.SendAsync(source.Binding.Owner.Key.CharacterId, sender.Value.Peer, chat, CancellationToken.None).ConfigureAwait(false);
        if (error is not null)
            await QueueBusinessMessageAsync(source.Binding, [GmChatPackets.Reply("[聊天] " + error)], CancellationToken.None).ConfigureAwait(false);
    }

    private BusinessChatPeer CreateBusinessChatPeer(MapRouteBinding binding)
    {
        ChatPeer? peer = null;
        var queue = new ChatDeliveryQueue(async (delivery, token) =>
        {
            if (peer is null || !await server.Chat.IsCurrentDeliveryAsync(peer, delivery, token).ConfigureAwait(false)
                || delivery.Sender is not { } sender
                || !businessChatByCharacter.TryGetValue(sender.CharacterId, out var original)
                || original.Binding.Connection.ConnectionGeneration != sender.Generation) return false;
            return await QueueBusinessMessageAsync(binding, [delivery.Packet], token, original.Binding, delivery.Channel).ConfigureAwait(false);
        });
        peer = new ChatPeer(_ => Task.FromResult(businessChatPresence.GetValueOrDefault(binding.Owner.Key.CharacterId)),
            (delivery, _) => Task.FromResult(queue.TryEnqueue(delivery)));
        server.Chat.Register(binding.Owner.Key.CharacterId, peer);
        var registered = new BusinessChatPeer(binding, peer, queue);
        businessChatByCharacter[binding.Owner.Key.CharacterId] = registered;
        return registered;
    }
    private async Task<bool> QueueBusinessMessageAsync(MapRouteBinding binding, byte[][] frames, CancellationToken cancellationToken,
        MapRouteBinding? sender = null, byte? channel = null)
    {
        if (!routes.TryGetValue(binding.Connection, out var route) || !route.Admission.IsCompletedSuccessfully
            || route.Admission.Result.Binding != binding || route.Retirement is not null) return false;
        var root = Guid.NewGuid();
        try
        {
            // Best-effort bounded chat is not an asset save dependency and does
            // not hold the sender turn behind another role's socket or queue.
            using var bounded = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            bounded.CancelAfter(TimeSpan.FromSeconds(2));
            return await map.InvokeAsync<MapBusinessPublicationRequest, bool>(ServiceRpcOperation.MapBusinessPublication,
                root, new(root, binding, frames) { Sender = sender, Channel = channel }, bounded.Token).ConfigureAwait(false);
        }
        catch (IOException) { return false; }
        catch (OperationCanceledException) { return false; }
        catch (System.Net.Sockets.SocketException) { return false; }
    }
    private void ForgetBusinessOwner(CharacterOwnerIdentity owner)
    {
        if (businessChatPeers.TryRemove(owner, out var lazy) && lazy.IsValueCreated)
        {
            var peer = lazy.Value;
            server.Chat.Remove(owner.Key.CharacterId, peer.Peer); peer.Queue.Stop();
            businessChatByCharacter.TryRemove(new KeyValuePair<long, BusinessChatPeer>(owner.Key.CharacterId, peer));
        }
        businessChatPresence.TryRemove(owner.Key.CharacterId, out _);
        businessCharacters.TryRemove(owner, out _); businessSessions.TryRemove(owner, out _);
        businessSkills.TryRemove(owner, out _);
        businessBanks.TryRemove(owner, out _);
        moduleWorlds.TryRemove(owner, out _);
        bankLayoutRequiresLogin.TryRemove(owner, out _);
        temporarySkills.TryRemove(owner, out _);
        lock (ingress)
        {
            foreach (var pair in businessWork.Where(pair => pair.Value.Binding.Owner == owner).ToArray())
            {
                if (!pair.Value.Work.IsCompletedSuccessfully)
                    throw new InvalidDataException("Business retirement cannot forget an unresolved original source.");
                if (businessWork.TryRemove(pair.Key, out _)) businessRetainedBytes -= pair.Value.Bytes;
            }
            businessPrefixes.TryRemove(owner, out _); businessLatestSources.TryRemove(owner, out _);
            TrimBusinessReceipts();
        }
        ForgetEidolonOwner(owner);
    }
}
