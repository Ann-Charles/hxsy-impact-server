using Impact.Server.Domain;
using Impact.Server.Hosting;
using Impact.Server.Persistence.ClientData;

internal static partial class AxeScytheMechanismTests
{
    private static void VerifyAutomaticStormAttackEvents(ClientResourceCatalog resources)
    {
        var initial = CharacterInitialProfile.Create(4) with
        {
            Level = 85, EquipmentAttributeBaseline = null,
            Provenance = PlayerEquipmentAttributeBaseline.LevelGrowthProfileProvenance,
            WeaponExpert = new(1, new Dictionary<uint, IReadOnlyList<WeaponExpertBranch>>
            { [4] = new[] { WeaponExpertBranch.Initial with { Level = 60 }, WeaponExpertBranch.Initial with { Level = 60 } } }, 0)
        };
        SceneFixture Fixture() => new(resources, initialProfile: initial, initializeRoad: true, weaponItem: 10002);
        var f = Fixture();
        f.Step(TimeSpan.FromMilliseconds(100));
        var passiveIds = f.World.ReadCombatAttributes(f.Owner)!.Totals.SelectMany(total => total.Sources)
            .Where(source => source.Source.Kind == AttributeSourceKind.Passive).Select(source => source.EffectId).ToHashSet();
        Require(passiveIds.Contains(50370) && passiveIds.Contains(50778),
            "Actual main-axe road/expert sources did not establish50370+50778: stacks="
                + string.Join(',', f.Runtime.KnownState(f.Owner).Stacks.Keys) + "; roots="
                + string.Join(',', f.Runtime.Snapshot(f.Owner).Select(effect => effect.Definition.EffectId))
                + "; faults=" + string.Join(';', f.World.ReadCombatEffectFaults().Select(fault => fault.Reason)));
        var grants = new ClientWeaponExpertEffectCatalog(resources).Project(f.Profile, new(1, PlayerAttributeMacroFactory.QualifiedDefinitions));
        Require(grants.GrantedSkills.Contains((ushort)51511) && grants.SwappedSkills.GetValueOrDefault((ushort)51506) == 51511,
            "Automatic storm fixture did not receive its actual branch1 level60 replacement.");
        VerifyPassiveGrantProof(f);
        var target = f.Targets[0];
        Apply(f, 35463, target, 1000);
        Require(f.Services.Effects.Programs.Get(35463).Program is { EventProgram.Trigger: 3 }
            && f.Runtime.ShieldSnapshot(target).Count == 0,
            "Current incoming shield must start as a received-hit source, without a speculative active shield.");
        Cast(f, 51511);
        var primarySequences = new HashSet<long>();
        var childSequences = new HashSet<long>();
        var peakFields = 0;
        var observedSource = false;
        var observedIncomingShield = false;
        for (var tick = 0; tick < 110; tick++)
        {
            f.Step(TimeSpan.FromMilliseconds(100));
            var snapshot = f.World.Snapshot();
            foreach (var damage in snapshot.PlayerEffectDamageEvents ?? [])
                if (damage.Source == f.Player && damage.Presentation.EffectId == 51520 && damage.HealthChange.ActualDamage > 0)
                    primarySequences.Add(damage.Sequence);
            foreach (var cut in snapshot.PlayerSkillEvents ?? [])
                if (cut.Kind == SceneOrdinaryCombatEventKind.CutCommitted && cut.Plan.Source == f.Player
                    && cut.Plan.Profile.Definition.SkillId == 51515 && cut.HealthChange?.ActualDamage > 0)
                {
                    childSequences.Add(cut.Sequence);
                    Require(cut.Plan.OutgoingProcDepth == 1 && cut.Plan.SkillOrigin?.SkillId == 51511
                        && cut.Plan.Profile.Definition.FormulaKey == 85,
                        "Automatic storm lost its frozen parent skill/formula or outgoing proc depth.");
                }
            peakFields = Math.Max(peakFields, snapshot.GroundFields.Count(field => field.SkillId == 51515));
            observedSource |= f.Runtime.Snapshot(f.Owner).Any(effect => effect.Definition.EffectId == 120711)
                && f.Runtime.Snapshot(target).Any(effect => effect.Definition.EffectId == 120712);
            observedIncomingShield |= f.Runtime.ShieldSnapshot(target).Any(shield => shield.EffectId == 35463);
            Require(f.World.ReadCombatEffectFaults().Count == 0,
                "Automatic current source clock fault at " + f.At + ": "
                    + string.Join(';', f.World.ReadCombatEffectFaults().Select(fault => fault.Reason))
                    + "; roots=" + string.Join(',', f.Runtime.Snapshot(f.Owner).Select(effect => $"{effect.Definition.EffectId}@{effect.ExpiresAt}"))
                    + "; sourceRows=" + string.Join(',', f.World.ReadCombatAttributes(f.Owner)!.Totals.SelectMany(total => total.Sources)
                        .Where(row => row.EffectId == 120711).Select(row => $"{row.Source.Kind}/{row.Definition.Id}/{row.Value}")));
        }
        Require(primarySequences.Count > 1 && childSequences.Count > 1 && observedSource,
            "Committed51520 did not automatically route120711/120712 into real51515 field damage; primary="
                + primarySequences.Count + "; child=" + childSequences.Count + "; roots="
                + string.Join(',', f.Runtime.Snapshot(f.Owner).Select(effect => effect.Definition.EffectId))
                + "; faults=" + string.Join(';', f.World.ReadCombatEffectFaults().Select(fault => fault.Reason)));
        Require(peakFields > 0 && peakFields <= primarySequences.Count
            && f.World.Snapshot().GroundFields.All(field => field.SkillId != 51515),
            "Derived storm fields recursively emitted outgoing procs or outlived their parent/field clocks.");
        Require(observedIncomingShield, "Derived/periodic damage lost the current35463 incoming shield event.");
        var stopped = f.Actor(target.ActorId).CurrentHp;
        f.Step(TimeSpan.FromSeconds(1));
        Require(f.Actor(target.ActorId).CurrentHp == stopped && f.World.ReadCombatEffectFaults().Count == 0
            && f.World.ReadPlayerTargetSkillFaults().Count == 0,
            "Automatic storm expiry or shared incoming protection faulted: "
                + string.Join(';', f.World.ReadCombatEffectFaults().Select(fault => fault.Reason))
                + string.Join(';', f.World.ReadPlayerTargetSkillFaults().Select(fault => fault.Reason)));

        // An ordinary native parent remains depth zero and retains the same
        // outgoing event contract; no illegal attack is injected during the
        // whirlwind's NoMagic/NoAttack window.
        var ordinary = Fixture();
        ordinary.Step(TimeSpan.FromMilliseconds(100));
        Apply(ordinary, 120711, ordinary.Owner, 30);
        Cast(ordinary, 51501);
        for (var tick = 0; tick < 15; tick++)
        { ordinary.Step(TimeSpan.FromMilliseconds(100)); _ = ordinary.World.DispatchPlayerTargetSkills(); }
        // Install the real incoming source after the native parent finished.
        // Its first activation must come from a derived field, with its real
        //60s event cooldown intact rather than manually reset for the fixture.
        Apply(ordinary, 35463, ordinary.Targets[0], 1000);
        var clearedAt = ordinary.At;
        Require(ordinary.Runtime.ShieldSnapshot(ordinary.Targets[0]).Count == 0, "Incoming source invented a shield before a committed hit.");
        for (var tick = 0; tick < 10; tick++)
        { ordinary.Step(TimeSpan.FromMilliseconds(100)); _ = ordinary.World.DispatchPlayerTargetSkills(); }
        var incomingShields = ordinary.Runtime.ShieldSnapshot(ordinary.Targets[0]);
        Require(incomingShields.Count == 1, "Only a depth1 field remained, but its incoming shield event did not activate.");
        var refreshedShield = incomingShields.Single();
        var shieldedDamage = ordinary.World.TryDamage(ordinary.Player, ordinary.Targets[0].ActorId, 100, 100);
        Require(refreshedShield.EffectId == 35463 && shieldedDamage.Change?.ActualDamage == 65
            && ordinary.Runtime.ShieldSnapshot(ordinary.Targets[0]).Sum(shield => shield.RemainingHits) == refreshedShield.RemainingHits - 1,
            "A depth1 field lost its incoming event or the normal35% shield damage/counter contract.");
        for (var tick = 0; tick < 25; tick++)
        { ordinary.Step(TimeSpan.FromMilliseconds(100)); _ = ordinary.World.DispatchPlayerTargetSkills(); }
        var ordinaryCuts = ordinary.World.Snapshot().PlayerSkillEvents ?? [];
        Require(ordinaryCuts.Any(cut => cut.Kind == SceneOrdinaryCombatEventKind.CutCommitted
                && cut.Plan.Profile.Definition.SkillId == 51501 && cut.Plan.OutgoingProcDepth == 0 && cut.HealthChange?.ActualDamage > 0)
            && ordinaryCuts.Any(cut => cut.Kind == SceneOrdinaryCombatEventKind.CutCommitted
                && cut.Plan.Profile.Definition.SkillId == 51515 && cut.Plan.OutgoingProcDepth == 1
                && cut.Plan.SkillOrigin?.SkillId == 51501 && cut.At > clearedAt && cut.HealthChange?.ActualDamage > 0)
            && ordinaryCuts.Where(cut => cut.Kind == SceneOrdinaryCombatEventKind.CutCommitted
                && cut.Plan.Profile.Definition.SkillId == 51501).All(cut => cut.At <= clearedAt),
            "Ordinary parent outgoing event was globally suppressed or its derived field inherited the wrong origin.");
        Require(ordinary.World.ReadCombatEffectFaults().Count == 0 && ordinary.World.ReadPlayerTargetSkillFaults().Count == 0,
            "Ordinary parent attack event faulted.");
        Console.WriteLine($"Automatic committed1999 attacks:50370+50778/51511 ->120711/120712/51515, original skill/formula, incoming35463 shield and no outgoing reentry/expiry passed; primary={primarySequences.Count}, fieldCuts={childSequences.Count}, peakFields={peakFields}; ordinary51501 control passed.");

        static void VerifyPassiveGrantProof(SceneFixture fixture)
        {
            foreach (var id in new uint[] { 50768, 50781 })
            {
                var state = new SceneKnownEnchantState(true, new Dictionary<uint, ushort> { [id] = 1 });
                var plan = fixture.Profile.AttributeBuildPlan!;
                Require(fixture.Services.Effects.TryQualifyUnmodifiedSpellSource(state, out _, out _, fixture.World.ReadCombatAttributes(fixture.Owner)),
                    "Real passive grant/swap projection did not qualify:" + id);
                var markerOnly = new PlayerAttributeBuildPlan(fixture.Profile, plan.Sources.Select(source => source with
                { Contributions = source.Contributions.Select(row => row.EffectId == id && row.MacroKind is 2301 or 2304
                    ? row with { MacroKind = null } : row).ToArray() }), plan.EquipmentEvents).CreateFactory(1).ReadSnapshot(DateTimeOffset.UnixEpoch);
                Require(!fixture.Services.Effects.TryQualifyUnmodifiedSpellSource(state, out _, out _, markerOnly)
                    && !fixture.Services.Effects.TryQualifyUnmodifiedSpellSource(state, out _, out _),
                    "Marker-only or absent immutable passive proof qualified grant/swap:" + id);
                var activeSource = new AttributeSource(AttributeSourceKind.Buff, "active-grant-negative");
                var activeRows = plan.Sources.SelectMany(source => source.Contributions).Where(row => row.EffectId == id)
                    .Select(row => row with { Source = activeSource }).ToArray();
                var active = new PlayerAttributeBuildPlan(fixture.Profile,
                    plan.Sources.Select(source => source with { Contributions = source.Contributions.Where(row => row.EffectId != id).ToArray() }),
                    plan.EquipmentEvents).CreateFactory(1, [new(activeSource, activeRows)]).ReadSnapshot(DateTimeOffset.UnixEpoch);
                Require(!fixture.Services.Effects.TryQualifyUnmodifiedSpellSource(state, out _, out _, active),
                    "An active Buff acquired a passive registration exemption:" + id);
            }
        }

        static void Apply(SceneFixture fixture, uint effect, CombatEffectEntity recipient, int duration)
        {
            var proposal = fixture.Runtime.PrepareBatch([new(effect, fixture.Owner, recipient, 85, 1, duration)], fixture.At);
            Require(proposal.Result.Accepted && fixture.World.TryCommitCombatEffectState(proposal),
                "Automatic attack source refused:" + effect + ":" + proposal.Result.Reason);
        }
        void Cast(SceneFixture fixture, ushort skill)
        {
            Require(fixture.Services.Effects.TryQualifyUnmodifiedSpellSource(fixture.Runtime.KnownState(fixture.Owner),
                out var qualification, out var reason, fixture.World.ReadCombatAttributes(fixture.Owner)), "Automatic source: " + reason);
            var registration = new ClientSkillCatalog(resources).AssessLearning(skill,
                new(85, 4, 0, new Dictionary<ushort, ushort> { [skill] = 85 }));
            var definition = fixture.Services.Definitions.GetRegistered(skill, registration, qualification!.Formula, out reason);
            Require(definition is not null, "Automatic current registration: " + reason);
            Require(ClientPlayerSkillTimingCatalog.TryReadCastGateTenths(definition!, out var gate, out reason), "Automatic cast gate: " + reason);
            Require(fixture.Services.Timing.TryCreateQualified(fixture.Weapon!, new byte[32], definition!, .5f, .5f,
                new(0, 0, gate, "Current main-axe ordinary/periodic outgoing-event reproduction"), out var timing, out reason),
                "Automatic timing: " + reason);
            var prepared = timing! with { ControlQualification = CandidatePlayerSkillControlClassification.Resolve(definition!) };
            ScenePlayerTargetSkillProfile? executable;
            var targets = new Dictionary<uint, CandidatePlayerMeleeTarget> { [40323] = fixture.Prototype.TargetCombatProfile!.Attributes };
            var attached = definition!.IsSelfEffectCast
                ? PlayerSkillExecutionAdapter.TryAttachSelf(fixture.World, fixture.Player, fixture.Services, qualification, prepared, out executable, out reason)
                : PlayerSkillExecutionAdapter.TryAttach(fixture.World, fixture.Player, fixture.Services, fixture.Weapon!, qualification, targets,
                    prepared, out executable, out reason);
            Require(attached, "Automatic production attachment: " + reason);
            ScenePlayerTargetSkillError? error;
            if (definition.IsSelfEffectCast)
                error = fixture.World.TryBeginPlayerCenteredSkill(fixture.Player, executable!, () => new(true), out _);
            else
            {
                Require(fixture.World.TryGetBiologyCombatTarget(fixture.Player, fixture.Targets[0].ActorId, out var target), "Ordinary target missing.");
                error = fixture.World.TryBeginPlayerTargetSkill(fixture.Player, target!, targets[40323], executable!, () => new(true), out _);
            }
            Require(error is null, "Automatic public cast rejected: " + error);
            _ = fixture.World.DispatchPlayerTargetSkills();
        }
    }
}
