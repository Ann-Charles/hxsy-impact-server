using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using Impact.Server.Domain;
using Impact.Server.Hosting;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Protocol;

internal static partial class FiveServiceLiveProtocolTests
{
    internal static Task LiveEidolonZeroDirection() => RetainedZeroDirectionOrMovementCancellation(false);
    internal static Task LiveMovementPreparationCancellation() => RetainedZeroDirectionOrMovementCancellation(true);

    // Two explicit, independent admissions. Neither entry is a Boss win.
    private static async Task RetainedZeroDirectionOrMovementCancellation(bool cancellationOnly)
    {
        var resources = Resources();
        var items = new ClientItemCatalog(new(resources.DatabasePath, resources.GameSha256, resources.PackageIndexSha256), resources);
        var eidolons = new ClientEidolonCatalog(resources);
        var scenes = new ClientSceneCatalog(resources.DatabasePath, resources.GameSha256, resources.PackageIndexSha256);
        var workspace = Directory.GetCurrentDirectory();
        var prefix = cancellationOnly ? "HXSY_MOVEMENT_CANCEL" : "HXSY_EIDOLON_ZERO";
        var evidence = Path.GetFullPath(Environment.GetEnvironmentVariable(prefix + "_EVIDENCE")
            ?? throw new InvalidDataException("An explicit fresh " + prefix + "_EVIDENCE is required."));
        Require(evidence.StartsWith(Path.GetFullPath(Path.Combine(workspace, "work")) + Path.DirectorySeparatorChar,
            StringComparison.OrdinalIgnoreCase) && !Directory.Exists(evidence), "Preserve previous zero-direction evidence; use a fresh work/ directory.");
        Directory.CreateDirectory(evidence);
        await using var roster = new PersistentCombatRoster(workspace, 1, GetRemainingProfessionSelections(resources),
            RemainingProfessionJournalName, readExistingOnly: true);
        var member = roster.LoadExisting().Single(value => value.Character.Id == 2974 && value.Character.ClassId == 512);
        var character = member.Character;
        await WaitReleased(roster.Target, character);
        var beforeOwner = roster.ReadOwner(character);
        Require(!beforeOwner.OwnerPresent, "The original retained owner is still active; no replacement or owner clearing.");
        var plan = ReadBossEidolonPlan(character, roster.Target, resources, eidolons, items);
        var mapped = plan.CommandActions.TryGetValue(101, out var skill);
        Require(plan.Slot == 0 && plan.Owned.PartnerClientId == 5 && mapped && skill == 54010,
            "The retained slot/partner/current operation changed; do not grant or replace it.");
        var appearance = eidolons.GetCombatAppearance(plan.Owned.PartnerClientId, plan.Owned.Level, plan.Owned.Star);
        var combat = appearance.Combat ?? throw new InvalidDataException("The retained original Eidolon has no current combat profile.");
        var action = combat.Skills.Actions[skill];
        Require(!action.IsOwnedUtility && action.Definition.AreaShapeMode == 1 && action.Definition.AreaShapeExtent > 0
            && action.Definition.MaximumRange > 0 && action.Hits.Count > 0 && action.End > TimeSpan.Zero && action.EffectGaps.Count == 0,
            "The actual selected command lacks a complete current line/hit/end capability.");
        var dummyDefinition = scenes.GetBiologyDefinition(47941);
        Require(dummyDefinition.TemplateMaxHp is > 0 && SceneOrdinaryAiProfileFactory.Create(dummyDefinition) is null,
            "This isolated reproduction requires the current qualified stationary training target.");
        var phase = "admission";
        var wire = new ConcurrentQueue<BossNativeFrame>();
        var controls = new ConcurrentQueue<object>();
        var stanceControls = new ConcurrentQueue<BossEidolonControl>();
        var captureErrors = new ConcurrentQueue<string>();
        var taps = new List<NativePacketObservation>();
        var role = new Role(character, member.Account, member.Password);
        PersistentCombatRoster.OwnerObservation? admitted = null;
        BossEidolonBinding? binding = null;
        object? result = null;
        uint target = 0;
        Exception? primary = null, cleanup = null;
        using var mapLog = new BossMapLogCapture(Environment.GetEnvironmentVariable("HXSY_BOSS_MAP_LOG"));
        Require(mapLog.Available, "This focused probe requires the actual deployed Map log and its byte-bounded append capture.");
        role.bossExpectedTemplates = new HashSet<uint> { 47941 };
        role.onZoneOpened = native =>
        {
            role.ResetPartyView(); role.ResetBookStaffHarpNative();
            role.eidolonNativeActors.Clear(); role.eidolonNativeSlots.Clear(); role.bossNativeActors.Clear();
            role.eidolonNativeChangedAt = 0;
            taps.Add(native.Observe(packet =>
            {
                try
                {
                    role.ObservePartyRegistration(packet, resources); role.ObservePartyActor(packet);
                    role.ObserveWhipResource(packet); role.ObserveBookStaffHarpNative(packet);
                    role.ObserveEidolonNative(packet); role.ObserveBossNative(packet);
                    wire.Enqueue(new(character.Id, Volatile.Read(ref phase), Stopwatch.GetTimestamp(), Id(packet), Convert.ToHexString(packet)));
                    if (Id(packet) == RequestFailurePackets.FailureMessage) native.AcknowledgeExpectedFailure(packet);
                }
                catch (Exception failure) when (failure is not OutOfMemoryException) { captureErrors.Enqueue(failure.ToString()); }
                return false;
            }, 1));
        };
        try
        {
            await Save("configuration.json", new { character.Id, character.AccountId, character.ClassId, BeforeOwner = beforeOwner,
                CancellationOnly = cancellationOnly, Prefix = prefix, Plan = plan, Appearance = new { appearance.PictureId, appearance.Greeting, appearance.RunSpeed,
                    combat.Skills.BodyRadius }, resources.GameSha256, resources.PackageIndexSha256,
                Line = new { action.Definition.SkillId, action.Definition.AreaShapeMode, action.Definition.AreaShapeExtent,
                    action.Definition.MaximumRange, action.Hits, action.End, action.Cooldown },
                Boundary = "Independent retained-account public manual geometry reproduction, not a Boss win, natural AI contribution or graphical acceptance." });
            await Healthy();
            await role.Connect(initializeGm: false);
            admitted = roster.ReadOwner(character);
            Require(admitted.OwnerPresent && admitted.OwnerEpoch == beforeOwner.OwnerEpoch + 1
                && role.BossMap == 3 && role.BossOwnHp > 0, "A new exact retained live owner/map baseline is required.");
            await StopBossTeamDamage([role]);
            var xParsed = float.TryParse(Environment.GetEnvironmentVariable(prefix + "_X"), NumberStyles.Float,
                CultureInfo.InvariantCulture, out var x);
            var yParsed = float.TryParse(Environment.GetEnvironmentVariable(prefix + "_Y"), NumberStyles.Float,
                CultureInfo.InvariantCulture, out var y);
            Require(xParsed && yParsed && float.IsFinite(x) && float.IsFinite(y),
                "Supply finite " + prefix + "_X/Y for the explicit real movement.");
            var point = new ScenePoint(x, y);
            var collision = scenes.GetMap(role.BossMap)?.Collision ?? throw new InvalidDataException("Current collision unavailable.");
            var moveBefore = role.CaptureBossHealth();
            Require(LocalSceneRegistry.ValidPosition(point) && !collision.IsBlocked(point)
                && !collision.ClipMove(moveBefore.Position, point).Blocked
                && BossDistanceSquared(moveBefore.Position, point) > .25f,
                "Choose a distinct directly reachable current-map point; no teleport/path or collision fallback.");
            if (cancellationOnly)
            {
                result = await ProbeRetainedPreparationMovementCancellation(role, resources, point, wire,
                    label => phase = label, value => target = value, Save, mapLog, evidence);
                await Save("outcome.json", result);
            }
            else
            {
                phase = "owner-real-move-before-birth";
                var moveAt = Stopwatch.GetTimestamp();
                using (var movement = new CancellationTokenSource(TimeSpan.FromSeconds(45)))
                    await role.MoveBossTacticalPoint(point, phase, movement.Token);
                await Task.Delay(1000); // finite local settle tactic before any original source is born
                await Save("owner-movement.json", new { Before = moveBefore, Requested = point, After = role.CaptureBossHealth(),
                    StartedAt = moveAt, Frames = wire.Where(f => f.At >= moveAt
                        && f.Opcode is SceneEntityPackets.MoveMessage or MovementPackets.PositionAcknowledgementMessage).ToArray(),
                    Boundary = "Only the existing public native Move/own-arrival path before source birth. No movement input occurs after birth." });
                phase = "single-original-pet-birth";
                var summonAt = Stopwatch.GetTimestamp();
                await role.ChangeEidolonNative(plan.Slot, true, eidolons.GetSummonCooldownTenths());
                await ObserveUntil(() => role.eidolonNativeActors.Count == 1, "Original Eidolon birth absent.", 20000);
                binding = BindBossEidolon(role, plan, roster.ReadOwner(character), wire.ToArray(), summonAt);
                await SendBossEidolonControl(role, binding, phase, 2, null, wire, stanceControls);
                foreach (var operation in plan.CommandActions.Keys.Order()) await Command(operation, 0, 0);
                await Task.Delay(checked((int)Math.Ceiling((appearance.Greeting?.Duration.TotalMilliseconds ?? 0) + 1000)));
                CheckCapture();
                var petBirth = binding.Birth;
                var petPoint = BirthPoint(petBirth);
                Require(NoMovement(binding.Native.Actor, petBirth.At, Stopwatch.GetTimestamp()),
                    "The original pet moved after birth; do not substitute a rounded stop or respawn it.");
                phase = "single-public-target-birth";
                target = await role.SpawnNaturalBoss(47941); // existing generic public GM birth codec; this is not a Boss battle
                await ObserveUntil(() => role.bossNativeActors.TryGetValue(target, out var value) && value.Hp > 0,
                    "Original target has no actual positive HP birth.", 20000);
                var targetBirths = wire.Where(f => f.Opcode == SceneEntityPackets.SpawnMessage && Actor(f) == target).ToArray();
                Require(targetBirths.Length == 1, "Target source has ambiguous birth snapshots.");
                var targetBirth = targetBirths.Single(); var targetPoint = BirthPoint(targetBirth);
                Require(SameBits(petPoint, targetPoint) && NoMovement(binding.Native.Actor, petBirth.At, targetBirth.At)
                    && NoMovement(checked((uint)character.Id), petBirth.At, targetBirth.At),
                    "Pet/target float births or unmodified owner/source position differ; no geometry repair or new source.");
                await Save("float-birth-proof.json", new { Binding = binding, PetBirth = petBirth, TargetBirth = targetBirth,
                    PetPosition = petPoint, TargetPosition = targetPoint, SameFloatBits = true,
                    NoIntermediatePositionInput = true, Boundary = "Two actual float S36124 births at the unchanged owner's real position; not quantized stop equality." });
                phase = "one-public-manual-line-cast";
                await SendBossEidolonControl(role, binding, phase, 3, null, wire, stanceControls);
                var beforeTarget = role.bossNativeActors[target];
                var sent = Stopwatch.GetTimestamp();
                await Command(101, 2, target);
                await ObserveUntil(() => Actions(sent).Length > 0, "The original manual request produced no matching cast.", 20000);
                var first = Actions(sent).First();
                var actionPacket = Convert.FromHexString(first.Hex);
                var actualAim = new ScenePoint(BitConverter.UInt32BitsToSingle(BinaryPrimitives.ReadUInt32LittleEndian(actionPacket.AsSpan(28))),
                    BitConverter.UInt32BitsToSingle(BinaryPrimitives.ReadUInt32LittleEndian(actionPacket.AsSpan(32))));
                Require(SameBits(actualAim, petPoint) && SameBits(actualAim, targetPoint)
                    && NoMovement(binding.Native.Actor, petBirth.At, first.At) && NoMovement(target, targetBirth.At, first.At),
                    "The exact new cast has no unchanged float-birth/Aim zero-direction proof.");
                var endAt = checked(first.At + (long)Math.Ceiling((action.End.TotalMilliseconds + 1000) * Stopwatch.Frequency / 1000d));
                while (Stopwatch.GetTimestamp() < endAt) { CheckCapture(); await Task.Delay(25); }
                var ended = Stopwatch.GetTimestamp();
                var observed = wire.Where(f => f.At >= sent && f.At <= ended).ToArray();
                var sourceResults = observed.Where(f => f.Opcode == SkillResultPackets.Message)
                    .Select(f => (Frame: f, Result: WhipReadDamage(Convert.FromHexString(f.Hex))))
                    .Where(v => v.Result is { } r && r.Source == binding.Native.Actor && r.Target == target && r.Skill == skill).ToArray();
                var positive = sourceResults.Where(v => IsPositiveBossPetDamage(v.Result!)).ToArray();
                var foreign = observed.Where(f => f.Opcode == SkillResultPackets.Message)
                    .Select(f => WhipReadDamage(Convert.FromHexString(f.Hex))).OfType<WhipWireResult>()
                    .Where(r => r.Target == target && r.Source != binding.Native.Actor && IsPositiveBossPetDamage(r)).ToArray();
                var effectHp = observed.Where(f => f.Opcode == MeleeAttributeResultPackets.Message)
                    .Select(ReadBossEidolonHealth).OfType<BossEidolonHealth>().Where(v => v.Target == target && v.Delta != 0).ToArray();
                var afterTarget = role.bossNativeActors[target];
                var directDamage = positive.Sum(v => (long)v.Result!.Value);
                var expectedLoss = directDamage - effectHp.Where(v => v.Source == binding.Native.Actor).Sum(v => v.Delta);
                var actualLoss = beforeTarget.Hp - afterTarget.Hp;
                var allHpDelta = observed.Where(f => f.Opcode is ActorStatePackets.PropertyDeltaMessage or MeleeAttributeResultPackets.Message)
                    .Sum(f => NativeProbeHpDelta([Convert.FromHexString(f.Hex)], target));
                var hitCoverage = action.Hits.Select(hit => positive.Count(v => Math.Abs(
                    Stopwatch.GetElapsedTime(first.At, v.Frame.At).TotalMilliseconds - hit.TotalMilliseconds) <= 500)).ToArray();
                var failures = wire.Where(IsBossEidolonControlFailure).ToArray();
                mapLog.Refresh();
                await mapLog.Save(Path.Combine(evidence, "map-cast-append.log"));
                var sourceIdentity = new Regex(@"\b(?:source|actor)=(?:0x" + binding.Native.Actor.ToString("X8", CultureInfo.InvariantCulture)
                    + "|" + binding.Native.Actor.ToString(CultureInfo.InvariantCulture) + @")\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
                var sourceDiagnostics = (await File.ReadAllLinesAsync(Path.Combine(evidence, "map-cast-append.log")))
                    .Where(line => sourceIdentity.IsMatch(line)
                        && (line.Contains("aborted", StringComparison.OrdinalIgnoreCase) || line.Contains("deferred", StringComparison.OrdinalIgnoreCase))).ToArray();
                result = new { Character = character.Id, Binding = binding, Target = target, PetBirth = petBirth, TargetBirth = targetBirth,
                    FirstAction = first, ActualAim = actualAim, SourceResults = sourceResults.Select(v => new { v.Frame, v.Result }).ToArray(),
                    PositiveHitCount = positive.Length, HitCoverage = hitCoverage, EffectHp = effectHp, ForeignDirectResults = foreign,
                    BeforeTarget = beforeTarget, AfterTarget = afterTarget, DirectDamage = directDamage, ExpectedHpLoss = expectedLoss,
                    ActualHpLoss = actualLoss, AllHpDelta = allHpDelta, Controls = controls.ToArray(), StanceControls = stanceControls.ToArray(),
                    ControlFailures = failures, SourceDiagnostics = sourceDiagnostics, MapLog = mapLog.Snapshot(),
                    ExactFloatBirthBitsMatched = SameBits(petPoint, targetPoint),
                    SourceAndTargetHadNoMovement = NoMovement(binding.Native.Actor, petBirth.At, ended) && NoMovement(target, targetBirth.At, ended),
                    OwnerHadNoMovementAfterBirth = NoMovement(checked((uint)character.Id), petBirth.At, ended),
                    AimFloatBitsMatchedOriginalBirths = SameBits(actualAim, petPoint) && SameBits(actualAim, targetPoint),
                    Boundary = "Actual public manual queue through the existing owned dispatcher. Three geometry proofs are separate; no raw Origin field is invented. Native graphical/official-formula acceptance and Boss count are excluded." };
                await Save("outcome.json", result);
                Require(Actions(sent).Length == 1 && sourceResults.Length == action.Hits.Count && positive.Length == action.Hits.Count
                    && hitCoverage.All(count => count == 1) && foreign.Length == 0 && failures.Length == 0
                    && sourceDiagnostics.Length == 0 && effectHp.All(v => v.Source == binding.Native.Actor)
                    && actualLoss > 0 && actualLoss == expectedLoss && allHpDelta == -actualLoss
                    && NoMovement(binding.Native.Actor, petBirth.At, ended) && NoMovement(target, targetBirth.At, ended)
                    && NoMovement(checked((uint)character.Id), petBirth.At, ended)
                    && role.BossOwnHp > 0 && role.eidolonNativeActors.ContainsKey(binding.Native.Actor),
                    "Original source/cast/hit/end/HP closure or stable geometry failed; no retry/source replacement/forced hit.");
            }
        }
        catch (Exception failure) when (failure is not OutOfMemoryException) { primary = failure; }
        finally
        {
            try { await role.Close(); } catch (Exception failure) when (failure is not OutOfMemoryException) { cleanup = failure; }
            foreach (var tap in taps) tap.Dispose();
            try
            {
                await WaitReleased(roster.Target, character);
                var released = roster.ReadOwner(character);
                var confirmed = HasConfirmedArchiveRelease(roster.Target, character) && !released.OwnerPresent
                    && released.LeaseUntilUtcMs == 0 && (admitted is null || released.OwnerEpoch == admitted.OwnerEpoch);
                await Save("release.json", new { Before = beforeOwner, Admitted = admitted, Released = released, Confirmed = confirmed, Retained = true });
                Require(confirmed, "Original exact owner release has no real Confirmed closure.");
            }
            catch (Exception failure) when (failure is not OutOfMemoryException) { cleanup ??= failure; }
            await Save("frames.json", new { Frames = wire.ToArray(), CaptureErrors = captureErrors.ToArray() });
            try
            {
                mapLog.Refresh(); await mapLog.Save(Path.Combine(evidence, "map-whole-append.log"));
                await Save("map-capture.json", mapLog.Snapshot());
                var faultActors = new HashSet<uint> { checked((uint)character.Id) };
                if (target != 0) faultActors.Add(target);
                if (binding is not null) faultActors.Add(binding.Native.Actor);
                Require(captureErrors.IsEmpty && wire.Count < 20000 && mapLog.FaultLines(faultActors).Length == 0,
                    "This retained owner has an actual shared Map fault; preserve the original outcome.");
            }
            catch (Exception failure) when (failure is not OutOfMemoryException) { cleanup ??= failure; }
            await Save("result.json", new { Passed = primary is null && cleanup is null && result is not null,
                PrimaryFailure = primary?.ToString(), CleanupFailure = cleanup?.ToString(), Outcome = result, Retained = true,
                Boundary = "No account/character/inventory reset or target deletion. A later run must use a new evidence path; this failed cast is never backfilled." });
        }
        if (primary is not null || cleanup is not null) throw new InvalidDataException("Original zero-direction reproduction failed; evidence retained.", primary ?? cleanup);

        static async Task Healthy()
        {
            using var response = await http.GetAsync("/health");
            using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            Require(response.IsSuccessStatusCode && body.RootElement.GetProperty("status").GetString() == "ready",
                "Shared fleet is not Ready; preserve evidence and stop this dependent probe.");
        }
        async Task Save(string name, object value)
        {
            await using var output = new FileStream(Path.Combine(evidence, name), FileMode.CreateNew, FileAccess.Write, FileShare.Read);
            await JsonSerializer.SerializeAsync(output, value, new JsonSerializerOptions { WriteIndented = true });
        }
        static uint Actor(BossNativeFrame frame) => Convert.FromHexString(frame.Hex) is { Length: >= 6 } packet
            ? BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(2)) : 0;
        static ScenePoint BirthPoint(BossNativeFrame f)
        {
            var p = Convert.FromHexString(f.Hex);
            Require(f.Opcode == SceneEntityPackets.SpawnMessage && p.Length >= 17, "Not an original float spawn frame.");
            return new(BitConverter.UInt32BitsToSingle(BinaryPrimitives.ReadUInt32LittleEndian(p.AsSpan(9))),
                BitConverter.UInt32BitsToSingle(BinaryPrimitives.ReadUInt32LittleEndian(p.AsSpan(13))));
        }
        static bool SameBits(ScenePoint a, ScenePoint b) => BitConverter.SingleToUInt32Bits(a.X) == BitConverter.SingleToUInt32Bits(b.X)
            && BitConverter.SingleToUInt32Bits(a.Y) == BitConverter.SingleToUInt32Bits(b.Y);
        bool NoMovement(uint actor, long start, long end) => !wire.Any(f => f.At >= start && f.At <= end
            && f.Opcode is SceneEntityPackets.MoveMessage or MovementPackets.PositionAcknowledgementMessage && Actor(f) == actor);
        void CheckCapture()
        {
            Require(captureErrors.IsEmpty && wire.Count < 20000, "Original native capture errored or exceeded its finite frame bound.");
            Require(role.BossOwnHp > 0, "The actual owner died; no GM heal/revival.");
        }
        async Task ObserveUntil(Func<bool> ready, string message, int milliseconds)
        {
            var start = Stopwatch.GetTimestamp();
            while (!ready()) { CheckCapture(); Require(Stopwatch.GetElapsedTime(start).TotalMilliseconds < milliseconds, message); await Task.Delay(10); }
            CheckCapture();
        }
        BossNativeFrame[] Actions(long start) => wire.Where(f => f.At >= start && f.Opcode == MonsterSkillEventPackets.ActionMessage
            && Convert.FromHexString(f.Hex) is { Length: >= 36 } p && BinaryPrimitives.ReadUInt32LittleEndian(p.AsSpan(8)) == binding!.Native.Actor
            && BinaryPrimitives.ReadUInt16LittleEndian(p.AsSpan(6)) == skill
            && BinaryPrimitives.ReadUInt32LittleEndian(p.AsSpan(24)) == target).OrderBy(f => f.At)
            .DistinctBy(f => BinaryPrimitives.ReadUInt32LittleEndian(Convert.FromHexString(f.Hex).AsSpan(2))).ToArray();
        async Task Command(ushort operation, uint mode, uint target)
        {
            var statusFrame = wire.Where(f => f.At >= binding!.SummonRequestedAt && f.Opcode == EidolonPackets.AttributeMessage)
                .Where(f => Convert.FromHexString(f.Hex) is { Length: >= 10 } p
                    && BinaryPrimitives.ReadUInt16LittleEndian(p.AsSpan(2)) == plan.Slot
                    && BinaryPrimitives.ReadUInt16LittleEndian(p.AsSpan(4)) == 3).OrderBy(f => f.At).Last();
            var statusReader = new PacketReader(Convert.FromHexString(statusFrame.Hex));
            statusReader.U16(); statusReader.U16(); statusReader.U16(); var status = statusReader.U32(); statusReader.String(); statusReader.End();
            Require(status == 1 && plan.CommandActions.ContainsKey(operation), "Original active slot/current operation lost.");
            var request = new PacketWriter(EidolonRequests.CommandMessage).U16(plan.Slot).U16(operation).U32(target).U32(mode).Byte(checked((byte)status)).Build();
            var at = Stopwatch.GetTimestamp();
            var sent = false; string? error = null;
            try { await role.PartyWire.Send(request); sent = true; }
            catch (Exception failure) when (failure is not OutOfMemoryException) { error = failure.ToString(); throw; }
            finally
            {
                controls.Enqueue(new { At = at, operation, mode, target, StatusSource = statusFrame,
                    OutgoingHex = Convert.ToHexString(request), Sent = sent, Error = error,
                    Boundary = "Actual native manual/automatic configuration attempt; S2962 is the status source, not an ACK or hit proof." });
            }
        }
    }

