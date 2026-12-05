using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Diagnostics;
using Impact.Server.Domain;
using Impact.Server.Protocol;

internal static partial class FiveServiceLiveProtocolTests
{
    private sealed partial class BossTacticalFormation
    {
        private sealed record PreparedCircle(BossNativeFrame Preparation, ushort Skill, ScenePoint Aim,
            float Radius, double PreparationMilliseconds, double EndMilliseconds, long Deadline,
            BossAreaCast[] PriorActualTwoVictimCasts);

        private readonly SemaphoreSlim movementGate = new(1, 1);
        private readonly CancellationTokenSource avoidanceStop = new();
        private readonly Dictionary<long, BossAreaCast[]> preparedCircleProofs = new();
        private Task? avoidanceTask;
        private readonly ConcurrentDictionary<long, Role> ordinaryContributionOwners = new();

        // A prepared-area move must not invalidate the actual close-range
        // admission between the ordinary ready check and its first cut.
        // Find this source's actual close and safe point, rather than waiting
        // for every repeating warning to disappear. The game still decides
        // admission and all actual results independently.
        internal async Task SendOrdinaryInput(Role role, string phase, Func<Task> send, Func<int, Task> pauseHealing)
        {
            while (true)
            {
                ThrowIfAvoidanceFaulted();
                Require(roles.All(r => r.BossOwnHp > 0) && roles[0].PartyTargetAlive(boss),
                    "An actual actor died before the original ordinary contribution input.");
                var remaining = (int)Math.Floor(combatSeconds * 1000d - Stopwatch.GetElapsedTime(combatStarted).TotalMilliseconds);
                Require(remaining > 0, "The original encounter budget expired before ordinary contribution admission.");
                await movementGate.WaitAsync();
                try
                {
                    remaining = (int)Math.Floor(combatSeconds * 1000d - Stopwatch.GetElapsedTime(combatStarted).TotalMilliseconds);
                    Require(remaining > 0, "The original encounter budget ended while actual movement was being coordinated.");
                    Require(ordinaryGeometry is not null && ordinaryGeometry.TryGetValue(role.Character.Id, out _)
                        && profile.BodyRadius is { } targetBody && float.IsFinite(targetBody) && targetBody >= 0,
                        "Actual ordinary approach lacks captured current equipment range or qualified Boss body radius.");
                    var geometry = ordinaryGeometry![role.Character.Id];
                    var range = geometry.ConservativeBaseRange + body + profile.BodyRadius!.Value + 1.5f;
                    Require(float.IsFinite(range) && range > .25f,
                        "Conservative ordinary approach range is not finite and positive.");
                    var origin = CurrentBossPosition();
                    var hazards = PreparedCircleHazards();
                    var current = role.CaptureBossHealth().Position;
                    var candidate = FindOrdinaryApproachPoint(current, origin, range, hazards);
                    if (candidate is { } requested)
                    {
                        contributor = role;
                        var sent = Stopwatch.GetTimestamp();
                        if (BossDistanceSquared(current, requested) > .25f)
                        {
                            using var limit = new CancellationTokenSource(TimeSpan.FromMilliseconds(Math.Min(45000, remaining)));
                            await role.MoveBossTacticalPoint(requested, phase + "/actual-safe-ordinary-approach", limit.Token);
                        }
                        var after = role.CaptureBossHealth();
                        var actualOrigin = CurrentBossPosition();
                        var actualHazards = PreparedCircleHazards();
                        var eligible = OrdinaryApproachPointSafe(after.Position, actualOrigin, range, actualHazards);
                        var ended = Stopwatch.GetTimestamp();
                        records.Enqueue(new { Phase = phase, Kind = "actual-safe-ordinary-source-admission-point", Boss = boss,
                            Character = role.Character.Id, Geometry = geometry, ConservativeMaximumRange = range,
                            BossBodyRadius = profile.BodyRadius, PlayerBodyRadius = body,
                            Before = current, Requested = requested, After = after, BossPosition = origin,
                            BossPositionAfterMovement = actualOrigin, PreparedCircleHazards = hazards,
                            PreparedCircleHazardsAfterMovement = actualHazards,
                            SentAt = sent, EndedAt = ended, EligibleAtObservedPoint = eligible,
                            NativeMoveAcks = wire.Where(frame => frame.Observer == role.Character.Id && frame.At >= sent && frame.At <= ended
                                && frame.Opcode == MovementPackets.PositionAcknowledgementMessage).ToArray(),
                            Boundary = "Local source-only native approach from actual entry weapon/default minimum plus public body/range terms, covering wear-to-zero without a current authoritative weapon snapshot claim. The actual arrived point is rechecked against latest Boss position and all already-proven circles with a local0.25m range margin. Existing warnings may remain; no AI/damage/HP change or acceptance is inferred. No travelled route is certified." });
                        if (eligible)
                        {
                            sceneIsolationCheck?.Invoke();
                            Require(Stopwatch.GetElapsedTime(combatStarted).TotalSeconds < combatSeconds
                                && roles.All(owner => owner.BossOwnHp > 0) && roles[0].PartyTargetAlive(boss),
                                "A real actor or the original budget ended before the actual ordinary send.");
                            Require(ordinaryContributionOwners.TryAdd(role.Character.Id, role),
                                "This actual ordinary owner already has a pending protected input.");
                            try { await send(); return; }
                            catch { EndOrdinaryInput(role); throw; }
                        }
                    }
                }
                finally { movementGate.Release(); }
                remaining = (int)Math.Floor(combatSeconds * 1000d - Stopwatch.GetElapsedTime(combatStarted).TotalMilliseconds);
                Require(remaining > 0, "No original encounter budget remains while waiting for a real close and safe ordinary approach.");
                await pauseHealing(Math.Min(10000, remaining));
                await Task.Delay(25);
            }
        }

