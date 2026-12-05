using System.Buffers.Binary;
using System.Diagnostics;
using System.Globalization;
using System.Net.Http.Json;
using System.Text.Json;
using Impact.Server.Domain;
using Impact.Server.Persistence;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Protocol;

internal static partial class FiveServiceLiveProtocolTests
{
    private sealed partial class PairedUtilityRun
    {
        private async Task StatsCase()
        {
            var skill = Skill(caster.Character.Id == 2964 ? (ushort)51608 : (ushort)52608);
            var selection = EffectiveRoots(caster, skill);
            var definition = selection.Effective;
            Require(definition.TargetMode == 3 && definition.AreaShapeExtent > 8 && definition.EffectIds.Count > 0
                && definition.EffectIds.All(id => effects.Programs.Get(id).Program is { Gaps.Count: 0 }),
                "The complete current centered party-stat graph differs.");
            var roots = definition.EffectIds.ToHashSet();
            Require(!caster.CaptureCasterNative().Buffs.Concat(peer.CaptureCasterNative().Buffs).Any(b => roots.Contains(b.Effect) && !b.AdvertisedExpired),
                "A prior same root is still live; it is not removed to prepare a baseline.");
            var before = Stats(peer).LastOrDefault() ?? throw new InvalidDataException("No original peer-own56-byte S8825 baseline.");
            var sent = await Cast(caster, skill, [checked((uint)caster.Character.Id)], "party-stat/one-real-input");
            var own = wire.Where(f => f.Observer == caster.Character.Id && f.At >= sent.RequestSentTimestamp
                && f.Opcode == BuffPackets.AddMessage).Select(ReadBossEidolonBuff)
                .Where(b => b.Target == caster.Character.Id && roots.Contains(b.Effect) && b.SourceKey != 0)
                .DistinctBy(b => (b.Effect, b.SourceKey)).ToArray();
            Require(own.Length > 0, "The actual stat cast produced no current exact caster root.");
            await Wait(() => own.All(source => Buffs(peer, source.Effect).Any(b => !b.Removal && b.At >= sent.RequestSentTimestamp
                    && b.SourceKey == source.SourceKey)) && Stats(peer, sent.RequestSentTimestamp).Length > 0,
                "No exact same-source peer root and peer-own stat publication.", 15000);
            var peerSources = own.Select(source => Buffs(peer, source.Effect).Last(b => !b.Removal && b.At >= sent.RequestSentTimestamp
                && b.SourceKey == source.SourceKey)).ToArray();
            var after = Stats(peer, sent.RequestSentTimestamp).Last();
            var criticalChanged = after.Critical > before.Critical;
            var criticalDamageChanged = after.CriticalDamage > before.CriticalDamage;
            observations.Add(new { Phase = "party-stat/actual-peer-delta", Receipt = sent, Definition = definition, RootSelection = selection.Evidence,
                Programs = roots.Select(id => effects.Programs.Get(id).Program!.Definition), CasterSources = own, PeerSources = peerSources,
                Before = before, After = after, CriticalIncreased = criticalChanged, CriticalDamageIncreased = criticalDamageChanged,
                Boundary = "Actual own-stream peer attributes plus exact root. Aggregate increase is measured; no isolated official formula is claimed." });
            Require(criticalChanged || criticalDamageChanged, "Accurate party roots are present but no peer Critical/CriticalDamage increase was observed.");
            Require(peerSources.All(b => Live(peer, b, 15000)), "The actual source has insufficient remaining life for an early source-retirement gate.");
            phase = "paired/party-stat/source-normal-close"; var exitAt = Stopwatch.GetTimestamp();
            await caster.Close(); await WaitReleased(roster.Target, caster.Character); closed.Add(caster.Character.Id);
            await Wait(() => peerSources.All(b => Removed(peer, b, exitAt) is not null && !Live(peer, b))
                && Stats(peer, exitAt).Any(s => s.Critical == before.Critical && Math.Abs(s.CriticalDamage - before.CriticalDamage) < 0.0001f),
                "The exact peer source/removal and stat return were not published after normal caster Confirmed.", 15000);
            cases.Add(new { Skill = skill.SkillId, Passed = true, Kind = "real-peer-stat-and-source-retirement", Before = before, After = after,
                ExitAt = exitAt, Removed = peerSources.Select(b => Removed(peer, b, exitAt)).ToArray(), Returned = Stats(peer, exitAt),
                Boundary = "Normal source retirement, not1800-second natural expiry. No random damage ratio or full profession acceptance." });
        }

