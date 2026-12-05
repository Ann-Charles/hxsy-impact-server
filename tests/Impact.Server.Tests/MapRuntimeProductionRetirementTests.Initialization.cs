using System.Buffers.Binary;
using Impact.Map.Runtime;
using Impact.Server.Domain;
using Impact.Server.Protocol;

internal static partial class MapRuntimeProductionRetirementTests
{
    private static async Task VerifyNativeInitialization(MapRuntime runtime, MapActorAdmission admission,
        SharedSceneInstance world, MemoryOutput output, CancellationToken cancellation)
    {
        var lease = new ScenePlayerLease(admission.Actor.ActorId, admission.Actor.LeaseToken);
        var requests = ZoneInitializationPackets.RequestSequence;
        Require(requests.Count >= 2, "The initialization fixture lacks its canonical request order.");
        Require(world.TryReadPlayerState(lease, out var before, out _),
            "The initialization fixture lacks its actual admitted Map actor.");
        var original = before!;
        var unknown = new PacketWriter(ushort.MaxValue).Build();
        var gameRequest = new PacketWriter(GmChatPackets.RequestMessage).String("gm status").Build();
        Require(!MapGameBusinessMessages.Contains(ushort.MaxValue)
            && MapGameBusinessMessages.Contains(GmChatPackets.RequestMessage),
            "The fixture no longer distinguishes an unknown message from a Game-owned capability.");
        await NotMap(unknown); await NotMap(gameRequest);
        await Refused(new PacketWriter(requests[0]).Build());
        await Refused(new PacketWriter(15433).Build());
        await Refused(Move(original.Position));
        Require(await runtime.HandleNativeInputAsync(admission.Actor, new PacketWriter(43672).Build(), output, cancellation),
            "The actual Map preparation request was not handled.");
        await Refused(new PacketWriter(requests[1]).Build());
        for (var index = 0; index < requests.Count; index++)
        {
            // These frames can arrive between legitimate construction steps.
            // Neither an unknown frame nor Game's capability may advance the
            // Map initialization cursor or abort this native route.
            await NotMap(unknown); await NotMap(gameRequest);
            Require(await runtime.HandleNativeInputAsync(admission.Actor, new PacketWriter(requests[index]).Build(), output, cancellation),
                "Unknown dispatch changed the required native construction request order.");
            if (index == 0) await Refused(new PacketWriter(requests[0]).Build());
        }
        Require(!runtime.CanPipelineNativeInput(admission.Actor),
            "Completing construction fabricated native scene-ready.");
        Require(await runtime.HandleNativeInputAsync(admission.Actor, new PacketWriter(15433).Build(), output, cancellation)
            && runtime.CanPipelineNativeInput(admission.Actor), "The final ordered scene-ready request did not activate gameplay.");
        await NotMap(unknown);
        var framesBeforeMove = output.Frames.Count;
        Require(await runtime.HandleNativeInputAsync(admission.Actor, Move(original.Position), output, cancellation)
            && world.TryReadPlayerState(lease, out var moved, out _) && moved.Position.X == original.Position.X + 1
            && output.Frames.Skip(framesBeforeMove).Any(frame => BinaryPrimitives.ReadUInt16LittleEndian(frame)
                == MovementPackets.PositionAcknowledgementMessage
                && BinaryPrimitives.ReadUInt32LittleEndian(frame.AsSpan(2)) == lease.ActorId),
            "A route that received unknown loading frames failed its actual ready-state native movement.");

        async Task NotMap(byte[] frame)
        {
            var frameCount = output.Frames.Count;
            var ready = runtime.CanPipelineNativeInput(admission.Actor);
            Require(!await runtime.HandleNativeInputAsync(admission.Actor, frame, output, cancellation)
                && output.Frames.Count == frameCount && runtime.CanPipelineNativeInput(admission.Actor) == ready
                && world.TryReadPlayerState(lease, out var current, out _)
                && current.Position == original.Position && current.CurrentHp == original.CurrentHp,
                "Unknown/Game-owned loading input was handled, advanced readiness, or changed the actual Map role.");
        }
        async Task Refused(byte[] frame)
        {
            var frameCount = output.Frames.Count;
            try
            {
                await runtime.HandleNativeInputAsync(admission.Actor, frame, output, cancellation);
                throw new InvalidOperationException("An out-of-order native construction or premature gameplay frame was accepted.");
            }
            catch (InvalidDataException) { }
            Require(output.Frames.Count == frameCount && !runtime.CanPipelineNativeInput(admission.Actor),
                "Rejected construction/premature gameplay published state or advanced readiness.");
        }
        static byte[] Move(ScenePoint point) => new PacketWriter(MovementRequests.MoveMessage)
            .U32(BitConverter.SingleToUInt32Bits(point.X + 1)).U32(BitConverter.SingleToUInt32Bits(point.Y))
            .U32(BitConverter.SingleToUInt32Bits(point.X + 2)).U32(BitConverter.SingleToUInt32Bits(point.Y))
            .U16(0).U16(0).U16(0).U32(0).Build();
    }
}
