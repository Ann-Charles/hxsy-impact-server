using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Impact.Server.Domain;
using Impact.Server.Persistence;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Protocol;

internal static partial class FiveServiceLiveProtocolTests
{
    private sealed record BookOrbitFrame(long At, DateTimeOffset Utc, ushort Opcode, string Hex);
    private sealed record BookOrbitMovement(long At, DateTimeOffset Utc, uint Actor, ushort Mode, ScenePoint Position, string Hex);
    private sealed record BookOrbitTargets(BossNativeActor Primary, BossNativeActor Side, ScenePoint Home, ScenePoint SideInput);

    // Root registers this targeted entry. It never creates identities, resets
    // progression, edits HP, or kills the two real common-spawn targets.
    internal static async Task BookOrbitPull()
    {
        var resources = Resources(); var skills = new ClientSkillCatalog(resources);
        var programs = new ClientCombatEffectProgramCatalog(new(resources), new(resources));
        (string Name, string Key)[] names = [("剑盾", "shield"), ("小竖琴", "harp"), ("双手杖", "staff"),
            ("法书", "book"), ("魔枪", "lance"), ("圣剑", "holy")];
        var professions = names.Select(n => (Mask: skills.Classes.Single(c => c.Name == n.Name).ClassMask,
            n.Key, Name: "组测" + n.Name)).ToArray();
        await using var roster = new PersistentCombatRoster(Directory.GetCurrentDirectory(), 1, professions,
            "six-profession-party-experts60", readExistingOnly: true);
        var member = roster.LoadExisting().Single(m => m.Character.ClassId == professions.Single(p => p.Key == "book").Mask);
        Require(member.Character.Id == 2965, "Orbit pull must reuse the retained real Book2965.");
        var before = roster.ReadOwner(member.Character);
        Require(!before.OwnerPresent, "Orbit pull cannot replace an existing owner.");
        var skill = skills.GetByClientId(52015) ?? throw new InvalidDataException("Current Book orbit source absent.");
        var pull = programs.Get(120559).Program ?? throw new InvalidDataException("Current pull program absent.");
        var retire = programs.Get(120570).Program ?? throw new InvalidDataException("Current retire program absent.");
        Require(pull.Gaps.Count == 0 && pull.Once.OfType<CandidateEffectDisplacementCommand>().Any(c => c.Action == 102)
            && retire.Gaps.Count == 0 && retire.Once is [CandidateEffectRetireEmitterCommand],
            "Current complete displacement/self-retirement contract changed.");
        var evidence = Path.GetFullPath(Environment.GetEnvironmentVariable("HXSY_BOOK_ORBIT_EVIDENCE")
            ?? "work/logs/20261018/book-orbit-pull-" + DateTimeOffset.UtcNow.ToString("HHmmss"));
        Directory.CreateDirectory(evidence);
        var log = new BookOrbitLog(Environment.GetEnvironmentVariable("HXSY_BOOK_ORBIT_MAP_LOG"));
        var frames = new ConcurrentQueue<BookOrbitFrame>(); var movements = new ConcurrentQueue<BookOrbitMovement>();
        var role = new Role(member.Character, member.Account, member.Password);
        role.bossExpectedTemplates = new HashSet<uint> { 47941, 39762 };
        NativePacketObservation? tap = null; BookOrbitTargets? targets = null; PartyCastReceipt? cast = null;
        object? completion = null; Exception? primaryFailure = null;
        role.onZoneOpened = wire =>
        {
            role.ResetPartyView(); role.ResetBookStaffHarpNative(); role.bossNativeActors.Clear();
            tap = wire.Observe(packet =>
            {
                role.ObservePartyRegistration(packet, resources); role.ObservePartyActor(packet);
                role.ObserveWhipResource(packet); role.ObserveBookStaffHarpNative(packet); role.ObserveBossNative(packet);
                var at = Stopwatch.GetTimestamp(); var utc = DateTimeOffset.UtcNow;
                frames.Enqueue(new(at, utc, Id(packet), Convert.ToHexString(packet)));
                if (Id(packet) == SceneEntityPackets.MoveMessage && packet.Length >= 14)
                {
                    // Use only the current confirmed S44113 prefix. Modes>=100
                    // publish applied source XY; optional/opaque tails stay raw.
                    var actor = BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(2));
                    var mode = BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(10));
                    var point = new ScenePoint(BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(6)) / 16f,
                        BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(8)) / 16f);
                    movements.Enqueue(new(at, utc, actor, mode, point, Convert.ToHexString(packet)));
                }
                if (Id(packet) == RequestFailurePackets.FailureMessage) wire.AcknowledgeExpectedFailure(packet);
                return false;
            }, 1);
        };
        await Write("setup.json", new { Persistent = true, Retained = true, member.Character.Id, member.Character.ClassId,
            Before = before, Skill = skill, Pull = pull.Definition, Retire = retire.Definition,
            CurrentGraph = new[] { 120558u, 120569u }.Select(id => programs.Get(id).Program?.Definition).ToArray(),
            resources.GameSha256, resources.PackageIndexSha256, ObservationMilliseconds = 10000,
            Boundary = "Real native movement/spawn/cast only. S44113 has no effect or incarnation field: exact fresh births, current graph, one cast and Map incarnation logs bound the controlled causal association. No GM HP/damage/kill, forced RNG or synthetic actor is used. Targets and all business data are retained." });
        try
        {
            await Healthy(); await role.Connect(initializeGm: false);
            var admitted = roster.ReadOwner(member.Character);
            await Write("admission.json", new { Before = before, After = admitted });
            Require(admitted.OwnerPresent && admitted.OwnerEpoch == before.OwnerEpoch + 1,
                "Orbit pull did not acquire the exact next real epoch.");
            await Wait(() => role.partyLearned.GetValueOrDefault(skill.SkillId) > 0,
                "Retained current native source52015 is not registered.");
            targets = await role.PrepareBookOrbitPullTargets(resources);
            await Write("targets.json", targets);
            Require(Math.Abs(Distance(targets.Primary.Position, targets.Side.Position) - 5) <= .1,
                "Actual fresh primary/side births are not five metres apart.");
            await Healthy();
            cast = await role.PartyCast(skill, [targets.Primary.Actor, targets.Side.Actor], "book-orbit-pull/single-native-cast", 10000,
                allowPrimaryMissRetry: false, preparePositivePosition: true, prepareHealingRoom: false);
            await Save();
            var window = frames.Where(f => f.At >= cast.RequestSentTimestamp && f.At <= cast.ObservationEndTimestamp).ToArray();
            var births = log.Lines.Select(line => BookOrbitBornPattern.Match(line)).Where(m => m.Success
                && uint.Parse(m.Groups["owner"].Value, NumberStyles.HexNumber, CultureInfo.InvariantCulture) == member.Character.Id
                && m.Groups["effect"].Value == "52015" && m.Groups["template"].Value == "39762").ToArray();
            Require(births.Length == 1, "Exactly one committed source52015 fixed-emitter birth is required.");
            var born = births[0]; var emitter = uint.Parse(born.Groups["actor"].Value, NumberStyles.HexNumber, CultureInfo.InvariantCulture);
            var incarnation = Guid.ParseExact(born.Groups["inc"].Value, "N");
            var until = double.Parse(born.Groups["until"].Value, CultureInfo.InvariantCulture);
            var bornUtc = DateTimeOffset.Parse(born.Groups["utc"].Value, CultureInfo.InvariantCulture);
            Require(born.Groups["level"].Value == "150" && incarnation != Guid.Empty
                && Guid.ParseExact(born.Groups["parent"].Value, "N") != Guid.Empty,
                "Actual fixed emitter template level/source instance is unqualified.");
            Require(role.bossNativeActors.TryGetValue(emitter, out var emitterState) && emitterState.Template == 39762,
                "Actual fixed-emitter native birth was not visible.");
            var emitterBirth = window.Single(f => f.Opcode == SceneEntityPackets.SpawnMessage && Actor(f) == emitter);
            var roots = window.Select(f => LanceKillBuff(Convert.FromHexString(f.Hex))).OfType<PartyBuffFrame>()
                .Where(b => b.Opcode == BuffPackets.AddMessage && b.Actor == emitter && b.SourceKey > 0).ToArray();
            var birthRoots = new[] { 120558u, 120569u }.All(id => roots.Any(b => b.Effect == id));
            var sideMoves = movements.Where(m => m.At >= cast.RequestSentTimestamp && m.At <= cast.ObservationEndTimestamp
                && m.Actor == targets.Side.Actor && m.Mode == 102).OrderBy(m => m.At).ToArray();
            var nonzero = sideMoves.Where(m => Distance(m.Position, targets.Side.Position) >= .5
                && Distance(m.Position, targets.Primary.Position) < 4.5).ToArray();
            var nearCenter = sideMoves.Any(m => Distance(m.Position, targets.Primary.Position) <= .25);
            var retired = log.Lines.Select(line => BookOrbitRetiredPattern.Match(line)).Where(m => m.Success
                && uint.Parse(m.Groups["actor"].Value, NumberStyles.HexNumber, CultureInfo.InvariantCulture) == emitter
                && Guid.ParseExact(m.Groups["inc"].Value, "N") == incarnation && m.Groups["effect"].Value == "52015").ToArray();
            var retiredAtDeadline = retired.Length == 1
                && double.Parse(retired[0].Groups["at"].Value, CultureInfo.InvariantCulture) >= until
                && double.Parse(retired[0].Groups["at"].Value, CultureInfo.InvariantCulture) <= until + 1.5
                && (DateTimeOffset.Parse(retired[0].Groups["utc"].Value, CultureInfo.InvariantCulture) - bornUtc).TotalSeconds is >= 5.5 and <= 8;
            var emitterHp = window.Where(f => f.Opcode is ActorStatePackets.PropertyDeltaMessage or MeleeAttributeResultPackets.Message)
                .Where(f => NativeProbeHpDelta([Convert.FromHexString(f.Hex)], emitter) != 0).ToArray();
            var hpZero = emitterState!.Hp == 0 && emitterHp.Sum(f => NativeProbeHpDelta([Convert.FromHexString(f.Hex)], emitter)) == -(long)emitterState.Maximum;
            var removed = window.Where(f => f.Opcode == SceneEntityPackets.RemoveMessage && Actor(f) == emitter).ToArray();
            var retirementOrder = retiredAtDeadline && emitterHp.Length > 0 && removed.Length == 1
                && emitterHp.All(f => f.Utc >= DateTimeOffset.Parse(retired[0].Groups["utc"].Value, CultureInfo.InvariantCulture))
                && removed[0].At >= emitterHp.Max(f => f.At);
            var targetRows = new[] { targets.Primary, targets.Side }.Select(target =>
            {
                var hits = cast.ResultFrames.Where(h => h.Source == member.Character.Id && h.Target == target.Actor
                    && h.Value > 0 && (h.Flags & (SkillResultPackets.MissPresentation | SkillResultPackets.HealingPresentation)) == 0).ToArray();
                var hp = cast.HpFrames.Where(h => h.Actor == target.Actor && !h.Absolute).Sum(h => h.Value);
                var exactCuts = log.Lines.Select(line => BookOrbitCutPattern.Match(line)).Where(m => m.Success
                    && uint.Parse(m.Groups["target"].Value, NumberStyles.HexNumber, CultureInfo.InvariantCulture) == target.Actor).ToArray();
                var targetIncarnations = exactCuts.Select(m => Guid.ParseExact(m.Groups["inc"].Value, "N")).Distinct().ToArray();
                return new { target.Actor, Birth = target, Parent = hits.Where(h => h.Skill == 52015).ToArray(),
                    Orbit = hits.Where(h => h.Skill == 52868).ToArray(), SharedHpDelta = hp,
                    SourceQualifiedTotal = hits.Sum(h => (long)h.Value), HpMatched = hp < 0 && -hp == hits.Sum(h => (long)h.Value),
                    ExactCommittedCuts = exactCuts.Select(m => m.Value).ToArray(), TargetIncarnations = targetIncarnations,
                    ExactOneIncarnation = targetIncarnations.Length == 1 && targetIncarnations[0] != Guid.Empty };
            }).ToArray();
            var passed = PartyCastCompleted(cast) && !cast.ObservationInterrupted && birthRoots && nonzero.Length > 0 && nearCenter
                && retiredAtDeadline && hpZero && retirementOrder && role.BossOwnHp > 0
                && targetRows.All(row => row.Orbit.Length > 0 && row.HpMatched && row.ExactOneIncarnation);
            completion = new { Completed = true, Passed = passed, Cast = cast, Targets = targetRows,
                Emitter = new { Actor = emitter, Incarnation = incarnation, RuntimeBirth = born.Value, Native = emitterState,
                    NativeBirth = emitterBirth, BirthRoots = roots, BothBirthRootsObserved = birthRoots,
                    Retirement = retired.Select(m => m.Value).ToArray(), RetiredAtDeadline = retiredAtDeadline,
                    HpZero = hpZero, HpFrames = emitterHp, RemoveFrames = removed, PostCommitLogHpRemoveOrder = retirementOrder },
                SidePull = new { Before = targets.Side.Position, Center = targets.Primary.Position, Actual = sideMoves,
                    NonzeroObserved = nonzero.Length > 0, NearCenterObserved = nearCenter },
                Retained = true, BossVictory = false,
                Boundary = "Current 1807 local pull converges toward center over periodic cuts; tolerance0.25m does not claim an official displacement formula. Runtime/template150 and native WireLevel are separate. Committed retire log plus real HP0/removal is required; natural expiry alone fails. This single cast does not validate official orbit geometry, probabilities or graphical animation." };
            await Write("complete.json", completion); await Save();
            Require(passed, "Actual orbit/pull/birth/self-retirement row is failed or unestablished; retain evidence.");
            await Healthy();
        }
        catch (Exception error) when (error is not OutOfMemoryException)
        { primaryFailure = error; await Write("failure.json", new { Error = error.ToString() }); throw; }
        finally
        {
            Exception? cleanup = null;
            try { await role.Close(); } catch (Exception error) when (error is not OutOfMemoryException) { cleanup = error; }
            tap?.Dispose();
            try
            {
                await WaitReleased(roster.Target, member.Character);
                var after = roster.ReadOwner(member.Character);
                Require(!after.OwnerPresent && (!role.AdmissionAttempted || after.OwnerEpoch == before.OwnerEpoch + 1),
                    "Orbit pull release differs from its actual admitted epoch.");
                await Write("release.json", new { Confirmed = true, Owner = after, Retained = true,
                    Targets = targets, TargetPolicy = "No GM damage/kill or identity/data deletion; spawned targets retained." });
            }
            catch (Exception error) when (error is not OutOfMemoryException) { cleanup ??= error; }
            await Save();
            if (cleanup is not null)
            { await Write("cleanup-failure.json", new { Error = cleanup.ToString() }); if (primaryFailure is null) throw cleanup; }
        }
        async Task Save()
        {
            log.Refresh(); await Write("frames.json", frames.ToArray());
            await Write("evidence.json", new { Targets = targets, Cast = cast, Movement = movements.ToArray(),
                CurrentActors = role.bossNativeActors.Values.ToArray(), MapLog = log.Snapshot(), Complete = completion, Retained = true });
            await log.Save(Path.Combine(evidence, "map-append.raw.log"));
        }
        Task Write(string name, object value) => File.WriteAllTextAsync(Path.Combine(evidence, name),
            JsonSerializer.Serialize(value, new JsonSerializerOptions { WriteIndented = true }));
        static uint Actor(BookOrbitFrame frame) => BinaryPrimitives.ReadUInt32LittleEndian(Convert.FromHexString(frame.Hex).AsSpan(2));
        static double Distance(ScenePoint a, ScenePoint b) => Math.Sqrt(LocalScenePatrolPosition.DistanceSquared(a, b));
        static async Task Wait(Func<bool> ready, string failure)
        { var at = Stopwatch.GetTimestamp(); while (!ready()) { Require(Stopwatch.GetElapsedTime(at).TotalSeconds < 15, failure); await Task.Delay(25); } }
        static async Task Healthy()
        {
            using var response = await http.GetAsync("/health"); using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            Require(response.IsSuccessStatusCode && body.RootElement.GetProperty("status").GetString() == "ready", "Fleet not Ready; stop dependent orbit probe.");
        }
    }

    private sealed partial class Role
    {
        internal async Task<BookOrbitTargets> PrepareBookOrbitPullTargets(ClientResourceCatalog resources)
        {
            var collision = new ClientSceneCatalog(resources.DatabasePath, resources.GameSha256, resources.PackageIndexSha256)
                .GetMap(map)?.Collision ?? throw new InvalidDataException("Actual Book map collision unavailable.");
            var home = new ScenePoint(MathF.Round(x * 16) / 16, MathF.Round(y * 16) / 16);
            var sidePoint = new[] { new ScenePoint(home.X + 5, home.Y), new ScenePoint(home.X - 5, home.Y),
                new ScenePoint(home.X, home.Y + 5), new ScenePoint(home.X, home.Y - 5) }
                .First(point => !collision.IsBlocked(point) && collision.ClipMove(home, point).Position == point
                    && collision.ClipMove(point, home).Position == home);
            await MoveCombatPoint(home, "book-orbit/primary-position", 0, requireArrival: true);
            var primary = (await SpawnWhipDummies(1)).Single(); await AwaitPartyVisibility([this], [primary]);
            var primaryBirth = bossNativeActors[primary];
            await MoveCombatPoint(sidePoint, "book-orbit/side-position", 0, requireArrival: true);
            var side = (await SpawnWhipDummies(1)).Single(); await AwaitPartyVisibility([this], [side]);
            var sideBirth = bossNativeActors[side];
            Require(primary != side && primaryBirth.Hp > 0 && sideBirth.Hp > 0
                && primaryBirth.Position == home && sideBirth.Position == sidePoint,
                "Native fresh target births differ from actual reached spawn coordinates.");
            await MoveCombatPoint(home, "book-orbit/return-to-primary", 0, requireArrival: true);
            return new(primaryBirth, sideBirth, home, sidePoint);
        }
    }

    private sealed class BookOrbitLog
    {
        private readonly string path; private readonly long start; private long cursor; private readonly MemoryStream bytes = new();
        internal BookOrbitLog(string? configured)
        {
            Require(!string.IsNullOrWhiteSpace(configured), "HXSY_BOOK_ORBIT_MAP_LOG must identify actual deployed Map stdout.");
            path = Path.GetFullPath(configured!); Require(File.Exists(path), "Actual Map stdout absent."); start = cursor = new FileInfo(path).Length;
        }
        internal string[] Lines => Encoding.UTF8.GetString(bytes.ToArray()).Split('\n');
        internal void Refresh()
        {
            using var input = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            Require(input.Length >= cursor && bytes.Length + input.Length - cursor <= 8 * 1024 * 1024, "Map append rotated/truncated/exceeded8MiB.");
            input.Position = cursor; var batch = new byte[checked((int)(input.Length - cursor))]; input.ReadExactly(batch); cursor += batch.Length; bytes.Write(batch);
        }
        internal object Snapshot() => new { Path = path, InitialByteOffset = start, FinalByteOffset = cursor,
            CapturedBytes = bytes.Length, CapturedWindowSha256 = Convert.ToHexString(SHA256.HashData(bytes.ToArray())) };
        internal Task Save(string destination) => File.WriteAllBytesAsync(destination, bytes.ToArray());
    }
    private static readonly Regex BookOrbitBornPattern = new(@"\[(?<utc>[^\]]+)\] fixed effect emitter born: actor=0x(?<actor>[0-9A-Fa-f]{8}), incarnation=(?<inc>[0-9a-fA-F]{32}), template=(?<template>\d+), level=(?<level>\d+), owner=0x(?<owner>[0-9a-fA-F]{8})/(?<ownerInc>[0-9a-fA-F]{32}), source=(?<effect>\d+), instance=(?<parent>[0-9a-fA-F]{32}), until=(?<until>[0-9.]+)", RegexOptions.CultureInvariant);
    private static readonly Regex BookOrbitRetiredPattern = new(@"\[(?<utc>[^\]]+)\] fixed effect emitter retired: actor=0x(?<actor>[0-9A-Fa-f]{8}), incarnation=(?<inc>[0-9a-fA-F]{32}), source=(?<effect>\d+), at=(?<at>[0-9.]+)", RegexOptions.CultureInvariant);
    private static readonly Regex BookOrbitCutPattern = new(@"local linked orbit cut committed: skill=52868, cast=(?<cast>\d+), orb=(?<orb>\d+), lap=(?<lap>\d+), target=0x(?<target>[0-9A-Fa-f]{8})/(?<inc>[0-9a-fA-F]{32}), contact=(?<contact>[0-9.]+)", RegexOptions.CultureInvariant);
}
