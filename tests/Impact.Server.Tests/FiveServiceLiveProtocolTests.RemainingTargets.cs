using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Diagnostics;
using Impact.Server.Domain;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Protocol;

internal static partial class FiveServiceLiveProtocolTests
{
    private sealed record RemainingTargetObservation(uint Actor, ushort? Biology, ScenePoint? Position,
        long? Hp, long? MaximumHp);
    private sealed record RemainingTargetGeometry(DateTimeOffset Utc, long At, uint Owner,
        ScenePoint LastNativeOwnerPosition, IReadOnlyList<RemainingTargetObservation> Targets)
    {
        public string Boundary => "Exact original GM-returned actor IDs and the current native observer's positions/HP. "
            + "No placement or target state is fabricated. The common GM count spawn may place every target at the same point; "
            + "actor count alone does not prove separated centers, directions, pull displacement or distinct geometric contacts.";
    }

    private sealed record RemainingTargetLayoutStep(int Index, long StartedAt, long FinishedAt,
        ScenePoint RequestedOwnerPosition, ScenePoint ActualOwnerPosition, RemainingTargetObservation Target);
    private sealed record RemainingTargetSeparation(uint First, uint Second, double Distance);
    private sealed record RemainingTargetLayoutEvidence(string Status, DateTimeOffset Utc, long At,
        uint Owner, uint Map, float RequestedSpacing, int RequestedCount, ShieldProbeFrame? Admission,
        IReadOnlyList<ScenePoint> PlannedPositions, IReadOnlyList<RemainingTargetLayoutStep> Steps,
        uint[] CleanupRegisteredActors, RemainingTargetGeometry? Geometry,
        IReadOnlyList<RemainingTargetSeparation> Separations, IReadOnlyList<ShieldProbeFrame> NativeFrames,
        int DroppedFrames, string? BlockedReason)
    {
        public string Boundary => "Test-only real Move/own S65238 arrival followed by one common GM spawn per reached point. "
            + "S4038 identifies this native admission; it is not an XY packet. Birth/position frames supply coordinates. "
            + "Spacing is the requested adjacent polygon separation; actual pair distances are recorded independently. "
            + "Prepared layout does not prove skill acceptance, impact, pull or subsequent position stability. "
            + "All common GM-returned actors remain registered with the original cleanup, including a blocked partial layout.";
    }

    private sealed partial class Role
    {
        private ShieldProbeFrame? remainingTargetAdmission;
        internal void ResetRemainingTargetAdmission() => Volatile.Write(ref remainingTargetAdmission, null);
        internal void ObserveRemainingTargetAdmission(byte[] packet)
        {
            if (Id(packet) == ZoneCharacterPackets.StateMessage && packet.Length >= 6
                && BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(2)) == Character.Id)
                Interlocked.CompareExchange(ref remainingTargetAdmission,
                    new(Stopwatch.GetTimestamp(), Id(packet), Convert.ToHexString(packet)), null);
        }