        private bool OrdinaryApproachPointSafe(ScenePoint point, ScenePoint origin, float range, PreparedCircle[] hazards)
            => validPosition(point) && BossDistanceSquared(origin, point) <= (range - .25f) * (range - .25f)
                && hazards.All(h => !ScenePlayerTargetSkillAreaPolicy.Contains(h.Aim, point, h.Radius, body));

        private ScenePoint? FindOrdinaryApproachPoint(ScenePoint current, ScenePoint origin, float range, PreparedCircle[] hazards)
        {
            if (OrdinaryApproachPointSafe(current, origin, range, hazards)) return current;
            var candidates = new List<ScenePoint>();
            foreach (var fraction in new[] { .25f, .5f, .75f, .95f })
            for (var i = 0; i < 32; i++)
            {
                var angle = i * MathF.PI / 16;
                var radius = (range - .25f) * fraction;
                candidates.Add(new(origin.X + MathF.Cos(angle) * radius, origin.Y + MathF.Sin(angle) * radius));
            }
            return candidates.Where(point => OrdinaryApproachPointSafe(point, origin, range, hazards))
                .OrderBy(point => BossDistanceSquared(encounterAnchor, point))
                .ThenBy(point => BossDistanceSquared(current, point)).Select(point => (ScenePoint?)point).FirstOrDefault();
        }

        internal void EndOrdinaryInput(Role role)
            => ordinaryContributionOwners.TryRemove(role.Character.Id, out _);

        internal void ThrowIfAvoidanceFaulted()
        {
            sceneIsolationCheck?.Invoke();
            if (avoidanceTask?.IsFaulted == true) avoidanceTask.GetAwaiter().GetResult();
        }

