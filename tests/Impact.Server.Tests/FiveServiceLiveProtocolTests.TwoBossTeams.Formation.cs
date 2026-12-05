using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using Impact.Server.Domain;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Protocol;

internal static partial class FiveServiceLiveProtocolTests
{
    private static ScenePoint? ReadBossAssemblyPoint()
    {
        var x = Environment.GetEnvironmentVariable("HXSY_BOSS_ASSEMBLY_X");
        var y = Environment.GetEnvironmentVariable("HXSY_BOSS_ASSEMBLY_Y");
        if (x is null && y is null) return null;
        Require(x is not null && y is not null
            && float.TryParse(x, NumberStyles.Float, CultureInfo.InvariantCulture, out var px) && float.IsFinite(px)
            && float.TryParse(y, NumberStyles.Float, CultureInfo.InvariantCulture, out var py) && float.IsFinite(py),
            "HXSY_BOSS_ASSEMBLY_X/Y must both provide finite current-map coordinates.");
        return new(float.Parse(x!, CultureInfo.InvariantCulture), float.Parse(y!, CultureInfo.InvariantCulture));
    }

    // A test tactic, never a change to selection/damage/AI. Real movement and
    // actual victim-local results remain independent of desired geometry.
    private sealed partial class BossTacticalFormation : IAsyncDisposable
    {
        private readonly IReadOnlyList<Role> roles;
        private readonly ConcurrentQueue<BossNativeFrame> wire;
        private readonly uint boss;
        private readonly SceneMonsterSkillProfile profile;
        private readonly ConcurrentQueue<object> records;
        private readonly Func<ScenePoint, bool> validPosition;
        private readonly (Role Role, PlayerSkillDefinition Skill, float Radius)[] healers;
        private readonly Role partner;
        private readonly float body = new LocalScenePolicy().PlayerAiRadius;
        private readonly float safeDistance;
        private readonly int mechanismExposureCount;
        private readonly bool holdNearAfterProof;
        private readonly IReadOnlySet<uint> players;
        private readonly long encounterSince;
        private readonly Action? sceneIsolationCheck;
        private readonly IReadOnlyDictionary<long, BossOrdinaryGeometry>? ordinaryGeometry;
        private readonly ScenePoint encounterAnchor;
        private ScenePoint direction = new(1, 0);
        private bool directionChosen;
        private int phaseIndex;
        private long phaseSince;
        private long combatStarted;
        private int combatSeconds;
        private bool phasesComplete;
        private Role? contributor;

        internal BossTacticalFormation(IReadOnlyList<Role> roles, ConcurrentQueue<BossNativeFrame> wire,
            uint boss, SceneMonsterSkillProfile profile, ClientSkillCatalog skills, ClientSpellVariableCatalog variables,
            BossRecoveryGraphs recovery, ConcurrentQueue<object> records, Func<ScenePoint, bool> validPosition, long encounterAt,
            Action? sceneIsolationCheck = null, IReadOnlyDictionary<long, BossOrdinaryGeometry>? ordinaryGeometry = null)
        {
            this.roles = roles; this.wire = wire; this.boss = boss; this.profile = profile;
            this.records = records; this.validPosition = validPosition; phaseSince = encounterAt; encounterSince = encounterAt;
            this.sceneIsolationCheck = sceneIsolationCheck;
            this.ordinaryGeometry = ordinaryGeometry;
            var configuredExposure = Environment.GetEnvironmentVariable("HXSY_BOSS_EXPOSE_MEMBERS");
            Require(configuredExposure is null || int.TryParse(configuredExposure, NumberStyles.Integer,
                    CultureInfo.InvariantCulture, out var count) && count >= 2 && count <= roles.Count,
                "HXSY_BOSS_EXPOSE_MEMBERS must be2..the actual team member count.");
            mechanismExposureCount = configuredExposure is null ? 2 : int.Parse(configuredExposure, CultureInfo.InvariantCulture);
            var configuredHoldNear = Environment.GetEnvironmentVariable("HXSY_BOSS_HOLD_NEAR_FORMATION");
            Require(configuredHoldNear is null or "0" or "1", "HXSY_BOSS_HOLD_NEAR_FORMATION must be0or1.");
            holdNearAfterProof = configuredHoldNear == "1";
            encounterAnchor = CurrentBossPosition();
            Require(profile.Gaps.Count == 0 && profile.Actions.Values.All(a => a.EffectGaps.Count == 0
                && float.IsFinite(a.Definition.AreaShapeExtent) && a.Definition.AreaShapeExtent >= 0),
                "Tactical formation requires the complete qualified current action graph.");
            safeDistance = profile.Actions.Values.Select(a => a.Definition.AreaShapeExtent).DefaultIfEmpty(0).Max() + body + 2.5f;
            players = roles.Select(r => checked((uint)r.Character.Id)).ToHashSet();
            healers = roles.SelectMany(role => SelectBossRotation(role, skills, variables)
                .Where(skill => IsBossRecovery(skill) && recovery.HasPositiveHealth(skill))
                .Select(skill => (Role: role, Skill: skill, Radius: skill.Targeting!.TargetMode == 4
                    ? skill.Targeting.BaseMaximumRange : skill.Targeting.AreaShapeExtent)))
                .Where(value => float.IsFinite(value.Radius) && value.Radius > 0).ToArray();
            var candidates = roles.Skip(1).Where(r => !healers.Any(h => h.Role == r)).ToArray();
            if (candidates.Length == 0) candidates = roles.Skip(1).ToArray();
            partner = candidates.OrderByDescending(r => r.CaptureBossHealth().Maximum).ThenBy(r => r.Character.Id).First();
        }

