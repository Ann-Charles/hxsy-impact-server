using System.Reflection;
using System.Text.Json;
using Impact.Server.Domain;
using Impact.Server.Hosting;
using Impact.Server.Persistence.ClientData;

internal static partial class AxeScytheMechanismTests
{
    // Current-data in-memory reproduction only. No business PG, sockets or host lifecycle.
    internal static void ScythePartyShieldRepro(ClientResourceCatalog resources)
    {
        var records = new List<object>();
        var failures = new List<string>();
        foreach (var members in new[] { 1, 2, 4 })
        {
            try { VerifyScythePartyShield(resources, members, records); }
            catch (Exception error) when (error is InvalidOperationException or InvalidDataException or ArgumentException)
            {
                failures.Add($"members={members}: {error.Message}");
                records.Add(new { Members = members, Error = error.ToString() });
            }
        }
        var output = Path.GetFullPath("work/tmp/four-profession-scythe-party-shield-repro.json");
        File.WriteAllText(output, JsonSerializer.Serialize(new
        {
            resources.GameSha256, resources.PackageIndexSha256, NoBusinessDatabase = true,
            NoNetwork = true, Records = records, Failures = failures
        }, new JsonSerializerOptions { WriteIndented = true }));
        Require(failures.Count == 0, "Current52513 actual-state reproduction failed: " + string.Join("; ", failures)
            + "; evidence=" + output);
        Console.WriteLine("Current52513 actual-state: right60/no50727, real52503 three choices, full52504/52506/52508/52511 sequence, solo/two/four-player mode8 selection and actual HP classification passed; " + output);
    }

