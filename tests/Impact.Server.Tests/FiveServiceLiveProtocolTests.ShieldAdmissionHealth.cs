using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using Impact.Server.Domain;
using Impact.Server.Persistence;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Protocol;

internal static partial class FiveServiceLiveProtocolTests
{
    private sealed class ShieldAdmissionIncomplete(string message) : Exception(message);
    private sealed record ShieldAdmissionState(int Round, long Observer, long At, uint Actor, ushort Level,
        uint Hp, uint Maximum, int HpOffset, string Hex);
    private sealed record ShieldAdmissionPanel(long At, uint Maximum, string Hex);

    // Native re-entry of the same retained owners, not a profile/PG fixture.
    // The temporary maximum comes from the legitimate left60 51404 graph;
    // its incoming50% self-heal is not used or forced. No Boss is needed.
    internal static async Task ShieldAdmissionHealth()
    {
        var resources = Resources(); var skills = new ClientSkillCatalog(resources);
        var effects = new CurrentSkillEffectCatalog(resources);
        var items = new ClientItemCatalog(new(resources.DatabasePath, resources.GameSha256, resources.PackageIndexSha256), resources);
        var strengthening = new ClientStrengtheningAttributeCatalog(resources, items.GetItem, new(resources));
        var reflect = skills.GetByClientId(51404) ?? throw new InvalidDataException("Current51404 absent.");
        var heal = skills.GetByClientId(51703) ?? throw new InvalidDataException("Current51703 absent.");
        var root = effects.Programs.Get(51370).Program ?? throw new InvalidDataException("Current left60 reflection source absent.");
        Require(root.Gaps.Count == 0 && root.Definition.OrdinaryMacros.Any(m => m.Kind == 2002
                && m.Command?.Parameters is { Count: 6 } p && p[0] == 15 && p.Skip(1).All(v => v == 0))
            && root.EventProgram is { Trigger: 3, Probability: 50 },
            "The complete current direct MaxHP source/incoming-event separation differs; no fixed HP/RNG fallback.");
        var x = Environment.GetEnvironmentVariable("HXSY_SHIELD_ADMISSION_ASSEMBLY_X");
        var y = Environment.GetEnvironmentVariable("HXSY_SHIELD_ADMISSION_ASSEMBLY_Y");
        Require(float.TryParse(x, NumberStyles.Float, CultureInfo.InvariantCulture, out var px)
            && float.TryParse(y, NumberStyles.Float, CultureInfo.InvariantCulture, out var py)
            && float.IsFinite(px) && float.IsFinite(py), "Both explicit finite quiet assembly coordinates are required.");
        var assembly = new ScenePoint(float.Parse(x!, CultureInfo.InvariantCulture), float.Parse(y!, CultureInfo.InvariantCulture));
        Require(BossDistanceSquared(assembly, new(511.0625f, 651.875f)) > 100 * 100,
            "This retained no-Boss probe must assemble over100m from the current511.0625/651.875 encounter area.");
        var seconds = int.TryParse(Environment.GetEnvironmentVariable("HXSY_SHIELD_ADMISSION_WAIT_SECONDS"), out var configured) ? configured : 240;
        Require(seconds is >= 120 and <= 300, "The shared two-admission budget must be bounded to120..300s.");
        var evidence = Path.GetFullPath(Environment.GetEnvironmentVariable("HXSY_SHIELD_ADMISSION_EVIDENCE")
            ?? "work/logs/20261018/shield-admission-health-" + DateTimeOffset.UtcNow.ToString("HHmmss"));
        Directory.CreateDirectory(evidence);
        var stdout = Path.GetFullPath(Environment.GetEnvironmentVariable("HXSY_SHIELD_ADMISSION_MAP_LOG")
            ?? throw new InvalidOperationException("HXSY_SHIELD_ADMISSION_MAP_LOG must name the current Map stdout."));
        var mapCapture = new ShieldProbeMapCapture(stdout, Environment.GetEnvironmentVariable("HXSY_SHIELD_ADMISSION_MAP_STDERR"));
        (string Name, string Key)[] names = [("剑盾", "shield"), ("小竖琴", "harp"), ("双手杖", "staff"),
            ("法书", "book"), ("魔枪", "lance"), ("圣剑", "holy")];
        await using var roster = new PersistentCombatRoster(Directory.GetCurrentDirectory(), 1,
            names.Select(n => (Mask: skills.Classes.Single(c => c.Name == n.Name).ClassMask, n.Key, Name: "组测" + n.Name)).ToArray(),
            "six-profession-party-experts60", readExistingOnly: true);
        var members = roster.LoadExisting().Where(m => m.Character.Id is 2962 or 2963).ToArray();
        Require(members.Length == 2 && members.Single(m => m.Character.Id == 2962).Character.ClassId == reflect.ClassMask
            && members.Single(m => m.Character.Id == 2963).Character.ClassId == heal.ClassMask,
            "The two existing actual Shield/Harp identities are required.");
        var beforeOwners = members.ToDictionary(m => m.Character.Id, m => roster.ReadOwner(m.Character));
        Require(beforeOwners.Values.All(o => !o.OwnerPresent), "This probe cannot replace or clear a live owner.");
        var progress = new CharacterProgressStore(roster.Target); var inventory = new InventoryStore(roster.Target, items.GetItem);
        var sceneBuffs = new ItemUseStore(roster.Target, inventory, _ => null);
        var original = members.ToDictionary(m => m.Character.Id, m => progress.GetOrCreate(m.Character));
        var originalInventory = members.ToDictionary(m => m.Character.Id, m => inventory.Get(m.Character.AccountId, m.Character.Id));
        var permanent = original.ToDictionary(p => p.Key, p => strengthening.Rebuild(p.Value, originalInventory[p.Key]).Profile);
        var wire = new ConcurrentQueue<BossNativeFrame>(); var allRoles = new List<Role>();
        var taps = new List<NativePacketObservation>(); var watches = new Dictionary<Role, ShieldProbeObserverWatch>();
        var closed = new HashSet<Role>(); var admitted = new HashSet<Role>(); var openedAt = new Dictionary<Role, long>();
        var rounds = new Dictionary<Role, int>(); var ownerBefore = new Dictionary<Role, PersistentCombatRoster.OwnerObservation>();
        var states = new List<ShieldAdmissionState>(); var receipts = new List<PartyCastReceipt>(); var checkpoints = new List<object>();
        var healing = new List<object>(); var releases = new List<object>(); var expiryReads = new List<object>();
        var phase = "shield-admission/offline-preconditions"; var started = Stopwatch.GetTimestamp(); var startedUtc = DateTimeOffset.UtcNow;
        Role? shield = null, harp = null; BossEidolonBuff? source = null;
        CharacterInitialProfile? firstCheckpoint = null, secondCheckpoint = null;
        BossHealth? beforeFirstClose = null; long firstClosedAt = 0; long quietAt = 0;
        long offlineExpiryObservedUtc = 0, sourceAbsenceConfirmedUtc = 0, firstConfirmedUtc = 0;
        string? sourceEndPath = null; bool persistedFiniteSource = false; bool firstSavedAboveBase = false;
        uint permanentMax = 0; Exception? primary = null, cleanup = null; object? completion = null;
        try
        {
            await Healthy(); await Admit(1);
            var selected = original[2962];
            Require(selected.WeaponExpert.Weapons.TryGetValue(selected.ClassMask, out var branches) && branches[0].Level >= 60,
                "This entry cannot manufacture left60 specialization experience.");
            var left = selected with { WeaponExpert = selected.WeaponExpert with { SelectedBranch = 0 } };
            var expert = new ClientWeaponExpertEffectCatalog(resources).Project(left,
                new PlayerAttributeFactory(2962, PlayerAttributeMacroFactory.QualifiedDefinitions));
            shield!.partyExpectedGrants = expert.GrantedSkills; shield.partyExpectedSwaps = expert.SwappedSkills;
            if (selected.WeaponExpert.SelectedBranch != 0) await shield.SelectWhipExpert(0);
            await WaitWhipNativeGrants(shield.partyLearned, expert.GrantedSkills, expert.SwappedSkills);
            Require(shield.partyLearned.GetValueOrDefault(reflect.SkillId) > 0 && harp!.partyLearned.GetValueOrDefault(heal.SkillId) > 0,
                "Actual native51404/51703 registration is required; no hidden or replacement registration.");
            permanent[2962] = strengthening.Rebuild(left, originalInventory[2962]).Profile;
            await shield.Gm("gm team " + shield.Character.Id); await harp!.Gm("gm team " + shield.Character.Id);
            foreach (var role in Active()) await role.ReturnToPartyBoss(assembly);
            Require(Active().All(r => BossDistanceSquared(r.CaptureBossHealth().Position, assembly) <= 4), "Actual assembly Move/ACK differs.");
            quietAt = Stopwatch.GetTimestamp();
            await Wait(() => Active().All(r => !r.CaptureCasterNative().Buffs.Any(b => !b.AdvertisedExpired
                && b.Effect is 51370 or 51123 or 51410 or 120864 or 120865 or 120866)),
                "An older finite MaxHP/party source did not naturally withdraw; no source is deleted.", 45000);
            permanentMax = checked((uint)shield.CaptureBossHealth().Maximum);
            Require(permanentMax == permanent[2962].MaxHp,
                "Native no-temporary-source maximum differs from the current permanent public attribute projection.");
            checkpoints.Add(new { Phase = "permanent-native-baseline", At = Stopwatch.GetTimestamp(), PermanentMax = permanentMax,
                PublicPermanentProfile = permanent[2962], Shield = shield.CaptureBossHealth(), Harp = harp.CaptureBossHealth(),
                Native = shield.CaptureCasterNative(), Assembly = assembly });
            await Write("sources.json", new { Retained = true, Original = original, Permanent = permanent,
                BeforeOwners = beforeOwners, OriginalInventory = originalInventory, resources.GameSha256, resources.PackageIndexSha256,
                ReflectionSkill = reflect, ReflectionRoot = root.Definition, IncomingEvent = new { root.EventProgram!.Trigger, root.EventProgram.Probability,
                    root.EventProgram.DurationTenths, root.EventProgram.Program.Definition }, HealingSkill = heal,
                Assembly = assembly, SharedBudgetSeconds = seconds, MapStreams = mapCapture.Proof(),
                Boundary = "No Boss, GM HP/damage/god, item mutation, fake owner, fixture or forced proc.51370 ordinary2002 supplies temporary HP maximum; incoming50percent self-heal has no damaging trigger in this quiet scene." });
            // Real friendly recovery may prepare a wounded but naturally living
            // owner. No GM health is used even before this non-Boss sequence.
            for (var attempt = 0; attempt < 8 && shield.BossOwnHp < permanentMax; attempt++) await Recover("admission/real-pre-source-recovery");
            if (shield.BossOwnHp != permanentMax) throw new ShieldAdmissionIncomplete("Bounded actual friendly recoveries did not establish the no-source full baseline.");
            await shield.WaitNativeProbeCooldown(reflect);
            await Wait(() => shield.BossCommonCastGate(skills, wire).Ready, "Actual source caster action/global gate is busy.", 15000);
            phase = "admission/one-real51404";
            var timing = sharedBossCastTiming.Value.Get(shield, reflect);
            using (var limit = new CancellationTokenSource(TimeSpan.FromSeconds(20)))
                receipts.Add(await shield.PartyCast(reflect, [2962], phase, timing.SourceObservationMilliseconds,
                    allowPrimaryMissRetry: false, preparePositivePosition: false, prepareHealingRoom: false, cancellationToken: limit.Token));
            var cast = receipts.Last();
            if (cast.Rejected || cast.Failures != 0 || cast.Cancellations != 0) throw new InvalidDataException("The actual temporary-Max source input was refused/failed/cancelled.");
            if (!cast.Accepted || cast.Actions == 0) throw new ShieldAdmissionIncomplete("The one actual51404 has no complete native admission/action.");
            source = Buffs(shield, 51370).FirstOrDefault(b => !b.Removal && b.At >= cast.RequestSentTimestamp)
                ?? throw new ShieldAdmissionIncomplete("The actual51404 did not publish its exact formal51370 source.");
            Require(source.SourceKey != 0 && source.Stacks == 1 && source.RemainingTenths is > 0 and <= 600,
                "Actual finite51370 source shape is outside this bounded test; no fixed26s fallback.");
            await Wait(() => shield.CaptureBossHealth().Maximum > permanentMax,
                "The exact formal source did not produce a real higher native maximum.", 5000);
            var withSource = shield.CaptureBossHealth();
            checkpoints.Add(new { Phase = "actual-finite-MaxHP-source", Source = source, Receipt = cast, At = Stopwatch.GetTimestamp(),
                Before = permanentMax, After = withSource, Delta = withSource.Maximum - permanentMax,
                DerivedMax = Derived(shield), Boundary = "Actual additive aggregation, not an isolated15percent formula claim." });
            for (var attempt = 0; attempt < 4 && shield.BossOwnHp <= permanentMax; attempt++)
            {
                if (SourceRemainingMilliseconds() < sharedBossCastTiming.Value.Get(harp, heal).SourceObservationMilliseconds + 10000)
                    throw new ShieldAdmissionIncomplete("The real remaining source TTL cannot contain another complete friendly action and normal release margin.");
                await Recover("admission/real-healing-above-permanent-maximum");
            }
            beforeFirstClose = shield.CaptureBossHealth();
            if (beforeFirstClose.Hp <= permanentMax || beforeFirstClose.Hp > beforeFirstClose.Maximum)
                throw new ShieldAdmissionIncomplete("Actual friendly recovery did not establish HP above base and within the still-live temporary maximum.");
            if (SourceRemainingMilliseconds() < 10000 || SourceRemoved())
                throw new ShieldAdmissionIncomplete("The same formal source lacks the conservative10s normal-release margin; it is never refreshed.");
            Check();
            checkpoints.Add(new { Phase = "real-high-hp-before-normal-close", At = Stopwatch.GetTimestamp(), Health = beforeFirstClose,
                Source = source, RemainingMilliseconds = SourceRemainingMilliseconds(), Healing = healing.ToArray(),
                Boundary = "Legal HP at the actual temporary Max; no incoming hit or50percent self-heal is necessary." });
            phase = "admission/first-normal-close";
            await CloseRound(1); firstClosedAt = Stopwatch.GetTimestamp(); firstConfirmedUtc = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            firstCheckpoint = progress.GetOrCreate(members.Single(m => m.Character.Id == 2962).Character);
            firstSavedAboveBase = firstCheckpoint.CurrentHp > permanentMax && firstCheckpoint.CurrentHp <= beforeFirstClose.Maximum;
            checkpoints.Add(new { Phase = phase, FirstClosedAt = firstClosedAt, Before = beforeFirstClose,
                ActualRawDurable = firstCheckpoint, FirstSavedAboveBase = firstSavedAboveBase,
                SourceDeadlineObservedAt = source.At, SourceRemainingTenths = source.RemainingTenths,
                Boundary = "Read only after real Confirmed. Preserve the legal final HP checkpoint; never patch it to construct the next admission." });
            if (!firstSavedAboveBase) throw new ShieldAdmissionIncomplete("Normal first retirement did not retain a legal HP checkpoint above permanent Max; the desired real branch was not constructed.");
            if (firstCheckpoint.CurrentHp != beforeFirstClose.Hp)
                throw new ShieldAdmissionIncomplete("Final retired HP differs from the captured quiet native high-HP sample; retain the real checkpoint without attributing the difference.");
            var shieldCharacter = members.Single(m => m.Character.Id == 2962).Character;
            var firstReadUtc = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            var remaining = sceneBuffs.ReadSceneBuffs(shieldCharacter.AccountId, shieldCharacter.Id, firstReadUtc);
            var finite = remaining.SingleOrDefault(b => b.EffectId == 51370);
            persistedFiniteSource = finite is { DurationTenths: > 0, RestoreWithoutOnce: true };
            expiryReads.Add(new { AtUtc = firstReadUtc, Effects = remaining, Phase = "first-confirmed-source-read", PersistedFiniteSource = persistedFiniteSource });
            if (finite is not null && !persistedFiniteSource)
                throw new ShieldAdmissionIncomplete("A residual51370 has an unknown/permanent or non-restorable lifetime; it is not qualified as either safe source-end path.");
            sourceEndPath = persistedFiniteSource ? "finite-persisted-source/natural-offline-expiry"
                : "nonpersistent-source/ended-by-confirmed-original-map-retirement";
            phase = persistedFiniteSource ? "admission/offline-real-source-expiry" : "admission/retired-source-advertised-deadline-margin";
            long? notBeforeUtc = persistedFiniteSource ? checked(firstReadUtc + finite!.DurationTenths * 100L + 500) : null;
            // Generic spell applications do not set PersistSelfEffect. The
            // original Map incarnation is detached before Confirmed and its
            // nonpersistent owner effects have ended. Still wait past that
            // source's actual advertised deadline; do not call this offline
            // expiry, and never alter the production persistence policy.
            var advertisedDeadlineWithMargin = checked(source.At + (long)Math.Ceiling(
                (source.RemainingTenths * 100d + 500) * Stopwatch.Frequency / 1000d));
            checkpoints.Add(new { Phase = "source-end-path", SourceEndPath = sourceEndPath,
                OriginalOwnerConfirmedByUtc = firstConfirmedUtc, PersistedFiniteSource = persistedFiniteSource,
                PersistedExpiryWaitNotBeforeUtc = notBeforeUtc, Source = source,
                OriginalAdvertisementDeadlineWithMargin = advertisedDeadlineWithMargin,
                Boundary = "A missing persisted source after exact normal retirement ends with that Map incarnation; it is not claimed to have expired offline. Both paths preserve the same raw high-HP checkpoint." });
            while (true)
            {
                Check(); var now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
                var current = sceneBuffs.ReadSceneBuffs(shieldCharacter.AccountId, shieldCharacter.Id, now);
                expiryReads.Add(new { AtUtc = now, Effects = current, Phase = phase });
                if (!persistedFiniteSource && current.Any(b => b.EffectId == 51370))
                    throw new ShieldAdmissionIncomplete("A source absent after Confirmed unexpectedly reappeared offline; no unqualified residual source is accepted.");
                var deadlinePassed = persistedFiniteSource ? now >= notBeforeUtc!.Value
                    : Stopwatch.GetTimestamp() >= advertisedDeadlineWithMargin;
                if (deadlinePassed && current.All(b => b.EffectId != 51370))
                { sourceAbsenceConfirmedUtc = now; if (persistedFiniteSource) offlineExpiryObservedUtc = now; break; }
                await Task.Delay(500);
            }
            var rawBeforeSecond = progress.GetOrCreate(shieldCharacter);
            Require(rawBeforeSecond.CurrentHp == firstCheckpoint.CurrentHp,
                "The original raw high-HP checkpoint changed offline; no artificial replacement branch is accepted.");
            phase = "admission/second-native-entry-after-expiry"; await Admit(2);
            var secondState = states.Single(s => s.Round == 2 && s.Observer == 2962);
            var expected = Math.Min(rawBeforeSecond.CurrentHp, secondState.Maximum);
            var native = shield!.CaptureBossHealth();
            var panel = Derived(shield);
            Require(rawBeforeSecond.CurrentHp > secondState.Maximum,
                "The second actual admission did not traverse rawHP>newMax; an already-normal account is not this regression proof.");
            Require(secondState.Hp == expected && native.Hp == expected && native.Maximum == secondState.Maximum
                && panel.Length > 0 && panel.All(p => p.Maximum == secondState.Maximum),
                "The first raw S4038, native HP baseline and independent S8825 maximum disagree after the actual high-HP branch.");
            Require(!shield.CaptureCasterNative().Buffs.Any(b => b.Effect == 51370 && !b.AdvertisedExpired),
                "The expired original source was reinstalled in the second incarnation.");
            checkpoints.Add(new { Phase = "second-first-raw4038-bounded", RawDurableBeforeEntry = rawBeforeSecond, FirstRaw4038 = secondState,
                Expected = expected, Actual = native, Panel = panel, SourceEndPath = sourceEndPath,
                OfflineExpiryObservedAtUtc = offlineExpiryObservedUtc, SourceAbsenceConfirmedAtUtc = sourceAbsenceConfirmedUtc,
                Boundary = "First immutable S4038 is checked, not corrected parser state. A second real final retirement separately checks Map HP through the normal authoritative checkpoint." });
            phase = "admission/second-normal-close-without-heal-or-combat"; await CloseRound(2);
            secondCheckpoint = progress.GetOrCreate(shieldCharacter);
            Require(secondCheckpoint.CurrentHp == expected && secondCheckpoint.MaxHp == secondState.Maximum,
                "The second actual Map retirement checkpoint does not agree with the first bounded native value.");
            completion = new { Passed = true, Retained = true, NoBoss = true, PermanentMax = permanentMax, ActualTemporarySource = source,
                FirstExitNative = beforeFirstClose, FirstExitRawCheckpoint = firstCheckpoint, SourceEndPath = sourceEndPath,
                OriginalOwnerConfirmedByUtc = firstConfirmedUtc, SourceExpiryObservedUtc = offlineExpiryObservedUtc,
                SourceAbsenceConfirmedUtc = sourceAbsenceConfirmedUtc,
                RawBeforeSecond = rawBeforeSecond, SecondFirst4038 = secondState, ExpectedBoundedHp = expected,
                SecondFinalCheckpoint = secondCheckpoint, BothRounds = states, NormalReleases = releases,
                Boundary = "Two real owner generations. Public finite source+Harp recovery, raw legal retirement HP, qualified source end (natural persisted expiry or nonpersistent original-Map retirement followed by advertised-deadline margin), first native re-entry and second authoritative Map final HP. Only the persisted path claims offline expiry. No native GUI/client appearance claim or zero/lowHP gameplay claim." };
        }
        catch (Exception error) when (error is not OutOfMemoryException)
        {
            primary = error; await Write("failure.json", new { Phase = phase,
                Classification = error is ShieldAdmissionIncomplete ? "observation-incomplete" : "failure-requires-review", Error = error.ToString(), Retained = true });
        }
        finally
        {
            foreach (var role in allRoles.Where(r => !closed.Contains(r)))
                try { await Close(role); } catch (Exception error) when (error is not OutOfMemoryException) { cleanup ??= error; }
            foreach (var tap in taps) tap.Dispose();
            await Save();
            var owners = members.Select(m => new { m.Character.Id, Before = beforeOwners[m.Character.Id], After = roster.ReadOwner(m.Character),
                ActualAdmissions = admitted.Count(r => r.Character.Id == m.Character.Id) }).ToArray();
            var finalProfiles = members.ToDictionary(m => m.Character.Id, m => progress.GetOrCreate(m.Character));
            var finalInventory = members.ToDictionary(m => m.Character.Id, m => inventory.Get(m.Character.AccountId, m.Character.Id));
            var confirmed = cleanup is null && owners.All(o => !o.After.OwnerPresent && o.After.LeaseUntilUtcMs == 0
                && o.After.OwnerEpoch == o.Before.OwnerEpoch + o.ActualAdmissions) && allRoles.All(closed.Contains);
            var roadMatched = original.All(p => finalProfiles[p.Key].AdventureRoadNodes.Order().SequenceEqual(p.Value.AdventureRoadNodes.Order()));
            var inventoryMatched = originalInventory.All(p => Convert.ToHexString(InventoryPackets.FinalState(p.Value, items.GetItem))
                == Convert.ToHexString(InventoryPackets.FinalState(finalInventory[p.Key], items.GetItem)));
            await Write("release.json", new { Owners = owners, Confirmed = confirmed, Releases = releases, Profiles = finalProfiles,
                RoadMatched = roadMatched, InventoryMatched = inventoryMatched, Inventory = finalInventory, Retained = true,
                FirstRawCheckpoint = firstCheckpoint, SecondRawCheckpoint = secondCheckpoint, Error = primary?.ToString(), Cleanup = cleanup?.ToString() });
            if (!confirmed || !roadMatched || !inventoryMatched || mapCapture.Faults.Length != 0)
                cleanup ??= new InvalidDataException("Exact normal generations, Road/inventory preservation or scoped Map fault gate failed.");
        }
        if (primary is not null) throw primary; if (cleanup is not null) throw cleanup;
        await Write("complete.json", completion ?? throw new InvalidDataException("No completed real two-admission proof."));

        async Task Admit(int round)
        {
            phase = "admission/round" + round + "/native-connect";
            foreach (var member in members)
            {
                Check(); var before = roster.ReadOwner(member.Character);
                Require(!before.OwnerPresent && before.OwnerEpoch == beforeOwners[member.Character.Id].OwnerEpoch + round - 1,
                    "The next actual admission has no exact prior Confirmed generation.");
                var role = new Role(member.Character, member.Account, member.Password);
                allRoles.Add(role); ownerBefore[role] = before; rounds[role] = round; openedAt[role] = Stopwatch.GetTimestamp();
                role.onZoneOpened = native =>
                {
                    role.ResetPartyView(); role.ResetBookStaffHarpNative(); role.bossNativeActors.Clear();
                    role.eidolonNativeActors.Clear(); role.eidolonNativeSlots.Clear();
                    var tap = native.Observe(packet =>
                    {
                        role.ObservePartyRegistration(packet, resources); role.ObservePartyActor(packet);
                        role.ObserveWhipResource(packet); role.ObserveBookStaffHarpNative(packet);
                        role.ObserveBossNative(packet); role.ObserveEidolonNative(packet);
                        wire.Enqueue(new(role.Character.Id, Volatile.Read(ref phase), Stopwatch.GetTimestamp(), Id(packet), Convert.ToHexString(packet)));
                        if (Id(packet) == RequestFailurePackets.FailureMessage) native.AcknowledgeExpectedFailure(packet);
                        return false;
                    }, 1);
                    taps.Add(tap); watches[role] = new(role.Character.Id, tap.ReadAsync(CancellationToken.None).AsTask());
                };
                await role.Connect(initializeGm: false); admitted.Add(role);
                Require(role.BossMap == 3 && role.BossOwnHp > 0 && role.eidolonNativeActors.IsEmpty,
                    "Natural living map3 owners and no active pets are required; no revival/GM health.");
                var current = roster.ReadOwner(member.Character);
                Require(current.OwnerPresent && current.OwnerEpoch == before.OwnerEpoch + 1, "Actual native owner epoch differs.");
                var first = wire.Where(f => f.Observer == member.Character.Id && f.At >= openedAt[role]
                    && f.Opcode == ZoneCharacterPackets.StateMessage).MinBy(f => f.At)
                    ?? throw new ShieldAdmissionIncomplete("This actual connection has no original S4038.");
                var state = ReadState(first, round); states.Add(state);
                Require(state.Actor == member.Character.Id && state.Hp > 0 && state.Hp <= state.Maximum,
                    "The first raw owner S4038 is dead or above its own maximum; no parser reset/clamp is applied.");
                checkpoints.Add(new { Phase = phase, Owner = current, OriginalState = state, Native = role.CaptureBossHealth(), Panel = Derived(role) });
            }
            shield = Active().Single(r => r.Character.Id == 2962); harp = Active().Single(r => r.Character.Id == 2963);
            Check();
        }
        async Task Recover(string label)
        {
            phase = label; Check();
            await harp!.WaitNativeProbeCooldown(heal);
            await Wait(() => harp.BossCommonCastGate(skills, wire).Ready, "Actual Harp action/global gate is not ready.", 15000);
            var before = shield!.CaptureBossHealth(); var resource = harp.CaptureCasterNative();
            Require(before.Hp > 0 && before.Hp < before.Maximum && BossDistanceSquared(before.Position, harp.CaptureBossHealth().Position) < 25 * 25,
                "Real friendly recovery requires an alive wounded target in current native range.");
            var timing = sharedBossCastTiming.Value.Get(harp, heal);
            if (source is not null && (SourceRemoved() || SourceRemainingMilliseconds() < timing.SourceObservationMilliseconds + 10000))
                throw new ShieldAdmissionIncomplete("After the real healer cooldown/global wait, the source no longer fits its full action plus release margin; no input is sent.");
            using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(20));
            var receipt = await harp.PartyCast(heal, [2962], label, timing.SourceObservationMilliseconds,
                allowPrimaryMissRetry: false, preparePositivePosition: false, prepareHealingRoom: false, cancellationToken: limit.Token,
                beforeSend: () => { harp.BeginBossRecoveryInput(heal.SkillId); return null!; });
            var captured = await harp.CompleteBossRecoveryWindow(receipt, [2962], skills, wire, limit.Token);
            receipts.Add(captured.Receipt);
            var hp = wire.Where(f => f.Observer == 2962 && f.At >= receipt.RequestSentTimestamp && f.At <= captured.Receipt.ObservationEndTimestamp)
                .Select(ReadBossEidolonHealth).OfType<BossEidolonHealth>().Where(h => h.Target == 2962 && h.Delta > 0).ToArray();
            var recovery = ObserveBossRecipientRecoveryPresentations(wire.ToArray(), [2962],
                receipt.RequestSentTimestamp, captured.Receipt.ObservationEndTimestamp);
            var sourceQualified = captured.Receipt.ResultFrames.Any(h => h.Skill == heal.SkillId && h.Source == 2963 && h.Target == 2962
                    && h.Value > 0 && (h.Flags & SkillResultPackets.HealingPresentation) != 0)
                || captured.Receipt.EffectResults.Any(h => h.Source == 2963 && h.Target == 2962 && h.Property == ActorStatePackets.CurrentHpProperty && h.RawValues.Any(v => v > 0));
            healing.Add(new { Phase = label, Receipt = captured.Receipt, captured.Complete, captured.Boundary, Before = before,
                After = shield.CaptureBossHealth(), NativePositiveHp = hp, ActualRecoveryPresentations = recovery,
                SourceQualified = sourceQualified, BeforeResource = resource, AfterResource = harp.CaptureCasterNative(),
                Attribution = sourceQualified ? "source-qualified-friendly-recovery" : "quiet-no-incoming-friendly-window/anonymous-native-source-boundary" });
            if (captured.Receipt.Rejected || captured.Receipt.Failures != 0 || captured.Receipt.Cancellations != 0)
                throw new InvalidDataException("Actual Harp friendly recovery was rejected/failed/cancelled.");
            if (!captured.Complete || !captured.Receipt.Accepted || captured.Receipt.Actions == 0 || hp.Length == 0 || recovery.Length == 0)
                throw new ShieldAdmissionIncomplete("The real Harp input lacks complete action, victim-own positive HP or its native recovery presentation.");
            Check();
        }
        async Task CloseRound(int round)
        {
            foreach (var role in Active().Where(r => rounds[r] == round).OrderBy(r => r.Character.Id).ToArray()) await Close(role);
        }
        async Task Close(Role role)
        {
            var at = Stopwatch.GetTimestamp(); var health = role.CaptureBossHealth();
            await role.Close(); await WaitReleased(roster.Target, role.Character); closed.Add(role);
            var after = roster.ReadOwner(role.Character); var before = ownerBefore[role];
            Require(!after.OwnerPresent && after.OwnerEpoch == before.OwnerEpoch + 1 && after.LeaseUntilUtcMs == 0,
                "The original actual admission did not reach same-generation Confirmed.");
            admitted.Add(role); // Exact released epoch also proves a late failed Connect acquired this incarnation.
            releases.Add(new { Round = rounds[role], role.Character.Id, StartedAt = at, ConfirmedAt = Stopwatch.GetTimestamp(),
                Before = before, After = after, LastNativeHealth = health, HasActualConfirmedReceipt = HasConfirmedArchiveRelease(roster.Target, role.Character),
                Boundary = "Normal Close and actual Archive release. No owner clearing or synthetic confirmation." });
        }
        Role[] Active() => allRoles.Where(r => admitted.Contains(r) && !closed.Contains(r)).ToArray();
        BossEidolonBuff[] Buffs(Role role, uint effect) => wire.Where(f => f.Observer == role.Character.Id && f.At >= openedAt[role]
                && f.Opcode is BuffPackets.AddMessage or BuffPackets.RemoveMessage).Select(ReadBossEidolonBuff)
            .Where(b => b.Target == role.Character.Id && b.Effect == effect).OrderBy(b => b.At).ToArray();
        bool SourceRemoved() => source is not null && Buffs(shield!, source.Effect).Any(b => b.Removal && b.SourceKey == source.SourceKey && b.At > source.At);
        double SourceRemainingMilliseconds() => source is null ? 0 : source.RemainingTenths * 100d - Stopwatch.GetElapsedTime(source.At).TotalMilliseconds;
        ShieldAdmissionPanel[] Derived(Role role) => wire.Where(f => f.Observer == role.Character.Id && f.At >= openedAt[role]
                && f.Opcode == InitialStatsPackets.DerivedStatsMessage && Convert.FromHexString(f.Hex).Length == 56)
            .Select(f => new ShieldAdmissionPanel(f.At, BinaryPrimitives.ReadUInt32LittleEndian(Convert.FromHexString(f.Hex).AsSpan(10)), f.Hex)).ToArray();
        void Check()
        {
            mapCapture.Read(members.Select(m => checked((uint)m.Character.Id)).Concat(allRoles.SelectMany(r => r.eidolonNativeActors.Keys.Concat(r.partyOwnedSummons.Keys))));
            Require(mapCapture.Faults.Length == 0, "Actual scoped Map stdout/stderr failure: " + string.Join('\n', mapCapture.Faults));
            Require(Stopwatch.GetElapsedTime(started).TotalSeconds < seconds, "The original shared two-admission budget expired; no timer reset.");
            var active = Active(); RequireShieldProbeTransport(active, active.Select(r => watches[r]).ToArray());
            Require(active.All(r => r.BossOwnHp > 0 && r.eidolonNativeActors.IsEmpty && r.partyOwnedSummons.IsEmpty),
                "A real owner died or an active pet appeared; no revival or synthetic HP is used.");
            if (quietAt != 0 && UnexpectedIncoming().Length > 0)
                throw new ShieldAdmissionIncomplete("Actual hostile incoming contaminated the requested quiet no-Boss scene; preserve the source-labelled frames, never attribute RNG self-heal to Harp.");
        }
        BossNativeFrame[] UnexpectedIncoming() => wire.Where(f => f.At >= quietAt && f.Observer is 2962 or 2963
            && (source is not null && f.At >= source.At && ReadBossEidolonHealth(f) is { Delta: < 0 } hp && hp.Target == f.Observer
                || f.Opcode == OrdinaryMeleePackets.Message && ReadBossOrdinary(f) is { } h && h.Target == f.Observer && h.Source != 0
                && h.Amount > 0 && h.Animation == ushort.MaxValue && (h.Flags & (8 | HealingPackets.RecoveryFlag)) == 0
                || f.Opcode == SkillResultPackets.Message && WhipReadDamage(Convert.FromHexString(f.Hex)) is { } r && r.Target == f.Observer
                    && r.Value > 0 && (r.Flags & (SkillResultPackets.MissPresentation | SkillResultPackets.HealingPresentation)) == 0)).ToArray();
        async Task Wait(Func<bool> ready, string error, int milliseconds)
        {
            var at = Stopwatch.GetTimestamp();
            while (!ready()) { Check(); if (Stopwatch.GetElapsedTime(at).TotalMilliseconds >= milliseconds) throw new ShieldAdmissionIncomplete(error); await Task.Delay(25); }
        }
        async Task Save()
        {
            mapCapture.Read(members.Select(m => checked((uint)m.Character.Id)).Concat(allRoles.SelectMany(r => r.eidolonNativeActors.Keys.Concat(r.partyOwnedSummons.Keys))), force: true);
            await mapCapture.Save(evidence);
            await Write("evidence.json", new { Phase = phase, Clock = new { started, startedUtc, SharedBudgetSeconds = seconds }, Frames = wire.ToArray(),
                States = states, Checkpoints = checkpoints, Casts = receipts, Healing = healing, Releases = releases, ExpiryReads = expiryReads,
                ActualSource = source, PermanentMaximum = permanentMax, FirstExitNative = beforeFirstClose, FirstClosedAt = firstClosedAt,
                FirstRawCheckpoint = firstCheckpoint, SecondRawCheckpoint = secondCheckpoint, SourceExpiryObservedUtc = offlineExpiryObservedUtc,
                SourceEndPath = sourceEndPath, OriginalOwnerConfirmedByUtc = firstConfirmedUtc,
                SourceAbsenceConfirmedUtc = sourceAbsenceConfirmedUtc, PersistedFiniteSource = persistedFiniteSource, FirstSavedAboveBase = firstSavedAboveBase,
                UnexpectedIncoming = quietAt == 0 ? [] : UnexpectedIncoming(), Map = mapCapture.Proof(),
                Transport = ShieldProbeTransportProof(allRoles, watches.Values.ToArray()), Retained = true, NoBoss = true });
        }
        Task Write(string name, object value) => File.WriteAllTextAsync(Path.Combine(evidence, name), JsonSerializer.Serialize(value, new JsonSerializerOptions { WriteIndented = true }));
        static ShieldAdmissionState ReadState(BossNativeFrame frame, int round)
        {
            var bytes = Convert.FromHexString(frame.Hex); var reader = new PacketReader(bytes);
            Require(reader.U16() == ZoneCharacterPackets.StateMessage, "The original admission frame is not S4038.");
            var actor = reader.U32(); var name = reader.String(); var first = reader.String(); var second = reader.String();
            reader.U32(); reader.Byte(); reader.U32(); var level = reader.U16(); var hp = reader.U32(); var maximum = reader.U32();
            var offset = checked(2 + 4 + 6 + System.Text.Encoding.UTF8.GetByteCount(name) + System.Text.Encoding.UTF8.GetByteCount(first)
                + System.Text.Encoding.UTF8.GetByteCount(second) + 4 + 1 + 4 + 2);
            return new(round, frame.Observer, frame.At, actor, level, hp, maximum, offset, frame.Hex);
        }
        static async Task Healthy()
        { using var response = await http.GetAsync("/health"); using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            Require(response.IsSuccessStatusCode && json.RootElement.GetProperty("status").GetString() == "ready", "Shared fleet notReady; no dependent admission work."); }
    }
}