        private async Task Birth()
        {
            Check(); Require(boss == 0, "Only one actual61103 birth is permitted in this mode.");
            var biology = scenes.GetBiologyDefinition(61103);
            var monster = new ClientMonsterSkillCatalog(resources).Get(biology) ?? throw new InvalidDataException("Canonical61103 combat absent.");
            Require(monster.Gaps.Count == 0 && monster.Actions.Values.All(a => a.EffectGaps.Count == 0), "The current Boss graph has a gap.");
            phase = "paired/one-canonical-boss-birth"; StartBudget();
            // The receiver births at the qualified assembly. It is a natural
            // current template, without HP/AI/level/probability overrides.
            boss = await peer.SpawnNaturalBoss(61103);
            await Wait(() => roles.All(r => r.bossNativeActors.ContainsKey(boss) && r.PartyTargetAlive(boss)),
                "Both actual owner streams lack this one fresh61103 birth.", 20000);
            var earliest = wire.Where(f => f.Opcode == SceneEntityPackets.SpawnMessage && Convert.FromHexString(f.Hex) is { Length: >= 8 } p
                && BinaryPrimitives.ReadUInt32LittleEndian(p.AsSpan(2)) == boss).MinBy(f => f.At)!;
            var birth = ReadReflectionBirth(earliest);
            Require(birth.Template == 61103 && birth.Maximum == biology.TemplateMaxHp, "Original native birth maximum/template differ.");
            bossActive = true; Check();
            observations.Add(new { Phase = phase, Boss = boss, Birth = birth, Biology = biology, CandidateBirthEffects = monster.CandidateBirthEffects,
                Boundary = "One retained natural Boss only; no kill/victory or official AI formula acceptance." });
            var origin = peer.BossCurrentTargetPosition(boss);
            await Move(peer, new(origin.X + 2, origin.Y), "near-current-boss-peer");
            await Move(caster, new(origin.X + (mode == "book" ? 20 : 3), origin.Y), "near-current-boss-source");
        }

        private async Task OnePull(Role owner)
        {
            for (var attempt = 1; attempt <= 3; attempt++)
            {
                phase = "paired/one-natural-pull-" + attempt;
                await WaitBossOrdinaryReady(owner, wire, boss, budgetAt, 300, phase); Check();
                var sent = Stopwatch.GetTimestamp();
                await owner.PartyWire.Send(new PacketWriter(CombatRequests.OrdinaryAttackMessage).U32(boss).Byte(0).Build());
                try { await WaitBossOrdinaryFirstOutcome(owner, wire, boss, sent, 20000, () => Remaining() > 0); }
                finally { await owner.PartyWire.Send(new PacketWriter(CombatRequests.OrdinaryAttackMessage).U32(0).Byte(2).Build()); }
                var actual = wire.Where(f => f.Observer == owner.Character.Id && f.At >= sent && f.Opcode == OrdinaryMeleePackets.Message)
                    .Select(ReadBossOrdinary).Where(c => c.Source == owner.Character.Id && c.Target == boss).ToArray();
                var positive = actual.Any(c => c.Amount > 0 && c.Animation == ushort.MaxValue && (c.Flags & (8 | HealingPackets.RecoveryFlag)) == 0);
                observations.Add(new { Phase = phase, owner.Character.Id, SentAt = sent, Actual = actual, Positive = positive,
                    Boundary = "At most3 actual completed natural Miss retries, each with the real ordinary clock. No rejection/unknown input is retried." });
                if (positive) return;
                Require(actual.Any(c => c.Animation == ushort.MaxValue && (c.Flags & 8) != 0), "An ordinary outcome is neither positive nor a genuine Miss.");
            }
            throw new PairedUtilityIncomplete("All bounded natural pull cuts missed; no successful threat contribution was fabricated.");
        }