        internal void BeginCombat(long started, int seconds)
        {
            combatStarted = started; combatSeconds = seconds;
            avoidanceTask = RunPreparedAreaAvoidance();
        }
        internal void SelectPhase(int index, long since) { phaseIndex = index; phaseSince = since; }
        internal void CompletePhases() { phasesComplete = true; }

        private BossAreaCast[] AreaEvidence()
            // Match the unchanged final area gate: each skill needs its own
            // actual two-victim cast in this encounter. A repeated timed ID
            // still needs its new phase action, but does not invent a second
            // mandatory AoE acceptance gate after that skill already qualified.
            => ObserveBossAreaCasts(wire.Where(f => f.At >= encounterSince).ToArray(), boss, profile, players);

        internal ushort[] RequiredAreas()
            => phasesComplete || phaseSince == long.MaxValue ? [] : profile.Phases[phaseIndex].TimedSkills.Append(profile.Phases[phaseIndex].BattleSkillId)
                .Where(id => id != 0 && profile.Actions.TryGetValue(id, out var action)
                    && action.Definition.TargetMode is 4 or 5 && action.Definition.AreaShapeExtent > 0).Distinct().ToArray();

        internal bool PhaseAreaEvidenceComplete()
        {
            var required = RequiredAreas();
            if (required.Length == 0) return true;
            var observed = AreaEvidence().Where(c => c.HpLossTargets.Length >= 2).Select(c => c.Skill).ToHashSet();
            return required.All(observed.Contains);
        }

        private ScenePoint CurrentBossPosition()
        {
            return roles[0].BossCurrentTargetPosition(boss);
        }

        private ScenePoint At(ScenePoint center, float along, float across)
            => new(center.X + direction.X * along - direction.Y * across,
                center.Y + direction.Y * along + direction.X * across);

        private Dictionary<Role, ScenePoint> Positions(ScenePoint origin, bool exposePartner)
        {
            // A nonzero actual source/aim vector, close enough for ordinary
            // admission to check its real weapon/body range independently.
            var front = At(origin, 2.5f, 0);
            var points = new Dictionary<Role, ScenePoint> { [roles[0]] = front };
            var diagonal = safeDistance / MathF.Sqrt(2);
            var signs = new (int X, int Y)[] { (1, 1), (-1, 1), (-1, -1), (1, -1) };
            var others = roles.Skip(1).ToArray();
            for (var i = 0; i < others.Length; i++)
                points[others[i]] = At(front, signs[i].X * diagonal, signs[i].Y * diagonal);
            if (exposePartner)
            {
                points[partner] = At(front, 2, 0);
                var additional = others.Where(role => role != partner).Take(mechanismExposureCount - 2).ToArray();
                for (var i = 0; i < additional.Length; i++)
                {
                    var across = (i % 2 == 0 ? 1 : -1) * 1.5f * (1 + i / 2);
                    points[additional[i]] = At(front, 1, across);
                }
            }
            if (contributor is not null && contributor != roles[0]) points[contributor] = At(origin, 2.5f, 1);
            return points;
        }