        private PreparedCircle[] PreparedCircleHazards()
        {
            var now = Stopwatch.GetTimestamp();
            var own = wire.Where(f => f.Observer == roles[0].Character.Id && f.At >= encounterSince).ToArray();
            return own.Where(f => f.Opcode == MonsterSkillEventPackets.PreparationMessage)
                .Select(f => (Frame: f, Packet: Convert.FromHexString(f.Hex)))
                .Where(p => p.Packet.Length >= 26 && BinaryPrimitives.ReadUInt32LittleEndian(p.Packet.AsSpan(4)) == boss)
                .Select(p => (p.Frame, p.Packet, Skill: BinaryPrimitives.ReadUInt16LittleEndian(p.Packet.AsSpan(2))))
                .Where(p => profile.Actions.TryGetValue(p.Skill, out var action)
                    && action.Definition.TargetMode is 4 or 5 && action.Definition.AreaShapeMode is 0 or 2
                    && action.Definition.AreaShapeExtent > 0 && action.Preparation > TimeSpan.Zero
                    && Stopwatch.GetElapsedTime(p.Frame.At).TotalMilliseconds
                        < action.Preparation.TotalMilliseconds + action.End.TotalMilliseconds + 500)
                .Select(p =>
                {
                    var action = profile.Actions[p.Skill];
                    // The first required cast is never dodged based on its own
                    // later result. Capture prior proof once for this actual
                    // preparation, without repeatedly decoding the full wire.
                    if (!preparedCircleProofs.TryGetValue(p.Frame.At, out var prior))
                    {
                        prior = AreaEvidence().Where(c => c.HpLossTargets.Length >= 2
                            && c.Skill == p.Skill && c.StartedAt < p.Frame.At).ToArray();
                        preparedCircleProofs.Add(p.Frame.At, prior);
                    }
                    return new PreparedCircle(p.Frame, p.Skill,
                        new(BitConverter.ToSingle(p.Packet, 13), BitConverter.ToSingle(p.Packet, 17)),
                        action.Definition.AreaShapeExtent, action.Preparation.TotalMilliseconds, action.End.TotalMilliseconds,
                        checked(p.Frame.At + (long)Math.Ceiling((action.Preparation.TotalMilliseconds + action.End.TotalMilliseconds + 500)
                            * Stopwatch.Frequency / 1000d)),
                        prior);
                })
                .Where(h => h.PriorActualTwoVictimCasts.Length > 0 && now < h.Deadline
                    && float.IsFinite(h.Aim.X) && float.IsFinite(h.Aim.Y)
                    && !own.Any(f => f.At > h.Preparation.At && f.At <= now
                        && f.Opcode == MonsterSkillEventPackets.CancellationMessage
                        && Convert.FromHexString(f.Hex) is { Length: >= 9 } cancelled
                        && BinaryPrimitives.ReadUInt32LittleEndian(cancelled.AsSpan(2)) == boss
                        && BinaryPrimitives.ReadUInt16LittleEndian(cancelled.AsSpan(6)) == h.Skill))
                .OrderBy(h => h.Preparation.At).ToArray();
        }

        private Dictionary<Role, ScenePoint> AvoidCircles(Dictionary<Role, ScenePoint> requested, PreparedCircle[] hazards)
        {
            bool Safe(ScenePoint point) => validPosition(point)
                && hazards.All(h => !ScenePlayerTargetSkillAreaPolicy.Contains(h.Aim, point, h.Radius, body));
            foreach (var role in requested.Keys.ToArray())
            {
                if (Safe(requested[role])) continue;
                var current = role.CaptureBossHealth().Position;
                if (Safe(current)) { requested[role] = current; continue; }
                var options = hazards.SelectMany(h => Enumerable.Range(0, 16).Select(i =>
                {
                    var angle = i * MathF.PI / 8;
                    var distance = h.Radius + body + 2.5f;
                    return new ScenePoint(h.Aim.X + MathF.Cos(angle) * distance, h.Aim.Y + MathF.Sin(angle) * distance);
                })).Where(Safe).OrderBy(p => BossDistanceSquared(encounterAnchor, p))
                    .ThenBy(p => BossDistanceSquared(current, p)).ToArray();
                Require(options.Length > 0,
                    "No collision-qualified real dodge point avoids all currently prepared, already-proven circles; no safe coordinate is invented.");
                requested[role] = options[0];
            }
            return requested;
        }