        private async Task HealBetweenInputs()
        {
            Check();
            if (roles.All(r => r.BossOwnHp * 4 >= r.CaptureBossHealth().Maximum * 3)) return;
            var priorFailures = healingFailures.Count;
            // The Book's previous temporary queue skill is intentionally not
            // an ordinary learned registration. Keep that completed owner out
            // of the healer candidate/gate scan and preserve its selection;
            // only the genuinely registered Harp may send this recovery.
            await HealDuringBossPause(roles, skills, variables, sharedBossPauseRecoveryGraphs.Value,
                wire, healingCasts, healing, healingFailures, "paired/between-complete-book-inputs", 4500,
                Math.Min(Remaining(), 30000), new HashSet<long> { caster.Character.Id });
            Check();
            if (healingFailures.Count > priorFailures) throw new PairedUtilityIncomplete("A real friendly recovery input/gate remains incomplete; no later input cancels or replaces it.");
        }

        private async Task BookCase()
        {
            var family = variables.BookVoid.Definition.GenerationFamilies.Single(f => f.SkillGroup == 52018);
            Require(family.CanonicalSkill == 52018 && family.Aliases.Contains((ushort)52020), "Current canonical domain aliases differ.");
            var limit = int.TryParse(Environment.GetEnvironmentVariable("HXSY_PAIRED_UTILITIES_BOOK_DRAWS"), out var requested) ? requested : 24;
            Require(limit is >= 1 and <= 36, "Book natural draw budget must be1..36.");
            await Birth(); await OnePull(peer);
            var generated = 0; var requests = 0; var releases = 0; PartyCastReceipt? domain = null;
            PairedUtilityRootSelection? domainSelection = null;
            while (generated < limit && domain is null)
            {
                await HealBetweenInputs();
                var tail = caster.CurrentBookTail(skills, variables, out _);
                if (tail is null)
                {
                    var before = caster.CurrentBookNative;
                    var generator = Skill(requests++ % 2 == 0 ? (ushort)52001 : (ushort)52002);
                    await Cast(caster, generator, [boss], "book/natural-generator-" + requests);
                    var after = caster.CurrentBookNative;
                    Require(after is not null && (before is null || after.Sequence > before.Sequence), "No fresh exact S37227 after the admitted generator.");
                    var created = Math.Max(0, after!.Queue.Count - (before?.Queue.Count ?? 0)); generated += created;
                    observations.Add(new { Phase = "book/natural-generation", Request = requests, Generated = generated, Budget = limit, Before = before, After = after });
                    Require(requests <= limit * 4, "Natural generation requests exhausted the explicit4-per-draw observation ceiling.");
                    tail = caster.CurrentBookTail(skills, variables, out _);
                    if (tail is null) continue;
                }
                if (tail.SkillId == family.CanonicalSkill)
                {
                    domainSelection = EffectiveRoots(caster, tail);
                    var parentPrograms = domainSelection.Effective.EffectIds.Select(id => effects.Programs.Get(id).Program!).ToArray();
                    var peerChildren = parentPrograms.SelectMany(program => program.PeriodicCommands.OfType<CandidateEffectTargetChildCommand>())
                        .Where(command => command.Friendship == 1 && command.Radius == 20 && command.DurationTenths == 2).ToArray();
                    Require(peerChildren.Length == 1 && peerChildren[0].ChildId == 52020
                        && effects.Programs.Get(peerChildren[0].ChildId).Program is { Gaps.Count: 0 },
                        "Effective domain graph is not the complete current20m friendly2t child capability.");
                    // Establish the outside baseline before spending this one
                    // real tail. No extra draw occurs while the domain lives.
                    var center = caster.CaptureBossHealth().Position;
                    await Move(peer, new(center.X - 23, center.Y), "book/domain-outside-before-release");
                    await HealBetweenInputs();
                }
                var beforeTail = caster.CurrentBookNative ?? throw new InvalidDataException("Actual book queue disappeared.");
                var expected = tail.SkillId; var captureBefore = caster.CaptureCasterNative();
                var recovery = tail.Source!.RawFields[54] == "7" && tail.Targeting!.TargetMode is 3 or 4;
                var receipt = await Cast(caster, tail, recovery ? [checked((uint)caster.Character.Id)] : [boss], "book/actual-tail-" + (++releases), beforeSend: () =>
                {
                    var current = caster.CurrentBookNative;
                    Require(current is not null && current.Sequence == beforeTail.Sequence && current.Queue.SequenceEqual(beforeTail.Queue)
                        && current.Queue[^1] == expected, "The real current tail changed before this input; stale hidden input is not sent.");
                    return null!;
                }, learned: false);
                var afterTail = caster.CurrentBookNative;
                var consumed = afterTail is not null && afterTail.Sequence > beforeTail.Sequence
                    && afterTail.Queue.SequenceEqual(beforeTail.Queue.Take(beforeTail.Queue.Count - 1));
                observations.Add(new { Phase = "book/accurate-tail-consumption", Receipt = receipt, Before = beforeTail, After = afterTail,
                    ExactTailConsumed = consumed, ResourceBefore = captureBefore, ResourceAfter = caster.CaptureCasterNative() });
                Require(consumed, "The exact queue tail was not consumed; no hidden grant or second request is substituted.");
                if (expected == family.CanonicalSkill) domain = receipt;
            }
            if (domain is null)
            {
                cases.Add(new { Kind = "book-domain", Passed = false, Status = "natural-draw-budget-exhausted", Generated = generated,
                    GeneratorRequests = requests, Releases = releases, Budget = limit, Queue = caster.CurrentBookNative });
                throw new PairedUtilityIncomplete("The domain was not naturally drawn within this explicit budget.");
            }
            Require(domainSelection is not null, "No current canonical effective domain root selection was retained.");
            var domainRoots = domainSelection!.Effective.EffectIds;
            Require(domainRoots.Count == 1, "The current domain probe requires one qualified finite parent root.");
            var source = Buffs(caster, domainRoots[0]).LastOrDefault(b => !b.Removal && b.At >= domain.RequestSentTimestamp && b.SourceKey != 0)
                ?? throw new PairedUtilityIncomplete("Exact52018 parent was not published after real tail consumption.");
            Require(!Buffs(peer, 52020).Any(b => !b.Removal && b.At >= domain.RequestSentTimestamp), "The outside23m beneficiary already received52020.");
            var centerPoint = caster.CaptureBossHealth().Position;
            await Move(peer, new(centerPoint.X - 18, centerPoint.Y), "book/domain-join18m");
            var joinAt = Stopwatch.GetTimestamp();
            await Wait(() => Buffs(peer, 52020).Any(b => !b.Removal && b.At >= domain.RequestSentTimestamp), "No peer-own52020 after actual18m join.", 3000);
            var joined = Buffs(peer, 52020).Last(b => !b.Removal && b.At >= domain.RequestSentTimestamp);
            Require(Live(caster, source, 3000), "Domain parent lacks time for an isolated outside-removal gate.");
            var exitAt = Stopwatch.GetTimestamp(); await Move(peer, new(centerPoint.X - 23, centerPoint.Y), "book/domain-leave23m");
            await Wait(() => Removed(peer, joined, exitAt) is not null && !Live(peer, joined), "Exact52020 child has not naturally removed outside23m.", 3000);
            Require(Live(caster, source, 1500) && Removed(caster, source) is null, "Parent expiry cannot count as range-exit removal.");
            var rejoinAt = Stopwatch.GetTimestamp(); await Move(peer, new(centerPoint.X - 18, centerPoint.Y), "book/domain-rejoin18m");
            await Wait(() => Buffs(peer, 52020).Any(b => !b.Removal && b.At >= rejoinAt), "No fresh52020 after same-parent rejoin.", 3000);
            var rejoined = Buffs(peer, 52020).Last(b => !b.Removal && b.At >= rejoinAt);
            Require(Live(caster, source), "The parent was not live when the rejoined child was observed.");
            cases.Add(new { Kind = "book-domain-real-peer-join-leave", Passed = true, Receipt = domain, Parent = source, RootSelection = domainSelection.Evidence,
                Joined = joined, JoinedAt = joinAt, ExitAt = exitAt, ChildRemoved = Removed(peer, joined, exitAt), Rejoined = rejoined,
                Generated = generated, GeneratorRequests = requests, Releases = releases, Budget = limit,
                Boundary = "Own receiver stream and exact child source.18m/23m are actual Move/ACK endpoints; child expiry outside is separate from the still-live parent. No isolated attribute multiplier, official RNG or full LIFO proof." });
        }

