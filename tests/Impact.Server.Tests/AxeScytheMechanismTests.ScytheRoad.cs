using Impact.Server.Domain;
using Impact.Server.Hosting;
using Impact.Server.Persistence.ClientData;

internal static partial class AxeScytheMechanismTests
{
    private static void VerifyScytheRoad(ClientResourceCatalog resources)
    {
        VerifyActorHealthCondition(resources);
        VerifyFourProfessionEventSources(resources);
        var items = new ClientItemCatalog(new(resources.DatabasePath, resources.GameSha256, resources.PackageIndexSha256), resources);
        var strengthening = new ClientStrengtheningAttributeCatalog(resources, items.GetItem, new(resources));
        var inventory = new InventorySnapshot([new(0, 30), new(1, 32, InventoryContainerKind.Equipment)],
            [new(1, 1, 1, 5, 15382, 1, 100, Field58: 100)]);
        // An exact integer 30% boundary avoids mistaking a rounded neighbour
        // for equality. All attributes still come from the current level/items.
        var road = new ClientAdventureRoadCatalog(resources, new(resources)).Get(2048);
        var effects = new ClientAdventureRoadEffectCatalog(resources);
        CharacterInitialProfile? baseline = null;
        CharacterInitialProfile? activeCandidate = null;
        IReadOnlyList<uint>? selectedCandidate = null;
        uint liveMaximum = 0;
        // The selected guardian's real birth aura51318 also contributes5% HP.
        // Forecast only the integer boundary to choose a level; the scene below
        // must obtain the aura through the actual pet birth and match this HP.
        var auraDefinitions = new ClientCombatEffectCatalog(resources);
        var auraPrograms = new ClientCombatEffectProgramCatalog(auraDefinitions, new(resources));
        var aura = auraDefinitions.Get(51318).Definition! with { Macros = auraPrograms.Get(51318).Program!.BasicAttributes, EventMacroSlots = [] };
        for (ushort level = 85; level <= 99; level++)
        {
            var candidate = strengthening.Rebuild(strengthening.InitializeAdventureRoad(
                CharacterInitialProfile.Create(2048) with { Level = level,
                    Provenance = PlayerEquipmentAttributeBaseline.LevelGrowthProfileProvenance }), inventory).Profile;
            var path = ScytheRoadPath(candidate, road, effects, 50727);
            var withRoad = strengthening.Rebuild(candidate with { AdventureRoadNodes = path }, inventory).Profile;
            var preview = withRoad.AttributeBuildPlan!.CreateFactory(1);
            var auraSource = new AttributeSource(AttributeSourceKind.Buff, "boundary-forecast/current-pet-birth-aura");
            var auraProjection = PlayerAttributeMacroFactory.Project(aura, auraSource, preview);
            Require(auraProjection.Complete, "Current real pet HP aura could not forecast the exact boundary.");
            preview.ApplyBatch([new(auraSource, auraProjection.Contributions)]);
            var maximum = preview.ReadSnapshot(DateTimeOffset.MinValue).Core!.MaxHp;
            if (maximum % 10 == 0)
            { baseline = candidate; activeCandidate = withRoad; selectedCandidate = path; liveMaximum = maximum; break; }
        }
        Require(baseline is not null, "Scythe Road fixture has no current high-level exact 30% HP boundary.");
        var selected = selectedCandidate!;
        var active = activeCandidate!;
        var projection = effects.Project(active, new(1, PlayerAttributeMacroFactory.QualifiedDefinitions));
        Require(projection.GrantedSkills.Contains((ushort)52512) && projection.SwappedSkills.GetValueOrDefault((ushort)52503) == 52512,
            "Road50727 did not project its real2304 replacement52503->52512.");
        var skills = new ClientSkillCatalog(resources);
        var baseRegistered = skills.GetLevelAbilities(baseline!).Where(ability => ability.RawValue != 0)
            .ToDictionary(ability => ability.SkillId, ability => checked((ushort)ability.RawValue));
        var admitted = GameWeaponExpertBusiness.PrepareSkills(skills, new(resources), baseline!, active, baseRegistered);
        var withdrawn = GameWeaponExpertBusiness.PrepareSkills(skills, new(resources), active, baseline!, admitted.Skills);
        Require(admitted.Skills.GetValueOrDefault((ushort)52512) != 0 && !admitted.Skills.ContainsKey(52503)
            && withdrawn.Skills.GetValueOrDefault((ushort)52503) != 0 && !withdrawn.Skills.ContainsKey(52512)
            && baseRegistered.ContainsKey(52503) && !baseRegistered.ContainsKey(52512),
            "Road2304 did not replace the actual registered skill vector or failed to restore its baseline.");
        Require(active.AttributeBuildPlan!.EquipmentEvents.Count(item => item.SourceEffectId == 50727 || item.EffectId == 50727) == 1,
            "Road50727 did not install exactly one real event source beside its skill replacement.");
        VerifyEventSourceWire(resources, active, inventory, "road50727");
        Console.WriteLine($"SCYTHE ROAD path={string.Join(',', selected)} level={active.Level} maxHp={active.MaxHp} livePetAuraMaxHp={liveMaximum} grants=52512 swap=52503->52512");

        VerifyBoundary(liveMaximum * 3 / 10 + 1, triggers: false, withdraw: false);
        VerifyBoundary(liveMaximum * 3 / 10, triggers: false, withdraw: false);
        VerifyBoundary(liveMaximum * 3 / 10 - 1, triggers: true, withdraw: false);
        VerifyBoundary(liveMaximum * 3 / 10 - 1, triggers: true, withdraw: false, fullPets: false);
        VerifyBoundary(liveMaximum * 3 / 10 - 1, triggers: true, withdraw: false, reverse: true);
        VerifyBoundary(liveMaximum * 3 / 10 - 1, triggers: true, withdraw: false, fullPets: false, reverse: true);
        VerifyBoundary(1, triggers: false, withdraw: true);
        VerifyPaymentProposal();

        void VerifyBoundary(uint hpAfter, bool triggers, bool withdraw, bool fullPets = true, bool reverse = false)
        {
            var f = new SceneFixture(resources, ai: true, profession: 2048, initialProfile: active, weaponItem: 15382, registerPeerFirst: reverse);
            var monsters = new ClientMonsterSkillCatalog(resources);
            _ = new ZoneSceneDefinition(f.World, new(), new Dictionary<uint, ZoneScenePresentation>(), 0, 0, [], monsters.GetSceneProfile);
            var peer = f.EarlierPeer ?? f.Register(2, new(40, 40));
            var peerOwner = new CombatEffectEntity(peer.ActorId, peer.Token);
            Require(f.World.TryPrepareSpellParticipants(peerOwner, f.Runtime, out _)
                && f.World.RegisterPlayerProfession(peer, f.Runtime, 2048)
                && f.World.RegisterPlayerEquipmentEffects(peer, f.Runtime), "Road peer exact owner was not registered.");
            var family = new ClientSummonSelectionCatalog(resources).Family(2048)!;
            var owners = reverse ? new[] { peerOwner, f.Owner } : new[] { f.Owner, peerOwner };
            foreach (var owner in owners)
            foreach (var choice in family.Effects.Take(3))
                Require(f.World.TryCommitCombatEffectState(f.Runtime.PrepareSummonSelection(owner, family, choice, 0, f.At)),
                    "Road actual three-pet selection failed.");
            foreach (var owner in owners)
            {
                var summon = f.Runtime.PrepareBatch([new(52512, owner, owner, 1, 1, 1000)], f.At);
                Require(summon.Result.Accepted && f.World.TryCommitCombatEffectState(summon),
                    "Road granted52512 actual summon failed: " + summon.Result.Reason);
            }
            // Materialize pet birth and owner aura children, then let the same
            // immutable owner attributes reach each pet before measuring cost.
            for (var tick = 0; tick < 6; tick++) f.Step(TimeSpan.FromMilliseconds(100));
            var ownPets = Pets(f.Player); var otherPets = Pets(peer);
            Require(ownPets.Length == 3 && otherPets.Length == 3
                && ownPets.Select(actor => actor.BiologyId).Order().SequenceEqual(new uint[] { 38807, 38808, 38809 }),
                "Road52512 did not materialize its three selected exact source pets.");
            Require(f.Runtime.Snapshot(f.Owner).Any(instance => instance.Definition.EffectId == 52512),
                "Road real summon source was not retained by its owner.");
            if (fullPets)
            {
                // Current45324 is a plain100% max-HP recovery. This fixture
                // preparation uses the same resource/runtime/HP outlet as the
                // later cost; it does not assign pet HP or change its maximum.
                foreach (var pet in ownPets.Concat(otherPets))
                {
                    var entity = f.Runtime.RegisteredOwners.Single(owner => owner.ActorId == pet.ActorId);
                    var recovery = f.Runtime.PrepareBatch([new(45324, entity, entity, 1, 1, 10)], f.At);
                    Require(recovery.Result.Accepted && f.World.TryCommitCombatEffectState(recovery),
                        "Road public pet full-HP recovery failed: " + recovery.Result.Reason);
                }
                for (var tick = 0; tick < 11; tick++) f.Step(TimeSpan.FromMilliseconds(100));
                Require(ownPets.Concat(otherPets).All(pet => f.Actor(pet.ActorId).CurrentHp == f.Actor(pet.ActorId).MaxHp),
                    "Road public recovery did not prepare genuinely full-HP pets.");
            }
            if (withdraw)
            {
                Require(f.World.TryCommitPlayerMemoryEquipment(f.Player, (_, _, scope) =>
                {
                    var proposed = baseline! with { CurrentHp = scope.ProjectCurrentHp(baseline!) };
                    scope.Commit(proposed, () => { });
                    return new ScenePersistedHealth<bool>(true, proposed.CurrentHp, proposed.MaxHp, proposed);
                }, out _), "Road source withdrawal did not commit through the common profile path.");
                f.Step(TimeSpan.FromMilliseconds(100));
                Require(f.World.ReadCombatAttributes(f.Owner)!.Core!.PanelProfile!.AttributeBuildPlan!.EquipmentEvents
                    .All(item => item.SourceEffectId != 50727 && item.EffectId != 50727),
                    "Road source withdrawal left its incoming event installed.");
            }
            var maximum = f.Actor(f.Player.ActorId).MaxHp;
            Require(withdraw || maximum == liveMaximum,
                $"Road profile did not publish its actual pet-aura maximum HP: actual={maximum}, forecast={liveMaximum}.");
            Require(f.World.ObservePlayerMovement(f.Player, new(9, 10))?.Accepted == true,
                "Road incoming attack geometry failed.");
            Require(f.World.TryDamage(f.Player, f.Targets[0].ActorId, 1, 100).Accepted, "Road incoming threat failed.");
            f.Step(TimeSpan.FromMilliseconds(100));
            Require(f.World.TryCommitPlayerHealth(f.Player, actor => new ScenePersistedHealth<bool>(true, hpAfter + 1, actor.MaxHp), out _),
                "Road incoming HP preparation failed.");
            var ownBefore = ownPets.ToDictionary(actor => actor.ActorId, actor => f.Actor(actor.ActorId));
            var peerBefore = otherPets.ToDictionary(actor => actor.ActorId, actor => f.Actor(actor.ActorId).CurrentHp);
            var beforeSequence = f.World.Snapshot().LastPlayerEffectDamageSequence;
            Require(f.World.TryBeginOrdinaryAttack(f.Targets[0].ActorId, f.Player, [TimeSpan.Zero], out var plan) is null && plan is not null,
                "Road real incoming ordinary cut did not reserve.");
            Require(f.World.TryCommitOrdinaryAttackSlice(plan!, 0, 1,
                (_, _, maximum, hp) => new ScenePersistedHealth<bool>(true, hp, maximum), out var cut) is null
                && cut!.Change.ActualDamage == 1, "Road real incoming HP cut failed.");
            // Public range children deliberately commit on later scene passes:
            // incoming event -> each pet cost -> each owner recovery.
            for (var tick = 0; tick < 5; tick++) f.Step(TimeSpan.FromMilliseconds(100));
            var events = (f.World.Snapshot().PlayerEffectDamageEvents ?? []).Where(item => item.Sequence > beforeSequence).ToArray();
            foreach (var pet in ownPets)
            {
                var expected = triggers ? Math.Min(ownBefore[pet.ActorId].CurrentHp,
                    checked((uint)Math.Round(ownBefore[pet.ActorId].MaxHp * .5, MidpointRounding.AwayFromZero))) : 0u;
                Require(ownBefore[pet.ActorId].CurrentHp - f.Actor(pet.ActorId).CurrentHp == expected,
                    $"Road threshold/source failed pet={pet.ActorId}, hp={hpAfter}, expected cost={expected}, actual={ownBefore[pet.ActorId].CurrentHp - f.Actor(pet.ActorId).CurrentHp}; "
                    + $"before={ownBefore[pet.ActorId].CurrentHp}/{ownBefore[pet.ActorId].MaxHp}, after={f.Actor(pet.ActorId).CurrentHp}/{f.Actor(pet.ActorId).MaxHp}; "
                    + "events=" + string.Join(';', events.Select(item => $"{item.Source.ActorId}->{item.TargetActorId}/{item.Presentation.EffectId}:{item.HealthChange.ActualDamage}/{item.HealthChange.ActualHealing}"))
                    + "; faults=" + string.Join(';', f.World.ReadCombatEffectFaults().Select(fault => fault.Reason)));
                var costs = events.Where(item => item.Presentation.EffectId == 50730 && item.Source.ActorId == f.Player.ActorId
                    && item.TargetActorId == pet.ActorId && item.HealthChange.ActualDamage > 0).ToArray();
                var heals = events.Where(item => item.Presentation.EffectId == 50731 && item.Source.ActorId == pet.ActorId
                    && item.TargetActorId == f.Player.ActorId && item.HealthChange.ActualHealing > 0).ToArray();
                Require(triggers ? costs.Length == 1 && costs[0].HealthChange.ActualDamage == expected
                        && heals.Length == 1 && heals[0].Source.Token == costs[0].TargetIncarnation
                        && heals[0].HealthChange.ActualHealing == maximum / 10
                    : costs.Length == 0 && heals.Length == 0,
                    $"Road did not preserve accurate owner->pet cost and per-pet->owner healing, pet={pet.ActorId}.");
            }
            Require(f.Actor(f.Player.ActorId).CurrentHp == hpAfter + (triggers ? 3 * maximum / 10 : 0)
                && otherPets.All(pet => f.Actor(pet.ActorId).CurrentHp == peerBefore[pet.ActorId]),
                "Road healing total/cap was wrong or another owner's pet was charged.");
            Require(f.World.ReadCombatEffectFaults().Count == 0 && f.World.ReadPlayerTargetSkillFaults().Count == 0,
                "Road event graph faulted: " + string.Join(';', f.World.ReadCombatEffectFaults().Select(fault => fault.Reason)));
            var settledSequence = f.World.Snapshot().LastPlayerEffectDamageSequence;
            var settledHp = f.Actor(f.Player.ActorId).CurrentHp;
            for (var tick = 0; tick < 15; tick++) f.Step(TimeSpan.FromMilliseconds(100));
            Require(!(f.World.Snapshot().PlayerEffectDamageEvents ?? []).Any(item => item.Sequence > settledSequence
                    && item.Presentation.EffectId is 50730 or 50731) && f.Actor(f.Player.ActorId).CurrentHp == settledHp,
                "Road payment or recovery fired again from its expiry/dead source.");
            Console.WriteLine($"SCYTHE ROAD hpAfter={hpAfter}/{maximum} trigger={triggers} withdrawn={withdraw} fullPets={fullPets} reverse={reverse}: "
                + $"costs=[{string.Join(',', events.Where(item => item.Presentation.EffectId == 50730).Select(item => item.HealthChange.ActualDamage))}] "
                + $"heals=[{string.Join(',', events.Where(item => item.Presentation.EffectId == 50731).Select(item => item.HealthChange.ActualHealing))}]; exact3pet, peer isolation and no-repeat passed.");

            SharedSceneActor[] Pets(ScenePlayerLease owner) => f.World.Snapshot().Actors
                .Where(actor => actor.OwnerActorId == owner.ActorId && actor.IsAlive).OrderBy(actor => actor.ActorId).ToArray();
        }

        void VerifyPaymentProposal()
        {
            var f = new SceneFixture(resources, profession: 2048, initialProfile: active, weaponItem: 15382);
            var monsters = new ClientMonsterSkillCatalog(resources);
            _ = new ZoneSceneDefinition(f.World, new(), new Dictionary<uint, ZoneScenePresentation>(), 0, 0, [], monsters.GetSceneProfile);
            var family = new ClientSummonSelectionCatalog(resources).Family(2048)!;
            foreach (var choice in family.Effects.Take(3))
                Require(f.World.TryCommitCombatEffectState(f.Runtime.PrepareSummonSelection(f.Owner, family, choice, 0, f.At)), "Payment pet selection failed.");
            Require(f.World.TryCommitCombatEffectState(f.Runtime.PrepareBatch([new(52512, f.Owner, f.Owner, 1, 1, 1000)], f.At)),
                "Payment legal source summon failed.");
            for (var tick = 0; tick < 6; tick++) f.Step(TimeSpan.FromMilliseconds(100));
            var pet = f.World.Snapshot().Actors.First(actor => actor.OwnerActorId == f.Player.ActorId && actor.IsAlive);
            var entity = f.Runtime.RegisteredOwners.Single(owner => owner.ActorId == pet.ActorId);
            Require(f.World.TryCommitPlayerHealth(f.Player, actor => new ScenePersistedHealth<bool>(true, 1, actor.MaxHp), out _),
                "Payment owner public HP preparation failed.");
            var ownerBefore = f.Actor(f.Player.ActorId);
            var petBefore = f.Actor(pet.ActorId);
            var failed = f.Runtime.PrepareBatch([new(50730, f.Owner, entity, 1, 1, 1), new(uint.MaxValue, f.Owner, f.Owner, 1, 1, 1)], f.At);
            Require(!failed.Result.Accepted && f.Actor(pet.ActorId).CurrentHp == petBefore.CurrentHp
                && f.Actor(f.Player.ActorId).CurrentHp == ownerBefore.CurrentHp,
                "A later child definition failure partially committed the payment/recovery prefix.");
            var proposal = f.Runtime.PrepareBatch([new(50730, f.Owner, entity, 1, 1, 1)], f.At);
            var health = proposal.Result.WorldActions.Where(item => item.Command is CandidateEffectPeriodicHealthAction).ToArray();
            Require(proposal.Result.Accepted && health.Length == 2
                && health[0].Caster == f.Owner && health[0].Target == entity && health[0].Command is CandidateEffectPeriodicHealthAction { EffectId: 50730, MinimumRate: -50 }
                && health[1].Caster == entity && health[1].Target == f.Owner && health[1].Command is CandidateEffectPeriodicHealthAction { EffectId: 50731, MinimumRate: 10 }
                && proposal.Result.WorldActions.All(item => item.Command is not CandidateEffectAreaChildCommand)
                && f.Actor(pet.ActorId).CurrentHp == petBefore.CurrentHp && f.Actor(f.Player.ActorId).CurrentHp == 1,
                "Mode7 only installed two independent clocks, or published HP before the single proposal committed.");
            var beforeSequence = f.World.Snapshot().LastPlayerEffectDamageSequence;
            Require(f.World.TryCommitCombatEffectState(proposal), "Exact payment/recovery HP proposal failed.");
            var cuts = (f.World.Snapshot().PlayerEffectDamageEvents ?? []).Where(item => item.Sequence > beforeSequence).ToArray();
            Require(cuts.Length == 2 && cuts[0].Presentation.EffectId == 50730 && cuts[1].Presentation.EffectId == 50731
                && cuts[0].At == cuts[1].At && cuts[0].HealthChange.ActualDamage == petBefore.CurrentHp
                && cuts[1].HealthChange.ActualHealing == ownerBefore.MaxHp / 10
                && f.Actor(pet.ActorId).CurrentHp == 0 && f.Actor(f.Player.ActorId).CurrentHp == 1 + ownerBefore.MaxHp / 10,
                "Lethal payment and accepted owner recovery did not publish in the same exact HP commit.");
            var dead = f.Runtime.PrepareBatch([new(50730, f.Owner, entity, 1, 1, 1)], f.At);
            Require(!dead.Result.Accepted && f.Actor(f.Player.ActorId).CurrentHp == 1 + ownerBefore.MaxHp / 10,
                "A separately prepared dead-pet payload reused the accepted payment permission.");
            Require(f.World.UnregisterPlayer(f.Player), "Payment source did not leave its exact lease.");
            var departed = f.Runtime.PrepareBatch([new(50730, f.Owner, entity, 1, 1, 1)], f.At);
            Require(!departed.Result.Accepted, "A departed owner reused a payment source.");
            Console.WriteLine($"SCYTHE ROAD single HP proposal: actual WorldActions50730 cost ->50731 recovery; beforeCommit unchanged; "
                + $"cost={cuts[0].HealthChange.ActualDamage}, heal={cuts[1].HealthChange.ActualHealing}, sameAt={cuts[0].At}; later failure/dead/departed refused.");
        }
    }

