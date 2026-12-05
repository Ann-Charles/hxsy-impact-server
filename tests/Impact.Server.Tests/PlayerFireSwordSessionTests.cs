using Impact.Server.Domain;
using Impact.Server.Hosting;
using Impact.Server.Persistence;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Protocol;
using Microsoft.Data.Sqlite;

internal static partial class PlayerTargetSkillSessionTests
{
    public static async Task VerifyFireSwordSession()
    {
        var resources = new ClientResourceCatalog(Canonical, GameHash, IndexHash);
        VerifyBiologySlowMotion(resources);
        var map = new ClientSceneCatalog(Canonical, GameHash, IndexHash).GetMap(2)!;
        var f = new Fixture(resources, map, equip: true, classMask: 1u << 20, testWeapon: 110196,
            targetMaxHp: 50000, qualifyNoRoute: true);
        await using var wire = await Transport.Open(f);
        await wire.Enter();
        var adapter = new ClientMainWeaponStrengtheningAdapter(resources, f.Inventory.GetDefinition);
        var xp = new CharacterExperienceStore(new(resources),
            new(resources, f.Inventory.GetDefinition, new ClientMainWeaponCatalog(resources)), adapter);
        await wire.CommitProgress((_, _) =>
        {
            using var db = new SqliteConnection($"Data Source={f.DatabasePath};Pooling=False"); db.Open();
            using var tx = db.BeginTransaction();
            var profile = xp.SetLevelInTransaction(db, tx, f.Character.Id, 8);
            wire.ValidateProgressProfile(profile); tx.Commit();
            return new ScenePersistedHealth<CharacterInitialProfile>(profile, profile.CurrentHp, profile.MaxHp, profile);
        }, _ => [], progressPublisher: true);
        await wire.Drain();
        var ai = SceneOrdinaryAiProfileFactory.CreateForPlacement(f.Map.Biology.Single(p => p.ClientId == TargetActor(f).PlacementId))!;
        for (int cast = 0; cast < 3; cast++)
        {
            var before = TargetActor(f).CurrentHp;
            await wire.Skill(52336, f.TargetActorId);
            var start = await wire.Drain();
            Require(start.Any(p => Id(p) == SkillCastPackets.StartMessage), "Fire sword did not start after its actual cooldown.");
            var plan = f.World.Snapshot().PlayerSkillEvents!.Last(e => e.Kind == SceneOrdinaryCombatEventKind.Started).Plan;
            f.Clock.AdvanceTo(plan.StartedAt + plan.Profile.HitOffsets[0]);
            Require(f.World.DispatchPlayerTargetSkills() > 0,
                "Fire sword failed at impact: " + string.Join(';', f.World.ReadPlayerTargetSkillFaults().Select(e => e.Reason)));
            await wire.Refresh();
            var hit = await wire.Drain();
            Require(TargetActor(f).CurrentHp < before && hit.Any(p => Id(p) == SkillResultPackets.Message)
                && f.World.ReadPlayerTargetSkillFaults().Count == 0 && wire.Wear.Calls == cast + 1,
                "Fire sword lost damage, native result or first-impact resource ownership.");
            Require(Math.Abs(TargetActor(f).PatrolMotion!.Speed - ai.RunSpeed * .9f) < .001,
                "Target slow was displayed but did not affect authoritative AI speed.");
            f.Clock.AdvanceTo(plan.StartedAt + TimeSpan.FromSeconds(cast < 2 ? 4 : 6));
            Require(Math.Abs(TargetActor(f).PatrolMotion!.Speed - ai.RunSpeed * (cast < 2 ? .9f : 1)) < .001,
                "Fire sword slow refreshed twice, expired early or retained its movement contribution.");
            await wire.Refresh(); await wire.Drain();
        }
        var ordinaryHp = TargetActor(f).CurrentHp;
        await wire.Ordinary(f.TargetActorId);
        var ordinaryStart = await wire.Drain();
        Require(ordinaryStart.All(p => Id(p) != RequestFailurePackets.FailureMessage)
            && wire.Wear.Calls == 4, "The same connection could not resume ordinary attacks after fire sword.");
        f.Clock.AdvanceTo(f.World.Snapshot().Elapsed + TimeSpan.FromSeconds(2));
        while (f.World.DispatchPlayerOrdinaryCombat() != 0) { }
        await wire.Refresh();
        var ordinaryHit = await wire.Drain();
        Require(TargetActor(f).CurrentHp < ordinaryHp
            && ordinaryHit.Any(p => Id(p) == OrdinaryMeleePackets.Message),
            "The same connection's ordinary attack lost damage/native results after fire sword.");
        var source = new CombatEffectEntity(wire.Lease.ActorId, wire.Lease.Token);
        var target = new CombatEffectEntity(f.TargetActorId, Guid.NewGuid());
        // Actual current tiers, then the actual 7020 child set. Its candidate
        // semantics must choose the matching condition rather than roll a tier.
        for (int tier = 0; tier < 3; tier++)
        {
            // The higher tiers' skill modifiers still have separate owners;
            // declare their existing state for this conditional routing fixture.
            var runtime = new CandidateCombatEffectRuntime(f.Services.Effects.Programs.Get, (_, _, _) => null,
                _ => throw new Exception("7020 conditional iteration incorrectly consumed random selection."));
            runtime.RegisterOwner(source, new(true, new Dictionary<uint, ushort> { [120760u + (uint)tier] = 1 }));
            runtime.RegisterOwner(target, SceneKnownEnchantState.KnownEmpty);
            var result = runtime.Apply(120763, source, target, 1, 1, 1, TimeSpan.Zero);
            Require(result.Accepted, "Conditional tier child proposal failed: " + result.Reason);
            var children = runtime.Snapshot(target).Where(e => e.Definition.EffectId is >= 120764 and <= 120766).ToArray();
            Require(children.Length == 1 && children[0].Definition.EffectId == 120764u + tier
                && children[0].ExpiresAt == TimeSpan.FromMilliseconds(500),
                "Conditional children picked another tier, stacked multiple tiers or lost the current p6 deadline.");
            Require(runtime.Advance(TimeSpan.FromSeconds(1)).Accepted && runtime.Snapshot(target).Count == 0,
                "Conditional child expiry retained a contribution.");
        }
        var atomic = new CandidateCombatEffectRuntime(id => id == 120766
                ? new(f.Services.Effects.Programs.Get(id).Program! with { Gaps = ["fixture-late-child-unavailable"] }, null)
                : f.Services.Effects.Programs.Get(id), (_, _, _) => null, _ => 0);
        atomic.RegisterOwner(source, new(true, new Dictionary<uint, ushort> { [120762] = 1 }));
        atomic.RegisterOwner(target, SceneKnownEnchantState.KnownEmpty);
        Require(!atomic.Apply(120763, source, target, 1, 1, 1, TimeSpan.Zero).Accepted
            && atomic.Snapshot(target).Count == 0,
            "A failed later conditional child leaked the earlier parent/children into the runtime.");
        Console.WriteLine("Fire sword52336: three successive native damage commits, ordinary damage on the same connection, biology slow/expiry/death cleanup and all three conditional child tiers PASS.");
    }