        private async Task HarpCase()
        {
            var rock = Skill(51711); var variable = variables.GetByClientId(rock.SkillId) ?? throw new InvalidDataException("Current51711 variables absent.");
            Require(variable.DefinitionSelectorRaw == 6 && variable.First(0) == 51226 && variable.First(2) == 51225,
                "Current51711 selector/gain/opposite differs.");
            await caster.WaitNativeProbeCooldown(rock);
            var redProducer = skills.Definitions.Where(s => caster.partyLearned.GetValueOrDefault(s.SkillId) > 0
                    && s.ClassMask == caster.Character.ClassId && s.Targeting?.TargetMode is 3 or 4)
                .Where(s => variables.GetByClientId(s.SkillId) is { DefinitionSelectorRaw: 6 } v && v.First(0) == 51225)
                .OrderBy(s => s.SkillId == 51703 ? 0 : 1).ThenBy(s => s.SkillId).FirstOrDefault()
                ?? throw new InvalidDataException("No actual registered current selector6 red producer is available.");
            await Cast(caster, redProducer, [checked((uint)peer.Character.Id)], "harp/real-red-producer-before-birth");
            Require(caster.CaptureCasterNative().Buffs.Any(b => b.Effect == 51225 && !b.AdvertisedExpired && b.Stacks > 0), "No real live red note after its producer.");
            await Birth();
            CasterNativeState? before = null;
            var receipt = await Cast(caster, rock, [boss], "harp/one51711-with-opposite-red", beforeSend: () =>
            {
                before = caster.CaptureCasterNative();
                Require(before.Buffs.Any(b => b.Effect == 51225 && !b.AdvertisedExpired && b.Stacks > 0
                    && b.ExpiresUtcMs - before.CapturedUtcMs > 2000), "Red expired before the exact51711 input; no consume PASS."); return null!;
            });
            var firstHit = wire.Where(f => f.Observer == caster.Character.Id && f.At >= receipt.RequestSentTimestamp && f.Opcode == SkillResultPackets.Message)
                .Where(f => WhipReadDamage(Convert.FromHexString(f.Hex)) is { } d && d.Source == caster.Character.Id && d.Target == boss
                    && d.Skill is 51711 or 51712 && d.Value > 0 && (d.Flags & (SkillResultPackets.MissPresentation | SkillResultPackets.HealingPresentation)) == 0)
                .MinBy(f => f.At) ?? throw new PairedUtilityIncomplete("No positive real51711/51712 hit establishes the selector/event fence.");
            var red = before!.Buffs.Where(b => b.Effect == 51225 && !b.AdvertisedExpired).ToArray();
            Require(red.Length == 1, "Multiple live red sources make this one-consume comparison ambiguous.");
            var preHit = wire.Where(f => f.Observer == caster.Character.Id && f.At >= receipt.RequestSentTimestamp && f.At < firstHit.At
                && f.Opcode is BuffPackets.AddMessage or BuffPackets.RemoveMessage).Select(ReadBossEidolonBuff).Where(b => b.Target == caster.Character.Id).ToArray();
            var remaining = Math.Max(0, red[0].Stacks - 1);
            var redConsumed = preHit.Any(b => b.Effect == 51225 && b.SourceKey == red[0].Source && (remaining == 0 ? b.Removal : !b.Removal && b.Stacks == remaining));
            var priorGreen = before.Buffs.Where(b => b.Effect == 51226 && !b.AdvertisedExpired).Sum(b => b.Stacks);
            var greenCap = effects.Programs.GetDefinition(51226).Definition?.MaximumStack
                ?? throw new InvalidDataException("Current green note stack cap absent.");
            Require(priorGreen < greenCap, "Green is already capped; this input cannot prove an actual green increase.");
            var green = preHit.Where(b => b.Effect == 51226 && !b.Removal && b.SourceKey != 0 && b.Stacks == Math.Min(greenCap, priorGreen + 1)).ToArray();
            observations.Add(new { Phase = "harp/immediate-opposite-selector-before-first-hit", Receipt = receipt, Before = before,
                FirstRealHit = firstHit, PreHitBuffs = preHit, RedConsumed = redConsumed, GreenGain = green, After = caster.CaptureCasterNative(),
                LaterNoteFrames = Buffs(caster, 51225).Where(b => b.At >= firstHit.At).ToArray() });
            Require(redConsumed && green.Length > 0, "No exact red diminution and green gain before the first real hit; later50851 gains are not substituted.");
            cases.Add(new { Kind = "harp51711-opposite-note-immediate-consume", Passed = true, Receipt = receipt, FirstRealHit = firstHit,
                Before = before, PreHitBuffs = preHit, Boundary = "Cast-time source/stack changes isolated from later attack events; no exact note damage/healing coefficient or GUI acceptance." });

            // Keep the original combined right-profile probe reproducible.
            // Its absent left-only grant still fails before a shield input;
            // the dedicated mode selects the real left profile first.
            await HarpShieldCase();
        }

