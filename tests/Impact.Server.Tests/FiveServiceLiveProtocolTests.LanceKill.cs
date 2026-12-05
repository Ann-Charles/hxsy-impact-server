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
    private sealed record LanceKillFrame(string Phase, long At, DateTimeOffset Utc, ushort Opcode, string Hex);
    private sealed record LanceKillInput(string Phase, long At, DateTimeOffset Utc, ushort Skill, uint Target, string Hex);
    private sealed record LanceKillTyped(DateTimeOffset Utc, JsonElement Data, string Raw);
    private sealed record LanceKillDeferredChain(LanceKillTyped Admission, LanceKillTyped End,
        Guid OriginalSourceInstance, Guid ProjectionInstance, Guid ChildInstance, string Boundary);
    private sealed class LanceKillWindowMiss(string message) : InvalidOperationException(message);

    // Existing retained six-profession journal only. Root registers this entry.
    internal static async Task LanceKillEvent()
    {
        var resources = Resources(); var skills = new ClientSkillCatalog(resources);
        var variables = new ClientSpellVariableCatalog(resources);
        var programs = new ClientCombatEffectProgramCatalog(new(resources), new(resources));
        var scenes = new ClientSceneCatalog(resources.DatabasePath, resources.GameSha256, resources.PackageIndexSha256);
        var low = scenes.GetBiologyDefinition(40024);
        Require(low.TemplateLevel == 19 && low.TemplateMaxHp == 1833, "Kill probe needs unchanged canonical level19/HP1833.");
        var killEvent = new ClientEquipmentEventCatalog(resources).Get(52931) ?? throw new InvalidDataException("Current52931 absent.");
        var child = programs.Get(52942).Program ?? throw new InvalidDataException("Current52942 absent.");
        Require(killEvent.Trigger == 12 && killEvent.Probability == 50 && killEvent.Program.Gaps.Count == 0
            && child.Gaps.Count == 0 && child.Once.OfType<CandidateEffectTriggeredSpellCommand>().Any(c => c.Skill == 53102),
            "Current kill event/50percent/1999 child differs.");
        var controller = (ushort)52974; var releaseId = (ushort)52972;
        var release = variables.Lance.Get(releaseId); var markers = release.Markers;
        Require(variables.Lance.ReleaseChoices(controller).Contains(releaseId)
            && release.FirstRequired == 0 && release.SecondRequired == markers.Capacity,
            "Right release needs its actual52974 controller; left52965 is not substituted.");
        var rounds = int.TryParse(Environment.GetEnvironmentVariable("HXSY_LANCE_KILL_ROUNDS"), out var configured) ? configured : 12;
        Require(rounds is >= 1 and <= 12, "Kill event must remain bounded to1..12 genuine rounds.");
        var evidence = Path.GetFullPath(Environment.GetEnvironmentVariable("HXSY_LANCE_KILL_EVIDENCE")
            ?? "work/logs/20261018/lance-kill-event12-" + DateTimeOffset.UtcNow.ToString("HHmmss"));
        Directory.CreateDirectory(evidence);
        var log = new LanceKillLogCapture(Environment.GetEnvironmentVariable("HXSY_LANCE_KILL_MAP_LOG"));
        (string Name, string Key)[] names = [("剑盾", "shield"), ("小竖琴", "harp"), ("双手杖", "staff"),
            ("法书", "book"), ("魔枪", "lance"), ("圣剑", "holy")];
        var professions = names.Select(n => (Mask: skills.Classes.Single(c => c.Name == n.Name).ClassMask,
            n.Key, Name: "组测" + n.Name)).ToArray();
        await using var roster = new PersistentCombatRoster(Directory.GetCurrentDirectory(), 1, professions,
            "six-profession-party-experts60", readExistingOnly: true);
        var member = roster.LoadExisting().Single(m => m.Character.ClassId == 16384);
        Require(member.Character.Id == 2966, "Kill probe must reuse retained2966.");
        var beforeOwner = roster.ReadOwner(member.Character);
        Require(!beforeOwner.OwnerPresent, "Kill probe cannot replace an existing owner.");
        var progress = new CharacterProgressStore(roster.Target); var currency = new CharacterCurrencyStore(roster.Target);
        var beforeProfile = progress.GetOrCreate(member.Character);
        Require(beforeProfile.WeaponExpert.Weapons.TryGetValue(beforeProfile.ClassMask, out var branches)
            && branches[1].Level >= 60, "Kill probe does not manufacture right60 experience.");
        var roads = new ClientAdventureRoadCatalog(resources, new(resources));
        var roadDefinition = roads.Get(beforeProfile.ClassMask);
        var beforeRoad = roadDefinition.ValidateSelection(beforeProfile.Level, beforeProfile.AdventureRoadNodes).ToArray();
        var expectedRoad = roadDefinition.ValidateSelection(beforeProfile.Level, [40]).ToArray();
        // The public reset charges only a real multi-node selection. The
        // retained [40] replay still returns native state but is a free NoOp.
        var resetDebitRequired = beforeRoad.Length > 1;
        var expected = new ClientWeaponExpertEffectCatalog(resources).Project(beforeProfile with {
            AdventureRoadNodes = expectedRoad, WeaponExpert = beforeProfile.WeaponExpert with { SelectedBranch = 1 } },
            new PlayerAttributeFactory(checked((uint)member.Character.Id), PlayerAttributeMacroFactory.QualifiedDefinitions));
        var role = new Role(member.Character, member.Account, member.Password);
        var frames = new ConcurrentQueue<LanceKillFrame>(); var inputs = new ConcurrentQueue<LanceKillInput>();
        var casts = new List<PartyCastReceipt>(); var cases = new List<object>(); var resourceSteps = new List<object>();
        var phase = "lance-kill/admission"; NativePacketObservation? tap = null;
        var bornNatural = new List<uint>(); uint[] dummy = []; var producerIndex = 0;
        // A local model end does not close a shape9 chain's later hops. This
        // isolated kill probe uses only current direct/cone blue producers.
        var producers = new ushort[] { 52954, 52955 }.Select(id => skills.GetByClientId(id)
            ?? throw new InvalidDataException("Current blue producer absent: " + id)).ToArray();
        var killSkill = skills.GetByClientId(52951) ?? throw new InvalidDataException("Current kill source absent.");
        var releaseSkill = skills.GetByClientId(releaseId) ?? throw new InvalidDataException("Current release absent.");
        var timings = new Dictionary<ushort, ShieldProbeActionTiming>();
        var firstHits = new Dictionary<ushort, int>();
        var goldBefore = currency.GetBalance(member.Character.AccountId, member.Character.Id, 1);
        var resetGold = roads.ResetGold(beforeProfile.Level); ulong? goldAfterReset = null; long resetSentAt = 0;
        var resetAcknowledged = false;
        var strictPassed = false; var genuineDeaths = 0; var probabilityMisses = 0;
        Exception? primary = null; object? completion = null;
        role.partyExpectedGrants = expected.GrantedSkills; role.partyExpectedSwaps = expected.SwappedSkills;
        role.bossExpectedTemplates = new HashSet<uint> { 40024, 47941 };
        role.onZoneOpened = wire =>
        {
            role.ResetPartyView(); role.ResetBookStaffHarpNative(); role.bossNativeActors.Clear();
            role.eidolonNativeActors.Clear(); role.eidolonNativeSlots.Clear();
            tap = wire.Observe(packet =>
            {
                role.ObservePartyRegistration(packet, resources); role.ObservePartyActor(packet);
                role.ObserveWhipResource(packet); role.ObserveBookStaffHarpNative(packet);
                role.ObserveEidolonNative(packet); role.ObserveBossNative(packet);
                frames.Enqueue(new(Volatile.Read(ref phase), Stopwatch.GetTimestamp(), DateTimeOffset.UtcNow, Id(packet), Convert.ToHexString(packet)));
                if (Id(packet) == RequestFailurePackets.FailureMessage) wire.AcknowledgeExpectedFailure(packet);
                return false;
            }, 1);
        };
        await Write("setup.json", new { Persistent = true, Retained = true, member.Character.Id, member.Character.ClassId,
            beforeOwner, Branch = 1, Controller = controller, ActualRelease = releaseId, Rounds = rounds,
            BeforeRoad = beforeProfile.AdventureRoadNodes, ExpectedRoad = expectedRoad, GoldBefore = goldBefore, ResetGold = resetGold,
            ResetDebitRequired = resetDebitRequired, ExpectedResetOperation = resetDebitRequired ? "paid-reset" : "native-reset-noop",
            resources.GameSha256, resources.PackageIndexSha256, Enchant = resources.GetSourceInfo("C_Enchant.ini"),
            Spell = resources.GetSourceInfo("C_Spell.ini"), LowEnemy = new { low.ClientId, low.DisplayName, low.TemplateLevel, low.TemplateMaxHp },
            Event = new { killEvent.EffectId, killEvent.Trigger, killEvent.Probability, killEvent.DurationTenths },
            Boundary = "PASS requires committed exact event12/instance/killer/52942/53102/native marker proof. Queued output or a blue layer alone never passes." });
        try
        {
            await Healthy(); await role.Connect(initializeGm: false);
            Require(role.BossMap == 3 && role.BossOwnHp > 0 && role.eidolonNativeActors.IsEmpty,
                "Kill probe needs living retained map3 owner and no active Eidolon; HP/god mode is not changed.");
            var admitted = roster.ReadOwner(member.Character);
            Require(admitted.OwnerPresent && admitted.OwnerEpoch == beforeOwner.OwnerEpoch + 1, "Admission epoch differs.");
            await Write("admission.json", new { Before = beforeOwner, After = admitted, NaturalHealth = role.CaptureBossHealth() });
            if (beforeProfile.WeaponExpert.SelectedBranch != 1) await role.SelectWhipExpert(1);
            var grants = expected.GrantedSkills.Where(id => variables.GetByClientId(id)?.DefinitionSelectorRaw != 27).ToHashSet();
            var swaps = expected.SwappedSkills.Where(pair => variables.GetByClientId(pair.Key)?.DefinitionSelectorRaw != 27
                && variables.GetByClientId(pair.Value)?.DefinitionSelectorRaw != 27).ToDictionary();
            await WaitWhipNativeGrants(role.partyLearned, grants, swaps);
            Require(role.partyLearned.GetValueOrDefault(controller) > 0, "Right controller not natively registered.");
            phase = "lance-kill/native-road-reset";
            resetSentAt = Stopwatch.GetTimestamp();
            await Write("road-native.json", await role.ApplyNativeAdventureRoad(beforeProfile.AdventureRoadNodes.ToArray(), expectedRoad, reset: true));
            resetAcknowledged = true;
            goldAfterReset = currency.GetBalance(member.Character.AccountId, member.Character.Id, 1);
            // PG may still expose the preceding async prefix while Game has
            // already published its committed memory view. Never redo reset or
            // reject that live operation based on an immediate PG observation.
            // Exact nodes/gold are checked after this generation is Confirmed.
            foreach (var skill in producers.Append(killSkill))
                Require(role.partyLearned.GetValueOrDefault(skill.SkillId) > 0, "Input not registered: " + skill.SkillId);
            foreach (var skill in producers)
            {
                var source = variables.Lance.Get(skill.SkillId);
                var definition = new ClientTargetedSkillCatalog(resources).Get(skill.SkillId, beforeProfile.Level, out var reason)
                    ?? throw new InvalidDataException(reason);
                Require(source.Selector == 10 && source.Markers.FirstEffect == markers.FirstEffect
                    && source.Markers.SecondEffect == markers.SecondEffect && source.Markers.Capacity == markers.Capacity
                    && source.Markers.FirstDurationTenths == 0 && source.Markers.SecondDurationTenths > 0
                    && definition.AreaShapeMode is 0 or 16 && definition.GroundField is null,
                    "Kill-isolation producer must be a current non-chain direct/cone source of the same formal blue marker.");
            }
            await Write("sources.json", new { Profile = new { beforeProfile.Level, beforeProfile.WeaponExpert },
                expected.GrantedSkills, expected.SwappedSkills, NativeLearned = role.partyLearned.OrderBy(p => p.Key),
                ControllerSource = variables.GetByClientId(controller), ActualChoice = release, KillSkill = killSkill,
                Producers = producers, Carrier = programs.GetDefinition(52931).Definition, Child = child.Definition,
                GoldAfterReset = goldAfterReset, Road = expectedRoad });
            dummy = await role.SpawnWhipDummies(1); await AwaitPartyVisibility([role], dummy);
            for (var round = 1; round <= rounds && !strictPassed; round++)
            {
                await Healthy(); phase = "lance-kill/round" + round;
                await ClearExisting(phase + "/clear-prior"); await Fill(blueOnly: true, phase + "/three-blue");
                await role.WaitNativeProbeCooldown(killSkill);
                var target = await role.SpawnNaturalBoss(40024); bornNatural.Add(target);
                await Wait(() => role.bossNativeActors.TryGetValue(target, out var state) && state.Hp > 0, "Natural birth absent.", 10000);
                var born = role.bossNativeActors[target];
                Require(born.Maximum == low.TemplateMaxHp && born.Hp == low.TemplateMaxHp, "Natural HP differs from the unchanged canonical template; native WireLevel is a separate presentation value.");
                await role.PrepareShieldProbePosition(killSkill, target, phase + "/preposition-before-carrier");
                var releaseBefore = role.CaptureCasterNative();
                var released = await Cast(releaseSkill, dummy[0], phase + "/actual-three-blue-choice", 2000, () => ActualChoice(releaseId));
                Require(PartyCastCompleted(released), "Actual three-blue release refused/cancelled.");
                var consumed = ExactConsumed(releaseBefore, released); var releaseAfter = role.CaptureCasterNative();
                Require(consumed && Sum(releaseAfter, markers.FirstEffect) == 0 && Sum(releaseAfter, markers.SecondEffect) == 0,
                    "Release lacks exact source removals or real zero markers.");
                var carrier = role.CaptureCasterNative().Buffs.SingleOrDefault(b => b.Effect == 52931 && !b.AdvertisedExpired);
                var beforeKill = role.CaptureCasterNative(); PartyCastReceipt? killed = null; string status; var attempted = false;
                if (carrier is null) status = "formal52931-not-observed";
                else
                {
                    _ = Timing(killSkill);
                    try
                    {
                        if (carrier.ExpiresUtcMs - DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() <= firstHits[killSkill.SkillId] + 750)
                            throw new LanceKillWindowMiss("Carrier TTL cannot cover the real hit schedule and margin.");
                        killed = await Cast(killSkill, target, phase + "/natural-first-hit-kill", 800,
                            () => role.HasLivePartyBuff(checked((uint)member.Character.Id), 52931, carrier.Source, firstHits[killSkill.SkillId] + 500),
                            () => beforeKill = role.CaptureCasterNative());
                        attempted = true; Require(PartyCastCompleted(killed), "Kill input refused/cancelled, not a50percent miss."); status = "kill-input-observed";
                    }
                    catch (LanceKillWindowMiss error) { status = "missed-carrier-window: " + error.Message; }
                }
                var afterKill = role.CaptureCasterNative(); var actual = role.bossNativeActors.GetValueOrDefault(target);
                var ownDamage = killed?.ResultFrames.Where(h => h.Source == member.Character.Id && h.Target == target
                    && h.Skill == killSkill.SkillId && h.Value > 0 && (h.Flags & (SkillResultPackets.MissPresentation | SkillResultPackets.HealingPresentation)) == 0).Sum(h => (long)h.Value) ?? 0;
                var death = actual is { Hp: 0 } && (actual.Flags & BiologyDeathPackets.DeadActorFlag) != 0
                    && ownDamage > 0 && killed!.HpFrames.Any(h => h.Actor == target && h.Value < 0);
                if (death) genuineDeaths++;
                await Task.Delay(300); log.Refresh();
                var matching = log.Events.Where(e => e.Data.TryGetProperty("Kill", out var context) && context.ValueKind == JsonValueKind.Object
                    && LanceEntityActor(context.GetProperty("Victim")) == target && LanceEntityActor(context.GetProperty("Killer")) == member.Character.Id
                    && e.Data.GetProperty("Trigger").GetInt32() == 12 && e.Data.GetProperty("Effect").GetUInt32() == 52931).ToArray();
                var chanceMiss = death && carrier is not null && matching.Any(e => LanceKillSourceMatches(e.Data,
                    checked((uint)member.Character.Id), target, carrier) && e.Data.GetProperty("Status").GetString() == "chance-miss"
                    && e.Data.GetProperty("Probability").GetInt32() == 50 && e.Data.GetProperty("RollObserved").GetBoolean()
                    && e.Data.GetProperty("Roll").GetInt32() is >= 50 and < 100);
                LanceKillFrame[] refundFrames = carrier is null ? [] : frames.Where(f => killed is not null
                        && f.At >= killed.RequestSentTimestamp && f.At <= killed.ObservationEndTimestamp
                        && LanceKillBuff(Convert.FromHexString(f.Hex)) is { Opcode: BuffPackets.AddMessage } b
                        && b.Actor == member.Character.Id && b.Effect == markers.SecondEffect && b.SourceKey == carrier.Source && b.Stacks == 1).ToArray();
                var wireRefund = carrier is not null && Sum(beforeKill, markers.SecondEffect) == 0
                    && Sum(afterKill, markers.SecondEffect) == 1 && refundFrames.Length == 1;
                var exact = carrier is null ? null : matching.Select(e => LanceKillTraceProvesChain(e, log.EndEvents,
                    checked((uint)member.Character.Id), target, carrier, markers.SecondEffect))
                    .OfType<LanceKillDeferredChain>().SingleOrDefault();
                strictPassed = death && wireRefund && exact is not null && consumed;
                if (strictPassed) status = "typed-committed-exact-event12-chain-and-native-refund";
                else if (chanceMiss) { probabilityMisses++; status = "genuine-50percent-chance-miss"; }
                else if (attempted && !death) status = killed!.ResultFrames.Any(h => h.Target == target && (h.Flags & SkillResultPackets.MissPresentation) != 0)
                    ? "genuine-primary-miss-no-death" : "death-not-established";
                else if (death) status = "event-chain-not-established";
                phase = "lance-kill/round" + round + "/natural-expiry";
                var expiry = await WaitCarrierExpiry(carrier, released.RequestSentTimestamp);
                var next = await Cast(producers[1], dummy[0], phase + "/next-legal-skill", 800); log.Refresh();
                var faults = log.FaultLines(checked((uint)member.Character.Id));
                var nextDamageObserved = next.ResultFrames.Any(h => h.Source == member.Character.Id && h.Target == dummy[0]
                    && h.Skill == producers[1].SkillId && h.Value > 0
                    && (h.Flags & (SkillResultPackets.MissPresentation | SkillResultPackets.HealingPresentation)) == 0)
                    && next.TargetHpDelta < 0;
                var nextNativeMiss = next.ResultFrames.Any(h => h.Source == member.Character.Id && h.Target == dummy[0]
                    && h.Skill == producers[1].SkillId && h.Value == 0 && (h.Flags & SkillResultPackets.MissPresentation) != 0)
                    && next.TargetHpDelta == 0;
                var stable = PartyCastCompleted(next) && (nextDamageObserved || nextNativeMiss) && faults.Length == 0;
                cases.Add(new { Round = round, Status = status, StrictPassed = strictPassed, CanonicalBirth = born, CanonicalTemplateLevel = low.TemplateLevel,
                    LevelBoundary = "S36124 WireLevel is preserved separately; current native publication level1 is not the server template combat level.",
                    ReleaseBefore = releaseBefore, Release = released, ExactSourceConsumed = consumed, ReleaseAfter = releaseAfter,
                    Carrier = carrier, BeforeKill = beforeKill, Kill = killed, AfterKill = afterKill, Actual = actual,
                    ActualDeath = death, ExactOwnDamage = ownDamage, NativeRefund = wireRefund, NativeRefundFrames = refundFrames,
                    ActualKillHpFrames = killed?.HpFrames.Where(frame => frame.Actor == target && frame.Property == ActorStatePackets.CurrentHpProperty).ToArray(), Typed = matching,
                    NextDamageObserved = nextDamageObserved, NextNativeMiss = nextNativeMiss,
                    NextStatus = nextDamageObserved ? "actual-damage-and-hp" : nextNativeMiss ? "native-miss-legal-action-damage-unestablished" : "legal-action-not-established",
                    ExactCommittedTrace = exact, ProbabilityMiss = chanceMiss, Expiry = expiry, NextLegalSkill = next, Stability = stable, ClockFaults = faults });
                await Save(); Require(stable, "Old52931 clock/source guard sequence failed after natural expiry; stop dependent work.");
                if (!strictPassed && !chanceMiss && death) throw new InvalidDataException("Real death lacks exact committed chain or an original probability miss.");
                // A missed first hit leaves its real enemy alive, never GM-damaged to fake an event.
                if (!death && role.PartyTargetAlive(target)) break;
            }
            completion = new { Completed = true, Passed = strictPassed, GenuineDeaths = genuineDeaths, ProbabilityMisses = probabilityMisses,
                Attempts = cases.Count, BoundedNoProc = !strictPassed && probabilityMisses == cases.Count, Retained = true,
                Boundary = "Exhausting up to12 actual chance misses is unestablished stochastic output, not a fabricated PASS or a gameplay defect." };
            await Write("complete.json", completion);
        }
        catch (Exception error) when (error is not OutOfMemoryException)
        { primary = error; await Write("failure.json", new { Error = error.ToString(), Retained = true }); throw; }
        finally
        {
            Exception? cleanup = null; phase = "lance-kill/cleanup-no-gameplay-credit";
            // Existing cleanup applies only to the exact high-HP dummy; a surviving40024 is not GM-killed.
            try { if (role.AdmissionAttempted && dummy.Length > 0) await role.ClearWhipDummies(); }
            catch (Exception error) when (error is not OutOfMemoryException) { cleanup = error; }
            try { await role.Close(); await WaitReleased(roster.Target, member.Character); }
            catch (Exception error) when (error is not OutOfMemoryException) { cleanup ??= error; }
            tap?.Dispose();
            try { log.Refresh(); await Save(); }
            catch (Exception error) when (error is not OutOfMemoryException)
            { cleanup ??= error; await Write("evidence-save-failure.json", new { Error = error.ToString() }); }
            var owner = roster.ReadOwner(member.Character); var retained = progress.GetOrCreate(member.Character);
            var confirmed = !owner.OwnerPresent && (!role.AdmissionAttempted || owner.OwnerEpoch == beforeOwner.OwnerEpoch + 1);
            await Write("release.json", new { Confirmed = confirmed, Before = beforeOwner, After = owner, Retained = true,
                PrimaryFailure = primary?.ToString(), CleanupFailure = cleanup?.ToString() });
            var nativeGold = frames.Where(f => f.At >= resetSentAt && f.Opcode == CurrencyPackets.BalanceMessage)
                .Select(f => (Frame: f, Packet: Convert.FromHexString(f.Hex)))
                .Where(f => f.Packet.Length == 12 && BinaryPrimitives.ReadUInt16LittleEndian(f.Packet.AsSpan(2)) == 1)
                .OrderBy(f => f.Frame.At).Select(f => new { f.Frame.At, f.Frame.Utc,
                    Balance = BinaryPrimitives.ReadUInt64LittleEndian(f.Packet.AsSpan(4)), f.Frame.Hex }).ToArray();
            var confirmedGold = currency.GetBalance(member.Character.AccountId, member.Character.Id, 1);
            var firstGameplayAt = inputs.FirstOrDefault()?.At ?? long.MaxValue;
            var resetGoldPublications = nativeGold.Where(f => f.At < firstGameplayAt).ToArray();
            var resetDebitMatched = resetAcknowledged && (resetDebitRequired
                ? goldBefore >= resetGold && resetGoldPublications.FirstOrDefault()?.Balance == goldBefore - resetGold
                : resetGoldPublications.All(f => f.Balance == goldBefore));
            var finalPublishedGold = nativeGold.LastOrDefault()?.Balance ?? goldBefore;
            var finalGoldMatched = finalPublishedGold == confirmedGold;
            var expectedResetGold = resetDebitRequired ? resetGold : 0;
            await Write("persistent-after.json", new { ExpectedRoad = expectedRoad, ActualRoad = retained.AdventureRoadNodes,
                RoadMatched = retained.AdventureRoadNodes.Order().SequenceEqual(expectedRoad.Order()), retained.WeaponExpert.SelectedBranch,
                GoldBefore = goldBefore, ResetGold = resetGold, ImmediatePgGoldObservation = goldAfterReset,
                ResetAcknowledged = resetAcknowledged, ResetDebitRequired = resetDebitRequired, ExpectedResetGold = expectedResetGold,
                ResetOperation = resetDebitRequired ? "paid-reset" : "native-reset-noop",
                NativeGold = nativeGold, ResetGoldPublications = resetGoldPublications, ResetNativeDebitMatched = resetDebitMatched,
                GoldAfterConfirmed = confirmedGold, ConfirmedGoldMatchedLastPublishedBalance = finalGoldMatched,
                FinalGoldBasis = nativeGold.Length == 0 ? "unchanged-confirmed-entry-balance-no-native-gold-publication" : "last-actual-native-balance",
                NetOtherCurrencyChangeAfterExpectedReset = (decimal)confirmedGold - ((decimal)goldBefore - expectedResetGold),
                Retained = true, Boundary = "Immediate online PG is observational only. A real multi-node reset requires the exact pre-gameplay coin1 debit publication. An acknowledged [40] NoOp requires no debit and permits no S30580. Later actual rewards/currency remain in the ledger; final Confirmed PG must match the last published balance, or the unchanged entry balance when none was published." });
            if (primary is null && cleanup is not null) throw cleanup;
            if (primary is null) Require(confirmed && retained.AdventureRoadNodes.Order().SequenceEqual(expectedRoad.Order())
                && resetDebitMatched && finalGoldMatched, "Confirmed owner, Road or exact published gold ledger differs.");
        }

        async Task<PartyCastReceipt> Cast(PlayerSkillDefinition skill, uint target, string label, int observe,
            Func<bool>? guard = null, Action? beforeSend = null)
        {
            phase = label; await role.WaitNativeProbeCooldown(skill); await role.SelectPartyTarget(target);
            if (guard?.Invoke() == false) throw new LanceKillWindowMiss("Exact resource/carrier changed before send.");
            beforeSend?.Invoke();
            var mode = skill.Targeting?.TargetMode ?? throw new InvalidDataException("Input targeting absent.");
            Require(mode is 0 or 1 or 3 or 4, "No qualified current public input target mode.");
            var packet = new PacketWriter(mode == 4 ? CombatRequests.TargetedSkillMessage : CombatRequests.CenteredSkillMessage)
                .U16(skill.SkillId).U32(mode == 4 ? target : 0).U16(0).Build();
            var utc = DateTimeOffset.UtcNow; var sent = Stopwatch.GetTimestamp();
            var request = new ShieldProbeRequest(skill, target, 0, label, sent, utc, Convert.ToHexString(packet), Timing(skill));
            inputs.Enqueue(new(label, sent, utc, skill.SkillId, target, Convert.ToHexString(packet)));
            await role.PartyWire.Send(packet); await Task.Delay(observe);
            await Wait(() =>
            {
                var receipt = Capture(request); if (receipt.Rejected || receipt.Failures > 0 || receipt.Cancellations > 0) return true;
                return receipt.ActionFrames.FirstOrDefault() is { } action
                    && Stopwatch.GetElapsedTime(action.AtTimestamp).TotalMilliseconds >= request.Timing.ReadyAfterActionMilliseconds;
            }, "Current motion/end did not finish in the bounded window.", 12000);
            var result = Capture(request); casts.Add(result); return result;
        }
        PartyCastReceipt Capture(ShieldProbeRequest request) => role.CaptureShieldProbe(request,
            frames.Where(f => f.At >= request.At).Select(f => new ShieldProbeFrame(f.At, f.Opcode, f.Hex)).ToArray(), Stopwatch.GetTimestamp());
        ShieldProbeActionTiming Timing(PlayerSkillDefinition skill)
        {
            if (timings.TryGetValue(skill.SkillId, out var cached)) return cached;
            var body = (BinaryPrimitives.ReadUInt64LittleEndian(member.Character.Appearance.AsSpan(24, 8)) >> 36) & 3;
            var path = body switch { 0 => "char/g.kfm", 1 => "char/b.kfm", 2 => "char/l.kfm", _ => "char/s.kfm" };
            var model = new ClientModelActionCatalog(resources).Get(path).Definition ?? throw new InvalidDataException("Current model absent.");
            var action = int.Parse(skill.Source!.RawFields[3], CultureInfo.InvariantCulture);
            var motion = new ClientMotionCatalog(resources).Get(model.Source.Prefix.ModelKey, action).Definition ?? throw new InvalidDataException("Current motion absent.");
            var definition = new ClientTargetedSkillCatalog(resources).Get(skill.SkillId, beforeProfile.Level, out var reason)
                ?? throw new InvalidDataException(reason);
            Require(CandidatePlayerSkillHitExpansion.TryCreate(definition,
                motion.Keys.Where(k => k.Name.Contains("hit", StringComparison.Ordinal)).OrderBy(k => k.TimeSeconds).ToArray(),
                out var keys, out reason) && keys.Count > 0, reason ?? "Hit schedule incomplete.");
            var ends = motion.Keys.Where(k => k.Name == "end").ToArray();
            Require(ends.Length == 1 && ends[0].TimeSeconds > 0 && float.IsFinite(ends[0].TimeSeconds)
                && keys.Max(k => k.Source.TimeSeconds) <= ends[0].TimeSeconds, "End does not bound all current hits.");
            Require(ClientPlayerSkillTimingCatalog.TryReadCastGateTenths(definition, out var gate, out reason), reason ?? "Cast gate unavailable.");
            var value = new ShieldProbeActionTiming(keys.Max(k => k.Tenths) * 100,
                checked((int)Math.Ceiling(ends[0].TimeSeconds * 1000d)), checked(gate * 100), keys.Count,
                model.Source.Prefix.ModelKey, action, motion.SourceSha256, model.Source.Sha256);
            firstHits.Add(skill.SkillId, keys.Min(k => k.Tenths) * 100);
            timings.Add(skill.SkillId, value); return value;
        }
        int Sum(CasterNativeState state, uint marker) => state.Buffs.Where(b => b.Effect == marker && !b.AdvertisedExpired).Sum(b => b.Stacks);
        bool ActualChoice(ushort choice) => role.partyLearned.GetValueOrDefault(controller) > 0
            && variables.Lance.ReleaseChoices(controller).Contains(choice) && BossLanceMarkersMatch(role.CaptureCasterNative(), variables.Lance.Get(choice));
        bool ExactConsumed(CasterNativeState before, PartyCastReceipt receipt)
        {
            var active = before.Buffs.Where(b => (b.Effect == markers.FirstEffect || b.Effect == markers.SecondEffect) && !b.AdvertisedExpired).ToArray();
            return active.Length > 0 && active.All(b => receipt.BuffFrames.Any(f => f.Opcode == BuffPackets.RemoveMessage
                && f.Actor == member.Character.Id && f.Effect == b.Effect && f.SourceKey == b.Source));
        }
        async Task Fill(bool blueOnly, string label)
        {
            for (var count = 0; count < 12; count++)
            {
                var before = role.CaptureCasterNative(); var red = Sum(before, markers.FirstEffect); var blue = Sum(before, markers.SecondEffect);
                if (blueOnly ? red == 0 && blue == markers.Capacity : red + blue == markers.Capacity)
                {
                    resourceSteps.Add(new { Phase = label, Status = "formal-marker-requirement-already-satisfied-stop-producing",
                        FirstMarker = markers.FirstEffect, SecondMarker = markers.SecondEffect, First = red, Second = blue, Snapshot = before });
                    return;
                }
                Require(red + blue <= markers.Capacity, "Paired markers exceed current shared capacity.");
                var skill = producers[producerIndex++ % producers.Length];
                var cast = await Cast(skill, dummy[0], label + "/producer-" + count, 800);
                var after = role.CaptureCasterNative();
                resourceSteps.Add(new { Phase = label, Producer = skill.SkillId, Before = before, Cast = cast, After = after,
                    FirstMarker = markers.FirstEffect, SecondMarker = markers.SecondEffect,
                    FormalFirst = Sum(after, markers.FirstEffect), FormalSecond = Sum(after, markers.SecondEffect),
                    Boundary = "Only the current selector27/control's formal marker IDs qualify the combination. Auxiliary120098/120099 never substitute. No further producer is sent after the formal requirement is met." });
                await Save(); Require(PartyCastCompleted(cast), "Blue producer refused/cancelled.");
            }
            throw new InvalidDataException("Bounded genuine producers did not establish three-blue capacity.");
        }
        async Task ClearExisting(string label)
        {
            for (var pass = 0; pass < 4; pass++)
            {
                var state = role.CaptureCasterNative();
                if (Sum(state, markers.FirstEffect) + Sum(state, markers.SecondEffect) == 0) return;
                await Fill(blueOnly: false, label + "/fill-to-actual-three"); state = role.CaptureCasterNative();
                var choice = variables.Lance.ReleaseChoices(controller).Single(id => BossLanceMarkersMatch(state, variables.Lance.Get(id)));
                var cast = await Cast(skills.GetByClientId(choice) ?? throw new InvalidDataException("Actual choice source absent."),
                    dummy[0], label + "/controller-choice-" + choice, 800, () => ActualChoice(choice));
                var after = role.CaptureCasterNative();
                resourceSteps.Add(new { Phase = label, Controller = controller, Choice = choice, Before = state, After = after,
                    Cast = cast, ExactOriginalSourcesConsumed = ExactConsumed(state, cast) });
                await Save(); Require(PartyCastCompleted(cast) && ExactConsumed(state, cast), "Old exact marker sources not consumed by actual release.");
            }
            throw new InvalidDataException("Resources remained after bounded real releases; no Buff/resource deletion attempted.");
        }
        async Task<object> WaitCarrierExpiry(CasterNativeBuff? carrier, long sent)
        {
            if (carrier is null) return new { Observed = false, Reason = "formal-carrier-never-published" };
            var until = carrier.ExpiresUtcMs + 250;
            await Wait(() => !role.partyActiveBuffs.ContainsKey((checked((uint)member.Character.Id), carrier.Effect, carrier.Source))
                && DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() >= until, "Exact52931 source did not naturally publish removal.", 12000);
            var removals = frames.Where(f => f.At >= sent && LanceKillBuff(Convert.FromHexString(f.Hex)) is { } b
                && b.Opcode == BuffPackets.RemoveMessage && b.Actor == member.Character.Id && b.Effect == carrier.Effect && b.SourceKey == carrier.Source).ToArray();
            Require(removals.Length > 0, "Local TTL alone is not source removal proof.");
            return new { Observed = true, Carrier = carrier, ActualRemovals = removals, EndUtc = DateTimeOffset.UtcNow };
        }
        async Task Save()
        {
            log.Refresh(); await Write("evidence.json", new { Inputs = inputs.ToArray(), Receipts = casts, Cases = cases,
                ResourceSteps = resourceSteps, CurrentNative = role.CaptureCasterNative(), Timing = timings, FirstHitMilliseconds = firstHits,
                ActualNaturalActors = bornNatural, Positions = role.partyPositionEvidence.ToArray(), Complete = completion,
                GoldAfterReset = goldAfterReset, MapLog = log.Snapshot(), Retained = true });
            await Write("frames.json", frames.ToArray()); await log.Save(Path.Combine(evidence, "map-append.raw.log"));
        }
        Task Write(string name, object value) => File.WriteAllTextAsync(Path.Combine(evidence, name),
            JsonSerializer.Serialize(value, new JsonSerializerOptions { WriteIndented = true }));
        static async Task Wait(Func<bool> ready, string failure, int milliseconds)
        { var at = Stopwatch.GetTimestamp(); while (!ready()) { if (Stopwatch.GetElapsedTime(at).TotalMilliseconds > milliseconds) throw new TimeoutException(failure); await Task.Delay(20); } }
        static async Task Healthy()
        {
            using var response = await http.GetAsync("/health"); using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            Require(response.IsSuccessStatusCode && body.RootElement.GetProperty("status").GetString() == "ready", "Fleet not Ready; preserve evidence and stop dependent work.");
        }
    }

    private static PartyBuffFrame? LanceKillBuff(byte[] packet)
    {
        if (Id(packet) == BuffPackets.AddMessage && packet.Length >= 29)
            return new(Id(packet), BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(2)), BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(6)),
                BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(25)), BinaryPrimitives.ReadInt32LittleEndian(packet.AsSpan(10)),
                BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(15)), 0);
        if (Id(packet) == BuffPackets.RemoveMessage && packet.Length >= 19)
            return new(Id(packet), BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(2)), BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(6)),
                BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(15)), null, null, 0);
        return null;
    }
    private static uint LanceEntityActor(JsonElement entity) => entity.GetProperty("ActorId").GetUInt32();
    private static bool LanceKillSourceMatches(JsonElement trace, uint owner, uint victim, CasterNativeBuff carrier)
    {
        if (trace.GetProperty("CapturedSource").ValueKind != JsonValueKind.Object) return false;
        var kill = trace.GetProperty("Kill"); var entity = trace.GetProperty("Owner"); var source = trace.GetProperty("CapturedSource");
        return LanceEntityActor(entity) == owner && LanceEntityActor(kill.GetProperty("Killer")) == owner
            && LanceEntityActor(kill.GetProperty("Victim")) == victim && kill.GetProperty("Biology").GetUInt32() == 40024
            && kill.GetProperty("DeathSequence").GetInt64() > 0
            && kill.GetProperty("Victim").GetProperty("Incarnation").GetGuid() != Guid.Empty
            && entity.GetProperty("Incarnation").GetGuid() == kill.GetProperty("Killer").GetProperty("Incarnation").GetGuid()
            && entity.GetProperty("Incarnation").GetGuid() == source.GetProperty("Caster").GetProperty("Incarnation").GetGuid()
            && source.GetProperty("InstanceId").GetGuid() == trace.GetProperty("InstanceId").GetGuid()
            && source.GetProperty("SourceKey").GetUInt32() == carrier.Source
            && TimeSpan.Parse(source.GetProperty("ExpiresAt").GetString()!, CultureInfo.InvariantCulture)
                > TimeSpan.Parse(kill.GetProperty("CapturedAt").GetString()!, CultureInfo.InvariantCulture);
    }
    private static LanceKillDeferredChain? LanceKillTraceProvesChain(LanceKillTyped admission,
        IReadOnlyList<LanceKillTyped> endEvents, uint owner, uint victim, CasterNativeBuff carrier, uint blue)
    {
        var trace = admission.Data;
        if (trace.GetProperty("Status").GetString() != "committed" || !trace.GetProperty("MutationsCommitted").GetBoolean()
            || !trace.GetProperty("ProposalAccepted").GetBoolean() || trace.GetProperty("ProposalTraceId").ValueKind != JsonValueKind.String
            || trace.GetProperty("Probability").GetInt32() != 50 || !trace.GetProperty("RollObserved").GetBoolean()
            || trace.GetProperty("Roll").GetInt32() is < 0 or >= 50) return null;
        if (!LanceKillSourceMatches(trace, owner, victim, carrier)
            || trace.GetProperty("ProposalTraceId").GetGuid() == Guid.Empty
            || trace.GetProperty("ProposalAttributeRevision").GetInt64() <= 0) return null;
        var incarnation = trace.GetProperty("Owner").GetProperty("Incarnation").GetGuid();
        if (incarnation == Guid.Empty || !trace.TryGetProperty("DeferredEndPhases", out var phases)
            || phases.ValueKind != JsonValueKind.Array) return null;
        bool Own(JsonElement value) => LanceEntityActor(value) == owner && value.GetProperty("Incarnation").GetGuid() == incarnation;
        JsonElement Effective(JsonElement c) => c.GetProperty("After").ValueKind == JsonValueKind.Object ? c.GetProperty("After") : c.GetProperty("Before");
        var pending = phases.EnumerateArray().Where(phase => Own(phase.GetProperty("Owner"))
            && Own(phase.GetProperty("Instance").GetProperty("Caster"))
            && phase.GetProperty("Instance").GetProperty("Effect").GetUInt32() == 52931
            && phase.GetProperty("Instance").GetProperty("SourceKey").GetUInt32() == carrier.Source
            && !phase.GetProperty("NativeViewRequired").GetBoolean()
            && phase.GetProperty("EndCommands").GetArrayLength() == 1
            && phase.GetProperty("EndCommands")[0].GetProperty("Command").GetString() == nameof(CandidateEffectTargetChildCommand)
            && phase.GetProperty("EndCommands")[0].GetProperty("Child").GetUInt32() == 52942
            && phase.GetProperty("EndCommands")[0].GetProperty("DurationTenths").GetInt32() == 1).ToArray();
        if (pending.Length != 1) return null;
        var projection = pending[0].GetProperty("Instance");
        var projectionId = projection.GetProperty("InstanceId").GetGuid();
        var originalId = trace.GetProperty("InstanceId").GetGuid();
        if (originalId == Guid.Empty || projectionId == Guid.Empty || projectionId == originalId
            || TimeSpan.Parse(projection.GetProperty("ExpiresAt").GetString()!, CultureInfo.InvariantCulture)
                - TimeSpan.Parse(projection.GetProperty("AppliedAt").GetString()!, CultureInfo.InvariantCulture) != TimeSpan.FromMilliseconds(100)
            || trace.GetProperty("Mutations").EnumerateArray().Count(change => change.GetProperty("Kind").GetString() == "Added"
                && Own(change.GetProperty("Owner")) && Effective(change).GetProperty("InstanceId").GetGuid() == projectionId) != 1) return null;
        var matched = new List<LanceKillDeferredChain>();
        foreach (var end in endEvents)
        {
            var data = end.Data;
            if (data.GetProperty("Status").GetString() != "end-committed" || !data.GetProperty("MutationsCommitted").GetBoolean()
                || !data.GetProperty("ProposalAccepted").GetBoolean() || data.GetProperty("ProposalTraceId").GetGuid() == Guid.Empty
                || data.GetProperty("ProposalAttributeRevision").GetInt64() <= 0 || data.GetProperty("ExpiredEventEndCount").GetInt32() != 1
                || !Own(data.GetProperty("Owner"))) continue;
            var expired = data.GetProperty("Projection");
            if (expired.GetProperty("InstanceId").GetGuid() != projectionId || expired.GetProperty("Effect").GetUInt32() != 52931
                || !Own(expired.GetProperty("Caster")) || expired.GetProperty("SourceKey").GetUInt32() != carrier.Source
                || expired.GetProperty("Level").GetInt32() != projection.GetProperty("Level").GetInt32()
                || expired.GetProperty("Stack").GetInt32() != projection.GetProperty("Stack").GetInt32()
                || expired.GetProperty("AppliedAt").GetString() != projection.GetProperty("AppliedAt").GetString()
                || expired.GetProperty("ExpiresAt").GetString() != projection.GetProperty("ExpiresAt").GetString()
                || TimeSpan.Parse(data.GetProperty("At").GetString()!, CultureInfo.InvariantCulture)
                    < TimeSpan.Parse(expired.GetProperty("ExpiresAt").GetString()!, CultureInfo.InvariantCulture)) continue;
            var changes = data.GetProperty("Mutations").EnumerateArray().ToArray();
            if (changes.Count(change => change.GetProperty("Kind").GetString() == "Expired" && Own(change.GetProperty("Owner"))
                && change.GetProperty("Before").GetProperty("InstanceId").GetGuid() == projectionId) != 1) continue;
            var children = changes.Where(c => c.GetProperty("Kind").GetString() is "Added" or "Refreshed"
                && Own(c.GetProperty("Owner")) && Own(Effective(c).GetProperty("Caster")) && Effective(c).GetProperty("Effect").GetUInt32() == 52942).ToArray();
            var blueAdds = changes.Where(c => c.GetProperty("Kind").GetString() is "Added" or "Refreshed"
                && Own(c.GetProperty("Owner")) && Own(Effective(c).GetProperty("Caster")) && Effective(c).GetProperty("Effect").GetUInt32() == blue
                && Effective(c).GetProperty("Stack").GetInt32() == 1 && Effective(c).GetProperty("SourceKey").GetUInt32() == carrier.Source).ToArray();
            if (children.Length != 1 || blueAdds.Length != 1) continue;
            var childId = Effective(children[0]).GetProperty("InstanceId").GetGuid();
            if (childId == Guid.Empty || !data.GetProperty("ExecutedSpells").EnumerateArray().Any(spell =>
                spell.GetProperty("Skill").GetInt32() == 53102 && spell.GetProperty("ParentEffect").GetUInt32() == 52942
                && Own(spell.GetProperty("Caster")) && Own(spell.GetProperty("Target"))
                && spell.GetProperty("ParentInstance").GetGuid() == childId)) continue;
            matched.Add(new(admission, end, originalId, projectionId, childId,
                "Exact original kill/carrier/roll admission -> distinct finite projection GUID/deadline -> same projection's committed End proposal -> unique52942 GUID ->53102 parent GUID -> own-source blue1. No same-time or arbitrary-blue fallback; actual death HP and native blue publication remain additional required proof."));
        }
        return matched.SingleOrDefault();
    }

    private sealed class LanceKillLogCapture
    {
        private readonly string path; private readonly long start; private long cursor;
        private readonly MemoryStream bytes = new(); private string partial = "";
        internal readonly List<LanceKillTyped> Events = [];
        internal readonly List<LanceKillTyped> EndEvents = [];
        internal LanceKillLogCapture(string? configured)
        {
            Require(!string.IsNullOrWhiteSpace(configured), "HXSY_LANCE_KILL_MAP_LOG must identify actual deployed Map stdout for exact typed proof.");
            path = Path.GetFullPath(configured!); Require(File.Exists(path), "Actual Map stdout absent."); start = cursor = new FileInfo(path).Length;
        }
        internal void Refresh()
        {
            using var input = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            Require(input.Length >= cursor, "Map stdout rotated/truncated; no silent proof replacement.");
            var length = input.Length - cursor; Require(bytes.Length + length <= 16 * 1024 * 1024, "Map append exceeded bounded16MiB.");
            input.Position = cursor; var batch = new byte[checked((int)length)]; input.ReadExactly(batch); cursor += length; bytes.Write(batch);
            var text = partial + Encoding.UTF8.GetString(batch); var lines = text.Split('\n'); partial = lines[^1];
            foreach (var raw in lines.Take(lines.Length - 1))
            {
                const string admissionPrefix = "] nonattack event trace: "; const string endPrefix = "] deferred event end trace: ";
                var prefix = raw.Contains(admissionPrefix, StringComparison.Ordinal) ? admissionPrefix : endPrefix;
                var at = raw.IndexOf(prefix, StringComparison.Ordinal); if (at < 0) continue;
                using var parsed = JsonDocument.Parse(raw[(at + prefix.Length)..]);
                Require(parsed.RootElement.GetProperty("Schema").GetInt32() == 1, "Actual nonattack trace schema differs.");
                var item = new LanceKillTyped(DateTimeOffset.Parse(raw[1..at], CultureInfo.InvariantCulture), parsed.RootElement.Clone(), raw.TrimEnd('\r'));
                if (prefix == admissionPrefix) Events.Add(item); else EndEvents.Add(item);
            }
        }
        internal string[] FaultLines(uint actor)
        {
            var owner = "0x" + actor.ToString("X8", CultureInfo.InvariantCulture);
            return Encoding.UTF8.GetString(bytes.ToArray()).Split('\n').Where(line =>
                line.Contains(owner, StringComparison.OrdinalIgnoreCase) && (line.Contains("effect-clock-admission", StringComparison.Ordinal)
                    || line.Contains("ClockFault", StringComparison.OrdinalIgnoreCase) || line.Contains("faulted=True", StringComparison.Ordinal))
                || line.Contains("effect52931:", StringComparison.Ordinal) && line.Contains("unavailable", StringComparison.Ordinal)).ToArray();
        }
        internal object Snapshot() => new { Path = path, InitialByteOffset = start, FinalByteOffset = cursor, CapturedBytes = bytes.Length,
            CapturedWindowSha256 = Convert.ToHexString(SHA256.HashData(bytes.ToArray())), Events = Events.ToArray(), EndEvents = EndEvents.ToArray(), TrailingPartialLine = partial,
            Boundary = "Read-only append window. proposalTraceId identifies this same effect proposal, not a new business operation or native protocol field." };
        internal Task Save(string destination) => File.WriteAllBytesAsync(destination, bytes.ToArray());
    }
}
