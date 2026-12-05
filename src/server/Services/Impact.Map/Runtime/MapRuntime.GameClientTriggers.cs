using System.Runtime.CompilerServices;
using Impact.Server.Domain;
using Impact.Server.Protocol;
using Impact.Service.Contracts;

namespace Impact.Map.Runtime;

public sealed partial class MapRuntime
{
    private readonly ConditionalWeakTable<ActorEntry, SceneNativeClientTriggerSlot> clientTriggerSlots = new();
    private readonly object clientTriggerTokensGate = new();
    // Retain across map transfers on the same Zone connection. Reusing token1
    // on every new actor would accept a delayed old-scene native completion.
    private readonly Dictionary<GatewayConnectionIdentity, int> clientTriggerTokens = new();

    private ushort AllocateClientTriggerToken(GatewayConnectionIdentity connection)
    {
        lock (clientTriggerTokensGate)
        {
            if (!clientTriggerTokens.ContainsKey(connection) && clientTriggerTokens.Count >= 8192)
                throw new InvalidDataException("Native client-trigger connection token capacity exhausted.");
            var token = clientTriggerTokens.GetValueOrDefault(connection) + 1;
            if (token > ushort.MaxValue)
                throw new InvalidDataException("Native client-trigger token space exhausted on this Zone connection; tokens cannot be reused.");
            clientTriggerTokens[connection] = token; return checked((ushort)token);
        }
    }

    private (byte[][] Frames, MapSceneClientTriggerSource? Source) PrepareClientTriggerAction(ActorEntry actor, SceneMapActionReservation reservation,
        MapSceneEventStep step, SceneEventAction? action)
    {
        var slot = clientTriggerSlots.GetValue(actor, _ => new());
        var binding = actor.BusinessBinding ?? throw new InvalidDataException("Native client-trigger has no original route binding.");
        if (action is ScenePlayCutScene { Type: not (2 or 4) } movie
            && movie.FileName.Contains("New", StringComparison.Ordinal))
        {
            slot.ReserveMovie(reservation.OperationId, binding, step.Origin, movie);
            reservation.RetainUntilSettlement(completed => slot.SettleMovie(reservation.OperationId, completed));
        }
        if (action is not SceneClientTriggerRegistration registration) return ([], null);
        var source = slot.ReserveRegistration(reservation.OperationId, binding, step, registration,
            () => AllocateClientTriggerToken(binding.Connection));
        reservation.RetainUntilSettlement(completed => slot.SettleRegistration(reservation.OperationId, completed));
        return ([SceneClientTriggerPackets.Register(source.Token)], source);
    }

    private void RestoreClientTriggerSlot(ActorEntry actor, MapRouteBinding binding)
    {
        if (actor.Seed.PendingClientTrigger is not { } pending) return;
        if (pending.Origin.MapId != actor.Seed.MapClientId)
            throw new InvalidDataException("Restored client-trigger belongs to another scene.");
        lock (clientTriggerTokensGate)
        {
            if (!clientTriggerTokens.ContainsKey(binding.Connection) && clientTriggerTokens.Count >= 8192)
                throw new InvalidDataException("Native client-trigger restoration token capacity exhausted.");
            clientTriggerTokens[binding.Connection] = Math.Max(clientTriggerTokens.GetValueOrDefault(binding.Connection), pending.Token);
        }
        clientTriggerSlots.GetValue(actor, _ => new()).Restore(binding, pending);
    }

    private MapSceneEventProduction CaptureClientTriggerCompletion(ActorEntry actor,
        SceneMapActionReservation reservation, byte[] plaintext)
    {
        var token = SceneClientTriggerPackets.ReadCompletion(plaintext);
        var binding = actor.BusinessBinding ?? throw new InvalidDataException("Native client-trigger has no original route.");
        var slot = clientTriggerSlots.GetValue(actor, _ => new());
        var source = slot.ReserveCompletion(reservation.OperationId, binding, token);
        if (source is null)
        {
            log($"Map native client-trigger ignored without an exact committed registration: actor={actor.Admission.Actor},token={token}");
            throw new MapSceneEventSourceUnavailableException("Native completion is unknown, consumed or retired; no scene graph produced.");
        }
        reservation.RetainUntilSettlement(completed => slot.SettleCompletion(reservation.OperationId, completed));
        var state = sceneEventRuns.GetValue(actor, _ => new());
        MapSceneEventProduction production;
        lock (state.Gate)
            production = new(reservation.OperationId, [new(source.RegistrationId, checked(++state.GatewaySequence),
                actor.Seed.MapClientId, source.CallbackEvent, actor.Lease, actor.Lease.Token) { ClientTrigger = source }]);
        sceneEventProductions.Add(reservation, production);
        return production;
    }

    private void RetireClientTriggerSlot(ActorEntry actor)
    {
        if (clientTriggerSlots.TryGetValue(actor, out var slot)) slot.Retire();
    }
}