        private async Task RunPreparedAreaAvoidance()
        {
            var token = avoidanceStop.Token;
            try
            {
                while (!token.IsCancellationRequested && Stopwatch.GetElapsedTime(combatStarted).TotalSeconds < combatSeconds
                    && roles[0].PartyTargetAlive(boss))
                {
                    await movementGate.WaitAsync(token);
                    try
                    {
                        sceneIsolationCheck?.Invoke();
                        if (!roles[0].PartyTargetAlive(boss)) return;
                        var hazards = PreparedCircleHazards();
                        if (ordinaryContributionOwners.IsEmpty && hazards.Length > 0)
                        {
                            Require(roles.All(r => r.BossOwnHp > 0), "An actual member died before a prepared-area dodge; no health repair.");
                            var before = roles.Select(r => r.CaptureBossHealth()).ToArray();
                            var requested = AvoidCircles(roles.ToDictionary(r => r, r => r.CaptureBossHealth().Position), hazards);
                            var moving = roles.Where(r => BossDistanceSquared(r.CaptureBossHealth().Position, requested[r]) > .25f).ToArray();
                            if (moving.Length > 0)
                            {
                                var sent = Stopwatch.GetTimestamp();
                                var remaining = Math.Min(combatSeconds * 1000d - Stopwatch.GetElapsedTime(combatStarted).TotalMilliseconds,
                                    (hazards.Min(h => h.Deadline) - Stopwatch.GetTimestamp()) * 1000d / Stopwatch.Frequency);
                                Require(remaining > 0, "The original encounter or prepared-area deadline ended before real dodge movement.");
                                using var limit = CancellationTokenSource.CreateLinkedTokenSource(token);
                                limit.CancelAfter(TimeSpan.FromMilliseconds(Math.Min(45000, remaining)));
                                try { await Task.WhenAll(moving.Select(r => r.MoveBossTacticalPoint(requested[r],
                                    "prepared-area/actual-native-dodge", limit.Token))); }
                                finally
                                {
                                    var ended = Stopwatch.GetTimestamp();
                                    records.Enqueue(new { Kind = "real-prepared-circle-dodge-after-prior-two-victim-proof", Boss = boss,
                                        Hazards = hazards, EncounterNativeAnchor = encounterAnchor,
                                        Before = before, After = roles.Select(r => r.CaptureBossHealth()).ToArray(),
                                        Requested = requested.Select(p => new { p.Key.Character.Id, Position = p.Value }).ToArray(),
                                        SentAt = sent, EndedAt = ended,
                                        AllNativeArrivalsObserved = moving.All(r => BossDistanceSquared(r.CaptureBossHealth().Position, requested[r]) <= .25f),
                                        CancelledAtEncounterEnd = avoidanceStop.IsCancellationRequested,
                                        NativeMoveAcks = wire.Where(f => f.At >= sent && f.At <= ended
                                            && f.Opcode == MovementPackets.PositionAcknowledgementMessage
                                            && moving.Any(r => r.Character.Id == f.Observer)).ToArray(),
                                        Boundary = "Local tactic from this actual S50740 aim and complete current circle/preparation/end graph. A skill is avoided only after an earlier same-encounter cast actually damaged two owner streams. Native arrival and later victim/HP results remain independent; movement may genuinely cancel the owner's action, and that is never accepted as completed skill semantics. No AI, HP, effect, cooldown, target or damage mutation." });
                                }
                                Require(moving.All(r => BossDistanceSquared(r.CaptureBossHealth().Position, requested[r]) <= .25f),
                                    "An actual prepared-area dodge did not reach its own native position; static geometry is not arrival proof.");
                            }
                        }
                    }
                    finally { movementGate.Release(); }
                    await Task.Delay(50, token);
                }
            }
            catch (OperationCanceledException) when (avoidanceStop.IsCancellationRequested) { }
        }

        public async ValueTask DisposeAsync()
        {
            avoidanceStop.Cancel();
            try { if (avoidanceTask is not null) await avoidanceTask; }
            finally { avoidanceStop.Dispose(); movementGate.Dispose(); }
        }
    }
}
