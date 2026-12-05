using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using Impact.Server.Domain;
using Impact.Server.Persistence;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Protocol;

internal static partial class FiveServiceLiveProtocolTests
{
    private sealed record FormationBuff(BossNativeFrame Frame, PartyBuffFrame Buff);
    private sealed record FormationStockStep(string Phase, long At, int Before, int After,
        InventoryItem[] BeforeInstances, InventoryItem[] AfterInstances, BossNativeFrame[] Native,
        string[] ExpectedNative, bool Matched);
    private sealed record FormationHealingTiming(int ObservationMilliseconds, int PreparationMilliseconds,
        int LastHitMilliseconds, int EndMilliseconds, int CastGateMilliseconds, string ModelKey, int Action,
        ushort RegisteredRawValue, string MotionSha256, string KfmSha256, string Boundary);

    // Explicit live entry: existing persistent identities only. Registration is
    // supplied by the real expert source; no panel insertion or hidden grant.
    internal static async Task GrantedFormations()
    {
        var resources = Resources(); var skills = new ClientSkillCatalog(resources);
        var effects = new CurrentSkillEffectCatalog(resources);
        var targeted = new ClientTargetedSkillCatalog(resources);
        var items = new ClientItemCatalog(new(resources.DatabasePath, resources.GameSha256, resources.PackageIndexSha256), resources);
        var expertCatalog = new ClientWeaponExpertEffectCatalog(resources);
        var evidence = Path.GetFullPath(Environment.GetEnvironmentVariable("HXSY_GRANTED_FORMATIONS_EVIDENCE")
            ?? "work/logs/20261018/granted-formations-" + DateTimeOffset.UtcNow.ToString("HHmmss"));
        Directory.CreateDirectory(evidence);
        var mapLogPath = Path.GetFullPath(Environment.GetEnvironmentVariable("HXSY_GRANTED_FORMATIONS_MAP_LOG")
            ?? throw new InvalidOperationException("HXSY_GRANTED_FORMATIONS_MAP_LOG must name this deployment's actual Map stdout."));
        Require(File.Exists(mapLogPath), "Actual Map stdout is absent; no substitute generation is selected.");
        var mapLogStart = new FileInfo(mapLogPath).Length;
        var gmAddress = new Uri(Environment.GetEnvironmentVariable("HXSY_GRANTED_FORMATIONS_GM_URL") ?? "http://127.0.0.1:6580");
        Require(gmAddress.IsLoopback && gmAddress.Scheme is "http" or "https", "Use the existing local GM management endpoint.");
        using var gm = new HttpClient(new HttpClientHandler { UseProxy = false }) { BaseAddress = gmAddress, Timeout = TimeSpan.FromSeconds(60) };
        (string Name, string Key)[] names = [("剑盾", "shield"), ("小竖琴", "harp"), ("双手杖", "staff"),
            ("法书", "book"), ("魔枪", "lance"), ("圣剑", "holy")];
        var professions = names.Select(n => (Mask: skills.Classes.Single(c => c.Name == n.Name).ClassMask, n.Key, Name: "组测" + n.Name)).ToArray();
        await using var roster = new PersistentCombatRoster(Directory.GetCurrentDirectory(), 1, professions,
            "six-profession-party-experts60", readExistingOnly: true);
        var members = roster.LoadExisting().Where(m => m.Character.ClassId == professions.Single(p => p.Key == "shield").Mask
            || m.Character.ClassId == professions.Single(p => p.Key == "harp").Mask).ToArray();
        Require(members.Length == 2 && members.Select(m => m.Character.AccountId).Distinct().Count() == 2,
            "Formations need the existing distinct shield/harp identities.");
        var shieldMember = members.Single(m => m.Character.ClassId == professions.Single(p => p.Key == "shield").Mask);
        var harpMember = members.Single(m => m != shieldMember);
        var inventory = new InventoryStore(roster.Target, items.GetItem);
        var initialInventory = inventory.Get(shieldMember.Character.AccountId, shieldMember.Character.Id);
        var progress = new CharacterProgressStore(roster.Target);
        var shieldSaved = progress.GetOrCreate(shieldMember.Character); var harpSaved = progress.GetOrCreate(harpMember.Character);
        var beforeOwners = members.ToDictionary(m => m.Character.Id, m => roster.ReadOwner(m.Character));
        Require(beforeOwners.Values.All(owner => !owner.OwnerPresent), "Do not replace a real live owner.");
        Require(shieldSaved.WeaponExpert.Weapons.TryGetValue(shieldSaved.ClassMask, out var shieldBranches) && shieldBranches[0].Level >= 60,
            "The retained shield must already have legitimate left60 experience.");
        var expert = expertCatalog.Project(shieldSaved with { WeaponExpert = shieldSaved.WeaponExpert with { SelectedBranch = 0 } },
            new PlayerAttributeFactory(checked((uint)shieldMember.Character.Id), PlayerAttributeMacroFactory.QualifiedDefinitions));
        var formations = expert.GrantedSkills.Select(skills.GetByClientId).OfType<PlayerSkillDefinition>()
            .Where(skill => skill is { Kind: 18, ClassMask: 0 } && skill.Source!.RawFields[31] is "" or "0")
            .Where(skill => targeted.Get(skill.SkillId, shieldSaved.Level) is { } definition
                && CandidateEffectSkillOrigin.IsGrantedCommonFormation(definition)).OrderBy(skill => skill.SkillId).ToArray();
        Require(formations.Length == 3 && formations.Select(s => s.SkillId).SequenceEqual(new ushort[] { 52357, 52358, 52359 }),
            "Current actual expert grants do not describe the expected complete three-formation validation scope.");
        var definitions = formations.ToDictionary(s => s.SkillId, s => targeted.Get(s.SkillId, shieldSaved.Level)!);
        var rootIds = definitions.Values.SelectMany(d => d.EffectIds).ToHashSet();
        Require(definitions.Values.All(d => d.EffectIds.Count == 1 && d.RootEffects is { CandidateDurationTenths: > 0 }
            && d.EffectIds.All(id => effects.Programs.Get(id).Program is { Gaps.Count: 0 })), "A formation has an incomplete current graph.");
        var hornIds = formations.Select(s => uint.Parse(s.Source!.RawFields[35])).Distinct().ToArray();
        Require(hornIds is [11110], "This validation scope must use the current exact11110 source, never a name-based replacement.");
        const uint horn = 11110;
        _ = new ClientGmItemGrantCatalog(items, resources).Resolve("C_Item.ini", horn.ToString(), horn);
        var wire = new ConcurrentQueue<BossNativeFrame>(); var taps = new List<NativePacketObservation>();
        var roles = new List<Role>(); var closed = new HashSet<long>();
        var casts = new List<PartyCastReceipt>(); var observations = new List<object>(); var stock = new List<FormationStockStep>();
        var phase = "formations/admission"; var ledger = initialInventory;
        var granted = 0; var paidCasts = 0; Exception? primary = null; Exception? cleanup = null; object? completion = null;
        Role? shield = null, harp = null; FormationBuff? finalSource = null;
        var clockAt = Stopwatch.GetTimestamp(); var clockUtc = DateTimeOffset.UtcNow;
        await Write("setup.json", new { Retained = true, Members = members.Select(m => new { m.Character.Id, m.Character.ClassId }),
            BeforeOwners = beforeOwners, ShieldProfile = shieldSaved, HarpProfile = harpSaved, expert.GrantedSkills, expert.SwappedSkills,
            Skills = formations, Definitions = definitions, Programs = rootIds.Select(id => effects.Programs.Get(id).Program),
            InitialInventory = initialInventory, resources.GameSha256, resources.PackageIndexSha256, MapLog = new { mapLogPath, mapLogStart },
            PlannedSuccessfulFormationCasts = 5,
            Boundary = "No fixture, Boss, GM HP/damage/god, fabricated registration or resource deletion. Ordinary sameTeam is a real GM business setup, not native invitation/UI acceptance." });
        try
        {
            await Healthy();
            foreach (var member in members)
            {
                var role = new Role(member.Character, member.Account, member.Password);
                role.onZoneOpened = native =>
                {
                    role.ResetPartyView(); role.ResetBookStaffHarpNative(); role.eidolonNativeActors.Clear(); role.eidolonNativeSlots.Clear();
                    taps.Add(native.Observe(packet =>
                    {
                        role.ObservePartyRegistration(packet, resources); role.ObservePartyActor(packet);
                        role.ObserveWhipResource(packet); role.ObserveBookStaffHarpNative(packet); role.ObserveEidolonNative(packet);
                        wire.Enqueue(new(role.Character.Id, Volatile.Read(ref phase), Stopwatch.GetTimestamp(), Id(packet), Convert.ToHexString(packet)));
                        if (Id(packet) == RequestFailurePackets.FailureMessage) native.AcknowledgeExpectedFailure(packet);
                        return false;
                    }, 1));
                };
                roles.Add(role); await role.Connect(initializeGm: false);
                Require(role.BossMap == 3 && role.BossOwnHp > 0 && role.eidolonNativeActors.IsEmpty,
                    "Formations require living retained map3 owners without an automatic pet attacker.");
                var admitted = roster.ReadOwner(member.Character);
                Require(admitted.OwnerPresent && admitted.OwnerEpoch == beforeOwners[member.Character.Id].OwnerEpoch + 1,
                    "Admission did not acquire the exact next owner generation.");
                observations.Add(new { Phase = phase, member.Character.Id, Admitted = admitted, Health = role.CaptureBossHealth() });
            }
            shield = roles.Single(r => r.Character.Id == shieldMember.Character.Id);
            harp = roles.Single(r => r.Character.Id == harpMember.Character.Id);
            shield.partyExpectedGrants = expert.GrantedSkills; shield.partyExpectedSwaps = expert.SwappedSkills;
            if (shieldSaved.WeaponExpert.SelectedBranch != 0) await shield.SelectWhipExpert(0);
            await WaitWhipNativeGrants(shield.partyLearned, expert.GrantedSkills, expert.SwappedSkills);
            Require(formations.All(s => shield.partyLearned.GetValueOrDefault(s.SkillId) > 0), "Formation inputs lack actual native grants.");
            if (harp.partyLearned.GetValueOrDefault((ushort)51703) == 0)
            {
                Require(harpSaved.WeaponExpert.Weapons.TryGetValue(harpSaved.ClassMask, out var harpBranches) && harpBranches[1].Level >= 60,
                    "51703 is not actually learned and no legitimate right60 branch is available; do not fabricate it.");
                var harpExpert = expertCatalog.Project(harpSaved with { WeaponExpert = harpSaved.WeaponExpert with { SelectedBranch = 1 } },
                    new PlayerAttributeFactory(checked((uint)harp.Character.Id), PlayerAttributeMacroFactory.QualifiedDefinitions));
                harp.partyExpectedGrants = harpExpert.GrantedSkills; harp.partyExpectedSwaps = harpExpert.SwappedSkills;
                await harp.SelectWhipExpert(1); await WaitWhipNativeGrants(harp.partyLearned, harpExpert.GrantedSkills, harpExpert.SwappedSkills);
            }
            Require(harp.partyLearned.GetValueOrDefault((ushort)51703) > 0, "Actual native51703 is required for real HP recovery.");
            await shield.Gm("gm team " + shield.Character.Id); await harp.Gm("gm team " + shield.Character.Id);
            await Near();
            var initialHex = Convert.ToHexString(InventoryPackets.FinalState(initialInventory, items.GetItem));
            Require(wire.Any(f => f.Observer == shield.Character.Id && f.Opcode == InventoryPackets.FinalStateMessage && f.Hex == initialHex),
                "Native initial bag does not match the captured offline inventory; do not infer zero/current stock from stale PG.");
            Require(!LiveFormations(shield).Any() && !LiveFormations(harp).Any(), "A prior formation still lives; it was not deleted to prepare this probe.");
            var noItem = Count(ledger) == 0;
            if (noItem)
            {
                var noCostAt = Stopwatch.GetTimestamp();
                var rejected = await shield.PartyCast(formations[0], [checked((uint)shield.Character.Id)], "formations/actual-zero-item", 2300,
                    allowPrimaryMissRetry: false, preparePositivePosition: false, prepareHealingRoom: false);
                casts.Add(rejected);
                var anyRoots = OwnBuffs(shield).Concat(OwnBuffs(harp)).Any(b => b.Frame.At >= rejected.RequestSentTimestamp && rootIds.Contains(b.Buff.Effect)
                    && b.Buff.Opcode == BuffPackets.AddMessage);
                var mutations = InventoryFrames(noCostAt);
                observations.Add(new { Phase = "actual-zero-item", Before = Count(ledger), Receipt = rejected, AnyFormationRoot = anyRoots,
                    InventoryMutations = mutations, MissingItemEstablished = true });
                Require(!rejected.Accepted && (rejected.Rejected || rejected.Failures > 0) && !anyRoots && mutations.Length == 0,
                    "Actual zero-item request did not refuse without roots/cost; preserve this production failure.");
            }
            else observations.Add(new { Phase = "actual-zero-item", Status = "not-run-existing-real-stock", Existing = Horns(ledger),
                Boundary = "Existing persistent items are retained; no artificial depletion or missing-item PASS." });
            phase = "formations/public-gm-horn-shortfall";
            var shortfall = Math.Max(0, 5 - Count(ledger));
            if (shortfall > 0)
            {
                var request = new GmItemGrantRequest(Guid.NewGuid().ToString("D"), shield.Character.Id, "C_Item.ini", horn.ToString(), horn,
                    shortfall, "Retained native granted-formation validation; exact required horn shortfall");
                await Write("horn-grant-request.json", new { Request = request, Before = ledger, gmAddress, At = Stopwatch.GetTimestamp() });
                var grantAt = Stopwatch.GetTimestamp();
                using var post = new HttpRequestMessage(HttpMethod.Post, "/api/gm/items/grant") { Content = JsonContent.Create(request) };
                post.Headers.Add("X-Impact-Local-Gm", "1");
                using var response = await gm.SendAsync(post);
                var body = await response.Content.ReadAsStringAsync();
                await Write("horn-grant-response.json", new { request.RequestId, Status = (int)response.StatusCode, Body = body });
                Require(response.IsSuccessStatusCode, "Public GM horn grant is not confirmed; keep the original request, never issue a replacement/replay automatically.");
                var result = JsonSerializer.Deserialize<GmItemGrantResult>(body, new JsonSerializerOptions(JsonSerializerDefaults.Web))
                    ?? throw new InvalidDataException("GM grant returned no typed committed receipt.");
                Require(result.RequestId == request.RequestId && result.CharacterId == shield.Character.Id && result.Quantity == shortfall
                    && result.ItemClientId == horn && !result.Replayed && result.CommittedUtc.Length > 0, "GM receipt does not match this exact committed grant.");
                granted = shortfall;
                // This is the strict GM transaction's confirmed prefix, not an
                // immediate PG read following an asynchronous gameplay mutation.
                var committed = inventory.Get(shield.Character.AccountId, shield.Character.Id);
                Require(Count(committed) == Count(ledger) + shortfall, "Strict GM committed inventory lacks its exact horn credit.");
                await StockMutation("public-gm-horn-shortfall", grantAt, ledger, committed);
                ledger = committed;
            }
            else observations.Add(new { Phase = phase, Status = "no-grant-needed", Existing = Horns(ledger) });
            await Near();
            var first = await CastFormation(formations[0], "formations/first-in-range", true);
            // The ordinary family must coexist in both directions. Use only
            // the actual selected branch's registered base/replacement input.
            var ordinary = new ushort[] { 51410, 51408 }.Select(skills.GetByClientId).OfType<PlayerSkillDefinition>()
                .FirstOrDefault(s => shield.partyLearned.GetValueOrDefault(s.SkillId) > 0)
                ?? throw new InvalidDataException("Neither actual51408/51410 family input is registered.");
            Require(ordinary.Source!.RawFields[35] is "" or "0", "The selected ordinary input has another real item cost; expand the explicit stock plan before running it.");
            var ordinaryDefinition = targeted.Get(ordinary.SkillId, shieldSaved.Level) ?? throw new InvalidDataException("Ordinary family definition missing.");
            phase = "formations/ordinary-family-coexist";
            var ordinaryCast = await shield.PartyCast(ordinary, [checked((uint)shield.Character.Id)], phase, 2300,
                allowPrimaryMissRetry: false, preparePositivePosition: false, prepareHealingRoom: false);
            casts.Add(ordinaryCast); RequireCast(ordinaryCast);
            var ordinarySelf = OwnBuffs(shield).Where(b => b.Frame.At >= ordinaryCast.RequestSentTimestamp
                && b.Buff.Opcode == BuffPackets.AddMessage && ordinaryDefinition.EffectIds.Contains(b.Buff.Effect)).LastOrDefault()
                ?? throw new InvalidDataException("Ordinary family produced no exact self source.");
            Require(Live(shield, first) && Live(harp, first), "Ordinary party family removed the actual formation source.");
            observations.Add(new { Phase = phase, Receipt = ordinaryCast, Source = ordinarySelf, Formation = first,
                BothFormationRecipientsRemain = true });
            var beforeHeavy = roles.Select(r => r.CaptureBossHealth()).ToArray();
            Require(Live(shield, ordinarySelf, 2800) && Live(harp, ordinarySelf, 2800),
                "Ordinary relation is no longer live for an isolated formation replacement; expiry cannot masquerade as coexistence.");
            var heavy = await CastFormation(formations[1], "formations/heavy-and-ordinary-remain", true);
            Require(Live(shield, ordinarySelf) && Live(harp, ordinarySelf), "Formation replacement removed a still-live ordinary party source.");
            var heavyHealth = roles.Select(r => r.CaptureBossHealth()).ToArray();
            var harpBaseline = beforeHeavy.Single(h => h.Actor == harp.Character.Id);
            var harpHeavy = heavyHealth.Single(h => h.Actor == harp.Character.Id);
            observations.Add(new { Phase = "heavy-max-hp", Before = beforeHeavy, After = heavyHealth,
                ObservedMaxHpRatio = (double)harpHeavy.Maximum / harpBaseline.Maximum, OrdinarySource = ordinarySelf,
                Boundary = "Observed maxHP only; no exact15percent formula claim from other aggregate modifiers and no automatic healing claim." });
            Require(harpHeavy.Maximum > harpBaseline.Maximum, "Heavy formation did not increase the beneficiary's actual native maximum HP.");
            var healing = skills.GetByClientId(51703) ?? throw new InvalidDataException("51703 definition missing.");
            var healingTiming = ReadHealingTiming(healing);
            observations.Add(new { Phase = "formations/current-healing-observation-timing", Timing = healingTiming });
            for (var attempt = 1; attempt <= 8 && harp.CaptureBossHealth().Hp <= harpBaseline.Maximum; attempt++)
            {
                phase = "formations/actual51703-healing/" + attempt;
                var before = harp.CaptureBossHealth();
                Require(before.Hp > 0 && before.Hp < before.Maximum && Live(harp, heavy), "Actual healing room/source disappeared; no GM HP adjustment is made.");
                var recovered = await harp.PartyCast(healing, [checked((uint)harp.Character.Id)], phase, healingTiming.ObservationMilliseconds,
                    allowPrimaryMissRetry: false, preparePositivePosition: false, prepareHealingRoom: false);
                casts.Add(recovered); RequireCast(recovered);
                var hp = OwnHp(harp, recovered.RequestSentTimestamp, recovered.ObservationEndTimestamp);
                var positiveOwnHp = hp.Where(p => p.Channel == ActorStatePackets.PropertyDeltaMessage && p.Delta > 0).ToArray();
                var positive = positiveOwnHp.Sum(p => p.Delta);
                var ownWindow = wire.Where(f => f.Observer == harp.Character.Id && f.At >= recovered.RequestSentTimestamp
                    && f.At <= recovered.ObservationEndTimestamp).ToArray();
                var nativeActions = ownWindow.Where(f => f.Opcode == SkillCastPackets.ActionMessage
                        && Convert.FromHexString(f.Hex) is { Length: 39 } packet
                        && BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(2)) != 0
                        && BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(6)) == harp.Character.Id
                        && BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(10)) == healing.SkillId)
                    .Select(f => new { Frame = f, Cast = BinaryPrimitives.ReadUInt32LittleEndian(Convert.FromHexString(f.Hex).AsSpan(2)),
                        Target = BinaryPrimitives.ReadUInt32LittleEndian(Convert.FromHexString(f.Hex).AsSpan(6)), Skill = healing.SkillId }).ToArray();
                var anonymousRecovery = ownWindow.Where(f => f.Opcode == HealingPackets.RecoveryPresentationMessage
                        && Convert.FromHexString(f.Hex) is { Length: 20 } packet
                        && BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(16)) == HealingPackets.DirectResultAnimation)
                    .Select(ReadBossRecovery).Where(r => r.Source == 0 && r.Target == harp.Character.Id && r.Amount > 0
                        && r.Flags == HealingPackets.RecoveryPresentationFlags).ToArray();
                var pairedRecovery = anonymousRecovery.Where(r => positiveOwnHp.Any(p => p.Delta == r.Amount
                    && Math.Abs(Stopwatch.GetElapsedTime(p.At, r.At).TotalMilliseconds) <= 250)).ToArray();
                var exactWireSkillSource = recovered.ResultFrames.Any(r => r.Source == harp.Character.Id && r.Target == harp.Character.Id
                        && r.Skill == healing.SkillId && r.Value > 0 && (r.Flags & SkillResultPackets.HealingPresentation) != 0)
                    || recovered.EffectResults.Any(r => r.Source == harp.Character.Id && r.Target == harp.Character.Id
                        && r.Property == ActorStatePackets.CurrentHpProperty && r.RawValues.Any(v => v > 0));
                observations.Add(new { Phase = phase, Before = before, After = harp.CaptureBossHealth(), Receipt = recovered,
                    Timing = healingTiming, OwnHp = hp, PositiveHp = positive, NativeOwnActions = nativeActions,
                    AnonymousRecovery = anonymousRecovery, PairedRecovery = pairedRecovery, ExactWireSkillSourceQualified = exactWireSkillSource,
                    Status = "native-action-plus-positive-own-HP-with-anonymous-heal-source-boundary",
                    Boundary = "One admitted own51703 scalar action has exact cast/target/skill on the recipient's own stream. S16863 does not encode an independent source; recovery S219 deliberately has source0 and no skill. Paired positive S53742 proves actual recipient HP, not unique51703 attribution, isolated healing amount or official formula. No GM HP, pet or additional retry repairs a missing outcome." });
                Require(nativeActions.Length == 1 && positive > 0 && pairedRecovery.Length > 0
                    && harp.CaptureBossHealth().Hp > before.Hp,
                    "The single actual51703 lacks its complete own action, paired anonymous recovery and positive own HP; retain it without retrying an unknown outcome.");
            }
            Require(harp.CaptureBossHealth().Hp > harpBaseline.Maximum, "Bounded real51703 did not establish HP above the pre-heavy maximum; clamp remains unestablished.");
            var beforeClamp = harp.CaptureBossHealth();
            var snake = await CastFormation(formations[2], "formations/snake-and-real-maxhp-clamp", true);
            var afterClamp = harp.CaptureBossHealth();
            var clampHp = OwnHp(harp, snake.Frame.At - (long)(Stopwatch.Frequency * 3d), Stopwatch.GetTimestamp());
            observations.Add(new { Phase = "actual-heavy-removal-clamp", Before = beforeClamp, After = afterClamp, OwnHp = clampHp,
                ExpectedFromActualMax = Math.Min(beforeClamp.Hp, afterClamp.Maximum),
                Boundary = "Real native maxHP decrease and actual negative own HP; no GM damage, fixed15percent expectation or fabricated recovery." });
            Require(afterClamp.Maximum < beforeClamp.Maximum && afterClamp.Hp == Math.Min(beforeClamp.Hp, afterClamp.Maximum)
                && afterClamp.Hp <= afterClamp.Maximum && clampHp.Any(h => h.Delta < 0), "Actual HP clamp after heavy removal did not close.");
            phase = "formations/recipient-real-move-outside";
            var outAt = Stopwatch.GetTimestamp(); var center = shield.CaptureBossHealth().Position;
            await harp.ReturnToPartyBoss(new(center.X + 16, center.Y));
            Require(!InRange(), "Actual native positions remain inside currentR10; requested coordinates are not proof.");
            var beforeOutsideReplacement = Live(harp, snake);
            observations.Add(new { Phase = phase, At = outAt, Shield = shield.CaptureBossHealth(), Harp = harp.CaptureBossHealth(),
                OldSnakeStillLive = beforeOutsideReplacement, PriorRemoval = Removal(harp, snake, outAt),
                Boundary = "If moving out naturally removes the old source, later replacement does not claim to clear it again." });
            var outside = await CastFormation(formations[0], "formations/outside-recipient-replacement", false);
            Require(!Live(harp, snake) && !LiveFormations(harp).Any(), "Old out-of-range recipient was not cleared or gained an out-of-range formation.");
            var outsideInputAt = casts.Last().RequestSentTimestamp;
            var oldOutsideRemoval = Removal(harp, snake, outAt);
            observations.Add(new { Phase = phase, NewSelf = outside, OutsideInputAt = outsideInputAt,
                OldSourceWasLiveAfterMove = beforeOutsideReplacement,
                ClearedOldOutsideRecipientAfterInput = oldOutsideRemoval is not null && oldOutsideRemoval.Frame.At >= outsideInputAt,
                OldExactRemoval = oldOutsideRemoval,
                RangeExitOnly = oldOutsideRemoval is not null && oldOutsideRemoval.Frame.At < outsideInputAt,
                Boundary = "Classify the actual removal against the post-cooldown request timestamp. A source removed while waiting is not credited to this replacement." });
            await Near();
            finalSource = await CastFormation(formations[2], "formations/rejoin-for-natural-source-exit", true);
            phase = "formations/caster-normal-close-confirmed";
            var exitAt = Stopwatch.GetTimestamp(); var beforeExit = harp.CaptureBossHealth();
            Require(Live(harp, finalSource, 10000), "No genuine finite beneficiary source remains for an early caster-exit check.");
            await shield.Close(); closed.Add(shield.Character.Id); await WaitReleased(roster.Target, shield.Character);
            await Wait(() => Removal(harp, finalSource, exitAt) is not null && !Live(harp, finalSource),
                "Beneficiary did not publish exact formation removal after normal caster release.", 15000);
            observations.Add(new { Phase = phase, At = exitAt, Source = finalSource, Before = beforeExit, After = harp.CaptureBossHealth(),
                ExactRemoval = Removal(harp, finalSource, exitAt), ShieldOwner = roster.ReadOwner(shield.Character),
                Boundary = "Normal Close plus authoritative Confirmed; no owner clearing, source deletion or advertised-expiry inference. Beneficiary remains live for its own removal frame." });
            completion = new { Passed = true, CoreFormationsOnly = true, ActualMissingItemTest = noItem,
                SuccessfulPaidFormationCasts = paidCasts, GrantedShortfall = granted, FinalExpectedHorns = Count(ledger),
                RemainingBoundary = "Event4 received-hit vulnerability, exact offensive/defensive formula isolation, peer appearance and native party UI remain untested; no Boss or event formula PASS." };
        }
        catch (Exception error) when (error is not OutOfMemoryException)
        { primary = error; await Write("failure.json", new { Phase = phase, Error = error.ToString(), Retained = true }); }
        finally
        {
            phase = "formations/normal-release";
            foreach (var role in roles)
                try { if (!closed.Contains(role.Character.Id)) await role.Close(); await WaitReleased(roster.Target, role.Character); }
                catch (Exception error) when (error is not OutOfMemoryException) { cleanup ??= error; }
            foreach (var tap in taps) tap.Dispose();
            try { await Save(); await CaptureMapLog(); }
            catch (Exception error) when (error is not OutOfMemoryException) { cleanup ??= error; }
            var released = members.Select(m => new { m.Character.Id, Before = beforeOwners[m.Character.Id], After = roster.ReadOwner(m.Character),
                Attempted = roles.Any(r => r.Character.Id == m.Character.Id && r.AdmissionAttempted) }).ToArray();
            var confirmed = released.All(r => !r.After.OwnerPresent && (!r.Attempted || r.After.OwnerEpoch == r.Before.OwnerEpoch + 1));
            var final = confirmed ? inventory.Get(shieldMember.Character.AccountId, shieldMember.Character.Id) : null;
            var actualStock = final is null ? (int?)null : Count(final);
            var stockMatched = actualStock == Count(initialInventory) + granted - paidCasts;
            await Write("release.json", new { Confirmed = confirmed, Owners = released, Retained = true,
                PrimaryFailure = primary?.ToString(), CleanupFailure = cleanup?.ToString() });
            await Write("persistent-after.json", new { Initial = initialInventory, Final = final, InitialHornCount = Count(initialInventory),
                Granted = granted, SuccessfulPaidFormationCasts = paidCasts, Expected = Count(initialInventory) + granted - paidCasts,
                ActualAfterConfirmed = actualStock, StockMatched = stockMatched,
                Profiles = confirmed ? members.Select(m => new { m.Character.Id, Profile = progress.GetOrCreate(m.Character) }).ToArray() : null,
                Boundary = "Final PG is checked only after exact normal Confirmed. Strict GM's committed credit and native bag deltas form the inventory ledger; online HP is never inferred from an asynchronous PG prefix." });
            if (primary is null && cleanup is null && (!confirmed || !stockMatched))
                cleanup = new InvalidDataException("Exact Confirmed release or retained horn ledger differs.");
        }
        if (primary is not null) throw primary;
        if (cleanup is not null) throw cleanup;
        await Write("complete.json", completion ?? throw new InvalidDataException("No completed formation matrix."));

        int Count(InventorySnapshot value) => Horns(value).Sum(item => item.Quantity);
        InventoryItem[] Horns(InventorySnapshot value) => value.Items.Where(i => i.ContainerId == 0 && i.TemplateId == horn).OrderBy(i => i.Slot).ToArray();
        bool InRange() => BossDistanceSquared(shield!.CaptureBossHealth().Position, harp!.CaptureBossHealth().Position)
            < definitions.Values.Min(d => d.AreaShapeExtent * d.AreaShapeExtent);
        async Task Near()
        {
            phase = "formations/native-in-range-position";
            var point = shield!.CaptureBossHealth().Position;
            await harp!.ReturnToPartyBoss(new(point.X + 4, point.Y));
            Require(InRange() && shield.BossOwnHp > 0 && harp.BossOwnHp > 0, "Native actual positions/life do not qualify centered friendly range.");
            observations.Add(new { Phase = phase, At = Stopwatch.GetTimestamp(), Shield = shield.CaptureBossHealth(), Harp = harp.CaptureBossHealth() });
        }
        FormationBuff[] OwnBuffs(Role role) => wire.Where(f => f.Observer == role.Character.Id)
            .Select(f => (Frame: f, Buff: LanceKillBuff(Convert.FromHexString(f.Hex))))
            .Where(p => p.Buff is not null && p.Buff.Actor == role.Character.Id).Select(p => new FormationBuff(p.Frame, p.Buff!)).ToArray();
        FormationBuff[] LiveFormations(Role role) => OwnBuffs(role).Where(b => rootIds.Contains(b.Buff.Effect)
            && b.Buff.Opcode == BuffPackets.AddMessage && Live(role, b)).GroupBy(b => (b.Buff.Effect, b.Buff.SourceKey)).Select(g => g.Last()).ToArray();
        bool Live(Role role, FormationBuff source, int remaining = 0) => role.HasLivePartyBuff(checked((uint)role.Character.Id), source.Buff.Effect, source.Buff.SourceKey, remaining);
        FormationBuff? Removal(Role role, FormationBuff source, long since) => OwnBuffs(role).FirstOrDefault(b => b.Frame.At >= since
            && b.Buff.Opcode == BuffPackets.RemoveMessage && b.Buff.Effect == source.Buff.Effect && b.Buff.SourceKey == source.Buff.SourceKey);
        BossEidolonHealth[] OwnHp(Role role, long start, long end) => wire.Where(f => f.Observer == role.Character.Id && f.At >= start && f.At <= end)
            .Select(ReadBossEidolonHealth).OfType<BossEidolonHealth>().Where(h => h.Target == role.Character.Id).DistinctBy(h => (h.At, h.Hex)).ToArray();
        FormationHealingTiming ReadHealingTiming(PlayerSkillDefinition skill)
        {
            var appearance = harpMember.Character.Appearance;
            Require(appearance.Length >= 32, "Actual retained harp appearance cannot select its current model.");
            var body = (BinaryPrimitives.ReadUInt64LittleEndian(appearance.AsSpan(24, 8)) >> 36) & 3;
            var path = body switch { 0 => "char/g.kfm", 1 => "char/b.kfm", 2 => "char/l.kfm", _ => "char/s.kfm" };
            var model = new ClientModelActionCatalog(resources).Get(path).Definition
                ?? throw new InvalidDataException("Actual harp model action registry is unavailable.");
            var registered = harp!.partyLearned.GetValueOrDefault(skill.SkillId);
            Require(registered > 0, "Healing timing requires this owner's actual native registered value.");
            var definition = targeted.Get(skill.SkillId, registered, out var reason)
                ?? throw new InvalidDataException(reason);
            var action = checked((int)definition.AnimationSelector);
            Require(model.FindAction(action) is not null, "Current harp model lacks the actual healing action.");
            var motion = new ClientMotionCatalog(resources).Get(model.Source.Prefix.ModelKey, action).Definition
                ?? throw new InvalidDataException("Actual harp healing timeline is unavailable.");
            Require(motion.DeclaredKeyCount == motion.Keys.Count && motion.Keys.All(k => float.IsFinite(k.TimeSeconds) && k.TimeSeconds >= 0),
                "Healing observation requires every current finite timeline key, not a partial sample.");
            var ends = motion.Keys.Where(k => k.Name == "end").ToArray();
            var hits = motion.Keys.Where(k => k.Name.Contains("hit", StringComparison.Ordinal)).OrderBy(k => k.TimeSeconds).ToArray();
            if (definition.IsSelfEffectCast && definition.Damage.Attribute == 7 && hits.Length == 0 && ends.Length == 1) hits = ends;
            Require(ends.Length == 1 && ends[0].TimeSeconds is > 0 and <= 600 && hits.Length > 0
                && hits.All(k => k.TimeSeconds <= ends[0].TimeSeconds), "Healing needs a complete current hit/end schedule.");
            Require(CandidatePlayerSkillHitExpansion.TryCreate(definition, hits, out var keys, out reason) && keys.Count > 0,
                reason ?? "Actual healing hit expansion is unavailable.");
            Require(new ClientPlayerSkillTimingCatalog(resources).TryCreatePreparation(appearance, skill, out var preparation, out reason),
                reason ?? "Actual healing preparation is unavailable.");
            Require(ClientPlayerSkillTimingCatalog.TryReadCastGateTenths(definition, out var gate, out reason),
                reason ?? "Actual healing cast gate is unavailable.");
            var preparationMs = checked(preparation!.Tenths * 100);
            var hitMs = Math.Max(checked(keys.Max(k => k.Tenths) * 100), checked((int)Math.Ceiling(keys.Max(k => k.Source.TimeSeconds) * 1000d)));
            var endMs = checked((int)Math.Ceiling(ends[0].TimeSeconds * 1000d));
            var gateMs = checked(gate * 100);
            var observeMs = checked(preparationMs + Math.Max(hitMs, Math.Max(endMs, gateMs)) + 1500);
            Require(observeMs is > 0 and <= 30000, "Complete healing timing exceeds this bounded probe; no shortened/fallback wait is substituted.");
            return new(observeMs, preparationMs, hitMs, endMs, gateMs, model.Source.Prefix.ModelKey, action, registered,
                motion.SourceSha256, model.Source.Sha256,
                "Current actual appearance/model, full preparation and expanded hit/end schedule plus independent cast gate.1500ms is a conservative local dispatch/publication margin, not official timing or acceptance proof. A single unknown outcome aborts; at most8 later natural-CD casts follow only already-observed completed positive recovery.");
        }
        BossNativeFrame[] InventoryFrames(long since) => wire.Where(f => f.Observer == shield!.Character.Id && f.At >= since
            && f.Opcode is InventoryPackets.SlotUpdateMessage or InventoryPackets.QuantityUpdateMessage or InventoryPackets.RemoveItemMessage).ToArray();
        async Task StockMutation(string label, long since, InventorySnapshot before, InventorySnapshot after)
        {
            var expected = InventoryPackets.Updates(before, after, items.GetItem).Select(Convert.ToHexString).ToArray();
            Require(expected.Length > 0, "A paid inventory step has no actual expected native mutation.");
            await Wait(() => expected.All(hex => InventoryFrames(since).Any(f => f.Hex == hex)), "Actual own inventory publication lacks its exact horn mutations.", 15000);
            stock.Add(new(label, since, Count(before), Count(after), Horns(before), Horns(after), InventoryFrames(since), expected, true));
        }
        async Task<FormationBuff> CastFormation(PlayerSkillDefinition skill, string label, bool recipient)
        {
            phase = label; await Healthy(); await shield!.WaitNativeProbeCooldown(skill);
            Require(shield.partyLearned.GetValueOrDefault(skill.SkillId) > 0 && expert.GrantedSkills.Contains(skill.SkillId), "Actual positive grant disappeared.");
            Require(InRange() == recipient && roles.All(r => r.BossOwnHp > 0), "Actual same-scene positions/life changed during the native cooldown wait.");
            var oldSelf = LiveFormations(shield); var oldPeer = LiveFormations(harp!);
            var before = ledger; var cost = InventoryConsumptionStore.PlanByTemplate(before.Items, shield.Character.Id, horn, 1, new HashSet<ushort> { 0 })
                .ToDictionary(c => c.Before.InstanceId);
            var after = new InventorySnapshot(before.Containers, before.Items.Where(i => !cost.TryGetValue(i.InstanceId, out var c) || c.Remaining != 0)
                .Select(i => cost.TryGetValue(i.InstanceId, out var c) ? i with { Quantity = c.Remaining } : i).ToArray());
            var receipt = await shield.PartyCast(skill, [checked((uint)shield.Character.Id)], label, 2300,
                allowPrimaryMissRetry: false, preparePositivePosition: false, prepareHealingRoom: false);
            casts.Add(receipt);
            if (receipt.Accepted)
            {
                await StockMutation(label, receipt.RequestSentTimestamp, before, after); ledger = after; paidCasts++;
            }
            RequireCast(receipt);
            var effect = definitions[skill.SkillId].EffectIds.Single();
            var added = OwnBuffs(shield).LastOrDefault(b => b.Frame.At >= receipt.RequestSentTimestamp
                && b.Buff.Opcode == BuffPackets.AddMessage && b.Buff.Effect == effect && b.Buff.SourceKey != 0)
                ?? throw new InvalidDataException("Formation lacks its actual caster-own formal source.");
            Require(Live(shield, added), "New caster formation did not remain live.");
            var peer = OwnBuffs(harp!).LastOrDefault(b => b.Frame.At >= receipt.RequestSentTimestamp && b.Buff.Opcode == BuffPackets.AddMessage
                && b.Buff.Effect == effect && b.Buff.SourceKey == added.Buff.SourceKey);
            Require(recipient ? peer is not null && Live(harp!, added) : peer is null && !Live(harp!, added),
                "New formation's actual beneficiary-own publication disagrees with the actual nativeR10 geometry.");
            foreach (var old in oldSelf.Where(b => b.Buff.Effect != effect))
                Require(Removal(shield, old, receipt.RequestSentTimestamp) is not null && !Live(shield, old), "Old caster formation was not removed by this replacement.");
            foreach (var old in oldPeer.Where(b => b.Buff.Effect != effect))
                Require(Removal(harp!, old, receipt.RequestSentTimestamp) is not null && !Live(harp!, old), "Old beneficiary formation was not removed by this replacement.");
            Require(LiveFormations(shield).All(b => b.Buff.Effect == effect)
                && LiveFormations(harp!).All(b => recipient && b.Buff.Effect == effect), "Multiple same-source formation roots remain live.");
            observations.Add(new { Phase = label, Receipt = receipt, NewSelf = added, NewBeneficiary = peer,
                OldSelf = oldSelf, OldBeneficiary = oldPeer, Shield = shield.CaptureBossHealth(), Harp = harp!.CaptureBossHealth(),
                SameOpaqueSourceKey = peer?.Buff.SourceKey == added.Buff.SourceKey, RecipientExpected = recipient,
                Boundary = "S17501/S28356 use each recipient's own stream and exact effect/sourceKey. Runtime GUID/incarnation is not carried by these packets and is not invented." });
            await Save(); return added;
        }
        static void RequireCast(PartyCastReceipt receipt) => Require(receipt.Accepted && !receipt.Rejected && receipt.Cancellations == 0
            && receipt.Failures == 0 && receipt.Actions > 0, "Actual formation/ordinary/heal input was rejected, cancelled or actionless; retain the original receipt.");
        Task Save() => Task.WhenAll(Write("frames.json", wire.ToArray()), Write("receipts.json", casts),
            Write("observations.json", observations), Write("stock-ledger.json", stock));
        Task Write(string file, object? value) => File.WriteAllTextAsync(Path.Combine(evidence, file), JsonSerializer.Serialize(value,
            new JsonSerializerOptions { WriteIndented = true }));
        async Task CaptureMapLog()
        {
            using var input = new FileStream(mapLogPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            Require(input.Length >= mapLogStart && input.Length - mapLogStart <= 8 * 1024 * 1024, "Map log rotated or exceeded the bounded capture; no substitute is accepted.");
            input.Position = mapLogStart; var bytes = new byte[checked((int)(input.Length - mapLogStart))]; input.ReadExactly(bytes);
            await File.WriteAllBytesAsync(Path.Combine(evidence, "map-observed.log"), bytes);
            await Write("map-capture.json", new { mapLogPath, Start = mapLogStart, Length = bytes.Length, SHA256 = Convert.ToHexString(SHA256.HashData(bytes)),
                ClockAt = clockAt, ClockUtc = clockUtc, EndUtc = DateTimeOffset.UtcNow,
                Boundary = "Original append segment, including refusals and known ambient diagnostics. No queued log is treated as committed gameplay." });
        }
        static async Task Healthy()
        {
            using var response = await http.GetAsync("/health");
            using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            Require(response.IsSuccessStatusCode && body.RootElement.GetProperty("status").GetString() == "ready",
                "Shared fleet is not Ready; retain evidence and stop dependent live work.");
        }
        static async Task Wait(Func<bool> ready, string message, int milliseconds)
        { var start = Stopwatch.GetTimestamp(); while (!ready()) { if (Stopwatch.GetElapsedTime(start).TotalMilliseconds >= milliseconds) throw new TimeoutException(message); await Task.Delay(25); } }
    }
}