    private static void VerifyActorHealthCondition(ClientResourceCatalog resources)
    {
        var condition = new CandidateEffectActorCondition(1, 0, 0, 0) { HpBelowPercent = 30 };
        Require(!condition.MatchesHealth(0, 100) && !condition.MatchesHealth(30, 100)
            && !condition.MatchesHealth(31, 100) && condition.MatchesHealth(29, 100)
            && !condition.MatchesHealth(uint.MaxValue, uint.MaxValue)
            && condition.MatchesHealth(uint.MaxValue / 10, uint.MaxValue)
            && !condition.MatchesHealth(uint.MaxValue / 2, uint.MaxValue),
            "6024 HP predicate lost strict/alive boundaries or overflowed its percentage products.");
        var definitions = new ClientCombatEffectCatalog(resources);
        var factory = new ClientEffectCommandFactory(definitions, new(resources));
        var source = definitions.Get(50727).Definition!;
        var current = source.EventMacros.Single(macro => macro.Kind == 6024);
        CandidateCombatEffectProgram Compile(params decimal[] values)
        {
            var macro = current with { Command = new(6024, values),
                RawParameters = values.Select(value => value.ToString(System.Globalization.CultureInfo.InvariantCulture)).ToArray() };
            return factory.Compile(source with { Macros = [macro], EventMacroSlots = [], EventKind = 0, EventProbability = 0 });
        }
        Require(Compile(0, 0, 0, 0, 0, 30) is { Gaps.Count: 0, ActorConditions: [{ HpBelowPercent: 30 }] }
            && Compile(0, 0, 0, 0, 6, 30).Gaps.Count != 0
            && Compile(0, 0, 1, 0, 0, 30).Gaps.Count != 0
            && Compile(0, 0, 0, 0, 0, 101).Gaps.Count != 0,
            "6024 unsupported selector/control/percentage became an accepted condition.");
        var f = new SceneFixture(resources, profession: 2048, weaponItem: 15382);
        Require(f.World.TryCommitPlayerHealth(f.Player, actor => new ScenePersistedHealth<bool>(true, 0, actor.MaxHp), out _),
            "6024 dead-owner fixture could not commit through the public HP owner.");
        Require(f.World.EvaluateEffectActorCondition(f.Owner, condition, 1) == false,
            "6024 committed low-HP context revived a dead event owner.");
        Require(f.World.UnregisterPlayer(f.Player)
            && f.World.EvaluateEffectActorCondition(f.Owner, condition, 1) is null,
            "6024 departed owner context was reused by its old incarnation.");
        Console.WriteLine("Current6024 strict30/alive/uint-max arithmetic and unmapped selector/control diagnostics: passed.");
    }

