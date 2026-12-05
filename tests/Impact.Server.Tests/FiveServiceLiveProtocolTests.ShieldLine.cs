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
    private sealed record ShieldLineAction(uint Cast, ushort Skill, uint Source, uint Target, long At,
        ScenePoint Origin, ScenePoint Aim, BossHealth Front, BossHealth Rear, string Hex);
    private sealed record ShieldLineTyped(DateTimeOffset Utc, ushort Skill, uint Cast, int Slice, uint Owner,
        Guid OwnerIncarnation, uint Effect, int Slot, Guid Instance, uint Caster, Guid CasterIncarnation,
        string Expires, float Distance, uint[] Excluded, string Raw);
    private sealed record ShieldLineWindow(string Phase, ShieldLineAction Action, bool Geometry,
        PartyResultFrame[] FrontHits, PartyResultFrame[] RearHits, BossEidolonHealth[] FrontHp,
        BossEidolonHealth[] RearHp, ShieldLineTyped[] Blocked, bool Passed, string Boundary);
    private sealed record ShieldLineMovement(uint Actor, long At, ScenePoint Position, string Hex);
    private sealed class ShieldLineUnestablished(string message) : Exception(message);

    // One retained shield + harp. Baseline and post-expiry must both actually
    // hit the rear; an absent result alone never proves linear protection.
    internal static async Task ShieldLinearBlock()
    {
        var resources = Resources(); var skills = new ClientSkillCatalog(resources);
        var variables = new ClientSpellVariableCatalog(resources);
        var scenes = new ClientSceneCatalog(resources.DatabasePath, resources.GameSha256, resources.PackageIndexSha256);
        var programs = new ClientCombatEffectProgramCatalog(new(resources), new(resources));
        var bossTemplate = uint.TryParse(Environment.GetEnvironmentVariable("HXSY_SHIELD_LINE_BOSS_ID"), out var configured) ? configured : 61103;
        var biology = scenes.GetBiologyDefinition(bossTemplate);
        var profile = new ClientMonsterSkillCatalog(resources).Get(biology) ?? throw new InvalidDataException("Current line Boss absent.");
        Require(profile.Gaps.Count == 0 && profile.Actions.Count == 1 && profile.CandidateBirthEffects.Count == 0
            && profile.Phases.All(p => p.StageEffectId == 0 && p.TimedSkills.Count == 0), "Line isolation requires a complete single-action canonical graph without extra birth/stage/timed owners.");
        var action = profile.Actions.Values.Single(); var line = action.Definition;
        Require(action.EffectGaps.Count == 0 && line.AreaShapeMode == 1 && line.TargetMode is 4 or 5
            && line.AreaShapeExtent > 0 && line.MaximumRange > 12 && line.AdditionalRootEffects is null && line.GroundField is null,
            "Selected canonical action is not a complete isolated sourced line.");
        foreach (var root in line.EffectIds.Where(id => id != 0))
        {
            var p = programs.Get(root).Program;
            Require(p is { Gaps.Count: 0, PeriodicHealth.Count: 0, PeriodicCommands.Count: 0, Once.Count: 0,
                End.Count: 0, EventProgram: null, PassiveSourceLifecycle: null, DamageTransfers.Count: 0, LinearBlocks.Count: 0,
                Controls.Count: 0, Movement.Count: 0, SpellHits.Count: 0, Forms.Count: 0, Rides.Count: 0,
                PetModifiers.Count: 0, Shields.Count: 0, DeathProtections.Count: 0, HealthFloors.Count: 0 }
                && p.Definition.PeriodTenths == 0,
                "Line HP isolation cannot silently include DOT/child/event/unknown root programs.");
        }
        var shieldSkill = skills.GetByClientId(51406) ?? throw new InvalidDataException("Current51406 absent.");
        var budget = int.TryParse(Environment.GetEnvironmentVariable("HXSY_SHIELD_LINE_WAIT_SECONDS"), out var seconds) ? seconds : 60;
        Require(budget is >= 20 and <= 120, "Natural AI observation must be bounded to20..120 seconds.");
        var rounds = int.TryParse(Environment.GetEnvironmentVariable("HXSY_SHIELD_LINE_ROUNDS"), out var count) ? count : 3;
        Require(rounds is >= 1 and <= 5, "Natural active-source rounds must be bounded to1..5.");
        var evidence = Path.GetFullPath(Environment.GetEnvironmentVariable("HXSY_SHIELD_LINE_EVIDENCE")
            ?? "work/logs/20261018/shield-linear-block-" + DateTimeOffset.UtcNow.ToString("HHmmss"));
        var assemblyX = Environment.GetEnvironmentVariable("HXSY_SHIELD_LINE_ASSEMBLY_X");
        var assemblyY = Environment.GetEnvironmentVariable("HXSY_SHIELD_LINE_ASSEMBLY_Y");
        ScenePoint? assembly = null;
        if (assemblyX is not null || assemblyY is not null)
        {
            Require(float.TryParse(assemblyX, NumberStyles.Float, CultureInfo.InvariantCulture, out var x)
                && float.TryParse(assemblyY, NumberStyles.Float, CultureInfo.InvariantCulture, out var y)
                && float.IsFinite(x) && float.IsFinite(y),
                "Both optional line assembly coordinates must be finite current observed positions.");
            assembly = new(float.Parse(assemblyX!, CultureInfo.InvariantCulture), float.Parse(assemblyY!, CultureInfo.InvariantCulture));
        }
        Directory.CreateDirectory(evidence);
        var log = new ShieldLineLogCapture(Environment.GetEnvironmentVariable("HXSY_SHIELD_LINE_MAP_LOG"));
        (string Name, string Key)[] names = [("剑盾", "shield"), ("小竖琴", "harp"), ("双手杖", "staff"),
            ("法书", "book"), ("魔枪", "lance"), ("圣剑", "holy")];
        var professions = names.Select(n => (Mask: skills.Classes.Single(c => c.Name == n.Name).ClassMask, n.Key, Name: "组测" + n.Name)).ToArray();
        await using var roster = new PersistentCombatRoster(Directory.GetCurrentDirectory(), 1, professions,
            "six-profession-party-experts60", readExistingOnly: true);
        var members = roster.LoadExisting().Where(m => m.Character.ClassId == shieldSkill.ClassMask
            || m.Character.ClassId == skills.Classes.Single(c => c.Name == "小竖琴").ClassMask).ToArray();
        Require(members.Length == 2, "Line probe needs the two distinct retained shield/harp identities.");
        var wire = new ConcurrentQueue<BossNativeFrame>(); var actions = new ConcurrentQueue<ShieldLineAction>();
        var movement = new ConcurrentQueue<ShieldLineMovement>(); var observations = new List<object>();
        var recoveryCasts = new ConcurrentQueue<PartyCastReceipt>(); var recoveries = new ConcurrentQueue<BossCastObservation>();
        var recoveryFailures = new ConcurrentQueue<BossLocalFailure>();
        var casts = new List<PartyCastReceipt>(); var positions = new List<object>(); var windows = new List<ShieldLineWindow>();
        var initialHealth = new List<object>();
        var roles = new List<Role>(); var taps = new List<NativePacketObservation>();
        var ownerBefore = members.ToDictionary(m => m.Character.Id, m => roster.ReadOwner(m.Character));
        Require(ownerBefore.Values.All(o => !o.OwnerPresent), "Line probe cannot replace a live owner.");
        Role? shield = null, harp = null; uint boss = 0; var phase = "shield-line/admission";
        var clockAt = Stopwatch.GetTimestamp(); var clockUtc = DateTimeOffset.UtcNow;
        long preparingAt = 0, lastActionAt = 0, lastReformAt = 0, lastHealingAt = 0;
        Exception? primary = null; object? completion = null;
        try
        {
            await Healthy();
            foreach (var member in members)
            {
                var role = new Role(member.Character, member.Account, member.Password);
                if (member.Character.ClassId == shieldSkill.ClassMask) shield = role; else harp = role;
                role.bossExpectedTemplates = new HashSet<uint> { bossTemplate };
                role.onZoneOpened = native =>
                {
                    role.ResetPartyView(); role.ResetBookStaffHarpNative(); role.bossNativeActors.Clear(); role.eidolonNativeActors.Clear();
                    taps.Add(native.Observe(packet =>
                    {
                        role.ObservePartyRegistration(packet, resources); role.ObservePartyActor(packet);
                        role.ObserveWhipResource(packet); role.ObserveBookStaffHarpNative(packet);
                        role.ObserveBossNative(packet); role.ObserveEidolonNative(packet);
                        var at = Stopwatch.GetTimestamp();
                        wire.Enqueue(new(role.Character.Id, Volatile.Read(ref phase), at, Id(packet), Convert.ToHexString(packet)));
                        if (packet.Length >= 6 && (Id(packet) is MovementPackets.PositionAcknowledgementMessage or SceneEntityPackets.MoveMessage))
                        {
                            var moved = BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(2));
                            if (moved == role.Character.Id)
                                movement.Enqueue(new(moved, at, role.CaptureBossHealth().Position, Convert.ToHexString(packet)));
                            else if (role == harp && moved == boss && boss != 0)
                                movement.Enqueue(new(moved, at, role.ShieldLineTargetPosition(boss), Convert.ToHexString(packet)));
                        }
                        if (role == harp && boss != 0 && Id(packet) == MonsterSkillEventPackets.PreparationMessage
                            && packet.Length >= 26 && BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(4)) == boss
                            && BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(2)) == line.SkillId)
                            Volatile.Write(ref preparingAt, at);
                        if (role == harp && boss != 0 && Id(packet) == MonsterSkillEventPackets.CancellationMessage
                            && packet.Length >= 9 && BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(2)) == boss)
                            Volatile.Write(ref preparingAt, 0);
                        if (role == harp && shield is not null && boss != 0 && Id(packet) == MonsterSkillEventPackets.ActionMessage
                            && packet.Length >= 45 && BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(8)) == boss
                            && BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(6)) == line.SkillId)
                        {
                            Volatile.Write(ref preparingAt, 0); Volatile.Write(ref lastActionAt, at);
                            actions.Enqueue(new(BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(2)), line.SkillId, boss,
                                BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(24)), at, role.ShieldLineTargetPosition(boss),
                                new(BitConverter.ToSingle(packet, 28), BitConverter.ToSingle(packet, 32)),
                                shield.CaptureBossHealth(), harp.CaptureBossHealth(), Convert.ToHexString(packet)));
                        }
                        if (Id(packet) == RequestFailurePackets.FailureMessage) native.AcknowledgeExpectedFailure(packet);
                        return false;
                    }, 1));
                };
                roles.Add(role); await role.Connect(initializeGm: false);
                Require(role.BossMap == 3 && role.BossOwnHp > 0 && role.eidolonNativeActors.IsEmpty,
                    "Line probe requires living map3 owners and no active pet; no combat HP/god input is used.");
                var admitted = roster.ReadOwner(member.Character);
                Require(admitted.OwnerPresent && admitted.OwnerEpoch == ownerBefore[member.Character.Id].OwnerEpoch + 1,
                    "Line owner admission epoch differs.");
            }
            var front = shield ?? throw new InvalidOperationException("Actual shield absent.");
            var rear = harp ?? throw new InvalidOperationException("Actual harp absent.");
            var saved = new CharacterProgressStore(roster.Target).GetOrCreate(front.Character);
            var shieldTiming = ReadShieldTiming(front, saved.Level);
            // The current model's complete action bounds this one observation.
            // The extra1500ms is a local publication/transport margin, not a
            // longer effect lifetime or permission to send a second input.
            var shieldObservationMilliseconds = checked(Math.Max(shieldTiming.LastHitMilliseconds,
                Math.Max(shieldTiming.EndMilliseconds, shieldTiming.CastGateMilliseconds)) + 1500);
            Require(saved.WeaponExpert.Weapons.TryGetValue(saved.ClassMask, out var branches) && branches[0].Level >= 60,
                "Line probe does not manufacture left60 experience.");
            var expected = new ClientWeaponExpertEffectCatalog(resources).Project(saved with {
                WeaponExpert = saved.WeaponExpert with { SelectedBranch = 0 } },
                new PlayerAttributeFactory(checked((uint)front.Character.Id), PlayerAttributeMacroFactory.QualifiedDefinitions));
            front.partyExpectedGrants = expected.GrantedSkills; front.partyExpectedSwaps = expected.SwappedSkills;
            if (saved.WeaponExpert.SelectedBranch != 0) await front.SelectWhipExpert(0);
            await WaitWhipNativeGrants(front.partyLearned, expected.GrantedSkills, expected.SwappedSkills);
            Require(front.partyLearned.GetValueOrDefault(shieldSkill.SkillId) > 0, "51406 has no actual native grant.");
            await front.Gm("gm team " + front.Character.Id); await rear.Gm("gm team " + front.Character.Id);
            await Write("setup.json", new { Retained = true, Members = members.Select(m => new { m.Character.Id, m.Character.ClassId }),
                Owners = ownerBefore, resources.GameSha256, resources.PackageIndexSha256, NaturalActiveRounds = rounds,
                Biology = new { biology.ClientId, biology.DisplayName, biology.TemplateLevel, biology.TemplateMaxHp },
                ConfiguredAssembly = assembly,
                AssemblyBoundary = "Optional current observed location. Both retained owners move and acknowledge it before the new Boss birth; old controlled Bosses are retained, never GM-killed to repair isolation.",
                profile.Phases, Action = new { line.SkillId, line.AreaShapeMode, line.AreaShapeExtent, line.MaximumRange,
                    line.EffectIds, action.Hits, action.End, action.Cooldown }, Shield = shieldSkill,
                ShieldTiming = shieldTiming, ShieldObservationMilliseconds = shieldObservationMilliseconds,
                NativeLearned = front.partyLearned.OrderBy(p => p.Key),
                Boundary = "Current20percent AI stays unchanged. WireLevel remains separate from canonical template level. 51406 includes received-damage -100; active front may be a genuine zero-damage nonMiss." });
            phase = "shield-line/natural-prior-source-expiry";
            await Wait(() => !OwnLive(front, 51123) && !OwnLive(front, 51410) && !OwnLive(rear, 51410),
                "Old exact blocker/transfer source did not naturally clear.", 45000);
            if (assembly is { } assemblyPoint)
            {
                phase = "shield-line/pre-encounter-real-assembly";
                foreach (var role in roles) await role.ReturnToPartyBoss(assemblyPoint);
                Require(roles.All(role => BossDistanceSquared(role.CaptureBossHealth().Position, assemblyPoint) <= 4),
                    "Actual line assembly was not acknowledged by both owners.");
                positions.Add(new { Phase = phase, At = Stopwatch.GetTimestamp(), Requested = assemblyPoint,
                    Actual = roles.Select(role => role.CaptureBossHealth()).ToArray() });
            }
            foreach (var role in roles)
            {
                var before = role.CaptureBossHealth();
                if (before.Hp < before.Maximum)
                    await role.PrepareNativeProbeHealth("gm heal", hp => hp == role.CaptureBossHealth().Maximum,
                        "shield-line/before-encounter-baseline");
                var after = role.CaptureBossHealth();
                Require(after.Hp == after.Maximum, "One-time pre-encounter heal did not establish full actual health.");
                initialHealth.Add(new { role.Character.Id, Before = before, After = after,
                    Command = before.Hp < before.Maximum ? "gm heal" : "already-full-no-command",
                    Boundary = "Once before the new canonical Boss birth/pull. Subsequent damage is healed only by real profession skills; no combat GM HP/damage or god input." });
            }
            await Write("initial-health.json", initialHealth);
            await StopBossTeamDamage(roles);
            boss = await rear.SpawnNaturalBoss(bossTemplate);
            await Wait(() => roles.All(r => r.bossNativeActors.ContainsKey(boss)), "Both roles lack the actual canonical birth.", 15000);
            Require(rear.bossNativeActors[boss].Maximum == biology.TemplateMaxHp, "Actual canonical maxHP differs; no HP repair is sent.");
            phase = "shield-line/real-harp-pull";
            var pullAt = Stopwatch.GetTimestamp();
            await rear.PartyWire.Send(new PacketWriter(CombatRequests.OrdinaryAttackMessage).U32(boss).Byte(0).Build());
            try { await Wait(() => wire.Any(f => f.Observer == rear.Character.Id && f.At >= pullAt
                && IsBossOrdinaryDamage(f, checked((uint)rear.Character.Id), boss)), "Real harp pull lacks direct damage/threat.", 10000); }
            finally { await StopBossTeamDamage(roles); }
            await Reform();
            var baseline = await Observe("shield-line/baseline-both-direct-hp", Stopwatch.GetTimestamp(), positive: false, null);
            if (baseline is null) throw new ShieldLineUnestablished("Baseline natural line/geometry/direct HP was not established within the bound; no gameplay defect is inferred.");
            windows.Add(baseline); await Save();
            ShieldLineWindow? active = null; PartyBuffFrame? carrier = null; BossNativeFrame? removal = null;
            for (var round = 1; round <= rounds && active is null; round++)
            {
                phase = "shield-line/actual51406/round" + round;
                await front.WaitNativeProbeCooldown(shieldSkill); await MaybeHeal(); await Reform();
                Require(!OwnLive(front, 51123), "A previous51123 remains; never refresh it to extend an observation window.");
                var shieldCast = await front.PartyCast(shieldSkill, [checked((uint)front.Character.Id)], phase, shieldObservationMilliseconds,
                    allowPrimaryMissRetry: false, preparePositivePosition: false, prepareHealingRoom: false);
                casts.Add(shieldCast);
                Require(!shieldCast.Rejected && shieldCast.Failures == 0 && shieldCast.Cancellations == 0,
                    "Actual51406 has an explicit rejection/failure/cancellation; see its native frames.");
                if (!shieldCast.Accepted)
                {
                    observations.Add(new { Phase = phase, Status = "actual-input-observation-incomplete", Receipt = shieldCast,
                        Timing = shieldTiming, ObservationMilliseconds = shieldObservationMilliseconds,
                        Boundary = "One actual input has no native accepted acknowledgement and no explicit rejection/failure/cancellation in the complete sourced action window plus local margin. This is not classified as a rejected or cancelled skill; no input retry or blocker PASS is inferred." });
                    await Save();
                    throw new ShieldLineUnestablished("Actual51406 acknowledgement was not established in its sourced complete action window; outcome remains incomplete.");
                }
                await Wait(() => wire.Any(f => f.Observer == front.Character.Id && f.At >= shieldCast.RequestSentTimestamp
                    && LanceKillBuff(Convert.FromHexString(f.Hex)) is { Opcode: BuffPackets.AddMessage } b
                    && b.Actor == front.Character.Id && b.Effect == 51123 && b.SourceKey != 0), "Formal51123 was not published from51406.", 6000);
                var carrierFrame = wire.First(f => f.Observer == front.Character.Id && f.At >= shieldCast.RequestSentTimestamp
                    && LanceKillBuff(Convert.FromHexString(f.Hex)) is { Opcode: BuffPackets.AddMessage } b
                    && b.Actor == front.Character.Id && b.Effect == 51123 && b.SourceKey != 0);
                carrier = LanceKillBuff(Convert.FromHexString(carrierFrame.Hex))!;
                Require(carrier.RemainingTenths is > 0, "Formal51123 has no finite advertised source lifetime.");
                active = await Observe("shield-line/active-formal-instance/round" + round, carrierFrame.At, positive: true, carrier);
                if (active is not null) windows.Add(active);
                phase = "shield-line/actual51123-removal/round" + round;
                await Wait(() => wire.Any(f => f.Observer == front.Character.Id && f.At >= carrierFrame.At
                    && LanceKillBuff(Convert.FromHexString(f.Hex)) is { Opcode: BuffPackets.RemoveMessage } b
                    && b.Actor == front.Character.Id && b.Effect == 51123 && b.SourceKey == carrier.SourceKey),
                    "Exact51123 did not naturally publish removal; advertised TTL alone is insufficient.", 60000);
                removal = wire.First(f => f.Observer == front.Character.Id && f.At >= carrierFrame.At
                    && LanceKillBuff(Convert.FromHexString(f.Hex)) is { Opcode: BuffPackets.RemoveMessage } b
                    && b.Actor == front.Character.Id && b.Effect == 51123 && b.SourceKey == carrier.SourceKey);
                observations.Add(new { Round = round, SourceAdd = carrierFrame, Carrier = carrier, Removal = removal,
                    Status = active is null ? "active-proof-unestablished-see-natural-cast-observation" : "exact-block-proof-established",
                    Boundary = "No probability/HP/timing changes. Every retry waits actual source removal and natural skill cooldown; no source refresh." });
                await Save();
            }
            if (active is null || removal is null) throw new ShieldLineUnestablished("No exact active line block was established in bounded natural20percent rounds; see random/no-geometry/observed-nonpassing distinctions.");
            await Reform();
            var expired = await Observe("shield-line/expired-both-direct-hp", removal.At, positive: false, null);
            if (expired is null) throw new ShieldLineUnestablished("Post-removal natural line/geometry/direct HP was not established within the bound; no protection PASS is inferred.");
            windows.Add(expired); await Save();
            completion = new { Completed = true, Passed = baseline.Passed && active.Passed && expired.Passed,
                Baseline = baseline, Active = active, ExactNativeSource = carrier, ExactRemoval = removal, Expired = expired,
                Retained = true, BossVictory = false,
                Boundary = "Baseline and expiry require both real line victims and their own HP loss. Active additionally requires exact typed cast/instance/excluded rear and independent zero rear HP/root. A missing rear result alone never passes." };
        }
        catch (Exception error) when (error is not OutOfMemoryException)
        { primary = error; await Write("failure.json", new { Phase = phase, Error = error.ToString(),
            Classification = error is ShieldLineUnestablished ? "observation-incomplete" : "failure-requires-evidence-review", Retained = true }); throw; }
        finally
        {
            phase = "shield-line/normal-release";
            foreach (var role in roles)
                try { await role.Close(); await WaitReleased(roster.Target, role.Character); }
                catch (Exception error) when (error is not OutOfMemoryException) { primary ??= error; }
            foreach (var tap in taps) tap.Dispose();
            try { await Save(); }
            catch (Exception error) when (error is not OutOfMemoryException)
            { primary ??= error; await Write("evidence-save-failure.json", new { Error = error.ToString() }); }
            var owners = members.Select(m => new { m.Character.Id, Before = ownerBefore[m.Character.Id], After = roster.ReadOwner(m.Character) }).ToArray();
            var persisted = shield is null ? null : new CharacterProgressStore(roster.Target).GetOrCreate(shield.Character);
            await Write("release.json", new { Retained = true, Owners = owners, Failure = primary?.ToString(),
                PersistedShieldBranch = persisted?.WeaponExpert.SelectedBranch,
                ControlledBossRetained = boss == 0 ? null : harp?.bossNativeActors.GetValueOrDefault(boss), BossVictory = false });
            if (primary is null) Require(owners.All(o => !o.After.OwnerPresent && o.After.OwnerEpoch == o.Before.OwnerEpoch + 1)
                && persisted?.WeaponExpert.SelectedBranch == 0,
                "Line probe failed the exact Confirmed owner generation.");
        }
        if (primary is not null) throw primary;
        if (completion is not null) await Write("complete.json", completion);

        ShieldProbeActionTiming ReadShieldTiming(Role role, ushort level)
        {
            var body = (BinaryPrimitives.ReadUInt64LittleEndian(role.Character.Appearance.AsSpan(24, 8)) >> 36) & 3;
            var path = body switch { 0 => "char/g.kfm", 1 => "char/b.kfm", 2 => "char/l.kfm", _ => "char/s.kfm" };
            var model = new ClientModelActionCatalog(resources).Get(path).Definition
                ?? throw new InvalidDataException("Current retained shield model is unavailable.");
            var definition = new ClientTargetedSkillCatalog(resources).Get(shieldSkill.SkillId, level, out var reason)
                ?? throw new InvalidDataException(reason);
            Require(model.FindAction(checked((int)definition.AnimationSelector)) is not null,
                "Current retained shield model does not register its action.");
            var motion = new ClientMotionCatalog(resources).Get(model.Source.Prefix.ModelKey, checked((int)definition.AnimationSelector)).Definition
                ?? throw new InvalidDataException("Current retained shield action timeline is unavailable.");
            var ends = motion.Keys.Where(key => key.Name == "end").ToArray();
            var hits = motion.Keys.Where(key => key.Name.Contains("hit", StringComparison.Ordinal)).OrderBy(key => key.TimeSeconds).ToArray();
            if (definition.IsSelfEffectCast && definition.Damage.Attribute == 7 && hits.Length == 0 && ends.Length == 1) hits = ends;
            Require(motion.DeclaredKeyCount == motion.Keys.Count && ends.Length == 1
                && float.IsFinite(ends[0].TimeSeconds) && ends[0].TimeSeconds is > 0 and <= 600,
                "Current shield complete finite end key is unavailable.");
            Require(CandidatePlayerSkillHitExpansion.TryCreate(definition, hits, out var keys, out reason)
                && keys.Count > 0 && keys.All(key => float.IsFinite(key.Source.TimeSeconds)
                    && key.Source.TimeSeconds >= 0 && key.Source.TimeSeconds <= ends[0].TimeSeconds),
                reason ?? "Current shield complete hit/end schedule is unavailable.");
            Require(ClientPlayerSkillTimingCatalog.TryReadCastGateTenths(definition, out var gate, out reason),
                reason ?? "Current shield independent cast gate is unavailable.");
            return new(keys.Max(key => key.Tenths) * 100,
                checked((int)Math.Ceiling(ends[0].TimeSeconds * 1000d)), checked(gate * 100), keys.Count,
                model.Source.Prefix.ModelKey, checked((int)definition.AnimationSelector), motion.SourceSha256, model.Source.Sha256);
        }
        async Task Reform()
        {
            var front = shield!; var rear = harp!; var origin = rear.ShieldLineTargetPosition(boss);
            await rear.ReturnToPartyBoss(new(origin.X + 10, origin.Y));
            await front.ReturnToPartyBoss(new(origin.X + 5, origin.Y));
            positions.Add(new { At = Stopwatch.GetTimestamp(), Phase = phase, Origin = origin,
                Front = front.CaptureBossHealth(), Rear = rear.CaptureBossHealth(),
                Boundary = "Real native moves/acks. These requested offsets do not qualify a cast; its actual snapshot must also lie within the observed line." });
            lastReformAt = Stopwatch.GetTimestamp();
        }
        bool BossActionPending()
        {
            var prepared = Volatile.Read(ref preparingAt); var started = Volatile.Read(ref lastActionAt);
            return prepared != 0 && Stopwatch.GetElapsedTime(prepared) < action.Preparation + action.End + TimeSpan.FromSeconds(1)
                || started != 0 && Stopwatch.GetElapsedTime(started) < action.End + TimeSpan.FromSeconds(1);
        }
        async Task MaybeHeal()
        {
            if (BossActionPending() || lastHealingAt != 0 && Stopwatch.GetElapsedTime(lastHealingAt).TotalSeconds < 2
                || !roles.Any(r => r.BossOwnHp > 0 && r.BossOwnHp * 4 < r.CaptureBossHealth().Maximum * 3)) return;
            lastHealingAt = Stopwatch.GetTimestamp();
            await HealDuringBossPause(roles, skills, variables, wire, recoveryCasts, recoveries, recoveryFailures,
                phase + "/natural-friendly-maintenance", 4500, 6000);
        }
        async Task<ShieldLineWindow?> Observe(string label, long since, bool positive, PartyBuffFrame? carrier)
        {
            phase = label; var begun = Stopwatch.GetTimestamp(); var considered = new HashSet<uint>();
            while (Stopwatch.GetElapsedTime(begun).TotalSeconds < budget)
            {
                Require(roles.All(r => r.BossOwnHp > 0) && harp!.bossNativeActors[boss].Hp > 0,
                    "Natural participant/Boss death ends this case; no GM healing or HP repair.");
                log.Refresh();
                foreach (var cast in actions.Where(c => c.At >= since && !considered.Contains(c.Cast)
                    && Stopwatch.GetElapsedTime(c.At).TotalMilliseconds >= action.End.TotalMilliseconds + 600))
                {
                    considered.Add(cast.Cast); var result = Evaluate(cast, label, positive, carrier);
                    if (result.Passed)
                    {
                        observations.Add(new { Phase = label, Status = "exact-phase-proof-established", Cast = cast.Cast,
                            Began = begun, Ended = Stopwatch.GetTimestamp(), Carrier = carrier });
                        return result;
                    }
                    windows.Add(result); await Save();
                }
                // Let a real cast already inside the carrier window finish its
                // native output before deciding it was unobserved at expiry.
                if (positive && carrier is not null && !shield!.HasLivePartyBuff(checked((uint)shield.Character.Id),
                    51123, carrier.SourceKey, 250) && !BossActionPending()) break;
                if (!BossActionPending() && Stopwatch.GetElapsedTime(lastReformAt).TotalMilliseconds >= 1500)
                {
                    var origin = harp.ShieldLineTargetPosition(boss); var currentFront = shield!.CaptureBossHealth().Position;
                    var currentRear = harp.CaptureBossHealth().Position;
                    if (BossDistanceSquared(currentRear, new(origin.X + 10, origin.Y)) > 4
                        || BossDistanceSquared(currentFront, new(origin.X + 5, origin.Y)) > 4) await Reform();
                }
                if (!positive) await MaybeHeal();
                await Task.Delay(50);
            }
            var observed = actions.Where(c => c.At >= since && c.At <= Stopwatch.GetTimestamp()).ToArray();
            observations.Add(new { Phase = label, Carrier = carrier, Began = begun, Ended = Stopwatch.GetTimestamp(),
                ActualCastCount = observed.Length, ConsideredCasts = considered.ToArray(),
                Status = observed.Length == 0 ? "random-line-not-observed-in-natural-window"
                    : !windows.Any(w => w.Phase == label && w.Geometry) ? "line-observed-without-required-real-geometry"
                    : "same-line-observed-without-complete-hp-or-source-proof",
                Boundary = "Unestablished proof is separate from a skill rejection or an observed blocker failure. Raw native casts/positions/results/HP remain available." });
            await Save(); return null;
        }
        ShieldLineWindow Evaluate(ShieldLineAction cast, string label, bool positive, PartyBuffFrame? carrier)
        {
            var frontId = checked((uint)shield!.Character.Id); var rearId = checked((uint)harp!.Character.Id);
            var next = actions.Where(c => c.Skill == cast.Skill && c.At > cast.At).OrderBy(c => c.At).FirstOrDefault();
            var end = cast.At + (long)((action.End.TotalMilliseconds + 500) * Stopwatch.Frequency / 1000d);
            if (next is not null) end = Math.Min(end, next.At);
            bool HitWindow(long at) => at >= cast.At && at < end && action.Hits.Any(hit =>
                Math.Abs(Stopwatch.GetElapsedTime(cast.At, at).TotalMilliseconds - hit.TotalMilliseconds) <= 500);
            var results = wire.Where(f => HitWindow(f.At) && f.Opcode == SkillResultPackets.Message)
                .Select(f => (Frame: f, Hit: WhipReadDamage(Convert.FromHexString(f.Hex))))
                // Monster results have a victim-local native exit. Each player
                // contributes only its own received result once, never an AOI
                // copy from the other player's observer stream.
                .Where(p => p.Hit is { } hit && hit.Source == boss && hit.Skill == line.SkillId
                    && p.Frame.Observer == hit.Target && (hit.Target == frontId || hit.Target == rearId))
                .DistinctBy(p => (p.Frame.Observer, p.Frame.At, p.Frame.Hex))
                .Select(p => new PartyResultFrame(checked((ushort)p.Hit!.Skill), p.Hit.Source, p.Hit.Target,
                    checked((int)p.Hit.Value), p.Hit.Flags, Stopwatch.GetElapsedTime(cast.At, p.Frame.At).TotalMilliseconds)).ToArray();
            var frontHits = results.Where(r => r.Target == frontId).ToArray(); var rearHits = results.Where(r => r.Target == rearId).ToArray();
            var hp = wire.Where(f => HitWindow(f.At)).DistinctBy(f => (f.Observer, f.At, f.Hex))
                .Select(ReadBossEidolonHealth).OfType<BossEidolonHealth>().Where(h => h.Observer == h.Target).ToArray();
            var frontHp = hp.Where(h => h.Observer == shield.Character.Id && h.Target == frontId).ToArray();
            var rearHp = hp.Where(h => h.Observer == harp.Character.Id && h.Target == rearId).ToArray();
            var origin = cast.Origin; var dx = cast.Aim.X - origin.X; var dy = cast.Aim.Y - origin.Y;
            var distance = Math.Sqrt(dx * dx + dy * dy);
            double Along(ScenePoint p) => ((p.X - origin.X) * dx + (p.Y - origin.Y) * dy) / distance;
            var stable = !movement.Any(p => p.At > cast.At && p.At < end && (p.Actor == frontId
                && BossDistanceSquared(p.Position, cast.Front.Position) > .02f
                || p.Actor == rearId && BossDistanceSquared(p.Position, cast.Rear.Position) > .02f));
            var geometry = cast.Target == rearId && distance > 0 && stable
                && ScenePlayerTargetSkillAreaPolicy.ContainsLine(origin, cast.Aim, cast.Front.Position, line.AreaShapeExtent, line.MaximumRange, 0)
                && ScenePlayerTargetSkillAreaPolicy.ContainsLine(origin, cast.Aim, cast.Rear.Position, line.AreaShapeExtent, line.MaximumRange, 0)
                && Along(cast.Front.Position) > 1 && Along(cast.Rear.Position) > Along(cast.Front.Position) + 2;
            var typed = log.Events.Where(e => e.Skill == cast.Skill && e.Cast == cast.Cast && e.Owner == frontId && e.Caster == frontId
                && e.Effect == 51123 && e.Slot == 2 && e.Instance != Guid.Empty && e.OwnerIncarnation != Guid.Empty
                && e.OwnerIncarnation == e.CasterIncarnation
                && e.Excluded.Contains(rearId)).ToArray();
            bool Positive(PartyResultFrame hit) => hit.Value > 0 && (hit.Flags & (SkillResultPackets.MissPresentation | SkillResultPackets.HealingPresentation)) == 0;
            bool Hit(PartyResultFrame hit) => hit.Value >= 0 && (hit.Flags & (SkillResultPackets.MissPresentation | SkillResultPackets.HealingPresentation)) == 0;
            bool ExactOwnHp(PartyResultFrame hit, BossEidolonHealth[] own) => own.Any(h => h.Delta == -(long)hit.Value
                && Math.Abs(Stopwatch.GetElapsedTime(cast.At, h.At).TotalMilliseconds - hit.Ms) <= 250);
            var freshRearRoot = wire.Any(f => f.Observer == harp.Character.Id && HitWindow(f.At)
                && LanceKillBuff(Convert.FromHexString(f.Hex)) is { Opcode: BuffPackets.AddMessage } b
                && b.Actor == rearId && line.EffectIds.Contains(b.Effect));
            var passed = geometry && (positive
                ? typed.Length > 0 && frontHits.Any(Hit) && rearHits.Length == 0 && !rearHp.Any(h => h.Delta < 0) && !freshRearRoot
                : frontHits.Any(h => Positive(h) && ExactOwnHp(h, frontHp))
                    && rearHits.Any(h => Positive(h) && ExactOwnHp(h, rearHp))
                    && frontHp.Where(h => h.Delta < 0).Sum(h => -h.Delta) == frontHits.Where(Positive).Sum(h => (long)h.Value)
                    && rearHp.Where(h => h.Delta < 0).Sum(h => -h.Delta) == rearHits.Where(Positive).Sum(h => (long)h.Value)
                    && !typed.Any());
            // Front received-damage -100 is an actual part of51406, not a missing HP packet.
            if (positive && frontHits.Any(h => Hit(h) && h.Value > 0)) passed &= frontHits.Any(h => Hit(h) && h.Value > 0 && ExactOwnHp(h, frontHp));
            if (positive && carrier is null) passed = false;
            if (positive && carrier is not null)
            {
                var sourceAdd = wire.Where(f => f.Observer == shield.Character.Id && f.At <= cast.At
                    && LanceKillBuff(Convert.FromHexString(f.Hex)) is { Opcode: BuffPackets.AddMessage } b
                    && b.Actor == frontId && b.Effect == 51123 && b.SourceKey == carrier.SourceKey).OrderByDescending(f => f.At).FirstOrDefault();
                passed &= sourceAdd is not null && carrier.RemainingTenths is > 0
                    && action.Hits.All(hit => Stopwatch.GetElapsedTime(sourceAdd.At, cast.At).TotalMilliseconds + hit.TotalMilliseconds
                        < carrier.RemainingTenths.GetValueOrDefault() * 100)
                    && !wire.Any(f => f.Observer == shield.Character.Id && f.At >= sourceAdd.At && f.At < end
                        && LanceKillBuff(Convert.FromHexString(f.Hex)) is { Opcode: BuffPackets.RemoveMessage } b
                        && b.Actor == frontId && b.Effect == 51123 && b.SourceKey == carrier.SourceKey);
            }
            return new(label, cast, geometry, frontHits, rearHits, frontHp, rearHp, typed, passed,
                "One actual S47988 source/cast/skill with actual origin/aim and unmoved own native positions. Each victim contributes only its own S8941/HP observer flow once; AOI copies never add victims. S8941 has no castId: sourced hit offsets +/-500ms and next same-skill boundary are explicit correlation policy. Positive own HP loss must equal a direct result within250ms. Active front may legitimately take0 due51406; baseline and expiry must actually hurt both. Native sourceKey and typed instance are separate wire/runtime identities associated only within this isolated one-source lifetime.");
        }
        bool OwnLive(Role role, uint effect) => role.CaptureCasterNative().Buffs.Any(b => b.Effect == effect && !b.AdvertisedExpired);
        async Task Save()
        {
            log.Refresh(); await Write("evidence.json", new { Actions = actions.ToArray(), Windows = windows, Casts = casts,
                Positions = positions, Movement = movement.ToArray(), Observations = observations,
                RecoveryCasts = recoveryCasts.ToArray(), Recoveries = recoveries.ToArray(), RecoveryFailures = recoveryFailures.ToArray(),
                MapLog = log.Snapshot(), ClockAnchor = new { clockAt, clockUtc }, Complete = completion, Retained = true });
            await Write("frames.json", wire.ToArray()); await log.Save(Path.Combine(evidence, "map-append.raw.log"));
        }
        Task Write(string name, object value) => File.WriteAllTextAsync(Path.Combine(evidence, name), JsonSerializer.Serialize(value, new JsonSerializerOptions { WriteIndented = true }));
        static async Task Wait(Func<bool> ready, string error, int milliseconds)
        { var at = Stopwatch.GetTimestamp(); while (!ready()) { Require(Stopwatch.GetElapsedTime(at).TotalMilliseconds < milliseconds, error); await Task.Delay(25); } }
        static async Task Healthy()
        {
            using var response = await http.GetAsync("/health"); using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            Require(response.IsSuccessStatusCode && body.RootElement.GetProperty("status").GetString() == "ready", "Fleet notReady; stop dependent line work.");
        }
    }

    private sealed partial class Role
    {
        internal ScenePoint ShieldLineTargetPosition(uint actor) => partyTargetPositions.TryGetValue(actor, out var point)
            ? point : throw new InvalidDataException("No current native position for exact line source.");
    }

    private sealed class ShieldLineLogCapture
    {
        private readonly string path; private readonly long start; private long cursor;
        private readonly MemoryStream bytes = new(); private string partial = "";
        internal readonly List<ShieldLineTyped> Events = [];
        internal ShieldLineLogCapture(string? configured)
        {
            Require(!string.IsNullOrWhiteSpace(configured), "HXSY_SHIELD_LINE_MAP_LOG must identify the actual deployed Map stdout.");
            path = Path.GetFullPath(configured!); Require(File.Exists(path), "Actual Map stdout absent."); start = cursor = new FileInfo(path).Length;
        }
        internal void Refresh()
        {
            using var input = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            Require(input.Length >= cursor && bytes.Length + input.Length - cursor <= 16 * 1024 * 1024, "Actual Map append rotated/truncated/exceeded16MiB.");
            input.Position = cursor; var batch = new byte[checked((int)(input.Length - cursor))]; input.ReadExactly(batch); cursor += batch.Length; bytes.Write(batch);
            var lines = (partial + Encoding.UTF8.GetString(batch)).Split('\n'); partial = lines[^1];
            foreach (var raw in lines.Take(lines.Length - 1))
            {
                var m = ShieldLineLogPattern.Match(raw); if (!m.Success) continue;
                uint Number(string key) => uint.Parse(m.Groups[key].Value, CultureInfo.InvariantCulture);
                uint Actor(string key) => uint.Parse(m.Groups[key].Value, NumberStyles.HexNumber, CultureInfo.InvariantCulture);
                Guid Token(string key) => Guid.ParseExact(m.Groups[key].Value, "N");
                Events.Add(new(DateTimeOffset.Parse(m.Groups["utc"].Value, CultureInfo.InvariantCulture), checked((ushort)Number("skill")), Number("cast"),
                    checked((int)Number("slice")), Actor("owner"), Token("ownerToken"), Number("effect"), checked((int)Number("slot")),
                    Token("instance"), Actor("caster"), Token("casterToken"), m.Groups["expires"].Value,
                    float.Parse(m.Groups["distance"].Value, CultureInfo.InvariantCulture), m.Groups["excluded"].Value.Split(',', StringSplitOptions.RemoveEmptyEntries).Select(uint.Parse).ToArray(), raw));
            }
        }
        internal object Snapshot() => new { Path = path, InitialByteOffset = start, FinalByteOffset = cursor, CapturedBytes = bytes.Length,
            CapturedWindowSha256 = Convert.ToHexString(SHA256.HashData(bytes.ToArray())), Events = Events.ToArray(), TrailingPartialLine = partial };
        internal Task Save(string destination) => File.WriteAllBytesAsync(destination, bytes.ToArray());
    }
    private static readonly Regex ShieldLineLogPattern = new(@"\[(?<utc>[^\]]+)\] linear skill blocked: skill=(?<skill>\d+), cast=(?<cast>\d+), slice=(?<slice>\d+), owner=0x(?<owner>[0-9a-fA-F]{8})/(?<ownerToken>[0-9a-fA-F]{32}), effect=(?<effect>\d+), slot=(?<slot>\d+), instance=(?<instance>[0-9a-fA-F]{32}), caster=0x(?<caster>[0-9a-fA-F]{8})/(?<casterToken>[0-9a-fA-F]{32}), expires=(?<expires>[^,]*), distance=(?<distance>[0-9.]+), excluded=(?<excluded>[0-9,]*), projectileStopped=False", RegexOptions.CultureInvariant);
}