        private async Task HarpShieldCase(bool spawnBoss = false)
        {
            var shield = Skill(51709); var shieldSelection = EffectiveRoots(caster, shield); var shieldDefinition = shieldSelection.Effective;
            if (mode == "harp-shield")
            {
                var selected = selectedProfiles[caster.Character.Id];
                Require(selected.WeaponExpert.SelectedBranch == 0, "The shield-only input requires its actual selected left profile.");
                var expert = new ClientWeaponExpertEffectCatalog(resources).Project(selected,
                    new PlayerAttributeFactory(checked((uint)caster.Character.Id), PlayerAttributeMacroFactory.QualifiedDefinitions));
                Require(expert.GrantedSkills.Contains(shield.SkillId) && caster.partyLearned.GetValueOrDefault(shield.SkillId) > 0,
                    "The complete current selected Expert projection and positive native grant must both qualify this shield input.");
                var grantSources = expert.Sources.Where(source => source.Contributions.Any(row => row.MacroKind is 2301 or 2304)).ToArray();
                Require(grantSources.Length > 0, "No complete canonical ordinary grant source was retained.");
                observations.Add(new { Phase = "harp-shield/complete-current-grant-source", Requested = shield.SkillId,
                    SelectedBranch = selected.WeaponExpert.SelectedBranch, expert.GrantedSkills, expert.SwappedSkills,
                    GrantSources = grantSources,
                    CanonicalGrantDefinitions = grantSources.SelectMany(source => source.Contributions)
                        .Where(row => row.MacroKind is 2301 or 2304).Select(row => row.EffectId).Distinct()
                        .Select(id => effects.Programs.GetDefinition(id).Definition).ToArray(),
                    ActualNativeValue = caster.partyLearned[shield.SkillId],
                    NativeRegistrationFrames = wire.Where(frame => frame.Observer == caster.Character.Id
                        && frame.Opcode is InventoryPackets.EquipmentStateMessage or PlayerSkillRegistrationPackets.Message
                            or PlayerSkillRegistrationPackets.ReplacementMessage or PlayerSkillRegistrationPackets.ValuesMessage
                            or PlayerSkillRegistrationPackets.LearnedSetMessage).ToArray(),
                    Boundary = "Full selected canonical Expert2301/2304 source projection plus original positive native registration. Kind18 alone grants no permission; no synthetic learned value, direct grant or derived-skill fallback." });
            }
            Require(shieldDefinition.TargetMode == 3 && shieldDefinition.AreaShapeExtent >= 15 && shieldDefinition.EffectIds.Count == 1
                && shieldDefinition.EffectIds.All(id => effects.Programs.Get(id).Program is { Gaps.Count: 0, Shields.Count: > 0 }),
                "Current complete effective51709 times-shield graph differs.");
            if (spawnBoss)
            {
                await Birth();
                // This mode has no prior damaging note input. Establish one
                // real ordinary contribution before observing hostile cuts.
                await OnePull(peer);
            }
            var shieldRoot = shieldDefinition.EffectIds[0];
            var shieldCast = await Cast(caster, shield, [checked((uint)caster.Character.Id)], "harp/one51709-real-shield");
            var sources = roles.Select(owner => new { Owner = owner, Source = Buffs(owner, shieldRoot)
                .LastOrDefault(b => !b.Removal && b.At >= shieldCast.RequestSentTimestamp && b.SourceKey != 0) }).ToArray();
            Require(sources.All(p => p.Source is not null && p.Source.RemainingTenths > 0), "An exact participant shield root is absent.");
            PairedUtilityIncoming? withShield = null; BossEidolonBuff? hitSource = null;
            await Wait(() =>
            {
                foreach (var p in sources)
                {
                    var source = p.Source!; var removed = Removed(p.Owner, source);
                    var hit = Incoming(source.At, Stopwatch.GetTimestamp()).FirstOrDefault(h => h.Owner == p.Owner.Character.Id && h.ExactHp
                        && (removed is null || h.Cut.At < removed.At));
                    if (hit is not null) { withShield = hit; hitSource = source; return true; }
                }
                return false;
            }, "No new source-labelled natural ordinary cut and exact own HP while an exact51709 root lived.", 15000);
            foreach (var p in sources)
            {
                var duration = p.Source!.RemainingTenths * 100;
                Require(duration is > 0 and <= 30000, "The actual51709 advertised lifetime exceeds this finite expiry probe.");
                await Wait(() => Removed(p.Owner, p.Source) is not null && !Live(p.Owner, p.Source), "No exact natural51709 removal.", duration + 3000);
                var elapsed = Stopwatch.GetElapsedTime(p.Source.At, Removed(p.Owner, p.Source)!.At).TotalMilliseconds;
                Require(elapsed >= Math.Max(0, duration - 200) && elapsed <= duration + 3000,
                    "The shield removed outside its advertised lifetime margin; premature removal is not natural-expiry acceptance.");
            }
            var hitOwner = roles.Single(r => r.Character.Id == withShield!.Owner);
            var removal = Removed(hitOwner, hitSource!)!;
            await Wait(() => Incoming(removal.At, Stopwatch.GetTimestamp()).Any(h => h.Owner == hitOwner.Character.Id && h.ExactHp),
                "No fresh post-expiry ordinary Started/cut and exact HP for the original shield-hit recipient.", 30000);
            var afterShield = Incoming(removal.At, Stopwatch.GetTimestamp()).First(h => h.Owner == hitOwner.Character.Id && h.ExactHp);
            cases.Add(new { Kind = "harp51709-real-root-received-hit-natural-expiry", Passed = true, Receipt = shieldCast, RootSelection = shieldSelection.Evidence,
                Sources = sources.Select(p => new { p.Owner.Character.Id, p.Source, Removed = Removed(p.Owner, p.Source!) }).ToArray(),
                WithShield = withShield, AfterExpiry = afterShield,
                Boundary = "Exact roots, actual new hostile ordinary damage/own HP and natural removal are observed. Native damage is after resolution; absorption amount, remaining99999 counter, isolated15percent and random before/after ratios are NOT accepted." });
        }