    private static void VerifyFourProfessionEventSources(ClientResourceCatalog resources)
    {
        var definitions = new ClientCombatEffectCatalog(resources);
        var routes = new ClientWeaponExpertCatalog(resources);
        var experts = new ClientWeaponExpertEffectCatalog(resources);
        var items = new ClientItemCatalog(new(resources.DatabasePath, resources.GameSha256, resources.PackageIndexSha256), resources);
        var weapons = new ClientMainWeaponCatalog(resources, new ClientMainWeaponStrengtheningAdapter(resources, items.GetItem));
        var strengthening = new ClientStrengtheningAttributeCatalog(resources, items.GetItem, weapons);
        foreach (var mask in new uint[] { 1, 4, 2048, 131072 })
        {
            var weapon = resources.GetAll("C_Item.ini").Where(row => row.ClientId is > 0 && row.Fields.Length == 69 && row.Fields[9] == "9")
                .Select(row => items.GetItem(row.ClientId!.Value)).Where(item => item is { RequiredLevel: <= 1, EquipmentSlot: 5, EquipmentGroup: 0 }
                    && weapons.GetDefinition(item.Id)?.WeaponClassMask == mask).OrderBy(item => item!.Id).First(item =>
                { try { _ = strengthening.GetDefinition(item!.Id); return true; } catch (InvalidDataException) { return false; } })!;
            var inventory = new InventorySnapshot([new(0, 30), new(1, 32, InventoryContainerKind.Equipment)],
                [new(1, 1, 1, 5, weapon.Id, 1, 100, Field58: 100)]);
            foreach (short branch in new short[] { 0, 1 })
            foreach (ushort level in new ushort[] { 1, 30, 60 })
            {
                var profile = strengthening.InitializeAdventureRoad(CharacterInitialProfile.Create(mask) with { Level = 85,
                    Provenance = PlayerEquipmentAttributeBaseline.LevelGrowthProfileProvenance,
                    WeaponExpert = new(branch, new Dictionary<uint, IReadOnlyList<WeaponExpertBranch>>
                    { [mask] = [WeaponExpertBranch.Initial with { Level = level }, WeaponExpertBranch.Initial with { Level = level }] }, 0) });
                var expected = routes.Route(mask, branch).SelectMany(node => node.EffectsAt(level)).Distinct()
                    .Where(id => definitions.Get(id).Definition!.EventMacroSlots.Count != 0).Order().ToArray();
                var projected = experts.Project(profile, new(1, PlayerAttributeMacroFactory.QualifiedDefinitions));
                var built = strengthening.Rebuild(profile, inventory).Profile;
                Require(projected.Events.Select(item => item.SourceEffectId ?? item.EffectId).Order().SequenceEqual(expected)
                    && expected.All(id => built.AttributeBuildPlan!.EquipmentEvents.Count(item => (item.SourceEffectId ?? item.EffectId) == id) == 1),
                    $"Current expert event sources were not installed once: {mask}/{branch}/{level}.");
                VerifyEventSourceWire(resources, built, inventory, $"expert/{mask}/{branch}/{level}");
                var removed = strengthening.Rebuild(profile with { WeaponExpert = profile.WeaponExpert with { SelectedBranch = -1 } }, inventory).Profile;
                Require(expected.All(id => removed.AttributeBuildPlan!.EquipmentEvents.All(item => (item.SourceEffectId ?? item.EffectId) != id)),
                    $"Current expert withdrawal left its event installed: {mask}/{branch}/{level}.");
                Console.WriteLine($"EVENT PLAN class={mask} branch={branch} level={level} grants={string.Join(',', projected.GrantedSkills.Order())}" +
                    $" events={string.Join(',', expected)}: complete real-source build/revoke passed.");
            }
        }
    }