    private static async Task<object> ProbeRetainedPreparationMovementCancellation(Role role,
        ClientResourceCatalog resources, ScenePoint destination, ConcurrentQueue<BossNativeFrame> wire,
        Action<string> phase, Action<uint> bindTarget, Func<string, object, Task> save, BossMapLogCapture mapLog, string evidence)
    {
        const ushort requested = 52301;
        const string expectedCause = "skill-preparation-interrupted-by-native-movement";
        var skills = new ClientSkillCatalog(resources);
        var variables = new ClientSpellVariableCatalog(resources);
        var definition = skills.GetByClientId(requested) ?? throw new InvalidDataException("Current retained Bow preparation definition is absent.");
        await Wait(() => role.partyLearned.GetValueOrDefault(requested) > 0,
            "The actual retained owner did not register the existing Bow preparation.", 15000);
        var shape = PlanRemainingProfessionInputs(resources, skills, variables, checked((uint)role.Character.ClassId),
            role.partyLearned, new HashSet<ushort> { requested }, [definition]).Single(value => value.Skill == requested);
        Require(shape.InputSupported && shape.InputKind == "held-full-key-up" && shape.TargetMode == 4,
            "The original native registration no longer has the qualified held target input shape.");
        var timing = sharedBossCastTiming.Value.Get(role, definition);
        Require(!timing.Actionless && timing.PreparationMilliseconds > 0 && timing.EndMilliseconds > 0,
            "This negative probe requires the actual current preparation and complete source End timeline.");
        await role.WaitNativeProbeCooldown(definition);
        phase("movement-cancel/one-public-target-birth");
        var target = await role.SpawnNaturalBoss(47941);
        bindTarget(target);
        await Wait(() => role.bossNativeActors.TryGetValue(target, out var actor) && actor.Hp > 0,
            "Original negative-probe target has no positive native HP.", 20000);
        Require(role.eidolonNativeActors.IsEmpty, "The cancellation admission must not contain an active pet or replace its source.");
        var beforeTarget = role.bossNativeActors[target];
        var beforeOwner = role.CaptureBossHealth();
        var inputs = new List<RemainingNativeInput>();
        await role.SelectPartyTarget(target);
        phase("movement-cancel/one-native-held-input");
        var main = await Send(new PacketWriter(CombatRequests.TargetedSkillMessage).U16(requested).U32(target).U16(0).Build(),
            "one-held-key-down");
        BossNativeFrame? preparation = null, acknowledged = null, cancelled = null;
        RemainingNativeInput? move = null, keyUp = null;
        ScenePoint? actualPoint = null;
        var heldPending = true;
        Exception? inputFailure = null;
        long observationEnd = 0;
        try
        {
            await Wait(() => (preparation = Window().FirstOrDefault(f => f.Opcode == SkillCastPackets.StartMessage
                && Convert.FromHexString(f.Hex) is { Length: 14 } packet
                && BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(2)) == requested
                && BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(8)) == target
                && BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(4)) > 0 && packet[12] != 0)) is not null,
                "The one original held request did not publish accepted preparation.", 5000);
            var acceptedPacket = Convert.FromHexString(preparation!.Hex);
            var tenths = BinaryPrimitives.ReadUInt32LittleEndian(acceptedPacket.AsSpan(4));
            Require(tenths is > 0 and <= 300 && tenths * 100 == timing.PreparationMilliseconds,
                "Actual accepted preparation differs from its complete current source timing.");
            var preparationDeadline = checked(preparation.At + (long)Math.Ceiling(tenths * .1d * Stopwatch.Frequency));
            Require(Stopwatch.GetTimestamp() < preparationDeadline && role.BossOwnHp > 0
                && role.bossNativeActors[target].Hp == beforeTarget.Hp,
                "The original preparation was no longer live before movement; no replacement input.");
            phase("movement-cancel/one-native-move");
            // One ordinary C movement input, using the same codec as MoveCombatPoint.
            // The caller qualified the current collision/direct segment before key-down.
            // This negative case does not retry a refused move or assign actor position.
            move = await Send(new PacketWriter(MovementRequests.MoveMessage)
                .U32(BitConverter.SingleToUInt32Bits(destination.X)).U32(BitConverter.SingleToUInt32Bits(destination.Y))
                .U32(BitConverter.SingleToUInt32Bits(destination.X)).U32(BitConverter.SingleToUInt32Bits(destination.Y))
                .U16(0).U16(0).U16(0).U32(0).Build(), "one-real-movement-during-preparation");
            await Wait(() => (acknowledged = Window().FirstOrDefault(f => f.At >= move.At
                && f.Opcode == MovementPackets.PositionAcknowledgementMessage
                && Convert.FromHexString(f.Hex) is { Length: 14 } packet
                && BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(2)) == role.Character.Id)) is not null,
                "The one original movement has no real own acknowledgement.", 5000);
            var ack = Convert.FromHexString(acknowledged!.Hex);
            actualPoint = new ScenePoint(BitConverter.ToSingle(ack, 6), BitConverter.ToSingle(ack, 10));
            Require(acknowledged.At < preparationDeadline && BossDistanceSquared(actualPoint.Value, destination) < .0001f
                && BossDistanceSquared(beforeOwner.Position, actualPoint.Value) > .25f,
                "The actual move was refused, unchanged, late or did not reach its collision-qualified destination.");
            await Wait(() => (cancelled = Window().FirstOrDefault(f => f.Opcode == SkillCastPackets.CancellationMessage
                && Convert.FromHexString(f.Hex) is { Length: 9 } packet
                && BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(2)) == role.Character.Id
                && BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(6)) == requested && packet[8] != 10)) is not null,
                "Accepted movement did not produce the original pending cast cancellation.", 5000);
            Require(cancelled!.At >= move.At && cancelled.At < preparationDeadline,
                "Original cancellation was not observed after this move within its actual preparation window.");
        }
        catch (Exception failure) when (failure is not OutOfMemoryException) { inputFailure = failure; }
        finally
        {
            // Closes only the already-sent held input. It never begins a second cast.
            if (heldPending)
            {
                try
                {
                    keyUp = await Send(new PacketWriter(CombatRequests.ReleasePreparationMessage).Build(), "original-input-key-up");
                    heldPending = false;
                }
                catch (Exception failure) when (failure is not OutOfMemoryException) { inputFailure ??= failure; }
            }
            try
            {
                var finish = checked(main.At + (long)Math.Ceiling(timing.SourceObservationMilliseconds * Stopwatch.Frequency / 1000d));
                if (preparation is not null)
                    finish = Math.Max(finish, checked(preparation.At
                        + (long)Math.Ceiling(timing.SourceObservationMilliseconds * Stopwatch.Frequency / 1000d)));
                while (Stopwatch.GetTimestamp() < finish) { Alive(); await Task.Delay(10); }
                observationEnd = Stopwatch.GetTimestamp();
            }
            catch (Exception failure) when (failure is not OutOfMemoryException) { inputFailure ??= failure; observationEnd = Stopwatch.GetTimestamp(); }
            await save("movement-cancel-inputs.json", new { Shape = shape, Timing = timing, Main = main, Preparation = preparation,
                Move = move, Acknowledgement = acknowledged, ActualPoint = actualPoint, Cancelled = cancelled, KeyUp = keyUp,
                Inputs = inputs.ToArray(), InputFailure = inputFailure?.ToString(), ObservationEnd = observationEnd });
        }
        mapLog.Refresh();
        await mapLog.Save(Path.Combine(evidence, "map-cancel-append.log"));
        var logLines = await File.ReadAllLinesAsync(Path.Combine(evidence, "map-cancel-append.log"));
        var diagnostic = new Regex(@"local targeted skill aborted: skill=" + requested + @", cast=(?<cast>\d+), source=0x"
            + checked((uint)role.Character.Id).ToString("X8", CultureInfo.InvariantCulture) + @", target=0x"
            + target.ToString("X8", CultureInfo.InvariantCulture) + @", reason=(?<reason>[^\s]+)$", RegexOptions.CultureInvariant);
        var diagnoses = logLines.Select(line => (Line: line, Match: diagnostic.Match(line))).Where(value => value.Match.Success)
            .Select(value => new { value.Line, Cast = uint.Parse(value.Match.Groups["cast"].Value, CultureInfo.InvariantCulture),
                Reason = value.Match.Groups["reason"].Value }).ToArray();
        var frames = Window().Where(f => f.At <= observationEnd).ToArray();
        var actions = frames.Where(f => f.Opcode == SkillCastPackets.ActionMessage && Convert.FromHexString(f.Hex) is { Length: >= 12 } packet
            && BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(6)) == target
            && BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(10)) == requested).ToArray();
        var results = frames.Where(f => f.Opcode == SkillResultPackets.Message)
            .Select(f => WhipReadDamage(Convert.FromHexString(f.Hex))).OfType<WhipWireResult>()
            .Where(r => r.Source == role.Character.Id && r.Target == target && r.Skill == requested).ToArray();
        var failures = frames.Where(f => f.Opcode == RequestFailurePackets.FailureMessage).ToArray();
        var hpDelta = frames.Where(f => f.Opcode is ActorStatePackets.PropertyDeltaMessage or MeleeAttributeResultPackets.Message)
            .Sum(f => NativeProbeHpDelta([Convert.FromHexString(f.Hex)], target));
        var afterTarget = role.bossNativeActors[target];
        var outcome = new { Character = role.Character.Id, Target = target, Shape = shape, Timing = timing,
            BeforeOwner = beforeOwner, Destination = destination, ActualPoint = actualPoint,
            BeforeTarget = beforeTarget, AfterTarget = afterTarget, Main = main, Preparation = preparation, Move = move,
            Acknowledgement = acknowledged, Cancelled = cancelled, KeyUp = keyUp, Diagnoses = diagnoses,
            Actions = actions, Results = results, Failures = failures, HpDelta = hpDelta, ObservationEnd = observationEnd,
            InputFailure = inputFailure?.ToString(), MapLog = mapLog.Snapshot(),
            Boundary = "One retained owner/current learned held request, real accepted preparation, one collision-qualified native movement/own ACK and cancellation, then complete original preparation/hit/End/gate observation. The native cancellation has no typed cause; exact original Map cast diagnostic supplies it. No new attempt, source replacement, actor/HP assignment, pet, target deletion or Boss count. C204 remains its original unclassified diagnostic." };
        await save("movement-cancel-observation.json", outcome);
        Require(inputFailure is null && preparation is not null && move is not null && acknowledged is not null && cancelled is not null
            && keyUp is not null && keyUp.At > cancelled.At && diagnoses.Length == 1 && diagnoses[0].Reason == expectedCause
            && actions.Length == 0 && results.Length == 0 && failures.Length == 0 && hpDelta == 0
            && afterTarget.Hp == beforeTarget.Hp && afterTarget.Hp > 0 && role.BossOwnHp > 0,
            "The original preparation/movement/cancellation cause or complete no-action/unchanged-target proof failed; no retry.");
        return outcome;

        BossNativeFrame[] Window() => wire.Where(f => f.Observer == role.Character.Id && f.At >= main.At).ToArray();
        void Alive() => Require(role.BossOwnHp > 0 && wire.Count < 20000, "The original real owner/capture was not stable.");
        async Task Wait(Func<bool> ready, string message, int milliseconds)
        {
            var started = Stopwatch.GetTimestamp();
            while (!ready()) { Alive(); Require(Stopwatch.GetElapsedTime(started).TotalMilliseconds < milliseconds, message); await Task.Delay(5); }
            Alive();
        }
        async Task<RemainingNativeInput> Send(byte[] packet, string label)
        {
            var input = new RemainingNativeInput(label, Stopwatch.GetTimestamp(), DateTimeOffset.UtcNow, Convert.ToHexString(packet));
            inputs.Add(input); await role.PartyWire.Send(packet); return input;
        }
    }
}