        internal async Task<uint[]> PrepareRemainingTargetLayout(ClientResourceCatalog resources, int count,
            float spacing, Func<RemainingTargetLayoutEvidence, Task> save)
        {
            Require(count is >= 2 and <= 5 && float.IsFinite(spacing) && spacing is >= 2 and <= 4,
                "Separated remaining targets require2..5 actors and finite adjacent spacing2..4.");
            var steps = new List<RemainingTargetLayoutStep>();
            var targets = new List<uint>();
            ScenePoint[] planned = [];
            var nativeFrames = new ConcurrentQueue<ShieldProbeFrame>();
            var frameCount = 0; var droppedFrames = 0;
            using var capture = PartyWire.Observe(packet =>
            {
                var id = Id(packet);
                if (id is SceneEntityPackets.SpawnMessage or SceneEntityPackets.RemoveMessage or SceneEntityPackets.MoveMessage
                    || id == MovementPackets.PositionAcknowledgementMessage && packet.Length == 14
                    && BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(2)) == Character.Id)
                {
                    if (Interlocked.Increment(ref frameCount) <= 4096)
                        nativeFrames.Enqueue(new(Stopwatch.GetTimestamp(), id, Convert.ToHexString(packet)));
                    else Interlocked.Increment(ref droppedFrames);
                }
                return false;
            }, 1);
            RemainingTargetLayoutEvidence Snapshot(string status, string? blocked = null)
            {
                var geometry = targets.Count == 0 ? null : CaptureRemainingTargetGeometry(targets.ToArray());
                var separations = new List<RemainingTargetSeparation>();
                if (geometry is not null)
                    for (var first = 0; first < geometry.Targets.Count; first++)
                        for (var second = first + 1; second < geometry.Targets.Count; second++)
                            if (geometry.Targets[first].Position is { } a && geometry.Targets[second].Position is { } b)
                                separations.Add(new(geometry.Targets[first].Actor, geometry.Targets[second].Actor, Distance(a, b)));
                return new(status, DateTimeOffset.UtcNow, Stopwatch.GetTimestamp(), checked((uint)Character.Id), map,
                    spacing, count, Volatile.Read(ref remainingTargetAdmission), planned, steps.ToArray(),
                    whipDummies.ToArray(), geometry, separations.ToArray(), nativeFrames.ToArray(),
                    Volatile.Read(ref droppedFrames), blocked);
            }
            try
            {
                Require(Volatile.Read(ref remainingTargetAdmission) is not null,
                    "Separated targets require this admission's exact original own S4038 before moving or spawning.");
                var collision = new ClientSceneCatalog(resources.DatabasePath, resources.GameSha256, resources.PackageIndexSha256)
                    .GetMap(map)?.Collision ?? throw new InvalidDataException("Current actual map collision is unavailable for separated targets.");
                var actualHome = new ScenePoint(x, y);
                var home = Quantize(actualHome);
                var radius = spacing / (2 * Math.Sin(Math.PI / count));
                for (var rotation = 0; rotation < 8 && planned.Length == 0; rotation++)
                {
                    var angle = rotation * Math.PI / 4;
                    var candidate = Enumerable.Range(0, count).Select(index =>
                    {
                        var phase = 2 * Math.PI * index / count;
                        var dx = radius * (Math.Cos(phase) - 1); var dy = radius * Math.Sin(phase);
                        return Quantize(new(home.X + (float)(dx * Math.Cos(angle) - dy * Math.Sin(angle)),
                            home.Y + (float)(dx * Math.Sin(angle) + dy * Math.Cos(angle))));
                    }).ToArray();
                    var from = actualHome;
                    var qualified = candidate.Distinct().Count() == count;
                    foreach (var point in candidate)
                    {
                        qualified &= !collision.IsBlocked(point) && collision.ClipMove(from, point).Position == point
                            && collision.ClipMove(point, home).Position == home;
                        from = point;
                    }
                    // Quantization cannot quietly turn the requested separation into a coincident birth.
                    qualified &= candidate.SelectMany((point, index) => candidate.Skip(index + 1)
                        .Select(other => Distance(point, other))).All(distance => distance >= Math.Max(2, spacing - .125));
                    qualified &= candidate.Select((point, index) => Distance(point, candidate[(index + 1) % count]))
                        .All(distance => distance <= 4);
                    if (qualified) planned = candidate;
                }
                Require(planned.Length == count, "No complete current collision-qualified separated target layout is reachable.");
                await save(Snapshot("planned"));
                using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(180));
                foreach (var point in planned)
                {
                    var started = Stopwatch.GetTimestamp();
                    await MoveCombatPoint(point, "remaining-target-layout/point-" + (steps.Count + 1), 0,
                        requireArrival: true, cancellation: deadline.Token);
                    var reached = new ScenePoint(x, y);
                    Require(Distance(reached, point) < .015 && nativeFrames.Any(frame => frame.At >= started
                        && frame.Opcode == MovementPackets.PositionAcknowledgementMessage),
                        "Separated target point has no actual own movement arrival acknowledgement.");
                    var actor = (await SpawnWhipDummies(1)).Single();
                    Require(!targets.Contains(actor), "Separated GM birth reused an existing runtime actor.");
                    targets.Add(actor);
                    await AwaitPartyVisibility([this], [actor]);
                    var observed = CaptureRemainingTargetGeometry([actor], requireLivingPositions: true).Targets.Single();
                    Require(observed.Position is { } birth && Distance(birth, reached) < .015
                        && nativeFrames.Any(frame => frame.At >= started && frame.Opcode == SceneEntityPackets.SpawnMessage
                            && BinaryPrimitives.ReadUInt32LittleEndian(Convert.FromHexString(frame.Hex).AsSpan(2)) == actor),
                        "Separated GM birth did not publish the actual reached position and original runtime actor.");
                    steps.Add(new(steps.Count + 1, started, Stopwatch.GetTimestamp(), point, reached, observed));
                    await save(Snapshot("positioned-partial"));
                }
                var final = Snapshot("prepared");
                Require(final.DroppedFrames == 0 && final.Geometry!.Targets.All(target => target.Hp is > 0 && target.Position is not null)
                    && final.Separations.Count == count * (count - 1) / 2
                    && final.Separations.All(pair => pair.Distance >= Math.Max(2, spacing - .125))
                    && final.Geometry.Targets.Select((target, index) => Distance(target.Position!.Value,
                        final.Geometry.Targets[(index + 1) % count].Position!.Value)).All(distance => distance <= 4),
                    "Actual separated targets lost native evidence, life or required pair separation before input.");
                await save(final);
                // Ordinary targeted inputs still use the original PreparePartyPosition for the actual primary actor.
                return targets.ToArray();
            }
            catch (Exception error) when (error is not OutOfMemoryException)
            {
                await save(Snapshot("blocked", error.GetType().Name + ": " + error.Message));
                throw;
            }
            static ScenePoint Quantize(ScenePoint point) => new(MathF.Round(point.X * 16) / 16, MathF.Round(point.Y * 16) / 16);
            static double Distance(ScenePoint first, ScenePoint second)
                => Math.Sqrt(Math.Pow(first.X - second.X, 2) + Math.Pow(first.Y - second.Y, 2));
        }

        internal RemainingTargetGeometry CaptureRemainingTargetGeometry(uint[] targets, bool requireLivingPositions = false)
        {
            Require(targets.Length is >= 1 and <= 5 && targets.Distinct().Count() == targets.Length,
                "Remaining target observation requires1..5 distinct original native actors.");
            var observed = targets.Select(actor => new RemainingTargetObservation(actor,
                partyActorBiology.TryGetValue(actor, out var biology) ? biology : null,
                partyTargetPositions.TryGetValue(actor, out var position) ? position : null,
                partyTargetHp.TryGetValue(actor, out var hp) ? hp : null,
                partyTargetMaxHp.TryGetValue(actor, out var maximum) ? maximum : null)).ToArray();
            Require(!requireLivingPositions || observed.All(target => target.Hp is > 0
                && target.Position is { } position && float.IsFinite(position.X) && float.IsFinite(position.Y)),
                "Every original remaining target needs its actual living native position before setup is recorded.");
            return new(DateTimeOffset.UtcNow, Stopwatch.GetTimestamp(), checked((uint)Character.Id), new(x, y),
                Array.AsReadOnly(observed));
        }
    }
}