    private static void VerifyBiologySlowMotion(ClientResourceCatalog resources)
    {
        var clock = new AutomaticCombatTestData.Clock(useVirtualUtc: true);
        var ai = AutomaticCombatTestData.Ai with { CandidateFlags = AutomaticCombatTestData.Ai.CandidateFlags with { DisableGuard = true } };
        var world = new SharedSceneInstance(new("S002"), [new(1, 40323, new(0, 0), IsOffensiveTarget: true,
            InitialMaxHp: 100, AiProfile: ai)], clock);
        var player = world.RegisterPlayer(1, 1, new(100, 0), 100, 100);
        var target = world.Snapshot().Actors.Single(a => a.Kind == SceneActorKind.Biology).ActorId;
        Require(world.TryDamage(player, target, 1, 200).Accepted, "Slow pursuit threat setup failed.");
        var effects = new CurrentSkillEffectCatalog(resources);
        Require(world.TrySelectCombatEffectRuntime(effects.GetRuntimeKey(SharedSceneInstance.OrdinarySpellRuntimePolicy),
            _ => world.CreateOrdinarySpellEffectRuntime(effects.Programs.Get, new HitRandom()), out var runtime)
            && world.TryPrepareSpellParticipants(player, runtime!, out var owners), "Slow movement effect owners failed.");
        var caster = new CombatEffectEntity(player.ActorId, player.Token);
        var victim = runtime!.RegisteredOwners.Single(e => e.ActorId == target);
        var proposal = runtime.PrepareBatch([new(120685, caster, victim, 1, 1, 50)], TimeSpan.Zero);
        Require(world.TryCommitCombatEffectState(proposal), "Actual fire sword slow proposal failed.");
        clock.Advance(TimeSpan.FromSeconds(1));
        var moved = world.Snapshot().Actors.Single(a => a.ActorId == target);
        Require(Math.Abs(moved.Position.X - ai.RunSpeed * .9f) < .001, "Slowed motion packet speed did not match actual pursuit distance.");
        clock.Advance(TimeSpan.FromSeconds(5));
        moved = world.Snapshot().Actors.Single(a => a.ActorId == target);
        Require(Math.Abs(moved.Position.X - (ai.RunSpeed * .9f * 5 + ai.RunSpeed)) < .001,
            "A delayed tick integrated the wrong speed across the precompiled expiry boundary.");
        proposal = runtime.PrepareBatch([new(120685, caster, victim, 1, 1, 50)], world.Snapshot().Elapsed);
        Require(world.TryCommitCombatEffectState(proposal) && world.TryDamage(player, target, 100, 200).Accepted, "Slowed biology death setup failed.");
        _ = world.Snapshot();
        Require(runtime.Snapshot(victim).Count == 0, "Dead biology retained movement sources/effect instances.");
    }
}
