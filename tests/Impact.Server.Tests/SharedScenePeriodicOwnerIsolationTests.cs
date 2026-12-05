using Impact.Server.Domain;
using Impact.Server.Persistence.ClientData;
using Microsoft.Data.Sqlite;

internal static partial class SharedScenePlayerTargetSkillTests
{
    // Pending concentrated verification: no DB fixtures or real-time waits.
    private static void VerifyMultiplePeriodicOwners(ClientResourceCatalog resources, CharacterInitialProfile profile)
    {
        var catalog = new ClientCombatEffectProgramCatalog(new(resources), new(resources));
        var template = catalog.Get(51505).Program!;
        var hot = template with
        {
            Definition = template.Definition with
            { EffectId = 900046, Kind = 1, RawMaximumStack = 3, PeriodTenths = 10, Flags = 0, ConflictGroup = 0 },
            PeriodicHealth = [new(1, 100, 100)], PeriodicHealthBasis = _ => 10
        };
        bool firstQualified = true, secondQualified = true;
        static ScenePlayerCombatAuthority Memory(Func<bool> qualified) =>
            ScenePlayerCombatAuthority.BufferedRuntimeAttributes(_ => { }, () => { }, _ => { }, () => { }, qualified);
        var f = new Fixture(combatAuthority: Memory(() => firstQualified));
        Require(f.World.TryCommitPlayerHealth(f.Player,
                _ => new ScenePersistedHealth<bool>(true, profile.CurrentHp, profile.MaxHp, profile), out _),
            "First periodic memory owner failed to publish its profile.");
        PlayerCombatCacheSnapshot.TryCreate(profile, out var defense);
        PlayerOffensiveCacheSnapshot.TryCreate(profile, out var offense);
        var second = f.World.RegisterPlayer(2, 2, new(0, 0), profile.CurrentHp, profile.MaxHp, profile.Level,
            defense, Memory(() => secondQualified), offense, attributeProfile: profile);
        var a = new CombatEffectEntity(f.Player.ActorId, f.Player.Token);
        var b = new CombatEffectEntity(second.ActorId, second.Token);
        var runtime = new CandidateCombatEffectRuntime(_ => new(hot, null), (_, _, _) => null, _ => 0);
        runtime.RegisterOwner(a, SceneKnownEnchantState.KnownEmpty);
        runtime.RegisterOwner(b, SceneKnownEnchantState.KnownEmpty);
        CandidateEffectBatchProposal GrantBoth() => runtime.PrepareBatch(
            [new(hot.Definition.EffectId, a, a, 1, 1, 20), new(hot.Definition.EffectId, b, b, 1, 1, 20)],
            f.World.Snapshot().Elapsed);
        uint Hp(CombatEffectEntity owner) => f.World.Snapshot().Actors.Single(p => p.ActorId == owner.ActorId).CurrentHp;
        Require(f.World.TryCommitCombatEffectState(GrantBoth()), "Initial two-owner HOT failed.");
        var beforeA = Hp(a); var beforeB = Hp(b);
        secondQualified = false;
        Require(!f.World.TryCommitCombatEffectState(GrantBoth()) && Hp(a) == beforeA && Hp(b) == beforeB
            && runtime.Snapshot(a).Single().Stack == 1 && runtime.Snapshot(b).Single().Stack == 1,
            "A failed later owner partially committed an earlier owner's HOT/stack.");
        secondQualified = true;
        Require(f.World.TryCommitCombatEffectState(GrantBoth()) && Hp(a) > beforeA && Hp(b) > beforeB
            && Hp(a) - beforeA == Hp(b) - beforeB,
            "One proposal could not atomically refresh and heal two memory owners.");
        var acceptedA = Hp(a); var acceptedB = Hp(b);
        firstQualified = false;
        f.Clock.Advance(TimeSpan.FromSeconds(1));
        var tick = f.World.Snapshot();
        Require(tick.Actors.Single(p => p.ActorId == a.ActorId).CurrentHp == acceptedA
            && tick.Actors.Single(p => p.ActorId == b.ActorId).CurrentHp > acceptedB
            && f.World.ReadCombatEffectFaults().Any(fault => fault.Owners.SequenceEqual([a])),
            "An unqualified clock owner froze another player's independent HOT.");
        f.Clock.Advance(TimeSpan.FromSeconds(1)); _ = f.World.Snapshot();
        Require(runtime.Snapshot(b).Count == 0 && runtime.Snapshot(a).Count == 1,
            "An isolated clock stopped another player's final tick/expiry.");
        firstQualified = true;
        Require(f.World.TryCommitCombatEffectState(runtime.PrepareRemoval(a, [hot.Definition.EffectId])),
            "An isolated owner's explicit effect cleanup could not recover.");

        var durableWrites = 0;
        var legacy = new Fixture(combatAuthority: Memory(() => true));
        Require(legacy.World.TryCommitPlayerHealth(legacy.Player,
                _ => new ScenePersistedHealth<bool>(true, profile.CurrentHp, profile.MaxHp, profile), out _),
            "Mixed-authority first profile unavailable.");
        var legacyPlayer = legacy.World.RegisterPlayer(2, 2, new(0, 0), profile.CurrentHp, profile.MaxHp,
            profile.Level, defense, ScenePlayerCombatAuthority.QualifiedRuntimeAttributes((_, actor, hp) =>
            { durableWrites++; return new(true, hp, actor.MaxHp); }), offense, attributeProfile: profile);
        var memoryOwner = new CombatEffectEntity(legacy.Player.ActorId, legacy.Player.Token);
        var durableOwner = new CombatEffectEntity(legacyPlayer.ActorId, legacyPlayer.Token);
        var mixed = new CandidateCombatEffectRuntime(_ => new(hot, null), (_, _, _) => null, _ => 0);
        mixed.RegisterOwner(memoryOwner, SceneKnownEnchantState.KnownEmpty);
        mixed.RegisterOwner(durableOwner, SceneKnownEnchantState.KnownEmpty);
        CandidateEffectBatchProposal MixedGrant() => mixed.PrepareBatch(
            [new(hot.Definition.EffectId, memoryOwner, memoryOwner, 1, 1, 20),
                new(hot.Definition.EffectId, durableOwner, durableOwner, 1, 1, 20)], legacy.World.Snapshot().Elapsed);
        Require(legacy.World.TryCommitCombatEffectState(MixedGrant()), "Mixed-authority initial grant failed.");
        Require(!legacy.World.TryCommitCombatEffectState(MixedGrant()) && durableWrites == 0
            && mixed.Snapshot(memoryOwner).Single().Stack == 1 && mixed.Snapshot(durableOwner).Single().Stack == 1,
            "Multiple independent durable authorities were treated as an atomic memory batch.");

        bool busy = false;
        var random = new PeriodicRandom();
        var deferred = new Fixture(combatRandom: random,
            combatAuthority: ScenePlayerCombatAuthority.QualifiedRuntimeAttributes((_, actor, hp) =>
            {
                if (busy) throw new SqliteException("isolated periodic busy", 5);
                return new(true, hp, actor.MaxHp);
            }));
        Require(deferred.World.TryCommitPlayerHealth(deferred.Player,
                _ => new ScenePersistedHealth<bool>(true, profile.CurrentHp, profile.MaxHp, profile), out _),
            "Deferred periodic owner profile unavailable.");
        var independent = deferred.World.RegisterPlayer(2, 2, new(0, 0), profile.CurrentHp, profile.MaxHp,
            profile.Level, defense, Memory(() => true), offense, attributeProfile: profile);
        var pendingOwner = new CombatEffectEntity(deferred.Player.ActorId, deferred.Player.Token);
        var independentOwner = new CombatEffectEntity(independent.ActorId, independent.Token);
        var held = new CandidateCombatEffectRuntime(_ => new(hot, null), (_, _, _) => null, _ => 0);
        held.RegisterOwner(pendingOwner, SceneKnownEnchantState.KnownEmpty);
        held.RegisterOwner(independentOwner, SceneKnownEnchantState.KnownEmpty);
        Require(deferred.World.TryCommitCombatEffectState(held.PrepareBatch(
            [new(hot.Definition.EffectId, pendingOwner, pendingOwner, 1, 1, 10),
                new(hot.Definition.EffectId, independentOwner, independentOwner, 1, 1, 10)], TimeSpan.Zero)),
            "Deferred periodic setup failed.");
        busy = true; deferred.Clock.Advance(TimeSpan.FromSeconds(1));
        var independentTick = deferred.World.Snapshot();
        Require(independentTick.Actors.Single(p => p.ActorId == pendingOwner.ActorId).CurrentHp == profile.CurrentHp
            && independentTick.Actors.Single(p => p.ActorId == independentOwner.ActorId).CurrentHp > profile.CurrentHp
            && held.Snapshot(pendingOwner).Count == 1 && held.Snapshot(independentOwner).Count == 0,
            "A pending durable HP receipt blocked an unrelated memory clock.");
        var rolls = random.Calls;
        busy = false; var retry = deferred.World.Snapshot();
        Require(retry.Actors.Single(p => p.ActorId == pendingOwner.ActorId).CurrentHp ==
                retry.Actors.Single(p => p.ActorId == independentOwner.ActorId).CurrentHp
            && held.Snapshot(pendingOwner).Count == 0 && random.Calls == rolls,
            "Reserved periodic retry rerolled, lost the independent commit or repeated health.");
    }
}
