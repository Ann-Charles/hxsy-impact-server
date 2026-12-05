using Impact.Server.Domain;
using Impact.Server.Hosting;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Protocol;

internal static class QuestDungeonEventTests
{
    public static void Run()
    {
        var resources = new ClientResourceCatalog(ClientResourceIdentity.DatabasePath(Directory.GetCurrentDirectory()),
            ClientResourceIdentity.GameSha256, ClientResourceIdentity.PackageIndexSha256);
        var catalog = new ClientQuestSceneEventCatalog(resources);
        var scenes = new ClientSceneCatalog(resources.DatabasePath, resources.GameSha256, resources.PackageIndexSha256);
        var map = scenes.GetMap(622)!;
        foreach (var source in map.Events)
        {
            var lookup = catalog.GetForMap(622, uint.Parse(source.ClientKey));
            Require(lookup.Graph is not null, "Canonical dungeon root rejected: " + lookup.Diagnostic);
        }
        var population = CandidateSceneGeneratorLifecycle.QualifyPopulation(map);
        foreach (var pair in population)
            foreach (var gap in pair.Value.DeferredHooks.Values) Console.WriteLine($"HOOK {pair.Key}/{gap.Column}: {gap.Diagnostic}");
        var clock = new Clock();
        var skills = new ClientMonsterSkillCatalog(resources, line => { if (line.Contains("biology=55712") || line.Contains("biology=41165")) Console.WriteLine(line); });
        var scene = SceneDefinitionFactory.CreateSharedScene(map, clock, monsterSkills: skills.GetSceneProfile).World;
        Require(scene.ReadGeneratorStates().Keys.Intersect(new uint[] { 1, 3, 5, 6, 7, 8, 9, 10, 13, 14, 15 }).Count() == 11,
            "A qualified event graph has lost its real population owners.");
        var lease = scene.RegisterPlayer(191, 191, new(80, 80), 100, 100);
        var self = new CombatEffectEntity(lease.ActorId, lease.Token);
        var effects = new CurrentSkillEffectCatalog(resources);
        VerifyGuardStages(effects);
        Require(scene.TrySelectCombatEffectRuntime(effects.GetRuntimeKey(SharedSceneInstance.OrdinarySpellRuntimePolicy),
            random => scene.CreateOrdinarySpellEffectRuntime(effects.Programs.Get, random), out var runtime), "runtime unavailable");
        Require(scene.TryPrepareSpellParticipants(self, runtime!, out _), "participants unavailable");
        var buff = runtime!.PrepareBatch([new(113267, self, self, 0, 1, -2)], TimeSpan.Zero);
        Require(buff.Result.Accepted && scene.TryCommitCombatEffectState(buff), "canonical floor grant failed: " + buff.Result.Reason);
        Require(runtime.HasHealthFloor(self) && runtime.PreviewHealthFloor(self, 100, 100, 500) == 99, "floor preview failed");
        var temporaryFloor = runtime.PrepareRemoval(self, [113267], TimeSpan.Zero);
        Require(temporaryFloor.Result.Accepted && scene.TryCommitCombatEffectState(temporaryFloor) && !runtime.HasHealthFloor(self),
            "Floor removal left a stale damage restriction.");
        buff = runtime.PrepareBatch([new(113267, self, self, 0, 1, -2)], TimeSpan.Zero);
        Require(scene.TryCommitCombatEffectState(buff), "Floor regrant failed.");
        var hit = runtime.PrepareBatch([], TimeSpan.Zero);
        Require(hit.ResolveHealthChange(self, 100, 100, -500).After == 1, "public effect HP did not retain floor");
        var other = scene.RegisterPlayer(192, 192, new(80, 80), 100, 100);
        scene.EnableMapSceneEventProduction();
        scene.SetMapSceneEventProductionAllowance(lease, 64); scene.SetMapSceneEventProductionAllowance(other, 64);
        var group = catalog.GetForMap(622, 212).Graph!.Events[212];
        var action = (SceneAudienceAction)group.Branches[0].Actions[0];
        var owners = scene.MapSceneEventParticipants(group, 0, 0, false);
        var abort = scene.TryReserveMapAction(Guid.NewGuid(), lease, owners)!;
        var aborted = scene.PrepareMapScriptBuff(abort, action);
        Require(aborted is not null, "Real group effect cut was not prepared.");
        abort.AbortBeforeCommit();
        Require(!runtime.KnownState(new(other.ActorId, other.Token)).Stacks.ContainsKey(113181), "Aborted group Buff escaped preparation.");
        var accept = scene.TryReserveMapAction(Guid.NewGuid(), lease, owners)!;
        var accepted = scene.PrepareMapScriptBuff(accept, action)!;
        accept.Install(() => { scene.InstallMapEffectBatch(accepted); return true; });
        accept.ConfirmCompletion(); accept.ConfirmCompletion();
        Require(runtime.KnownState(self).Stacks.ContainsKey(113181)
            && runtime.KnownState(new(other.ActorId, other.Token)).Stacks.ContainsKey(113181), "Group Buff substituted one player for the audience.");
        var boundary = runtime.PrepareBatch([], scene.Snapshot().Elapsed);
        var boundedHealth = boundary.ResolveHealthChange(self, 100, 100, -500);
        Console.WriteLine("BOUNDARY " + boundedHealth.After + ":" + string.Join(',', boundary.Result.Transitions.Select(t => $"{t.Change.Kind}:{(t.Change.After ?? t.Change.Before).Definition.EffectId}")));
        Require(boundedHealth.After == 29
            && boundary.Result.Transitions.Count(t => (t.Change.After ?? t.Change.Before).Definition.EffectId == 113182) == 1,
            "Actual strongest floor did not produce its canonical threshold child.");
        boundary.ResolveHealthChange(self, 29, 100, -1);
        Require(boundary.Result.Transitions.Count(t => (t.Change.After ?? t.Change.Before).Definition.EffectId == 113182) == 1,
            "One floor instance replayed its threshold child.");
        var movie = catalog.GetForMap(622, 254).Graph!.Events[254].Branches[0].Actions.OfType<SceneAudienceAction>().Single();
        var movieProgram = new SceneEventProgram(map.SceneKey, 254, [new([], [movie])]);
        var before = scene.Snapshot().LastWorldEffectSequence;
        var movieCut = scene.TryReserveMapAction(Guid.NewGuid(), lease, scene.MapSceneEventParticipants(movieProgram, 0, 0, false))!;
        Require(scene.TryRetainMapSceneEventStep(movieCut, movieProgram, 0, 0, false), "Movie audience was not reserved.");
        scene.RetainMapSceneEventAction(movieCut, movie);
        movieCut.Install(() => true);
        Require(scene.Snapshot().LastWorldEffectSequence == before, "Movie was published before joint completion.");
        var lateObserver = scene.RegisterPlayer(193, 193, new(80, 80), 100, 100);
        movieCut.ConfirmCompletion(); movieCut.ConfirmCompletion();
        var movies = scene.Snapshot().WorldEffectEvents.Where(e => e.Sequence > before && e.ScriptPresentation is ScenePlayCutScene).ToArray();
        Require(movies.Length == 2 && movies.Select(e => e.Owner).ToHashSet().SetEquals([self, new(other.ActorId, other.Token)])
            && movies.All(e => ((ScenePlayCutScene)e.ScriptPresentation!).Type == 4), "Event movie audience/type/replay was wrong.");
        scene.UnregisterPlayer(lateObserver);
        Require(population[3].IdleMotion == 203 && population[6].IdleMotion == 1001
            && !population[3].Hooks.ContainsKey(28) && !population[6].DeferredHooks.ContainsKey(28),
            "Motion IDs were borrowed as dialogue/event IDs.");
        Require(scene.PeekMapProducedSceneEvents(lease).Count == 0, "A pose generated a fake interaction event.");
        Require(scene.TryResumeGenerator(1), "Boss population unavailable.");
        var boss = scene.Snapshot().Actors.Single(a => a.PlacementId == 1);
        Require(scene.TryDamage(lease, boss.ActorId, 1, 1000).Error is null, "First battle source failed.");
        for (var i = 0; i < 14; i++) { clock.Advance(TimeSpan.FromSeconds(1)); scene.Snapshot(); scene.DispatchOwnedSummonSkills(); scene.DispatchOrdinaryCombat(); }
        var battle = scene.Snapshot();
        Console.WriteLine("BATTLE " + string.Join(',', battle.Actors.Where(a => a.Kind == SceneActorKind.Biology).Select(a => $"{a.PlacementId}:hp{a.CurrentHp}:ai{a.AiState?.Phase}")));
        foreach (var fault in scene.ReadCombatEffectFaults()) Console.WriteLine("EFFECT " + fault.Reason);
        Require(runtime.KnownState(new(boss.ActorId, scene.ReadMapGmBiologyTarget(lease, boss.ActorId)!.Value.Incarnation)).Stacks.ContainsKey(113267),
            "Actual first-combat hook did not install the boss floor.");
        var bossEntity = scene.ReadMapGmBiologyTarget(lease, boss.ActorId)!.Value;
        var bossBirth = skills.GetSceneProfile(map.Biology.Single(a => a.ClientId == 1).Definition)!.CandidateBirthEffects;
        Require(bossBirth.Count > 0 && bossBirth.All(id => runtime.KnownState(bossEntity).Stacks.ContainsKey(id)),
            "Real biology birth lost its canonical template effect sources.");
        Require(battle.Actors.Any(a => a.PlacementId == 6) && battle.Actors.Any(a => a.PlacementId == 10),
            "Actual first-combat schedule failed to produce support NPC/birth-effect object.");
        for (var i = 0; i < 160; i++) { clock.Advance(TimeSpan.FromMilliseconds(250)); scene.Snapshot(); scene.DispatchOwnedSummonSkills(); scene.DispatchOrdinaryCombat(); }
        var support = scene.Snapshot();
        Console.WriteLine("SUPPORT " + string.Join(',', support.Actors.Where(a => a.PlacementId == 6 || a.PlacementId == 1)
            .Select(a => $"{a.PlacementId}:hp{a.CurrentHp}:pos{a.Position}:ai{a.AiState?.Phase}")));
        Require((support.CombatEvents ?? []).Any(e => e.TargetIsBiology && e.Kind == SceneOrdinaryCombatEventKind.CutCommitted)
            || support.MonsterSkillEvents.Any(e => e.TargetIsBiology && e.Kind == SceneOrdinaryCombatEventKind.CutCommitted),
            "Actual scripted biological threat failed to produce a common attack HP cut.");
        foreach (var fault in scene.ReadCombatEffectFaults()) Console.WriteLine("LATE EFFECT " + fault.Reason);
        var triggerAction = catalog.GetForMap(622, 2).Graph!.Events[2].Branches[0].Actions.OfType<SceneAudienceAction>()
            .First(a => a.Action is ScenePlayerBuff { EffectId: 113299 });
        var triggerProgram = new SceneEventProgram(map.SceneKey, 2, [new([], [triggerAction])]);
        var triggerCut = scene.TryReserveMapAction(Guid.NewGuid(), lease, scene.MapSceneEventParticipants(triggerProgram, 0, 0, false))!;
        var triggerBuff = scene.PrepareMapScriptBuff(triggerCut, triggerAction)!;
        var queueBefore = scene.PeekMapProducedSceneEvents(lease).Count;
        triggerCut.Install(() => { scene.InstallMapEffectBatch(triggerBuff); return true; });
        Require(scene.PeekMapProducedSceneEvents(lease).Count == queueBefore, "Effect callback published before common completion.");
        triggerCut.ConfirmCompletion(); triggerCut.ConfirmCompletion();
        Require(scene.PeekMapProducedSceneEvents(lease).Count(e => e.EventId == 256) == 1
            && scene.PeekMapProducedSceneEvents(other).Count(e => e.EventId == 256) == 1,
            "Group callback lost an exact recipient or duplicated its original source.");
        var followerAction = catalog.GetForMap(622, 9).Graph!.Events[9].Branches[0].Actions.OfType<SceneAudienceAction>().Single();
        var followerProgram = new SceneEventProgram(map.SceneKey, 9, [new([], [followerAction])]);
        var followerCut = scene.TryReserveMapAction(Guid.NewGuid(), lease, scene.MapSceneEventParticipants(followerProgram, 0, 0, false))!;
        var followers = scene.PrepareMapScriptBuff(followerCut, followerAction)!;
        followerCut.Install(() => { scene.InstallMapEffectBatch(followers); return true; }); followerCut.ConfirmCompletion();
        var followerId = effects.Programs.Get(113290).Program!.Once.OfType<CandidateEffectSummonCommand>().Single().Definition.ClientId;
        Require(scene.Snapshot().Actors.Count(a => a.BiologyId == followerId) == 2, "Fixed-template follower did not use actual audience owners.");
        var removeFollower = new SceneAudienceAction(31, 0, new ScenePlayerBuffRemoval(113290));
        var removeProgram = new SceneEventProgram(map.SceneKey, 9, [new([], [removeFollower])]);
        var removeCut = scene.TryReserveMapAction(Guid.NewGuid(), lease, scene.MapSceneEventParticipants(removeProgram, 0, 0, false))!;
        var removeEffects = scene.PrepareMapScriptBuff(removeCut, removeFollower)!;
        removeCut.Install(() => { scene.InstallMapEffectBatch(removeEffects); return true; }); removeCut.ConfirmCompletion();
        Require(!scene.Snapshot().Actors.Any(a => a.BiologyId == followerId && a.IsAlive), "Parent removal left a follower alive.");
        var kill = new SceneScriptKill(boss.BiologyId);
        var killProgram = new SceneEventProgram(map.SceneKey, 201, [new([], [kill])]);
        var killOwners = scene.MapSceneEventParticipants(killProgram, 0, 0, false);
        var abortKill = scene.TryReserveMapAction(Guid.NewGuid(), lease, killOwners)!;
        scene.PrepareMapScriptKill(abortKill, kill); abortKill.AbortBeforeCommit();
        Require(scene.Snapshot().Actors.Single(a => a.ActorId == boss.ActorId).IsAlive
            && !scene.PeekMapProducedSceneEvents(lease).Any(e => e.EventId == 201), "Aborted scripted death leaked HP/source.");
        var killCut = scene.TryReserveMapAction(Guid.NewGuid(), lease, killOwners)!;
        var death = scene.PrepareMapScriptKill(killCut, kill);
        killCut.Install(() => { scene.InstallMapGmDamage(death); return true; }); killCut.ConfirmCompletion(); killCut.ConfirmCompletion();
        Require(scene.PeekMapProducedSceneEvents(lease).Count(e => e.EventId == 201) == 1,
            "Canonical boss death did not retain exactly one original-player event source.");
        Console.WriteLine($"Dungeon public event minimum reproduction completed: roots={map.Events.Count}, controllers={population.Count}; real group/callback/movie/NPC combat/follower removal and death production.");
    }
    private static void VerifyGuardStages(CurrentSkillEffectCatalog effects)
    {
        var entity = new CombatEffectEntity(900, Guid.NewGuid());
        var runtime = new CandidateCombatEffectRuntime(effects.Programs.Get, (_, _, _) => null, _ => 0);
        runtime.RegisterOwner(entity, SceneKnownEnchantState.KnownEmpty);
        var grant = runtime.PrepareBatch([new(113190, entity, entity, 0, 1, -2)], TimeSpan.Zero);
        Require(grant.Result.Accepted && grant.TryCommit(() => { }), "Canonical 81% guard grant failed: " + grant.Result.Reason);
        var abandoned = runtime.PrepareBatch([], TimeSpan.Zero);
        Require(abandoned.ResolveHealthChange(entity, 100, 100, -1000).After == 81,
            "Canonical 81% threshold was not retained.");
        abandoned.AbortPreparation();
        Require(runtime.KnownState(entity).Stacks.ContainsKey(113190)
            && !runtime.KnownState(entity).Stacks.ContainsKey(113237), "Aborted cut advanced a guard stage.");
        uint hp = 100;
        foreach (var (effect, boundary, next) in new (uint, uint, uint)[] { (113190, 81, 113237), (113237, 41, 113267), (113267, 1, 0) })
        {
            var cut = runtime.PrepareBatch([], TimeSpan.Zero);
            hp = cut.ResolveHealthChange(entity, hp, 100, -1000).After;
            Require(hp == boundary && cut.TryCommit(() => { }), "Canonical guard stage failed: " + effect);
            var known = runtime.KnownState(entity);
            Require(!known.Stacks.ContainsKey(effect) && (next == 0 ? !runtime.HasHealthFloor(entity) : known.Stacks.ContainsKey(next)),
                "Guard End did not remove this instance/install its authored next stage: " + effect);
            Require(!cut.TryCommit(() => { }), "A guard proposal committed twice.");
        }
        var terminal = runtime.PrepareBatch([], TimeSpan.Zero);
        Require(terminal.ResolveHealthChange(entity, hp, 100, -1).After == 0 && terminal.TryCommit(() => { }),
            "Final guard left a permanent immortal floor.");
        Console.WriteLine("GUARD PASS: canonical 81 -> 41 -> 1 -> ordinary lethal cut; End children, aborted preparation and replay.");
    }
    private static void Require(bool condition, string reason) { if (!condition) throw new InvalidOperationException(reason); }
    private sealed class Clock : TimeProvider
    {
        private long ticks;
        public override long TimestampFrequency => TimeSpan.TicksPerSecond;
        public override long GetTimestamp() => ticks;
        public override DateTimeOffset GetUtcNow() => DateTimeOffset.UnixEpoch.AddTicks(ticks);
        public void Advance(TimeSpan value) => ticks += value.Ticks;
    }
}