        private bool CurrentActionUnfinished()
        {
            var latest = ObserveBossActionFrames(wire.ToArray(), boss, players).MaxBy(f => f.At);
            if (latest is null) return false;
            var packet = Convert.FromHexString(latest.Hex);
            var skill = BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(6));
            return profile.Actions.TryGetValue(skill, out var action)
                && Stopwatch.GetElapsedTime(latest.At) < action.End + TimeSpan.FromMilliseconds(500);
        }

        internal async Task Refresh(string phase, bool force = false, int reformation = 0)
        {
            ThrowIfAvoidanceFaulted();
            await movementGate.WaitAsync();
            try { await RefreshCore(phase, force, reformation); }
            finally { movementGate.Release(); }
        }

        private async Task RefreshCore(string phase, bool force = false, int reformation = 0)
        {
            Require(roles.All(r => r.BossOwnHp > 0), "A real member died before tactical movement; no revival/HP repair.");
            if (!force && CurrentActionUnfinished()) return;
            var origin = CurrentBossPosition();
            var mechanismNeedsExposure = !phasesComplete && !PhaseAreaEvidenceComplete();
            var expose = holdNearAfterProof || mechanismNeedsExposure;
            if (!directionChosen)
            {
                // Select a local orientation using the actual map collision
                // data. No failed move is replaced by an invented coordinate.
                for (var i = 0; i < 8; i++)
                {
                    var angle = i * MathF.PI / 4;
                    direction = new(MathF.Cos(angle), MathF.Sin(angle));
                    if (Positions(origin, expose).Values.All(validPosition)) { directionChosen = true; break; }
                }
                if (!directionChosen)
                {
                    // A narrow current-map opening can fit the unchanged
                    // formation between the original 45-degree samples.
                    // Keep those choices first, then make a finite half-degree
                    // search with the same points and collision qualification.
                    var tried = 0;
                    for (var i = 1; i < 720; i++)
                    {
                        if (i % 90 == 0) continue;
                        tried++;
                        var angle = i * MathF.PI / 360;
                        direction = new(MathF.Cos(angle), MathF.Sin(angle));
                        if (Positions(origin, expose).Values.All(validPosition)) { directionChosen = true; break; }
                    }
                    records.Enqueue(new { Phase = phase, Kind = "finite-current-collision-formation-orientation-search",
                        Boss = boss, BossPosition = origin, OriginalDirectionCount = 8, AdditionalDirectionsTried = tried,
                        StepDegrees = .5f, Chosen = directionChosen, Direction = direction,
                        RequestedExposedMembers = expose ? mechanismExposureCount : 1,
                        HoldNearAfterProof = holdNearAfterProof,
                        Boundary = "Test tactic only: unchanged near/safe points, collision and wire bounds. A chosen static orientation still requires original real movement/arrival and all independent combat gates." });
                }
                Require(directionChosen, "No complete collision-qualified near/safe formation fits the actual current Boss position.");
            }
            var hazards = PreparedCircleHazards();
            var desired = AvoidCircles(Positions(origin, expose), hazards);
            Require(desired.Values.All(validPosition), "Boss movement made the requested safe formation collide with current map geometry.");
            var moving = roles.Where(r => BossDistanceSquared(r.CaptureBossHealth().Position, desired[r]) > .25f).ToArray();
            if (moving.Length == 0) return;
            var before = roles.Select(r => r.CaptureBossHealth()).ToArray();
            var sent = Stopwatch.GetTimestamp();
            var remaining = combatStarted == 0 ? 45000 : (int)Math.Floor(combatSeconds * 1000d - Stopwatch.GetElapsedTime(combatStarted).TotalMilliseconds);
            if (hazards.Length > 0) remaining = Math.Min(remaining,
                (int)Math.Floor((hazards.Min(h => h.Deadline) - Stopwatch.GetTimestamp()) * 1000d / Stopwatch.Frequency));
            Require(remaining > 0, "The original natural encounter or prepared-area budget expired before tactical movement.");
            using var limit = new CancellationTokenSource(TimeSpan.FromMilliseconds(Math.Min(45000, remaining)));
            try { await Task.WhenAll(moving.Select(r => r.MoveBossTacticalPoint(desired[r], phase, limit.Token))); }
            finally
            {
                var ended = Stopwatch.GetTimestamp();
                var after = roles.Select(r => r.CaptureBossHealth()).ToArray();
                var recoveryReach = healers.Select(h => new { Character = h.Role.Character.Id, h.Skill.SkillId, h.Radius,
                    Reachable = after.Where(p => BossDistanceSquared(h.Role.CaptureBossHealth().Position, p.Position) <= h.Radius * h.Radius)
                        .Select(p => p.Actor).ToArray() }).ToArray();
                records.Enqueue(new { Phase = phase, Kind = "actual-tactical-near-two-or-safe-native-movement", Boss = boss,
                    PhaseIndex = phaseIndex, PhaseSince = phaseSince, BossPosition = origin,
                    BossPositionAfterMovement = roles[0].PartyTargetAlive(boss) ? CurrentBossPosition() : (ScenePoint?)null,
                    Direction = direction,
                    SafeDistance = safeDistance, PlayerBodyRadius = body, DesignatedPartner = partner.Character.Id,
                    PartnerExposureRequired = mechanismNeedsExposure, Contributor = contributor?.Character.Id,
                    RequestedExposedMembers = expose ? mechanismExposureCount : 1,
                    HoldNearAfterProof = holdNearAfterProof, NearFormationRequested = expose, SafeDistanceApplied = !expose,
                    PreparedCircleHazards = hazards,
                    RequiredAreaSkills = RequiredAreas(), ActualAreaEvidence = AreaEvidence(),
                    Requested = desired.Select(p => new { p.Key.Character.Id, Position = p.Value }), Before = before, After = after,
                    SentAt = sent, EndedAt = ended, RecoveryReach = recoveryReach,
                    NativeMoveAcks = wire.Where(f => f.At >= sent && f.At <= ended
                        && f.Opcode == MovementPackets.PositionAcknowledgementMessage && moving.Any(r => r.Character.Id == f.Observer)).ToArray(),
                    Boundary = "Only real C movement and exact own native arrival. Desired near/safe geometry and healer range are tactical observations, never AoE/HP/accepted evidence. HoldNearAfterProof retains configured near points and real incoming damage, not a proved safe distance. Current Boss position is the latest own native position. Two-victim qualification reuses actual victim-own S8941 plus own negativeHP, not static containment." });
            }
            Require(roles.All(r => BossDistanceSquared(r.CaptureBossHealth().Position, desired[r]) <= .25f),
                "A requested tactical formation was not actually reached; no static-geometry success is inferred.");
            if (roles[0].PartyTargetAlive(boss) && BossDistanceSquared(CurrentBossPosition(), origin) > 1)
            {
                Require(reformation < 3, "Boss kept moving during three actual formations; no stale requested geometry is accepted.");
                await RefreshCore(phase + "/actual-boss-moved", force: true, reformation: reformation + 1);
            }
        }

        internal async Task EnterContribution(Role role, string phase)
        {
            contributor = role;
            await Refresh(phase, force: true);
        }

        internal async Task LeaveContribution(string phase)
        {
            contributor = null;
            if (roles[0].PartyTargetAlive(boss)) await Refresh(phase, force: true);
        }
    }

    private sealed partial class Role
    {
        internal ScenePoint BossCurrentTargetPosition(uint boss)
        {
            Require(PartyTargetAlive(boss) && partyTargetPositions.TryGetValue(boss, out _),
                "Tactical formation has no actual current living Boss position.");
            return partyTargetPositions[boss];
        }
        internal Task MoveBossTacticalPoint(ScenePoint point, string phase, CancellationToken cancellation)
            => MoveCombatPoint(point, phase, 0, requireArrival: true, cancellation: cancellation);
    }
}