    private static void VerifyScythePartyShield(ClientResourceCatalog resources, int members, List<object> records)
    {
        var initial = CharacterInitialProfile.Create(2048) with
        {
            Level = 85, Provenance = PlayerEquipmentAttributeBaseline.LevelGrowthProfileProvenance,
            WeaponExpert = new(1, new Dictionary<uint, IReadOnlyList<WeaponExpertBranch>>
            {
                [2048] = new[] { WeaponExpertBranch.Initial with { Level = 60 }, WeaponExpertBranch.Initial with { Level = 60 } }
            }, 0)
        };
        var f = new SceneFixture(resources, profession: 2048, initialProfile: initial, initializeRoad: true, weaponItem: 15382);
        var monsters = new ClientMonsterSkillCatalog(resources);
        var scene = new ZoneSceneDefinition(f.World, new(), new Dictionary<uint, ZoneScenePresentation>(), 0, 0, [], monsters.GetSceneProfile);
        var team = new PlayerTeamMemberships();
        f.World.BindTeamMemberships(team);
        var players = new List<ScenePlayerLease> { f.Player };
        // In the four-player control the caster is third in actor order, with
        // both earlier and later party recipients, as in the failing native run.
        foreach (var id in members == 4 ? new uint[] { 2, 3, 4 } : members == 2 ? new uint[] { 2 } : [])
        {
            var peer = f.Register(id, new(10, 10));
            var entity = new CombatEffectEntity(peer.ActorId, peer.Token);
            Require(f.World.TryPrepareSpellParticipants(entity, f.Runtime, out _)
                && f.World.RegisterPlayerProfession(peer, f.Runtime, 2048)
                && f.World.RegisterPlayerEquipmentEffects(peer, f.Runtime), "Shield peer current sources were not installed.");
            players.Add(peer);
        }
        foreach (var peer in players) team.Set(peer.ActorId, 1);
        var source = members == 4 ? players.Single(peer => peer.ActorId == 3) : f.Player;
        var owner = new CombatEffectEntity(source.ActorId, source.Token);
        var skills = new ClientSkillCatalog(resources);
        var items = new ClientItemCatalog(new(resources.DatabasePath, resources.GameSha256, resources.PackageIndexSha256), resources);
        var baseRegistered = skills.GetLevelAbilities(f.Profile).Where(ability => ability.RawValue != 0)
            .ToDictionary(ability => ability.SkillId, ability => checked((ushort)ability.RawValue));
        var beforeExpert = f.Profile with { WeaponExpert = CharacterInitialProfile.Create(2048).WeaponExpert };
        var registered = GameWeaponExpertBusiness.PrepareSkills(skills, new(resources), beforeExpert, f.Profile, baseRegistered).Skills;
        Require(registered.ContainsKey(52503) && registered.ContainsKey(52511) && registered.ContainsKey(52513)
            && !registered.ContainsKey(52512) && !registered.ContainsKey(52505), "The reproduction did not retain actual right60/noRoad registrations.");
        Require(!f.Profile.AttributeBuildPlan!.EquipmentEvents.Any(item => item.SourceEffectId == 50727 || item.EffectId == 50727),
            "The base52503 control accidentally installed Road50727.");
        var family = new ClientSummonSelectionCatalog(resources).Family(2048)!;
        foreach (var choice in family.Effects.Take(3))
            Require(f.World.TryCommitCombatEffectState(f.Runtime.PrepareSummonSelection(owner, family, choice, 0, f.At)),
                "Actual current three-pet selection failed: " + choice);
        var biology = new ClientSceneCatalog(resources.DatabasePath, resources.GameSha256, resources.PackageIndexSha256).GetBiologyDefinition(47941);
        var boss = scene.SpawnTemporaryBiology(source, biology, 1).Single();
        var casts = new List<object>();
        Cast(52503);
        var pets = Pets();
        Require(pets.Length == 3 && pets.Select(pet => pet.BiologyId).Order().SequenceEqual(new uint[] { 38807, 38808, 38809 }),
            "The actual base52503 source did not create its three selected owned templates.");
        var birthState = CapturePets();
        foreach (var skill in new ushort[] { 52504, 52506, 52508, 52511 }) Cast(skill);

        var wrapper = f.Services.Effects.Programs.Get(51324).Program!;
        var selectorCommands = wrapper.Once.Select(command => (Phase: "Once", Command: command))
            .Concat(wrapper.PeriodicCommands.Select(command => (Phase: "Periodic", Command: command)))
            .Concat(wrapper.End.Select(command => (Phase: "End", Command: command)))
            .Where(value => value.Command is CandidateEffectTargetChildCommand { TargetMode: 8, ChildId: 51325 }).ToArray();
        Require(selectorCommands.Length == 1, "Current51324 must expose exactly one actual mode8/51325 selector; count=" + selectorCommands.Length);
        var selectedCommand = (CandidateEffectTargetChildCommand)selectorCommands[0].Command;
        // Invoke the real read-only scene selector, rather than reconstructing
        // a matching list in the fixture or committing a probe effect first.
        var selector = typeof(SharedSceneInstance).GetMethod("SelectOrdinaryEffectTargets", BindingFlags.Instance | BindingFlags.NonPublic)!;
        var selected = (IReadOnlyList<CombatEffectEntity>)selector.Invoke(f.World, [selectedCommand, owner, owner])!;
        Require(selected.Select(entity => entity.ActorId).ToHashSet().SetEquals(Pets().Select(pet => pet.ActorId)),
            "Mode8 did not select exactly the three live pets of the actual source lease.");
        var before = CapturePets();
        Console.WriteLine("SCYTHE52513 before " + JsonSerializer.Serialize(new
        {
            Members = members, Source = source.ActorId, AdventureRoadNodes = f.Profile.AdventureRoadNodes,
            Selection = selected.Select(entity => new { entity.ActorId, entity.Incarnation }), Pets = before
        }));
        var priorSequence = f.World.Snapshot().LastPlayerEffectDamageSequence;
        var shield = Cast(52513);
        var after = CapturePets();
        var recoveries = (f.World.Snapshot().PlayerEffectDamageEvents ?? [])
            .Where(item => item.Sequence > priorSequence && item.Presentation.EffectId == 51325).ToArray();
        var children = (f.World.Snapshot().PlayerSkillEvents ?? []).Where(item => item.Plan.CastId == shield.CastId
                && item.Kind == SceneOrdinaryCombatEventKind.CutCommitted && item.Effects is not null)
            .SelectMany(item => item.Effects!.WorldActions)
            .Where(action => action.Command is CandidateEffectAreaChildCommand { Application.EffectId: 51325 })
            .Select(action => new { action.Caster, action.Target, Child = ((CandidateEffectAreaChildCommand)action.Command).Application }).ToArray();
        var missing = before.Where(pet => pet.CurrentHp < pet.MaxHp).ToArray();
        records.Add(new
        {
            Members = members, Source = source.ActorId, f.Profile.AdventureRoadNodes,
            ProfileLevel = f.Profile.Level, SelectedBranch = f.Profile.WeaponExpert.SelectedBranch,
            PetBirth = birthState, Casts = casts, Before = before, SelectorPhase = selectorCommands[0].Phase,
            Selector = selectedCommand, SelectedMode8 = selected, After = after,
            WrapperSources = f.Runtime.Snapshot(owner).Where(effect => effect.Definition.EffectId == 51324)
                .Select(effect => new { effect.Caster, effect.InstanceId, effect.ExpiresAt }),
            ParentAreaChildren51325 = children,
            Recovery = recoveries.Select(item => new
            {
                item.Sequence, item.At, Source = item.Source.ActorId, item.TargetActorId, item.TargetIncarnation,
                item.Presentation.EffectId, item.HealthChange.BeforeHp, item.HealthChange.AfterHp,
                item.HealthChange.MaxHp, item.HealthChange.ActualHealing
            }),
            Classification = missing.Length == 0 ? "All actually full before cast; zero recovery is expected" : "Actual missing HP before cast; recovery is required for each qualified selected pet",
            EffectFaults = f.World.ReadCombatEffectFaults(), SkillFaults = f.World.ReadPlayerTargetSkillFaults()
        });
        foreach (var pet in before)
        {
            var final = after.Single(value => value.Actor == pet.Actor);
            Require(pet.ConditionKnown && pet.Type204Satisfied, "An actual selected pet failed the real current51325 type204 predicate.");
            var actualHealing = recoveries.Where(item => item.TargetActorId == pet.Actor && item.Source == source)
                .Sum(item => (long)item.HealthChange.ActualHealing);
            Require(final.MaxHp == pet.MaxHp && final.CurrentHp >= pet.CurrentHp && final.CurrentHp <= final.MaxHp,
                "Shield recovery changed the actual maximum or lowered/exceeded actual pet HP.");
            Require(actualHealing == (long)final.CurrentHp - pet.CurrentHp,
                "51325 committed recovery evidence differs from actual pet HP movement.");
            Require(pet.CurrentHp == pet.MaxHp ? actualHealing == 0 : actualHealing > 0,
                $"Current52513 did not recover a genuinely injured selected pet: members={members}; pet={pet.Actor}; before={pet.CurrentHp}/{pet.MaxHp}; after={final.CurrentHp}; heal={actualHealing}; children={children.Length}.");
        }
        Require(players.All(peer => f.Runtime.Snapshot(new(peer.ActorId, peer.Token)).Any(effect => effect.Definition.EffectId == 52513
                && effect.Caster == owner)), "52513 did not retain the original caster's root on all actual party recipients.");
        Require(f.World.ReadCombatEffectFaults().Count == 0 && f.World.ReadPlayerTargetSkillFaults().Count == 0,
            "The actual shield sequence faulted its public scene/effect chain.");

        SharedSceneActor[] Pets() => f.World.Snapshot().Actors.Where(actor => actor.IsAlive && actor.OwnerActorId == source.ActorId
            && actor.BiologyId is >= 38807 and <= 38809).OrderBy(actor => actor.ActorId).ToArray();
        ScytheShieldPetState[] CapturePets() => Pets().Select(pet =>
        {
            var entity = f.Runtime.RegisteredOwners.Single(value => value.ActorId == pet.ActorId);
            var known = f.Runtime.KnownState(entity);
            var conditions = f.Services.Effects.Programs.Get(51325).Program!.Conditions.Select(condition =>
            {
                var conditionKnown = condition.TryEvaluate(known, f.Runtime.KnownState(owner), out var satisfied);
                return new { Condition = condition, Known = conditionKnown, Satisfied = satisfied };
            }).ToArray();
            var type204Conditions = conditions.Where(value => value.Condition.ByType && value.Condition.EffectId == 204).ToArray();
            var typeSources = f.Runtime.Snapshot(entity).Where(effect => effect.Definition.ConflictGroup == 204)
                .Select(effect => new { effect.Definition.EffectId, effect.Definition.ConflictGroup,
                    effect.Caster, effect.Stack, effect.InstanceId, effect.ExpiresAt }).Cast<object>().ToArray();
            return new ScytheShieldPetState(pet.ActorId, pet.BiologyId, pet.CurrentHp, pet.MaxHp,
                pet.Attributes?.Core?.Biology?.MaxHp, known.TypeStacks.GetValueOrDefault(204u),
                type204Conditions.Length != 0 && type204Conditions.All(value => value.Known),
                type204Conditions.Length != 0 && type204Conditions.All(value => value.Satisfied),
                conditions.Cast<object>().ToArray(), typeSources);
        }).ToArray();
        ScenePlayerTargetSkillPlan Cast(ushort skill)
        {
            Require(f.World.TryGetBiologyCombatTarget(source, boss.ActorId, out var target), "The exact current47941 target disappeared.");
            Require(f.World.ObservePlayerMovement(source, target!.Actor.Position)?.Accepted == true, "The source did not actually return to current cast geometry.");
            var frame = f.World.ReadCombatAttributes(owner);
            Require(f.Services.Effects.TryQualifyUnmodifiedSpellSource(f.Runtime.KnownState(owner), out var qualification,
                out var reason, frame), $"Shield cast{skill} source qualification failed: " + reason);
            var learning = skills.AssessLearning(skill, new(f.Profile.Level, 2048, 0, registered));
            var definition = f.Services.Definitions.GetRegistered(skill, learning, qualification!.Formula, out reason);
            Require(definition is not null, $"The exact learned current spell{skill} failed: " + reason);
            if (frame!.Skills.EffectReplacements.TryGetValue(definition!.SharedCooldownKey, out var replacement))
                definition = definition with { EnchantId = replacement, EffectIds = [replacement] };
            Require(ClientPlayerSkillTimingCatalog.TryReadCastGateTenths(definition, out var gate, out reason), $"Current shield-sequence{skill} gate failed: " + reason);
            var requiredCastItem = uint.TryParse(definition.RawFields[ClientSpellFieldEvidence.RequiredCastItemIndex], out var requiredItem)
                && requiredItem != 0 && items.GetItem(requiredItem) is not null ? requiredItem : 0;
            Require(f.Services.Timing.TryCreateQualified(f.Weapon!, new byte[32], definition, .5f, .5f,
                new(0, 0, gate, "Current actual Scythe party shield reproduction; current Map canonical cast-item qualification")
                    { QualifiedCastItem = requiredCastItem }, out var timing, out reason),
                $"Current shield-sequence{skill} timing failed: " + reason);
            var prepared = timing! with { ControlQualification = CandidatePlayerSkillControlClassification.Resolve(definition), ProfessionRuntime = f.Runtime };
            ScenePlayerTargetSkillProfile? executable;
            var attached = definition.IsSelfEffectCast
                ? PlayerSkillExecutionAdapter.TryAttachSelf(f.World, source, f.Services, qualification!, prepared, out executable, out reason)
                : PlayerSkillExecutionAdapter.TryAttach(f.World, source, f.Services, f.Weapon!, qualification!,
                    scene.CombatProfiles.ToDictionary(pair => pair.Key, pair => pair.Value.Attributes), prepared, out executable, out reason);
            Require(attached, $"The actual shield-sequence{skill} adapter failed: " + reason);
            ScenePlayerTargetSkillPlan? plan;
            var error = definition.TargetMode <= 3
                ? f.World.TryBeginPlayerCenteredSkill(source, executable!, () => new(true), out plan)
                : f.World.TryBeginPlayerTargetSkill(source, target!, scene.CombatProfiles[target!.Actor.BiologyId].Attributes,
                    executable!, () => new(true), out plan);
            Require(error is null && plan is not null, "The actual shield-sequence cast was refused: " + skill + "/" + error);
            f.World.DispatchPlayerTargetSkills();
            // This includes the real52506 maximum keeping duration and ordinary
            // expiry work. It does not jump directly past independent clocks.
            for (var tick = 0; tick < 70; tick++)
            {
                f.Step(TimeSpan.FromMilliseconds(100));
                f.World.DispatchPlayerTargetSkills();
                f.World.DispatchOwnedSummonSkills();
            }
            var events = (f.World.Snapshot().PlayerSkillEvents ?? []).Where(item => item.Plan.CastId == plan!.CastId).ToArray();
            casts.Add(new { Skill = skill, plan!.CastId, Formula = definition.FormulaKey, QualifiedCastItem = requiredCastItem,
                Events = events.Select(item => new { item.Kind, item.At, item.SliceIndex, item.PresentationAmount }),
                ActualPets = CapturePets() });
            Require(events.Any(item => item.Kind == SceneOrdinaryCombatEventKind.CutCommitted)
                && events.All(item => item.Kind != SceneOrdinaryCombatEventKind.Cancelled),
                "The actual shield-sequence cast did not commit or was cancelled: " + skill);
            return plan!;
        }
    }

    private sealed record ScytheShieldPetState(uint Actor, uint Template, uint CurrentHp, uint MaxHp,
        uint? AttributeBiologyMaxHp, ushort Type204Stack, bool ConditionKnown, bool Type204Satisfied,
        IReadOnlyList<object> Conditions, IReadOnlyList<object> Type204Sources);
}
