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
    private sealed record TransferTyped(DateTimeOffset Utc, uint Effect, int Slot, Guid Instance,
        uint Protected, Guid ProtectedIncarnation, uint Protector, Guid ProtectorIncarnation,
        uint Attacker, Guid AttackerIncarnation, uint Input, uint Share, uint SourceBefore, uint SourceAfter,
        uint Protection, string Raw);
    private sealed record TransferHit(long At, ushort Channel, uint Source, uint Target, uint? Skill, long Amount, string Hex);
    private sealed record TransferHealthBaseline(long At, BossHealth Health);
    private sealed record TransferHpPoint(BossEidolonHealth Frame, long Before, long After);
    private sealed record TransferCut(TransferTyped Typed, long ExpectedSourceLoss, TransferHpPoint? SourceHp,
        TransferHit? IncomingHit, TransferHpPoint? ProtectedHp, bool Complete, string Status);
    private sealed record TransferNaturalDeath(TransferHit Hit, TransferHpPoint Hp,
        string Boundary);
    private sealed record TransferWindow(string Phase, long StartedAt, DateTimeOffset StartedUtc, long HealthSnapshotAt, long EndedAt,
        DateTimeOffset EndedUtc, BossHealth[] Before, BossHealth[] After, TransferHit[] NpcHits,
        BossEidolonHealth[] OwnHp, TransferTyped[] Typed, TransferCut[] Cuts, bool WirePositive, bool TypedPositive,
        string TypedStatus, bool BeneficiarySurvived, TransferNaturalDeath? NaturalDeath, string Boundary);

    internal static async Task ShieldDamageTransfer()
    {
        var resources = Resources();
        var skills = new ClientSkillCatalog(resources);
        var variables = new ClientSpellVariableCatalog(resources);
        var scenes = new ClientSceneCatalog(resources.DatabasePath, resources.GameSha256, resources.PackageIndexSha256);
        var monsters = new ClientMonsterSkillCatalog(resources);
        var effects = new CurrentSkillEffectCatalog(resources);
        var transfer = skills.GetByClientId(51410) ?? throw new InvalidDataException("Current shield transfer skill is absent.");
        var targeting = transfer.Targeting ?? throw new InvalidDataException("Current transfer targeting is absent.");
        var program = effects.Programs.Get(51410).Program ?? throw new InvalidDataException("Current transfer effect program is absent.");
        Require(transfer.Kind == 18 && targeting.TargetMode == 3 && targeting.AreaShapeExtent > 0
            && program is { Gaps.Count: 0, DamageTransfers.Count: 1 }, "Current centered party transfer source is unqualified.");
        var command = program.DamageTransfers.Single();
        var bossId = uint.TryParse(Environment.GetEnvironmentVariable("HXSY_TRANSFER_BOSS_ID"), out var configuredBoss) ? configuredBoss : 45903;
        var definition = scenes.GetBiologyDefinition(bossId);
        var bossProfile = monsters.Get(definition) ?? throw new InvalidDataException("Current canonical Boss combat is absent.");
        Require(definition.TemplateMaxHp > 0 && definition.CandidateAiMovement?.Runtime is not null
            && bossProfile is { Gaps.Count: 0, Actions.Count: > 0, Attacker: not null }
            && bossProfile.Actions.Values.All(action => action.EffectGaps.Count == 0), "Transfer probe needs a complete actual canonical Boss.");
        const float sourceSeparation = 16;
        const float isolationMargin = 4;
        Require(targeting.AreaShapeExtent > sourceSeparation
            && bossProfile.Actions.Values.All(action => action.Definition.AreaShapeExtent < sourceSeparation - isolationMargin),
            "The two-person isolation needs actual Boss areas below the real source separation minus its body/arrival margin, within the current friendly radius; larger AoE belongs in the five-person batch.");
        var waitSeconds = int.TryParse(Environment.GetEnvironmentVariable("HXSY_TRANSFER_WAIT_SECONDS"), out var configuredWait) ? configuredWait : 45;
        Require(waitSeconds is >= 15 and <= 90, "Transfer observation must remain bounded to15..90 seconds.");
        var evidence = Path.GetFullPath(Environment.GetEnvironmentVariable("HXSY_TRANSFER_EVIDENCE")
            ?? "work/logs/20261018/shield-transfer-" + DateTimeOffset.UtcNow.ToString("HHmmss"));
        Directory.CreateDirectory(evidence);
        (string Name, string Key)[] names = [("剑盾", "shield"), ("小竖琴", "harp"), ("双手杖", "staff"),
            ("法书", "book"), ("魔枪", "lance"), ("圣剑", "holy")];
        var professions = names.Select(value => (Mask: skills.Classes.Single(row => row.Name == value.Name).ClassMask,
            value.Key, Name: "组测" + value.Name)).ToArray();
        await using var roster = new PersistentCombatRoster(Directory.GetCurrentDirectory(), 1, professions,
            "six-profession-party-experts60", readExistingOnly: true);
        var members = roster.LoadExisting().Where(member => member.Character.ClassId == transfer.ClassMask
            || member.Character.ClassId == skills.Classes.Single(row => row.Name == "小竖琴").ClassMask).ToArray();
        Require(members.Length == 2 && members.Select(value => value.Character.AccountId).Distinct().Count() == 2,
            "Transfer requires the two distinct retained shield/harp identities.");
        var wire = new ConcurrentQueue<BossNativeFrame>();
        var casts = new ConcurrentQueue<PartyCastReceipt>();
        var castObservations = new ConcurrentQueue<BossCastObservation>();
        var failures = new ConcurrentQueue<BossLocalFailure>();
        var taps = new List<NativePacketObservation>();
        var roles = new List<Role>();
        var checkpoints = new List<object>();
        var healthBaselines = new Dictionary<uint, TransferHealthBaseline>();
        var windows = new List<TransferWindow>();
        var phase = "transfer/admission";
        var log = new TransferLogCapture(Environment.GetEnvironmentVariable("HXSY_TRANSFER_MAP_LOG"));
        var clockAt = Stopwatch.GetTimestamp(); var clockUtc = DateTimeOffset.UtcNow;
        Exception? primary = null;
        object? completion = null;
        Role? shield = null, harp = null;
        uint boss = 0;
        try
        {
            await TransferFleetReady();
            foreach (var member in members)
            {
                var before = roster.ReadOwner(member.Character);
                Require(!before.OwnerPresent, "Transfer cannot replace an existing live owner.");
                var role = new Role(member.Character, member.Account, member.Password);
                role.bossExpectedTemplates = new HashSet<uint> { bossId };
                role.onZoneOpened = native =>
                {
                    role.ResetPartyView(); role.ResetBookStaffHarpNative(); role.bossNativeActors.Clear();
                    role.eidolonNativeActors.Clear(); role.eidolonNativeSlots.Clear();
                    taps.Add(native.Observe(packet =>
                    {
                        role.ObservePartyRegistration(packet, resources); role.ObservePartyActor(packet);
                        role.ObserveWhipResource(packet); role.ObserveBookStaffHarpNative(packet);
                        role.ObserveEidolonNative(packet); role.ObserveBossNative(packet);
                        wire.Enqueue(new(role.Character.Id, Volatile.Read(ref phase), Stopwatch.GetTimestamp(), Id(packet), Convert.ToHexString(packet)));
                        if (Id(packet) == RequestFailurePackets.FailureMessage) native.AcknowledgeExpectedFailure(packet);
                        return false;
                    }, 1));
                };
                roles.Add(role); await role.Connect(initializeGm: false);
                Require(role.BossMap == 3 && role.BossOwnHp > 0 && role.eidolonNativeActors.IsEmpty,
                    "Transfer requires living retained map3 owners and no automatic pet attacker.");
                checkpoints.Add(new { Phase = phase, member.Character.Id, Before = before, After = roster.ReadOwner(member.Character) });
            }
            shield = roles.Single(role => role.Character.ClassId == transfer.ClassMask);
            harp = roles.Single(role => role != shield);
            var profile = new CharacterProgressStore(roster.Target).GetOrCreate(shield.Character);
            Require(profile.WeaponExpert.Weapons.TryGetValue(profile.ClassMask, out var branches) && branches[0].Level >= 60,
                "Transfer does not manufacture specialization level or a hidden registration.");
            var expected = new ClientWeaponExpertEffectCatalog(resources).Project(profile with {
                    WeaponExpert = profile.WeaponExpert with { SelectedBranch = 0 } },
                new PlayerAttributeFactory(checked((uint)shield.Character.Id), PlayerAttributeMacroFactory.QualifiedDefinitions));
            Require(expected.GrantedSkills.Contains(transfer.SkillId), "Current left specialization does not actually grant the transfer input.");
            shield.partyExpectedGrants = expected.GrantedSkills; shield.partyExpectedSwaps = expected.SwappedSkills;
            if (profile.WeaponExpert.SelectedBranch != 0) await shield.SelectWhipExpert(0);
            await WaitWhipNativeGrants(shield.partyLearned, expected.GrantedSkills, expected.SwappedSkills);
            Require(shield.partyLearned.GetValueOrDefault(transfer.SkillId) > 0, "Transfer has no actual native learned input.");
            await Write("sources.json", new { resources.GameSha256, resources.PackageIndexSha256,
                ExpertSource = resources.GetSourceInfo("C_WeaponExpert.ini"), Profile = new { profile.Level, profile.ClassMask, profile.WeaponExpert },
                LeftRoutes = new ClientWeaponExpertCatalog(resources).Route(profile.ClassMask, 0).Select(route => new {
                    route.Id, Effects = route.EffectsAt(branches![0].Level) }), expected.GrantedSkills, expected.SwappedSkills,
                ActualNativeLearned = shield.partyLearned.OrderBy(pair => pair.Key), Skill = transfer,
                Effect = program.Definition, TransferCommand = command,
                OwnShield = effects.Programs.Get(51443).Program!.Definition,
                Boss = new { definition.ClientId, definition.DisplayName, definition.TemplateLevel, definition.TemplateMaxHp,
                    definition.TemplateAiClientId, bossProfile.Phases, Actions = bossProfile.Actions.Values.Select(action => new {
                        action.Definition.SkillId, action.Definition.TargetMode, action.Definition.AreaShapeExtent, action.Hits, action.Cooldown }) },
                Boundary = "Specific real2075 probe, no hidden registration, fabricated Buff, GM damage, god or Boss victory. Target mode3 sends the current centered packet with target0." });
            await shield.Gm("gm team " + shield.Character.Id); await harp.Gm("gm team " + shield.Character.Id);
            foreach (var role in roles)
            {
                var before = role.CaptureBossHealth();
                if (before.Hp < before.Maximum)
                    await role.PrepareNativeProbeHealth("gm heal", hp => hp == role.CaptureBossHealth().Maximum, "transfer-before-encounter-baseline");
                var after = role.CaptureBossHealth(); Require(after.Hp == after.Maximum, "Transfer one-time initial real heal did not establish full baseline.");
                healthBaselines.Add(after.Actor, new(Stopwatch.GetTimestamp(), after));
                checkpoints.Add(new { Phase = "one-time-setup-health", role.Character.Id, Before = before, After = after,
                    Boundary = "Preparation only, not profession healing. No GM recovery after encounter begins." });
            }
            var harpPoint = harp.CaptureBossHealth().Position;
            await shield.ReturnToPartyBoss(new(harpPoint.X + sourceSeparation, harpPoint.Y));
            Require(BossDistanceSquared(shield.CaptureBossHealth().Position, harpPoint)
                > (sourceSeparation - isolationMargin) * (sourceSeparation - isolationMargin)
                && BossDistanceSquared(shield.CaptureBossHealth().Position, harpPoint) < targeting.AreaShapeExtent * targeting.AreaShapeExtent,
                "Shield must be outside the selected Boss's small primary area but inside the actual friendly radius.");
            await StopBossTeamDamage(roles);
            phase = "transfer/spawn-and-first-relation";
            boss = await harp.SpawnNaturalBoss(bossId);
            await WaitTransfer(() => roles.All(role => role.bossNativeActors.ContainsKey(boss)), "Both real owners lack the exact canonical Boss birth.", waitSeconds * 1000);
            var first = await CastRelation("transfer/online-positive", pull: true);
            phase = "transfer/online-expiry";
            await WaitTransfer(() => HasOwnRemoval(harp, 51410, first.Relation.SourceKey, first.Relation.At)
                && HasOwnRemoval(shield, 51410, first.Relation.SourceKey, first.Relation.At)
                && HasOwnRemoval(shield, 51443, first.Relation.SourceKey, first.Relation.At),
                "Original relation/caster shield did not actually publish all three matching native removals.", 15000);
            var removals = new[] { OwnRemoval(harp, 51410, first.Relation.SourceKey, first.Relation.At),
                OwnRemoval(shield, 51410, first.Relation.SourceKey, first.Relation.At),
                OwnRemoval(shield, 51443, first.Relation.SourceKey, first.Relation.At) };
            var expiryAt = removals.Max(value => value.At);
            await WaitTransfer(() =>
            {
                var latest = OwnHealth(wire.Where(frame => frame.At >= expiryAt).ToArray())
                    .Where(value => value.Target == shield.Character.Id && value.Delta < 0)
                    .Select(value => value.At).DefaultIfEmpty(expiryAt).Max();
                return Stopwatch.GetElapsedTime(latest).TotalMilliseconds >= 750;
            }, "Actual source HP did not settle after the native removal barrier; all pending frames remain retained.", 5000);
            var expired = await ObserveWindow("transfer/online-expired-no-share", expiryAt, waitSeconds * 1000, positive: false, casterOnline: true);
            log.Refresh();
            var expiryNoShare = expired.NpcHits.Any(hit => hit.Target == harp.Character.Id)
                && expired.OwnHp.Any(hp => hp.Observer == harp.Character.Id && hp.Target == harp.Character.Id && hp.Delta < 0)
                && !expired.OwnHp.Any(hp => hp.Observer == shield.Character.Id && hp.Target == shield.Character.Id && hp.Delta < 0)
                && !expired.Typed.Any(value => value.Protected == harp.Character.Id && value.Protector == shield.Character.Id);
            checkpoints.Add(new { Phase = phase, ActualNativeRemovals = removals, RemovalBarrierAt = expiryAt, Window = expired, NoFurtherShare = expiryNoShare,
                Boundary = "Caster remains alive and online. All matching real S28356 removals precede this barrier; it is never inferred from the advertised TTL. Source-HP quiet waiting does not move the window start: every negative source HP frame after this barrier remains in the no-share check. Earlier delayed cuts remain in the raw capture." });
            Require(expiryNoShare, "Real online expiry did not establish an actual protected hit without further source HP loss/share.");

            phase = "transfer/real-cooldown-and-friendly-healing";
            await WaitBossPauseWithHealing(() => shield.BossNativeSkillReady(transfer),
                "Transfer's actual native cooldown did not become ready within its bounded wait.", waitSeconds * 1000,
                remaining => HealDuringBossPause([harp], skills, variables, wire, casts, castObservations, failures, phase, 4500, remaining));
            await TransferFleetReady();
            var second = await CastRelation("transfer/fresh-relation-before-caster-exit", pull: false);
            phase = "transfer/caster-normal-disconnect-release";
            var ownerBeforeExit = roster.ReadOwner(shield.Character);
            var shieldBeforeExit = shield.CaptureBossHealth();
            checkpoints.Add(new { Phase = phase, ExitRequestedAt = Stopwatch.GetTimestamp(), Owner = ownerBeforeExit,
                Shield = shieldBeforeExit, Protected = harp.CaptureBossHealth(),
                Boundary = "Normal connection disposal and authoritative release; no10s menu countdown, owner clearing or fabricated confirmation." });
            await shield.Close(); await WaitReleased(roster.Target, shield.Character);
            var ownerAfterExit = roster.ReadOwner(shield.Character);
            Require(!ownerAfterExit.OwnerPresent, "Caster did not reach actual Confirmed normal release.");
            var exitedAt = Stopwatch.GetTimestamp();
            var secondDeadline = second.Relation.At + (long)(Math.Max(0, second.Relation.RemainingTenths * 100 - 200) * Stopwatch.Frequency / 1000d);
            phase = "transfer/caster-left-before-original-deadline";
            checkpoints.Add(new { Phase = phase, ExitConfirmedAt = exitedAt, Owner = ownerAfterExit,
                OriginalAdvertisedConservativeDeadline = secondDeadline, Protected = harp.CaptureBossHealth(),
                Boundary = "Actual normal disconnect/Confirmed release, recorded before the following observation can fail or the protected owner can naturally die." });
            var left = await ObserveWindow(phase, exitedAt, waitSeconds * 1000, positive: false, casterOnline: false);
            var earlyHit = left.NpcHits.FirstOrDefault(hit => hit.Target == harp.Character.Id && hit.At < secondDeadline);
            log.Refresh();
            var leftNoShare = earlyHit is not null && !left.Typed.Any(value => value.Protected == harp.Character.Id
                && value.Protector == shield.Character.Id);
            checkpoints.Add(new { Phase = phase, Before = ownerBeforeExit, After = ownerAfterExit, ShieldBeforeExit = shieldBeforeExit,
                ExitConfirmedAt = exitedAt, OriginalNativeRelationDeadline = secondDeadline, ActualProtectedHitBeforeOriginalExpiry = earlyHit,
                Window = left, NoFurtherShareBeforeExpiry = leftNoShare,
                Boundary = "Caster-left isolation requires this real hit before the conservative deadline derived from this actual advertised relation TTL, with200ms margin. It does not prove exact runtime expiry. Later hits only prove post-expiry behavior; source HP cannot be fabricated after its connection leaves." });
            var typed = log.Events.Where(value => value.Protected == harp.Character.Id && value.Protector == shield.Character.Id && value.Attacker == boss).ToArray();
            var instances = typed.Select(value => value.Instance).Distinct().ToArray();
            var casterGenerations = typed.Select(value => value.ProtectorIncarnation).Distinct().ToArray();
            var firstInstance = first.Window.Typed.Select(value => value.Instance).Distinct().ToArray();
            var secondInstance = second.Window.Typed.Select(value => value.Instance).Distinct().ToArray();
            var typedFence = log.Available && first.Window.TypedPositive && second.Window.TypedPositive
                && firstInstance.Length == 1 && secondInstance.Length == 1 && firstInstance[0] != secondInstance[0]
                && casterGenerations.Length == 1
                && typed.Select(value => value.ProtectedIncarnation).Distinct().Count() == 1
                && typed.Select(value => value.AttackerIncarnation).Distinct().Count() == 1;
            var passed = first.Window.WirePositive && second.Window.WirePositive && expiryNoShare && leftNoShare && typedFence;
            await Save();
            completion = new { Completed = true, Passed = passed, PositiveWire = first.Window.WirePositive && second.Window.WirePositive,
                TypedExactOriginalInstanceAndShare = typedFence, OnlineExpiryNoFurtherShare = expiryNoShare,
                CasterExitBeforeOriginalExpiryNoFurtherShare = leftNoShare, Instances = instances,
                CasterIncarnations = casterGenerations, Retained = true, BossVictory = false,
                Boundary = "Two-person controlled2075 lifecycle only. Missing typed log or a missed actual advertised-TTL caster-exit window is unestablished, not a synthetic pass. Current source modifiers can extend the base6s input; retain actual per-owner TTL and real removals. AoE simultaneous beneficiaries remain with the five-player Boss batch." };
            Require(passed, "Transfer probe retained incomplete exact typed/share or actual native-TTL lifecycle evidence; no guessed transfer/exit success was accepted.");
        }
        catch (Exception error) when (error is not OutOfMemoryException)
        { primary = error; await Write("failure.json", new { Phase = phase, Error = error.ToString(), Retained = true }); throw; }
        finally
        {
            if (boss != 0 && harp is not null)
                checkpoints.Add(new { Phase = "controlled-actor-retained", Actor = boss, State = harp.bossNativeActors.GetValueOrDefault(boss),
                    BossVictory = false, Boundary = "No GM damage/kill cleanup was sent. A retained living controlled actor is not a battle victory; normal owner departure lets its actual AI retire/return naturally." });
            foreach (var role in roles)
            {
                try { await role.Close(); await WaitReleased(roster.Target, role.Character); }
                catch (Exception error) when (error is not OutOfMemoryException)
                { failures.Enqueue(new(role.Character.Id, null, "normal-release", Stopwatch.GetTimestamp(), error.ToString(), "Release failure retained; no owner clearing.")); primary ??= error; }
            }
            foreach (var tap in taps) tap.Dispose();
            await Save();
            await Write("release.json", new { Members = members.Select(member => new { member.Character.Id, Owner = roster.ReadOwner(member.Character) }),
                Retained = true, Failure = primary?.ToString() });
        }
        if (primary is not null) throw primary;
        if (completion is not null) await Write("complete.json", completion);

        async Task<(BossEidolonBuff Relation, TransferWindow Window)> CastRelation(string label, bool pull)
        {
            var caster = shield ?? throw new InvalidOperationException("Original transfer caster has not entered.");
            var beneficiary = harp ?? throw new InvalidOperationException("Original transfer beneficiary has not entered.");
            phase = label;
            Require(caster.BossOwnHp > 0 && beneficiary.BossOwnHp > 0, "A natural death cannot be repaired with in-encounter GM HP.");
            var receipt = await caster.PartyCast(transfer, [checked((uint)beneficiary.Character.Id)], label, 500,
                allowPrimaryMissRetry: false, preparePositivePosition: false, prepareHealingRoom: false);
            var sent = receipt.RequestSentTimestamp;
            casts.Enqueue(receipt);
            Require(receipt.Accepted && !receipt.Rejected && receipt.Failures == 0 && receipt.Cancellations == 0,
                "Actual native transfer input was rejected/cancelled.");
            await WaitTransfer(() => HasOwnBuff(beneficiary, 51410, sent) && HasOwnBuff(caster, 51443, sent),
                "Actual friendly51410 and caster51443 did not both publish from this input.", 8000);
            var relation = OwnBuff(beneficiary, 51410, sent);
            var ownShield = OwnBuff(caster, 51443, sent);
            Require(relation.SourceKey != 0 && relation.SourceKey == ownShield.SourceKey,
                "The actual friend relation and caster shield have different original source discriminators.");
            checkpoints.Add(new { Phase = label, Receipt = receipt, ProtectedRelation = relation, CasterShield = ownShield,
                Owner = roster.ReadOwner(caster.Character), Percentage = command.Percentage });
            if (pull)
            {
                await StopBossTeamDamage(roles);
                var at = Stopwatch.GetTimestamp();
                await beneficiary.PartyWire.Send(new PacketWriter(CombatRequests.OrdinaryAttackMessage).U32(boss).Byte(0).Build());
                try { await WaitTransfer(() => wire.Any(frame => frame.Observer == beneficiary.Character.Id && frame.At >= at
                    && IsBossOrdinaryOutcome(frame, checked((uint)beneficiary.Character.Id), boss)), "The real harp pull had no first native outcome.", 8000); }
                finally { await StopBossTeamDamage(roles); }
                Require(wire.Any(frame => frame.Observer == beneficiary.Character.Id && frame.At >= at
                    && IsBossOrdinaryDamage(frame, checked((uint)beneficiary.Character.Id), boss)), "Actual harp pull was a Miss; damage/threat was not fabricated.");
            }
            var window = await ObserveWindow(label, sent, Math.Min(7000, waitSeconds * 1000), positive: true, casterOnline: true);
            return (relation, window);
        }
        bool HasOwnBuff(Role owner, uint effect, long since) => wire.Any(frame => frame.Observer == owner.Character.Id && frame.At >= since
            && frame.Opcode == BuffPackets.AddMessage && ReadBossEidolonBuff(frame) is var buff && buff.Target == owner.Character.Id && buff.Effect == effect);
        BossEidolonBuff OwnBuff(Role owner, uint effect, long since) => wire.Where(frame => frame.Observer == owner.Character.Id
                && frame.At >= since && frame.Opcode == BuffPackets.AddMessage).Select(ReadBossEidolonBuff)
            .First(value => value.Target == owner.Character.Id && value.Effect == effect);
        bool HasOwnRemoval(Role owner, uint effect, uint source, long since) => wire.Any(frame => frame.Observer == owner.Character.Id
            && frame.At >= since && frame.Opcode == BuffPackets.RemoveMessage && ReadBossEidolonBuff(frame) is var buff
            && buff.Target == owner.Character.Id && buff.Effect == effect && buff.SourceKey == source);
        BossEidolonBuff OwnRemoval(Role owner, uint effect, uint source, long since) => wire.Where(frame => frame.Observer == owner.Character.Id
                && frame.At >= since && frame.Opcode == BuffPackets.RemoveMessage).Select(ReadBossEidolonBuff)
            .First(value => value.Target == owner.Character.Id && value.Effect == effect && value.SourceKey == source);
        async Task<TransferWindow> ObserveWindow(string label, long started, int milliseconds, bool positive, bool casterOnline)
        {
            var caster = shield ?? throw new InvalidOperationException("Original transfer caster has not entered.");
            var beneficiary = harp ?? throw new InvalidOperationException("Original transfer beneficiary has not entered.");
            var healthSnapshotAt = Stopwatch.GetTimestamp();
            var before = roles.Where(role => casterOnline || role == beneficiary).Select(role => role.CaptureBossHealth()).ToArray();
            var startedUtc = clockUtc + Stopwatch.GetElapsedTime(clockAt, started);
            await WaitTransfer(() =>
            {
                if (positive) Require(beneficiary.BossOwnHp > 0 && caster.BossOwnHp > 0,
                    "Natural incoming damage killed a positive transfer participant.");
                else if (casterOnline) Require(caster.BossOwnHp > 0, "Online-expiry caster died; source lifecycle was not isolated.");
                var snapshot = wire.Where(frame => frame.At >= started).ToArray();
                var hp = OwnHealth(snapshot);
                var hits = TransferNpcHits(snapshot.Where(frame => frame.Observer == beneficiary.Character.Id).ToArray(), boss)
                    .Where(hit => hit.Target == beneficiary.Character.Id).ToArray();
                if (!positive)
                {
                    if (beneficiary.BossOwnHp == 0)
                        return FindTransferNaturalDeath(hits, TransferOwnHpTimeline(wire.ToArray(), healthBaselines), checked((uint)beneficiary.Character.Id), started) is not null;
                    return hits.Length > 0 && hp.Any(value => value.Observer == beneficiary.Character.Id && value.Target == beneficiary.Character.Id && value.Delta < 0);
                }
                // An earlier direct result plus an unrelated periodic transfer
                // is not a direct positive. Wait for one actual matched cut.
                log.Refresh();
                var nowUtc = clockUtc + Stopwatch.GetElapsedTime(clockAt, Stopwatch.GetTimestamp());
                var candidates = log.Events.Where(value => value.Utc >= startedUtc && value.Utc <= nowUtc
                    && value.Protected == beneficiary.Character.Id && value.Protector == caster.Character.Id && value.Attacker == boss).ToArray();
                var candidatePoints = TransferOwnHpTimeline(wire.ToArray(), healthBaselines).Where(value => value.Frame.At >= started).ToArray();
                return MatchTransferCuts(candidates, hits, candidatePoints, clockAt, clockUtc).Any(value => value.Complete && value.IncomingHit is not null);
            }, "Actual NPC/source/target and required double-HP transfer evidence was not observed in the bounded window.", milliseconds);
            await Task.Delay(250);
            log.Refresh();
            var ended = Stopwatch.GetTimestamp();
            var endedUtc = clockUtc + Stopwatch.GetElapsedTime(clockAt, ended);
            var raw = wire.Where(frame => frame.At >= started && frame.At <= ended).ToArray();
            var health = OwnHealth(raw);
            var attacks = TransferNpcHits(raw.Where(frame => frame.Observer == beneficiary.Character.Id).ToArray(), boss);
            var actual = log.Events.Where(value => value.Utc >= startedUtc && value.Utc <= endedUtc
                && value.Protected == beneficiary.Character.Id && value.Protector == caster.Character.Id && value.Attacker == boss).ToArray();
            var wirePositive = attacks.Any(value => value.Target == beneficiary.Character.Id)
                && !attacks.Any(value => value.Target == caster.Character.Id)
                && health.Any(value => value.Observer == beneficiary.Character.Id && value.Target == beneficiary.Character.Id && value.Delta < 0)
                && health.Any(value => value.Observer == caster.Character.Id && value.Target == caster.Character.Id && value.Delta < 0);
            var sourceHp = -health.Where(value => value.Observer == caster.Character.Id && value.Target == caster.Character.Id && value.Delta < 0).Sum(value => value.Delta);
            var points = TransferOwnHpTimeline(wire.ToArray(), healthBaselines).Where(value => value.Frame.At >= started && value.Frame.At <= ended).ToArray();
            var cuts = MatchTransferCuts(actual, attacks, points, clockAt, clockUtc);
            var naturalDeath = FindTransferNaturalDeath(attacks, points, checked((uint)beneficiary.Character.Id), started);
            var oneIdentity = actual.Length > 0 && actual.Select(value => value.Instance).Distinct().Count() == 1
                && actual.Select(value => value.ProtectedIncarnation).Distinct().Count() == 1
                && actual.Select(value => value.ProtectorIncarnation).Distinct().Count() == 1
                && actual.Select(value => value.AttackerIncarnation).Distinct().Count() == 1;
            var typedValues = actual.Length > 0 && actual.All(value => value.Effect == 51410 && value.Slot == command.SourceSlot
                && value.Instance != Guid.Empty && value.ProtectedIncarnation != Guid.Empty
                && value.ProtectorIncarnation != Guid.Empty && value.AttackerIncarnation != Guid.Empty
                && value.Share == CandidateDamageTransferMath.Share(value.Input, command.Percentage) && value.Share > 0
                && value.SourceBefore > value.SourceAfter && (long)value.SourceBefore - value.SourceAfter <= value.Share);
            var aggregateMatches = actual.Sum(value => (long)value.SourceBefore - value.SourceAfter) == sourceHp;
            var typedPositive = log.Available && oneIdentity && typedValues && aggregateMatches && cuts.All(value => value.Complete)
                && cuts.Any(value => value.IncomingHit is not null);
            var typedStatus = typedPositive ? "single-original-instance-every-cut-hp-point-qualified"
                : actual.Length == 0 ? "no-typed-cut-observed"
                : !oneIdentity ? "partial-multiple-or-unqualified-window-identities"
                : !typedValues ? "typed-value-or-incarnation-proof-failed"
                : aggregateMatches ? "partial-aggregate-only-or-ambiguous-hp-points" : "typed-and-own-hp-values-disagree";
            var window = new TransferWindow(label, started, startedUtc, healthSnapshotAt, ended, endedUtc, before,
                roles.Where(role => casterOnline || role == beneficiary).Select(role => role.CaptureBossHealth()).ToArray(),
                attacks, health, actual, cuts, wirePositive, typedPositive, typedStatus, beneficiary.BossOwnHp > 0, naturalDeath,
                "Each owner's own HP stream counted once. Before is captured at HealthSnapshotAt, which may follow this window's original input/pull; endpoint subtraction is not its damage proof. Each positive window must have one original instance and consistent nonempty beneficiary/caster/attacker incarnations. Each typed cut requires a unique source HP point whose replayed absolute Before/After agrees, and a unique NPC-result/beneficiary-HP pair within1000ms of the typed timestamp (result/HP within100ms), with no point reused. The actual CUT4 transport delayed a matched source point by457ms; time remains bounded and identities/absolute values remain strict. HP packets carry no instance/cast ID: temporal association remains a local controlled-probe boundary. Coalesced/ambiguous cuts or a total-only match remain partial. Typed Protection is a death-protection effect ID, not ordinary shield51443. Actual native51443 plus0<sourceLoss<=share is observed; its exact mitigation percentage and exclusivity are not asserted by this test.");
            windows.Add(window); return window;
        }
        Task Save()
        {
            log.Refresh();
            return Write("evidence.json", new { Roles = members.Select(member => new { member.Character.Id, member.Character.AccountId, member.Character.ClassId }),
                Clock = new { clockAt, clockUtc, StopwatchFrequency = Stopwatch.Frequency }, Phase = phase, Frames = wire.ToArray(),
                Casts = casts.ToArray(), CastObservations = castObservations.ToArray(), Failures = failures.ToArray(),
                Checkpoints = checkpoints, HealthBaselines = healthBaselines, Windows = windows, MapLog = log.Snapshot(), Retained = true, BossVictory = false });
        }
        Task Write(string name, object value) => File.WriteAllTextAsync(Path.Combine(evidence, name), JsonSerializer.Serialize(value, new JsonSerializerOptions { WriteIndented = true }));
    }

    private static BossEidolonHealth[] OwnHealth(BossNativeFrame[] frames) => frames
        .Where(frame => frame.Opcode is ActorStatePackets.PropertyDeltaMessage or MeleeAttributeResultPackets.Message)
        .Select(ReadBossEidolonHealth).OfType<BossEidolonHealth>().Where(value => value.Observer == value.Target).ToArray();
    private static TransferHpPoint[] TransferOwnHpTimeline(BossNativeFrame[] frames, IReadOnlyDictionary<uint, TransferHealthBaseline> baselines)
    {
        var hp = baselines.ToDictionary(pair => pair.Key, pair => pair.Value.Health.Hp);
        var points = new List<TransferHpPoint>();
        foreach (var frame in OwnHealth(frames).OrderBy(value => value.At))
        {
            if (!baselines.TryGetValue(frame.Target, out var baseline) || frame.At <= baseline.At) continue;
            var before = hp[frame.Target]; var after = checked(before + frame.Delta);
            points.Add(new(frame, before, after)); hp[frame.Target] = after;
        }
        return points.ToArray();
    }
    private static TransferCut[] MatchTransferCuts(TransferTyped[] typed, TransferHit[] hits, TransferHpPoint[] points,
        long clockAt, DateTimeOffset clockUtc)
    {
        var result = new List<TransferCut>();
        var usedHp = new HashSet<BossEidolonHealth>(); var usedHits = new HashSet<TransferHit>();
        foreach (var value in typed.OrderBy(value => value.Utc))
        {
            var at = clockAt + (long)((value.Utc - clockUtc).TotalSeconds * Stopwatch.Frequency);
            bool Near(long point, double ms) => Math.Abs((double)point - at) * 1000 / Stopwatch.Frequency <= ms;
            var expected = (long)value.SourceBefore - value.SourceAfter;
            var sources = points.Where(point => !usedHp.Contains(point.Frame) && point.Frame.Observer == value.Protector
                && point.Frame.Target == value.Protector && point.Frame.Delta == -expected && expected > 0
                && point.Before == value.SourceBefore && point.After == value.SourceAfter && Near(point.Frame.At, 1000)).ToArray();
            var primary = (from hit in hits
                where !usedHits.Contains(hit) && hit.Source == value.Attacker && hit.Target == value.Protected
                    && value.Input >= value.Share && hit.Amount > 0 && hit.Amount <= value.Input - value.Share && Near(hit.At, 1000)
                from point in points
                where !usedHp.Contains(point.Frame) && point.Frame.Observer == value.Protected && point.Frame.Target == value.Protected
                    && point.Frame.Delta == -hit.Amount && Near(point.Frame.At, 1000)
                    && Math.Abs((double)point.Frame.At - hit.At) * 1000 / Stopwatch.Frequency <= 100
                select (Hit: hit, Hp: point)).ToArray();
            var complete = sources.Length == 1 && primary.Length == 1;
            if (complete) { usedHp.Add(sources[0].Frame); usedHp.Add(primary[0].Hp.Frame); usedHits.Add(primary[0].Hit); }
            result.Add(new(value, expected, sources.Length == 1 ? sources[0] : null,
                primary.Length == 1 ? primary[0].Hit : null, primary.Length == 1 ? primary[0].Hp : null,
                complete, complete ? "unique-source-before-after-and-protected-hit-hp-point"
                    : sources.Length != 1 ? "partial-source-hp-point-missing-or-ambiguous" : "partial-protected-hit-hp-point-missing-or-ambiguous"));
        }
        return result.ToArray();
    }
    private static TransferNaturalDeath? FindTransferNaturalDeath(TransferHit[] hits, TransferHpPoint[] points, uint target, long since)
    {
        var matches = (from point in points
            where point.Frame.Target == target && point.Frame.Observer == target && point.Frame.At >= since
                && point.Before > 0 && point.After == 0 && point.Frame.Delta == -point.Before
            from hit in hits
            where hit.Target == target && hit.At >= since && hit.Amount > 0
                && -point.Frame.Delta == Math.Min(hit.Amount, point.Before)
                && Math.Abs((double)point.Frame.At - hit.At) * 1000 / Stopwatch.Frequency <= 100
            select new TransferNaturalDeath(hit, point,
                "Actual own HP reaches0 and the exact NPC positive result agrees after current-HP overkill cap. This is death, not survival or a fabricated damage assignment.")).ToArray();
        return matches.Length == 1 ? matches[0] : null;
    }
    private static TransferHit[] TransferNpcHits(BossNativeFrame[] frames, uint boss) => frames.Where(frame => frame.Opcode is SkillResultPackets.Message or OrdinaryMeleePackets.Message)
        .Select(frame =>
        {
            if (frame.Opcode == SkillResultPackets.Message && WhipReadDamage(Convert.FromHexString(frame.Hex)) is { } result
                && result.Source == boss && IsPositiveBossPetDamage(result))
                return new TransferHit(frame.At, frame.Opcode, result.Source, result.Target, result.Skill, result.Value, frame.Hex);
            if (frame.Opcode == OrdinaryMeleePackets.Message && ReadBossOrdinary(frame) is { } melee && melee.Source == boss
                && melee.Amount > 0 && melee.Animation == ushort.MaxValue && (melee.Flags & (8 | HealingPackets.RecoveryFlag)) == 0)
                return new TransferHit(frame.At, frame.Opcode, melee.Source, melee.Target, null, melee.Amount, frame.Hex);
            return null;
        }).OfType<TransferHit>().DistinctBy(value => (value.At, value.Hex)).ToArray();
    private static async Task WaitTransfer(Func<bool> ready, string message, int milliseconds)
    {
        var started = Stopwatch.GetTimestamp();
        while (!ready()) { Require(Stopwatch.GetElapsedTime(started).TotalMilliseconds < milliseconds, message); await Task.Delay(15); }
    }
    private static async Task TransferFleetReady()
    {
        using var response = await http.GetAsync("/health");
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Require(response.IsSuccessStatusCode && document.RootElement.GetProperty("status").GetString() == "ready",
            "Shared fleet is not Ready; stop dependent native transfer work and preserve evidence.");
    }

    private sealed class TransferLogCapture
    {
        private readonly string? path;
        private readonly long start;
        private long cursor;
        private readonly MemoryStream bytes = new();
        private string partial = "";
        private readonly List<TransferTyped> events = [];
        private string? fault;
        internal bool Available => path is not null && fault is null;
        internal IReadOnlyList<TransferTyped> Events => events;
        internal TransferLogCapture(string? configured)
        {
            if (string.IsNullOrWhiteSpace(configured)) { fault = "HXSY_TRANSFER_MAP_LOG not supplied; wire alone cannot prove original2075 instance/share."; return; }
            path = Path.GetFullPath(configured);
            if (!File.Exists(path)) { fault = "Selected actual Map stdout does not exist."; return; }
            start = cursor = new FileInfo(path).Length;
        }
        internal void Refresh()
        {
            if (!Available) return;
            try
            {
                using var input = new FileStream(path!, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                if (input.Length < cursor) throw new InvalidDataException("Actual Map log was truncated/rotated during the probe.");
                var length = input.Length - cursor;
                if (bytes.Length + length > 4 * 1024 * 1024) throw new InvalidDataException("Actual Map log capture exceeded bounded4MiB; no silent truncated proof.");
                input.Position = cursor; var batch = new byte[checked((int)length)]; input.ReadExactly(batch); cursor += length;
                bytes.Write(batch); var text = partial + Encoding.UTF8.GetString(batch); var lines = text.Split('\n'); partial = lines[^1];
                foreach (var line in lines.Take(lines.Length - 1))
                {
                    var match = TransferLogPattern.Match(line.TrimEnd('\r'));
                    if (!match.Success) continue;
                    uint Number(string key) => uint.Parse(match.Groups[key].Value, CultureInfo.InvariantCulture);
                    uint Actor(string key) => uint.Parse(match.Groups[key].Value, NumberStyles.HexNumber, CultureInfo.InvariantCulture);
                    Guid Token(string key) => Guid.ParseExact(match.Groups[key].Value, "N");
                    events.Add(new(DateTimeOffset.Parse(match.Groups["utc"].Value, CultureInfo.InvariantCulture), Number("effect"), checked((int)Number("slot")), Token("instance"),
                        Actor("protected"), Token("protectedToken"), Actor("protector"), Token("protectorToken"), Actor("attacker"), Token("attackerToken"),
                        Number("input"), Number("share"), Number("before"), Number("after"), Number("protection"), line));
                }
            }
            catch (Exception error) when (error is IOException or InvalidDataException or FormatException or OverflowException)
            { fault = error.ToString(); }
        }
        internal object Snapshot() => new { Path = path, InitialByteOffset = start, FinalByteOffset = cursor,
            CapturedBytes = bytes.Length, CapturedWindowSha256 = Convert.ToHexString(SHA256.HashData(bytes.ToArray())),
            Available, Fault = fault, Events = events, TrailingPartialLine = partial,
            Boundary = "Read-only append window of the caller-selected actual Map stdout. It is not an immutable full-file hash or a fabricated scene snapshot." };
    }
    private static readonly Regex TransferLogPattern = new(@"\[(?<utc>[^\]]+)\] damage transfer committed: effect=(?<effect>\d+), slot=(?<slot>\d+), instance=(?<instance>[0-9a-fA-F]{32}), protected=0x(?<protected>[0-9a-fA-F]{8})/(?<protectedToken>[0-9a-fA-F]{32}), protector=0x(?<protector>[0-9a-fA-F]{8})/(?<protectorToken>[0-9a-fA-F]{32}), attacker=0x(?<attacker>[0-9a-fA-F]{8})/(?<attackerToken>[0-9a-fA-F]{32}), input=(?<input>\d+), share=(?<share>\d+), sourceBefore=(?<before>\d+), sourceAfter=(?<after>\d+), protection=(?<protection>\d+), noChain=true", RegexOptions.CultureInvariant);
}