        private uint Material(PlayerSkillDefinition skill)
        {
            var text = skill.Source?.RawFields[35] ?? throw new InvalidDataException("Actual material source absent.");
            return text is "" or "0" ? 0 : uint.Parse(text, NumberStyles.None, CultureInfo.InvariantCulture);
        }
        private int MaterialCount(InventorySnapshot snapshot, uint material) => snapshot.Items.Where(i => i.ContainerId == 0 && i.TemplateId == material).Sum(i => i.Quantity);
        private async Task EnsureMaterial(Role owner, PlayerSkillDefinition skill)
        {
            var material = Material(skill); if (material == 0 || MaterialCount(stock[owner.Character.Id], material) >= 1) return;
            _ = new ClientGmItemGrantCatalog(items, resources).Resolve("C_Item.ini", material.ToString(CultureInfo.InvariantCulture), material);
            var address = new Uri(Environment.GetEnvironmentVariable("HXSY_PAIRED_UTILITIES_GM_URL") ?? "http://127.0.0.1:6580");
            Require(address.IsLoopback && address.Scheme is "http" or "https", "Use the existing local GM endpoint.");
            var request = new GmItemGrantRequest(Guid.NewGuid().ToString("D"), owner.Character.Id, "C_Item.ini", material.ToString(CultureInfo.InvariantCulture),
                material, 1, "Retained paired profession effect validation; exact one-input material shortfall");
            var prefix = "material-grant-" + request.RequestId;
            await Write(prefix + "-request.json", new { Request = request, Before = stock[owner.Character.Id], At = Stopwatch.GetTimestamp() });
            using var gm = new HttpClient(new HttpClientHandler { UseProxy = false }) { BaseAddress = address, Timeout = TimeSpan.FromSeconds(60) };
            using var post = new HttpRequestMessage(HttpMethod.Post, "/api/gm/items/grant") { Content = JsonContent.Create(request) };
            post.Headers.Add("X-Impact-Local-Gm", "1"); var at = Stopwatch.GetTimestamp();
            using var response = await gm.SendAsync(post); var body = await response.Content.ReadAsStringAsync();
            await Write(prefix + "-response.json", new { RequestId = request.RequestId, Status = (int)response.StatusCode, Body = body });
            Require(response.IsSuccessStatusCode, "GM material grant has unknown/failed outcome; do not replay or replace this request.");
            var result = JsonSerializer.Deserialize<GmItemGrantResult>(body, new JsonSerializerOptions(JsonSerializerDefaults.Web))
                ?? throw new InvalidDataException("GM material grant has no typed committed receipt.");
            Require(result.RequestId == request.RequestId && result.CharacterId == owner.Character.Id && result.ItemClientId == material
                && result.Quantity == 1 && !result.Replayed && result.CommittedUtc.Length > 0, "The exact GM material commit differs.");
            var committed = inventory.Get(owner.Character.AccountId, owner.Character.Id);
            Require(MaterialCount(committed, material) == MaterialCount(stock[owner.Character.Id], material) + 1,
                "Strict GM committed inventory lacks the exact material credit.");
            await NativeStock(owner, stock[owner.Character.Id], committed, at, "actual-gm-committed-material-credit");
            stock[owner.Character.Id] = committed; granted[owner.Character.Id][material] = granted[owner.Character.Id].GetValueOrDefault(material) + 1;
        }
        private async Task PayMaterial(Role owner, PlayerSkillDefinition skill, PartyCastReceipt receipt)
        {
            var material = Material(skill); if (material == 0) return;
            var before = stock[owner.Character.Id];
            var costs = InventoryConsumptionStore.PlanByTemplate(before.Items, owner.Character.Id, material, 1, new HashSet<ushort> { 0 }).ToDictionary(c => c.Before.InstanceId);
            var after = new InventorySnapshot(before.Containers, before.Items.Where(i => !costs.TryGetValue(i.InstanceId, out var c) || c.Remaining != 0)
                .Select(i => costs.TryGetValue(i.InstanceId, out var c) ? i with { Quantity = c.Remaining } : i).ToArray());
            await NativeStock(owner, before, after, receipt.RequestSentTimestamp, "actual-accepted-material-debit");
            foreach (var cost in costs.Values.Where(c => c.Remaining == 0))
                consumedInstances[owner.Character.Id].Add(cost.Before.InstanceId);
            stockSteps.Add(new { Kind = "exact-material-instance-consumption-plan", owner.Character.Id, Skill = skill.SkillId,
                receipt.RequestSentTimestamp, Template = material,
                Plan = costs.Values.Select(c => new { Before = c.Before, c.Remaining }).ToArray(),
                FullyConsumedInstanceIds = costs.Values.Where(c => c.Remaining == 0).Select(c => c.Before.InstanceId).ToArray(),
                Boundary = "Exact public PlanByTemplate followed by observed native debit; only these Remaining==0 instances may disappear. Final full inventory is checked after normal Confirmed." });
            stock[owner.Character.Id] = after; paid[owner.Character.Id][material] = paid[owner.Character.Id].GetValueOrDefault(material) + 1;
        }
        private async Task NativeStock(Role owner, InventorySnapshot before, InventorySnapshot after, long since, string kind)
        {
            var expected = InventoryPackets.Updates(before, after, items.GetItem).Select(Convert.ToHexString).ToArray();
            Require(expected.Length > 0, "The material mutation has no expected real native publication.");
            await Wait(() => expected.All(hex => wire.Any(f => f.Observer == owner.Character.Id && f.At >= since && f.Hex == hex)),
                "The exact material inventory publication was not observed.", 15000);
            stockSteps.Add(new { Kind = kind, owner.Character.Id, Since = since, Before = before, After = after, ExpectedNative = expected,
                Observed = wire.Where(f => f.Observer == owner.Character.Id && f.At >= since && expected.Contains(f.Hex)).ToArray(),
                Boundary = "GM credit has an exact committed receipt. Gameplay debit is native-observed and finally checked only after normal Confirmed; no online PG read is treated as ordinary async commit proof." });
        }
    }
}