    private static IReadOnlyList<uint> ScytheRoadPath(CharacterInitialProfile profile, AdventureRoadDefinition road,
        ClientAdventureRoadEffectCatalog effects, uint effectId)
    {
        var targets = road.Nodes.Values.Where(node => node.DefinitionIds.Contains(effectId)).Select(node => node.Position).ToHashSet();
        Require(targets.Count != 0, "Current Road has no node for " + effectId);
        var queue = new Queue<uint[]>(); queue.Enqueue(profile.AdventureRoadNodes.ToArray());
        var visited = profile.AdventureRoadNodes.ToHashSet();
        while (queue.TryDequeue(out var path))
        {
            if (path.Any(targets.Contains)) return road.ValidateSelection(profile.Level, path);
            foreach (var next in road.Nodes.Keys.Where(position => !visited.Contains(position)
                && path.Any(value => Math.Abs((int)(value / 9) - (int)(position / 9))
                    + Math.Abs((int)(value % 9) - (int)(position % 9)) == 1)))
            {
                var proposed = path.Append(next).ToArray();
                try { effects.RequireLearnable(profile with { AdventureRoadNodes = road.ValidateSelection(profile.Level, proposed) }); }
                catch (InvalidDataException) { continue; }
                visited.Add(next); queue.Enqueue(proposed);
            }
        }
        throw new InvalidOperationException("No current fully learnable connected Road path to " + effectId);
    }
}
