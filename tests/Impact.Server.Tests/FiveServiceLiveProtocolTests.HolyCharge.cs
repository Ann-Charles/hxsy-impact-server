using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Impact.Server.Domain;
using Impact.Server.Persistence;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Protocol;

internal static partial class FiveServiceLiveProtocolTests
{
    private sealed record HolyProbeAction(uint Cast, ushort Skill, long At, string Hex);
    private sealed record HolyProbeCharge(long At, int Value, string Hex);

    // Existing2967 only. Current C59811/C44639/movement and S8034 are
    // independent native evidence; no fixture, charge mutation or fake owner.
    internal static async Task HolySwordCharge()
    {
        var resources = Resources(); var skills = new ClientSkillCatalog(resources);
        var assembly = ReadBossAssemblyPoint();
        var variables = new ClientSpellVariableCatalog(resources); var targeted = new ClientTargetedSkillCatalog(resources);
        var requestedText = Environment.GetEnvironmentVariable("HXSY_HOLY_CHARGE_SKILL");
        Require(ushort.TryParse(requestedText, NumberStyles.None, CultureInfo.InvariantCulture, out var requested),
            "HXSY_HOLY_CHARGE_SKILL must explicitly name one currently granted selector8 master; no hidden variant registration.");
        var master = skills.GetByClientId(requested) ?? throw new InvalidDataException("Requested current master absent.");
        var variable = variables.GetByClientId(requested);
        Require(master.ClassMask == 4096 && master.Kind is 2 or 18 && master.Targeting?.TargetMode == 4
            && variable is { DefinitionSelectorRaw: 8, Variables.Count: 1 } && variable.Variables.TryGetValue(1, out var vector)
            && vector.Count == 1 && vector[0] is > 0 and <= ushort.MaxValue,
            "Requested source is not a complete current targeted holy held family.");
        var burstId = checked((ushort)variable!.First(1)!.Value);
        var selectedModes = (Environment.GetEnvironmentVariable("HXSY_HOLY_CHARGE_MODES") ?? "direct,short,full,cancel")
            .Split(',', StringSplitOptions.RemoveEmptyEntries);
        Require(selectedModes.Length is >= 1 and <= 4 && selectedModes.Distinct().Count() == selectedModes.Length
            && selectedModes.All(m => m is "direct" or "short" or "full" or "cancel"), "Select unique direct/short/full/cancel cases.");
        var evidence = Path.GetFullPath(Environment.GetEnvironmentVariable("HXSY_HOLY_CHARGE_EVIDENCE")
            ?? "work/logs/20261018/holy-charge-" + DateTimeOffset.UtcNow.ToString("HHmmss"));
        Directory.CreateDirectory(evidence);
        var mapPath = Path.GetFullPath(Environment.GetEnvironmentVariable("HXSY_HOLY_CHARGE_MAP_LOG")
            ?? throw new InvalidOperationException("HXSY_HOLY_CHARGE_MAP_LOG must identify the actual current Map stdout."));
        Require(File.Exists(mapPath), "Actual deployed Map stdout absent.");
        var mapStart = new FileInfo(mapPath).Length;
        (string Name, string Key)[] names = [("剑盾", "shield"), ("小竖琴", "harp"), ("双手杖", "staff"),
            ("法书", "book"), ("魔枪", "lance"), ("圣剑", "holy")];
        var professions = names.Select(n => (Mask: skills.Classes.Single(c => c.Name == n.Name).ClassMask, n.Key, Name: "组测" + n.Name)).ToArray();
        await using var roster = new PersistentCombatRoster(Directory.GetCurrentDirectory(), 1, professions,
            "six-profession-party-experts60", readExistingOnly: true);
        var member = roster.LoadExisting().Single(m => m.Character.ClassId == 4096);
        Require(member.Character.Id == 2967, "Reuse the exact retained Holy2967 identity.");
        var before = roster.ReadOwner(member.Character); Require(!before.OwnerPresent, "Do not replace an existing live owner.");
        var progress = new CharacterProgressStore(roster.Target); var saved = progress.GetOrCreate(member.Character);
        var branch = short.TryParse(Environment.GetEnvironmentVariable("HXSY_HOLY_CHARGE_BRANCH"), out var configured) ? configured : saved.WeaponExpert.SelectedBranch;
        Require(branch is 0 or 1 && saved.WeaponExpert.Weapons.TryGetValue(saved.ClassMask, out var branches)
            && branches[branch].Level >= 60, "Use one retained legitimate left/right60 branch; do not manufacture experience.");
        var expert = new ClientWeaponExpertEffectCatalog(resources).Project(saved with {
            WeaponExpert = saved.WeaponExpert with { SelectedBranch = branch } },
            new PlayerAttributeFactory(checked((uint)member.Character.Id), PlayerAttributeMacroFactory.QualifiedDefinitions));
        var role = new Role(member.Character, member.Account, member.Password);
        var frames = new ConcurrentQueue<ShieldProbeFrame>(); var inputs = new ConcurrentQueue<ShieldProbeInput>();
        var charges = new ConcurrentQueue<HolyProbeCharge>(); var nativeActions = new ConcurrentQueue<HolyProbeAction>();
        var cases = new List<object>(); var receipts = new List<PartyCastReceipt>(); var targets = new List<uint>();
        var results = new Dictionary<string, bool>(); var phase = "holy-charge/admission"; NativePacketObservation? tap = null;
        Exception? primary = null; Exception? cleanup = null; var completed = false;
        string[] ownerClockFaults = [];
        role.bossExpectedTemplates = new HashSet<uint> { 47941 };
        role.onZoneOpened = native =>
        {
            role.ResetPartyView(); role.ResetBookStaffHarpNative(); role.bossNativeActors.Clear(); role.eidolonNativeActors.Clear();
            tap = native.Observe(packet =>
            {
                role.ObservePartyRegistration(packet, resources); role.ObservePartyActor(packet);
                role.ObserveWhipResource(packet); role.ObserveBookStaffHarpNative(packet);
                role.ObserveBossNative(packet); role.ObserveEidolonNative(packet);
                var at = Stopwatch.GetTimestamp(); var id = Id(packet); var hex = Convert.ToHexString(packet);
                frames.Enqueue(new(at, id, hex));
                if (id == CharacterResourcePackets.ClassResourceMessage && packet.Length == 10
                    && BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(2)) == 4096)
                    charges.Enqueue(new(at, checked((int)BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(6))), hex));
                if (ReadHolyAction(packet, at) is { } action) nativeActions.Enqueue(action);
                if (id == RequestFailurePackets.FailureMessage) native.AcknowledgeExpectedFailure(packet);
                return false;
            }, 1);
        };
        try
        {
            await Healthy(); await role.Connect(initializeGm: false);
            var admitted = roster.ReadOwner(member.Character);
            Require(admitted.OwnerPresent && admitted.OwnerEpoch == before.OwnerEpoch + 1,
                "Holy admission did not acquire the exact next real owner epoch.");
            Require(role.BossMap == 3 && role.BossOwnHp > 0 && role.eidolonNativeActors.IsEmpty,
                "Probe requires a living map3 owner with no active pet; no GM revival/health/recall input.");
            if (assembly is { } isolatedPoint)
            {
                var beforeMove = role.CaptureBossHealth();
                await role.ReturnToPartyBoss(isolatedPoint);
                await Write("assembly.json", new { Requested = isolatedPoint, Before = beforeMove,
                    After = role.CaptureBossHealth(),
                    Boundary = "Optional HXSY_BOSS_ASSEMBLY_X/Y uses the common real owner Move/own S65238 arrival before any fresh target. Existing controlled Bosses retained; no GM relocation, HP repair or claimed travelled route." });
            }
            role.partyExpectedGrants = expert.GrantedSkills; role.partyExpectedSwaps = expert.SwappedSkills;
            if (saved.WeaponExpert.SelectedBranch != branch) await role.SelectWhipExpert(branch);
            await WaitWhipNativeGrants(role.partyLearned, expert.GrantedSkills, expert.SwappedSkills);
            await Wait(() => role.partyLearned.GetValueOrDefault(requested) > 0, "Requested held master has no actual native grant.");
            var rank = role.partyLearned[requested];
            var normal = targeted.Get(requested, rank, out var reason) ?? throw new InvalidDataException(reason);
            var burst = targeted.Get(burstId, rank, out reason) ?? throw new InvalidDataException(reason);
            Require(normal.TargetMode == 4 && burst.TargetMode == normal.TargetMode && burst.Kind == normal.Kind
                && burst.WeaponMask == normal.WeaponMask && normal.Damage.Attribute is >= 0 and <= 6
                && burst.Damage.Attribute is >= 0 and <= 6, "Current variant lineage/input/damage differs.");
            Require(new ClientPlayerSkillTimingCatalog(resources).TryCreatePreparation(member.Character.Appearance, master,
                out var preparation, out reason), reason ?? "Current master preparation unavailable.");
            var prepareMs = checked(preparation!.Tenths * 100); Require(prepareMs > 50 && prepareMs <= 30000,
                "Preparation cannot provide a bounded25ms short-release observation.");
            var normalTiming = Timing(normal); var burstTiming = Timing(burst);
            var programs = new CurrentSkillEffectCatalog(resources);
            var roots = normal.EffectIds.Concat(burst.EffectIds).Distinct().ToArray();
            Require(roots.All(id => programs.Programs.Get(id).Program is { Gaps.Count: 0 }), "A current root graph is incomplete.");
            await Write("setup.json", new { Persistent = true, Retained = true, member.Character.Id, member.Character.AccountId,
                Before = before, Admitted = admitted, Branch = branch, Saved = saved, Requested = master, Variables = variable,
                ActualNativeRegistered = rank, Normal = normal, Burst = burst, Preparation = preparation,
                NormalTiming = normalTiming, BurstTiming = burstTiming, ExpectedModes = selectedModes,
                ActualGrants = role.partyLearned.ToArray(), ExpertGrants = expert.GrantedSkills, ExpertSwaps = expert.SwappedSkills,
                RootPrograms = roots.Select(id => { var p = programs.Programs.Get(id).Program!; return new {
                    p.Definition, p.Gaps, Once = p.Once.Select(c => c.GetType().Name), End = p.End.Select(c => c.GetType().Name),
                    Periodic = p.PeriodicCommands.Select(c => c.GetType().Name) }; }),
                resources.GameSha256, resources.PackageIndexSha256,
                Protocol = new { Targeted = CombatRequests.TargetedSkillMessage, Direct = CombatRequests.DirectReleaseFlag,
                    Release = CombatRequests.ReleasePreparationMessage, Cancel = MovementRequests.MoveMessage,
                    Charge = CharacterResourcePackets.ClassResourceMessage, ShortDelayAfterNativePreparationMs = 25 },
                Boundary = "Current public input/lifecycle candidate only. Formula rank is the actual native registered value used to read this source timeline; active runtime formula/effect modifiers remain authoritative. No official multiplier, graphical hold UI, leap animation, mapwide stability or all-profession PASS." });

            foreach (var mode in selectedModes)
            {
                phase = "holy-charge/" + mode;
                await Healthy(); Require(role.BossOwnHp > 0, "Actual owner died; no GM heal/revival.");
                await role.WaitNativeProbeCooldown(master);
                var spawned = await role.SpawnWhipDummies(1); var target = spawned.Single(); targets.Add(target);
                await AwaitPartyVisibility([role], spawned);
                Require(role.bossNativeActors.TryGetValue(target, out var born) && born.Hp > 0 && born.Maximum > 1000000,
                    "Actual fresh highHP47941 birth absent; no HP/level override or arbitrary existing target.");
                await role.PrepareShieldProbePosition(master, target, phase);
                await Wait(() => charges.LastOrDefault()?.Value == 1000, "Natural own S8034 charge did not reach1000; no resource mutation.", 45000);
                var fullBefore = charges.Last(); var ownerBefore = role.CaptureBossHealth();
                var targetBefore = role.bossNativeActors[target];
                var nativeBefore = role.CaptureCasterNative();
                var control = mode == "direct" ? CombatRequests.DirectReleaseFlag : (ushort)0;
                await role.SelectPartyTarget(target);
                var packet = new PacketWriter(CombatRequests.TargetedSkillMessage).U16(requested).U32(target).U16(control).Build();
                var utc = DateTimeOffset.UtcNow; var at = await Raw(packet, phase + "/actual-input");
                var request = new ShieldProbeRequest(master, target, control, phase, at, utc, Convert.ToHexString(packet), normalTiming);
                ShieldProbeFrame? prepared = null; long? keyUp = null, cancel = null;
                if (mode != "direct")
                {
                    await Wait(() => Capture(request).Rejected || (prepared = Preparation(request)) is not null,
                        "Actual held input has neither native preparation nor explicit refusal.", 6000);
                    if (!Capture(request).Rejected)
                    {
                        if (mode == "full")
                        {
                            await Task.Delay(prepareMs + 250);
                            await Wait(() => Capture(request).Rejected || Action(request, burstId) is not null,
                                "Held source did not produce its actual burst action at the current deadline.", 6000);
                            keyUp = await Raw(new PacketWriter(CombatRequests.ReleasePreparationMessage).Build(), phase + "/late-key-up");
                        }
                        else
                        {
                            await Task.Delay(25);
                            if (mode == "cancel") cancel = await role.ShieldProbeCancelMovement(phase, inputs);
                            else keyUp = await Raw(new PacketWriter(CombatRequests.ReleasePreparationMessage).Build(), phase + "/early-key-up");
                        }
                    }
                }
                var expected = mode == "full" ? burstId : requested;
                var timing = mode == "full" ? burstTiming : normalTiming;
                if (mode == "cancel") await Task.Delay(checked(prepareMs + Math.Max(normalTiming.ReadyAfterActionMilliseconds,
                    burstTiming.ReadyAfterActionMilliseconds) + 1500));
                else
                {
                    await Wait(() => Capture(request).Rejected || Capture(request).Cancellations > 0
                        || Action(request, expected) is { } action
                            && Stopwatch.GetElapsedTime(action.At).TotalMilliseconds >= timing.ReadyAfterActionMilliseconds,
                        "Native action/end not established; outcome incomplete, not an invented refusal.", 15000);
                    await Task.Delay(1500);
                }
                var receipt = Capture(request); receipts.Add(receipt);
                var actionFrames = nativeActions.Where(a => a.At >= at && a.At <= receipt.ObservationEndTimestamp).ToArray();
                var selectedAction = actionFrames.FirstOrDefault(a => a.Skill == expected);
                var resource = charges.Where(c => c.At >= at && c.At <= receipt.ObservationEndTimestamp).ToArray();
                var zeros = resource.Where(c => c.Value == 0).ToArray();
                var primaryResults = receipt.ResultFrames.Where(r => r.Source == member.Character.Id && r.Target == target
                    && r.Skill == expected).ToArray();
                var positive = primaryResults.Any(r => r.Value > 0 && (r.Flags & (SkillResultPackets.MissPresentation | SkillResultPackets.HealingPresentation)) == 0);
                var genuineMiss = primaryResults.Any(r => (r.Flags & SkillResultPackets.MissPresentation) != 0);
                var targetAfter = role.bossNativeActors[target];
                var ownPrimary = receipt.ResultFrames.Where(r => r.Source == member.Character.Id && r.Target == target
                    && (r.Skill == requested || r.Skill == burstId)).ToArray();
                var cancelled = receipt.StopFrames.Any(s => s.Reason != 10);
                var cleanInput = receipt.Accepted && !receipt.Rejected && receipt.Failures == 0;
                var sourceResultLoss = receipt.ResultFrames.Where(r => r.Source == member.Character.Id && r.Target == target
                    && r.Value > 0 && (r.Flags & (SkillResultPackets.MissPresentation | SkillResultPackets.HealingPresentation)) == 0)
                    .Sum(r => (long)r.Value);
                var sourceEffectLoss = receipt.WireDamage.Where(r => r.Source == member.Character.Id && r.Target == target && r.HpDelta is < 0)
                    .Sum(r => -r.HpDelta!.Value);
                var sourceHpLedgerMatched = sourceResultLoss + sourceEffectLoss == -receipt.TargetHpDelta
                    && targetBefore.Hp - targetAfter.Hp == -receipt.TargetHpDelta;
                var lifecycle = mode == "cancel"
                    ? cleanInput && prepared is not null && cancelled && actionFrames.All(a => a.Skill != requested && a.Skill != burstId)
                        && ownPrimary.Length == 0 && receipt.TargetHpDelta == 0 && zeros.Length == 0
                        && charges.LastOrDefault()?.Value == 1000 && MoveAcknowledged(cancel)
                    : cleanInput && !cancelled && selectedAction is not null
                        && actionFrames.Count(a => a.Skill == expected) == 1
                        && actionFrames.All(a => a.Skill != (mode == "full" ? requested : burstId))
                        && (mode == "direct" ? prepared is null : prepared is not null)
                        && (mode == "full" ? zeros.Length == 1 && keyUp is { } releasedAt && releasedAt > selectedAction.At
                            && Math.Abs(Stopwatch.GetElapsedTime(zeros[0].At, selectedAction.At).TotalMilliseconds) <= 1000
                            : zeros.Length == 0 && charges.LastOrDefault()?.Value == 1000);
                var hpObserved = mode == "cancel" ? targetBefore.Hp == targetAfter.Hp
                    : positive && primaryResults.Length >= timing.ExpectedCuts && receipt.TargetHpDelta < 0
                        && targetAfter.Hp < targetBefore.Hp && sourceHpLedgerMatched;
                var passed = lifecycle && hpObserved;
                results[mode] = passed;
                cases.Add(new { Mode = mode, Phase = phase, Passed = passed, LifecyclePassed = lifecycle, HpEstablished = hpObserved,
                    Status = passed ? "native-lifecycle-resource-and-hp-established" : receipt.Rejected ? "explicitly-rejected"
                        : genuineMiss ? "real-miss-damage-unestablished" : "failed-or-observation-incomplete",
                    Request = request, ExpectedActionSkill = expected, Preparation = prepared, KeyUpAt = keyUp, CancelMoveAt = cancel,
                    ActualActionDelayFromPreparationMs = selectedAction is null || prepared is null ? (double?)null
                        : Stopwatch.GetElapsedTime(prepared.At, selectedAction.At).TotalMilliseconds,
                    FullNativeBefore = fullBefore, ResourceFrames = resource, ZeroFrames = zeros,
                    OwnerBefore = ownerBefore, OwnerAfter = role.CaptureBossHealth(), TargetBefore = targetBefore, TargetAfter = targetAfter,
                    NativeBefore = nativeBefore, NativeAfter = role.CaptureCasterNative(), ActualActions = actionFrames,
                    ExpectedPrimaryCuts = timing.ExpectedCuts, ActualPrimaryCuts = primaryResults.Length,
                    SourceResultLoss = sourceResultLoss, SourceEffectLoss = sourceEffectLoss, SourceHpLedgerMatched = sourceHpLedgerMatched,
                    SourceLabelledResults = receipt.ResultFrames.Where(r => r.Source == member.Character.Id && r.Target == target),
                    SourceLabelledEffectHp = receipt.WireDamage.Where(r => r.Source == member.Character.Id && r.Target == target && r.HpDelta is not null),
                    Receipt = receipt, Boundary = "Fresh target per case, no artificialcharge/HP or Miss retry. True child/effect labels and targetHP remain separate; full/normal ratios do not isolate multipliers from passives/RNG. Receiver timestamps do not reveal exact server preparation clocks. Native UI/animation consumption is untested." });
                await Save();
                Require(ownerClockFaults.Length == 0, "Actual scoped Holy owner effect-clock fault; stop dependent cases and retain raw evidence.");
                Require(!receipt.Rejected && receipt.Failures == 0, "Actual native input refused; preserve all frames rather than retrying unknown state.");
            }
            completed = selectedModes.All(m => results.GetValueOrDefault(m));
            await Write("complete.json", new { Completed = true, Passed = completed, Results = results, ExpectedModes = selectedModes,
                FullFourCases = selectedModes.Length == 4, Retained = true, BossVictory = false,
                Boundary = "Only this selected master/branch. Subset replays do not replace earlier originals. No graphical-client, officialformula or allHoly acceptance." });
            Require(completed, "Holy held matrix has a failed/unestablished row; Miss remains real and raw evidence is retained.");
        }
        catch (Exception error) when (error is not OutOfMemoryException)
        { primary = error; await Write("failure.json", new { Phase = phase, Error = error.ToString(), Retained = true }); throw; }
        finally
        {
            // Keep every diagnostic actor; no GM kill/damage cleanup.
            try { await role.Close(); await WaitReleased(roster.Target, member.Character); }
            catch (Exception error) when (error is not OutOfMemoryException) { cleanup = error; }
            tap?.Dispose();
            try { await Save(); }
            catch (Exception error) when (error is not OutOfMemoryException)
            { cleanup ??= error; await Write("evidence-save-failure.json", new { Error = error.ToString(), Retained = true }); }
            var after = roster.ReadOwner(member.Character); var retained = progress.GetOrCreate(member.Character);
            await Write("release.json", new { Before = before, After = after,
                Confirmed = !after.OwnerPresent && after.OwnerEpoch == before.OwnerEpoch + 1,
                Retained = true, SelectedBranch = retained.WeaponExpert.SelectedBranch, Road = retained.AdventureRoadNodes,
                UnchangedRoad = retained.AdventureRoadNodes.Order().SequenceEqual(saved.AdventureRoadNodes.Order()),
                TargetPolicy = "Fresh47941 diagnostic actors retained; no GMkill/HP, no Boss victory.", Targets = targets,
                PrimaryFailure = primary?.ToString(), CleanupFailure = cleanup?.ToString() });
            if (primary is null && cleanup is not null) throw cleanup;
            if (primary is null) Require(!after.OwnerPresent && after.OwnerEpoch == before.OwnerEpoch + 1
                && retained.WeaponExpert.SelectedBranch == branch
                && retained.AdventureRoadNodes.Order().SequenceEqual(saved.AdventureRoadNodes.Order()), "Exact Confirmed branch/Road persistence differs.");
        }

        ShieldProbeActionTiming Timing(CurrentTargetedSkillDefinition definition)
        {
            var body = (BinaryPrimitives.ReadUInt64LittleEndian(member.Character.Appearance.AsSpan(24, 8)) >> 36) & 3;
            var path = body switch { 0 => "char/g.kfm", 1 => "char/b.kfm", 2 => "char/l.kfm", _ => "char/s.kfm" };
            var model = new ClientModelActionCatalog(resources).Get(path).Definition ?? throw new InvalidDataException("Actual model absent.");
            Require(model.FindAction(checked((int)definition.AnimationSelector)) is not null, "Actual model does not register the current action.");
            var motion = new ClientMotionCatalog(resources).Get(model.Source.Prefix.ModelKey, checked((int)definition.AnimationSelector)).Definition
                ?? throw new InvalidDataException("Current actual action motion absent.");
            var ends = motion.Keys.Where(k => k.Name == "end").ToArray();
            var hits = motion.Keys.Where(k => k.Name.Contains("hit", StringComparison.Ordinal)).OrderBy(k => k.TimeSeconds).ToArray();
            Require(motion.DeclaredKeyCount == motion.Keys.Count && motion.Keys.All(k => float.IsFinite(k.TimeSeconds) && k.TimeSeconds >= 0)
                && ends.Length == 1 && ends[0].TimeSeconds is > 0 and <= 600 && hits.All(k => k.TimeSeconds <= ends[0].TimeSeconds), "Complete current hit/end unavailable.");
            Require(CandidatePlayerSkillHitExpansion.TryCreate(definition, hits, out var keys, out var reason) && keys.Count > 0,
                reason ?? "Current primary hit expansion unavailable.");
            Require(ClientPlayerSkillTimingCatalog.TryReadCastGateTenths(definition, out var gate, out reason), reason ?? "Current cast gate unavailable.");
            return new(keys.Max(k => k.Tenths) * 100, checked((int)Math.Ceiling(ends[0].TimeSeconds * 1000d)), checked(gate * 100),
                keys.Count, model.Source.Prefix.ModelKey, checked((int)definition.AnimationSelector), motion.SourceSha256, model.Source.Sha256);
        }
        async Task<long> Raw(byte[] packet, string label)
        { var at = Stopwatch.GetTimestamp(); inputs.Enqueue(new(label, at, DateTimeOffset.UtcNow, Convert.ToHexString(packet))); await role.PartyWire.Send(packet); return at; }
        PartyCastReceipt Capture(ShieldProbeRequest request) => role.CaptureShieldProbe(request, frames.ToArray(), Stopwatch.GetTimestamp());
        ShieldProbeFrame? Preparation(ShieldProbeRequest request) => frames.FirstOrDefault(f => f.At >= request.At
            && f.Opcode == SkillCastPackets.StartMessage && Convert.FromHexString(f.Hex) is { Length: 14 } b
            && BinaryPrimitives.ReadUInt16LittleEndian(b.AsSpan(2)) == requested
            && BinaryPrimitives.ReadUInt32LittleEndian(b.AsSpan(4)) > 0
            && BinaryPrimitives.ReadUInt32LittleEndian(b.AsSpan(8)) == request.Target && b[12] != 0);
        HolyProbeAction? Action(ShieldProbeRequest request, ushort skill) => nativeActions.FirstOrDefault(a => a.At >= request.At && a.Skill == skill);
        bool MoveAcknowledged(long? sent)
        {
            if (sent is not { } movedAt || inputs.FirstOrDefault(i => i.At == movedAt) is not { } input) return false;
            var raw = Convert.FromHexString(input.Hex);
            return frames.Any(f => f.At >= movedAt && f.Opcode == MovementPackets.PositionAcknowledgementMessage
                && Convert.FromHexString(f.Hex) is { Length: 14 } b && BinaryPrimitives.ReadUInt32LittleEndian(b.AsSpan(2)) == member.Character.Id
                && Math.Abs(BitConverter.ToSingle(b, 6) - BitConverter.ToSingle(raw, 2)) < .01f
                && Math.Abs(BitConverter.ToSingle(b, 10) - BitConverter.ToSingle(raw, 6)) < .01f);
        }
        async Task Save()
        {
            using var input = new FileStream(mapPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            Require(input.Length >= mapStart && input.Length - mapStart <= 16 * 1024 * 1024, "Map log rotated/truncated or exceeded16MiB; no replacement evidence.");
            var bytes = new byte[checked((int)(input.Length - mapStart))]; input.Position = mapStart; input.ReadExactly(bytes);
            await File.WriteAllBytesAsync(Path.Combine(evidence, "map-append.raw.log"), bytes);
            var owner = "0x" + checked((uint)member.Character.Id).ToString("X8", CultureInfo.InvariantCulture);
            var faults = Encoding.UTF8.GetString(bytes).Split('\n').Where(line => line.Contains(owner, StringComparison.OrdinalIgnoreCase)
                && (line.Contains("effect-clock-admission", StringComparison.Ordinal) || line.Contains("ClockFault", StringComparison.OrdinalIgnoreCase)
                    || line.Contains("faulted=True", StringComparison.Ordinal))).ToArray();
            ownerClockFaults = faults;
            await Write("evidence.json", new { Phase = phase, Frames = frames.ToArray(), Inputs = inputs.ToArray(), Charges = charges.ToArray(),
                Actions = nativeActions.ToArray(), Receipts = receipts, Cases = cases, Results = results, Completed = completed,
                Positions = role.partyPositionEvidence.ToArray(), CurrentHealth = role.CaptureBossHealth(),
                Targets = targets.Select(id => role.bossNativeActors.GetValueOrDefault(id)), MapLog = new { Path = mapPath, Start = mapStart,
                    Length = bytes.Length, SHA256 = Convert.ToHexString(SHA256.HashData(bytes)), OwnerClockFaults = faults }, Retained = true });
        }
        Task Write(string name, object value) => File.WriteAllTextAsync(Path.Combine(evidence, name), JsonSerializer.Serialize(value, new JsonSerializerOptions { WriteIndented = true }));
        static async Task Wait(Func<bool> ready, string error, int milliseconds = 15000)
        { var at = Stopwatch.GetTimestamp(); while (!ready()) { if (Stopwatch.GetElapsedTime(at).TotalMilliseconds > milliseconds) throw new TimeoutException(error); await Task.Delay(10); } }
        static async Task Healthy()
        { using var response = await http.GetAsync("/health"); using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            Require(response.IsSuccessStatusCode && json.RootElement.GetProperty("status").GetString() == "ready", "Fleet is notReady; preserve and stop this dependent probe."); }
    }

    private static HolyProbeAction? ReadHolyAction(byte[] packet, long at)
    {
        if (Id(packet) == SkillCastPackets.ActionMessage && packet.Length >= 12)
            return new(BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(2)), BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(10)), at, Convert.ToHexString(packet));
        if (Id(packet) != SkillCastPackets.ChainTargetsMessage || packet.Length < 8) return null;
        var offset = 8 + BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(6)) * 4;
        return packet.Length >= offset + 2 ? new(BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(2)),
            BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(offset)), at, Convert.ToHexString(packet)) : null;
    }
}
