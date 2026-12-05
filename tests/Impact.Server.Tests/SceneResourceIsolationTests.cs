using Impact.Server.Domain;
using Impact.Server.Persistence;
using Impact.Server.Persistence.ClientData;

internal static partial class SceneResourceIsolationTests
{
    // Registered for the concentrated test phase; no database fixture is needed.
    internal static async Task DurableState()
    {
        var f = new Fixture();
        using var entered = new ManualResetEventSlim(); using var release = new ManualResetEventSlim();
        SceneHealthCommit<int>? receipt = null;
        var work = Task.Run(() => f.World.TryCommitPlayerWeaponAttributes(f.First, (actor, furyPercent) =>
        {
            _ = f.World.CaptureCommittedPlayerEnchants(f.First);
            Require(f.World.CaptureCommittedPlayerBuffRemoval(f.First) is null, "No-removal progress invented a Buff capability.");
            entered.Set(); Require(release.Wait(TimeSpan.FromSeconds(10)), "Durable progress release timed out.");
            return new ScenePersistedHealth<int>(7, actor.CurrentHp, actor.MaxHp, f.Profile);
        }, out receipt));
        try
        {
            await Entered(entered);
            await Task.Run(() =>
            {
                Require(f.World.MovePlayer(f.Second, new(1, 0)), "Progress storage blocked another player's movement.");
                Require(f.Begin(f.Second, () => new(true), out _) is null && f.World.DispatchPlayerTargetSkills() == 1,
                    "Progress storage blocked another player's skill/impact.");
                f.DamageFirst(10);
            }).WaitAsync(TimeSpan.FromSeconds(2));
            Require(!work.IsCompleted, "The synthetic durable callback did not stay pending.");
        }
        finally { release.Set(); }
        Require(await work.WaitAsync(TimeSpan.FromSeconds(3)) && f.FirstHp == f.Profile.CurrentHp - 10
            && receipt!.AppliedProfile!.CurrentHp == f.FirstHp && receipt.ScenePublished,
            "Progress receipt overwrote incoming damage or published a stale HP profile.");

        var dead = new Fixture();
        using var healingEntered = new ManualResetEventSlim(); using var healingRelease = new ManualResetEventSlim();
        var healing = Task.Run(() => dead.World.TryCommitPlayerHealth(dead.First, actor =>
        {
            healingEntered.Set(); Require(healingRelease.Wait(TimeSpan.FromSeconds(10)), "Health release timed out.");
            return new ScenePersistedHealth<int>(9, actor.MaxHp, actor.MaxHp);
        }, out _));
        try
        {
            await Entered(healingEntered);
            await Task.Run(() =>
            {
                dead.DamageFirst(dead.Profile.MaxHp);
                Require(dead.World.MovePlayer(dead.Second, new(1, 0)), "Health storage blocked another player.");
            }).WaitAsync(TimeSpan.FromSeconds(2));
        }
        finally { healingRelease.Set(); }
        Require(await healing.WaitAsync(TimeSpan.FromSeconds(3)) && dead.FirstHp == 0,
            "A delayed healing receipt resurrected an actor killed during storage.");
    }

    internal static async Task Run()
    {
        await EquipmentAndIncomingDamage();
        await CastAndDeath();
        await ImpactAndCancellation();
        await OrdinaryWear();
        await LeaseReplacementAndFailure();
    }

    private static async Task EquipmentAndIncomingDamage()
    {
        var f = new Fixture();
        using var entered = new ManualResetEventSlim(); using var release = new ManualResetEventSlim();
        var work = Task.Run(() => f.World.TryCommitPlayerEquipment(f.First, (actor, _) =>
        {
            entered.Set(); Require(release.Wait(TimeSpan.FromSeconds(10)), "Equipment test release timed out.");
            return new ScenePersistedHealth<int>(1, f.Profile.CurrentHp, f.Profile.MaxHp, f.Profile);
        }, out _));
        try
        {
            await Entered(entered);
            await Task.Run(() =>
            {
                Require(f.World.MovePlayer(f.Second, new(1, 0)), "Equipment I/O blocked another player's movement.");
                Require(f.Begin(f.Second, () => new(true), out _) is null, "Equipment I/O blocked another player's skill.");
                Require(f.World.DispatchPlayerTargetSkills() == 1, "Equipment I/O blocked unrelated skill damage.");
                Require(f.Begin(f.First, () => throw new Exception("Duplicate resource callback"), out _)
                    == ScenePlayerTargetSkillError.SkillPending, "Same-player resource reservation was bypassed.");
                f.DamageFirst(10);
            }).WaitAsync(TimeSpan.FromSeconds(2));
            Require(!work.IsCompleted && f.FirstHp == f.Profile.CurrentHp - 10,
                "Equipment wait blocked incoming damage or bypassed persistence.");
        }
        finally { release.Set(); }
        Require(await work.WaitAsync(TimeSpan.FromSeconds(3)) && f.FirstHp == f.Profile.CurrentHp - 10,
            $"Equipment receipt overwrote combat HP observed during persistence: initial={f.Profile.CurrentHp}, actual={f.FirstHp}, max={f.Profile.MaxHp}.");
    }

    private static async Task CastAndDeath()
    {
        var f = new Fixture(); var calls = 0;
        using var entered = new ManualResetEventSlim(); using var release = new ManualResetEventSlim();
        var work = Task.Run(() => f.Begin(f.First, () =>
        {
            Interlocked.Increment(ref calls); entered.Set(); Require(release.Wait(TimeSpan.FromSeconds(10)), "Cast test timeout.");
            return new(true, f.Profile);
        }, out _));
        try
        {
            await Entered(entered);
            Require(!f.World.Snapshot().PlayerSkillEvents!.Any(e => e.Plan.Source == f.First),
                "Cast success was published before its transaction completed.");
            await Task.Run(() =>
            {
                f.DamageFirst(f.Profile.MaxHp);
                Require(f.Begin(f.Second, () => new(true), out _) is null && f.World.DispatchPlayerTargetSkills() == 1,
                    "A dying player's cast transaction blocked another player.");
            }).WaitAsync(TimeSpan.FromSeconds(2));
        }
        finally { release.Set(); }
        Require(await work.WaitAsync(TimeSpan.FromSeconds(3)) == ScenePlayerTargetSkillError.SourceDead
            && f.FirstHp == 0 && calls == 1,
            "A committed cast revived a dead player, launched stale damage or consumed twice.");
    }

    private static async Task ImpactAndCancellation()
    {
        var f = new Fixture(); var calls = 0;
        using var entered = new ManualResetEventSlim(); using var release = new ManualResetEventSlim();
        Require(f.World.TryBeginPlayerTargetSkill(f.First, f.Target, Fixture.TargetAttributes, f.Skill,
            () => new(true), out _, impactCommit: (_, _) =>
            {
                Interlocked.Increment(ref calls); entered.Set(); Require(release.Wait(TimeSpan.FromSeconds(10)), "Impact test timeout.");
                return new(true, f.Profile, f.Skill.Attacker, f.Skill.SourceCache);
            }) is null, "Impact fixture did not start.");
        var work = Task.Run(f.World.DispatchPlayerTargetSkills);
        try
        {
            await Entered(entered);
            await Task.Run(() =>
            {
                f.DamageFirst(f.Profile.MaxHp);
                Require(f.Begin(f.Second, () => new(true), out _) is null && f.World.DispatchPlayerTargetSkills() == 1,
                    "First-impact persistence blocked another player's hit.");
                Require(calls == 1, "Concurrent dispatch consumed first-hit resources twice.");
            }).WaitAsync(TimeSpan.FromSeconds(2));
        }
        finally { release.Set(); }
        Require(await work.WaitAsync(TimeSpan.FromSeconds(3)) == 0 && f.FirstHp == 0 && calls == 1,
            "A cancelled first hit consumed twice, revived its source or committed damage.");
        Require(f.World.Snapshot().PlayerSkillEvents!.Any(e => e.Plan.Source == f.First
            && e.Kind == SceneOrdinaryCombatEventKind.ResourcesCommitted), "Interrupted hit lost its resource publication exit.");
    }

    private static async Task OrdinaryWear()
    {
        var f = new Fixture(); var calls = 0;
        using var entered = new ManualResetEventSlim(); using var release = new ManualResetEventSlim();
        var keys = new[] { new MotionTextKeyDefinition(0, "hit", "synthetic", 1, []),
            new MotionTextKeyDefinition(1, "end", "synthetic", 2, []) };
        var timeline = new MotionTimelineDefinition("synthetic", 1020, 2, "synthetic", "synthetic", 1,
            [], keys, "synthetic", "synthetic", 1, "synthetic", "synthetic");
        var slices = CandidateOrdinaryAttackTiming.CreateSlices(new(0, 0, 0, 20, 20), timeline, TimeSpan.Zero,
            CandidateMotionTimeQuantization.TruncateCurrentSecondsToV15Tenths);
        var ordinary = new ScenePlayerOrdinaryAttackProfile(new(1, 190, 4, 100, 0, 0, 0), slices,
            20, 10, "synthetic-qualified", f.Skill.SourceCache);
        var work = Task.Run(() => f.World.TryBeginPlayerOrdinaryAttack(f.First, f.Target, Fixture.TargetAttributes,
            ordinary, () => new(true), out _, attackResources: () =>
            {
                Interlocked.Increment(ref calls); entered.Set(); Require(release.Wait(TimeSpan.FromSeconds(10)), "Ordinary test timeout.");
                return new(true, f.Profile, Attacker: ordinary.Attacker, SourceCache: ordinary.SourceCache);
            }));
        try
        {
            await Entered(entered);
            await Task.Run(() =>
            {
                f.DamageFirst(10);
                Require(f.Begin(f.Second, () => new(true), out _) is null && f.World.DispatchPlayerTargetSkills() == 1,
                    "Ordinary durability blocked another player's skill.");
            }).WaitAsync(TimeSpan.FromSeconds(2));
        }
        finally { release.Set(); }
        Require(await work.WaitAsync(TimeSpan.FromSeconds(3)) is null && calls == 1 && f.FirstHp == f.Profile.CurrentHp - 10,
            "Ordinary durability replaced newer HP or committed twice.");
    }

    private static async Task LeaseReplacementAndFailure()
    {
        var f = new Fixture();
        using var entered = new ManualResetEventSlim(); using var release = new ManualResetEventSlim();
        SceneHealthCommit<int>? receipt = null;
        int commits = 0;
        var work = Task.Run(() => f.World.TryCommitPlayerEquipment(f.First, (_, _) =>
        {
            entered.Set(); Require(release.Wait(TimeSpan.FromSeconds(10)), "Lease test timeout.");
            Interlocked.Increment(ref commits);
            return new ScenePersistedHealth<int>(1, f.Profile.CurrentHp, f.Profile.MaxHp, f.Profile);
        }, out receipt));
        ScenePlayerLease replacement;
        try
        {
            await Entered(entered);
            replacement = await Task.Run(() =>
            {
                Require(f.World.DetachPlayer(f.First), "Could not detach pending resource lease.");
                return f.World.RegisterPlayer(f.First.ActorId, 1, new(0, 0), 17, f.Profile.MaxHp,
                    offensiveCache: f.Skill.SourceCache);
            }).WaitAsync(TimeSpan.FromSeconds(2));
        }
        finally { release.Set(); }
        Require(await work.WaitAsync(TimeSpan.FromSeconds(3)) && receipt is { Result: 1, ScenePublished: false }
            && commits == 1 && f.World.TrySnapshot(replacement, out var observed) && observed.Player.CurrentHp == 17,
            "Detached lease must retain one committed receipt without publishing into its replacement.");
        try
        {
            f.World.TryCommitPlayerEquipment<int>(replacement, (_, _) => throw new InvalidDataException("transaction rejected"), out _);
            throw new Exception("Rejected transaction succeeded.");
        }
        catch (InvalidDataException) { }
        Require(f.World.TryCommitPlayerEquipment(replacement, (_, _) => new ScenePersistedHealth<int>(2,
            f.Profile.CurrentHp, f.Profile.MaxHp, f.Profile), out _) && f.World.MovePlayer(f.Second, new(2, 0)),
            "Failed transaction leaked a role reservation or scene lock.");
    }

    internal static async Task SqliteAssets()
    {
        using var directory = new SqliteTestDirectory("scene-resource-assets");
        await VerifyAssets(Path.Combine(directory.Path, "business.db")); directory.Complete();
    }

    internal static async Task VerifyAssets(BusinessDatabaseTarget target)
    {
        const string source = "work/runtime/sqlite/impact_client_18_0_1_58.db";
        const string index = "0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388";
        var resources = new ClientResourceCatalog(source, PlayerCombatCacheSnapshot.ClientSha256, index);
        var items = new ClientItemCatalog(new ClientDataCatalog(source, PlayerCombatCacheSnapshot.ClientSha256, index), resources);
        var weapons = new ClientMainWeaponCatalog(resources, new ClientMainWeaponStrengtheningAdapter(resources, items.GetItem));
        var characters = new CharacterStore(target); characters.Initialize();
        var account = characters.GetOrCreateLocalAccount(DevelopmentDatabaseTestFixture.QualifyAccount("scene-resource-isolation"));
        var character = characters.Create(account, 0, DevelopmentDatabaseTestFixture.Qualify("角色资源隔离"), 4, new byte[32]);
        new CharacterProgressStore(target).GetOrCreate(character);
        var inventory = new InventoryStore(target, items.GetItem);
        inventory.EnsureInitial(account, character.Id, "resource-isolation", [new(0, 30), new(1, 32, InventoryContainerKind.Equipment)],
            StarterInventory.ForClass(4).Select(e => new InitialInventoryItem(1, e.Slot, e.TemplateId, 1, e.BindFlags, e.Field58))
                .Append(new(1, 5, 10002, 1)).Append(new(0, 0, 10534, 2)).ToArray());
        var store = new PlayerWeaponResourceStore(target, weapons, durabilityDecrementPercent: 100);
        var equipment = store.Recalculate(account, character.Id);
        var f = new Fixture(equipment.Profile);
        using var entered = new ManualResetEventSlim(); using var release = new ManualResetEventSlim();
        using var db = target.IsPostgres ? BusinessDatabase.Open(target) : null;
        using var blocked = db?.BeginTransaction(); blocked?.LockCharacter(character.Id);
        PlayerWeaponResourceReceipt? receipt = null;
        var casts = Task.Run(() => f.Begin(f.First, () =>
        {
            entered.Set(); if (!target.IsPostgres) Require(release.Wait(TimeSpan.FromSeconds(10)), "SQLite asset release timeout.");
            receipt = store.CommitSnapshotSkill(account, character.Id, equipment, null, 4,
                p => f.World.ProjectPlayerCurrentHp(f.First, p), 10534);
            return new(true, receipt.Profile);
        }, out _));
        try
        {
            await Entered(entered);
            await Task.Run(() =>
            {
                Require(f.Begin(f.Second, () => new(true), out _) is null && f.World.DispatchPlayerTargetSkills() == 1,
                    "Asset SQL wait held the shared scene gate.");
                Require(!f.World.Snapshot().PlayerSkillEvents!.Any(e => e.Plan.Source == f.First),
                    "Asset cast published success before SQL commit.");
            }).WaitAsync(TimeSpan.FromSeconds(2));
            Require(!casts.IsCompleted, "Cast bypassed its required asset transaction.");
        }
        finally { blocked?.Rollback(); release.Set(); }
        Require(await casts.WaitAsync(TimeSpan.FromSeconds(15)) is null && receipt is not null
            && inventory.Get(account, character.Id).Items.Single(i => i.TemplateId == 10534).Quantity == 1,
            "Cast consumption did not persist exactly once.");
        equipment = store.ProjectSnapshot(receipt!.Profile, receipt.After);
        using var wearEntered = new ManualResetEventSlim(); using var wearRelease = new ManualResetEventSlim();
        using var wearDb = target.IsPostgres ? BusinessDatabase.Open(target) : null;
        using var wearBlock = wearDb?.BeginTransaction(); wearBlock?.LockCharacter(character.Id);
        PlayerWeaponResourceReceipt? worn = null; var random = new FixedRandom();
        var rebuild = Task.Run(() => f.World.TryCommitPlayerEquipment(f.First, (_, _) =>
        {
            wearEntered.Set(); if (!target.IsPostgres) Require(wearRelease.Wait(TimeSpan.FromSeconds(10)), "Wear test timeout.");
            worn = store.CommitSnapshotWear(account, character.Id, equipment, random, null, true, 4,
                p => f.World.ProjectPlayerCurrentHp(f.First, p));
            return new ScenePersistedHealth<int>(1, worn.Profile.CurrentHp, worn.Profile.MaxHp, worn.Profile);
        }, out _));
        try
        {
            await Entered(wearEntered);
            await Task.Run(() => Require(f.World.MovePlayer(f.Second, new(1, 0)), "Real wear SQL blocked unrelated movement."))
                .WaitAsync(TimeSpan.FromSeconds(2));
            Require(!rebuild.IsCompleted, "Wear bypassed its required transaction.");
        }
        finally { wearBlock?.Rollback(); wearRelease.Set(); }
        Require(await rebuild.WaitAsync(TimeSpan.FromSeconds(15)) && worn is { DurabilityChanged: true } && random.Calls == 1
            && inventory.Get(account, character.Id).Items.Single(i => i.TemplateId == 10002).Durability
                == equipment.Capability!.Weapon.Durability - 1, "Wear did not persist its single reserved draw.");
    }

    private static Task Entered(ManualResetEventSlim entered) => Task.Run(() =>
        Require(entered.Wait(TimeSpan.FromSeconds(5)), "Resource transaction did not enter its wait."));

    private sealed class Fixture
    {
        internal static readonly CandidatePlayerMeleeTarget TargetAttributes = new(1, 1, 0, 0);
        internal CharacterInitialProfile Profile { get; }
        internal SharedSceneInstance World { get; }
        internal ScenePlayerLease First { get; }
        internal ScenePlayerLease Second { get; }
        internal SceneBiologyCombatTarget Target { get; }
        internal ScenePlayerTargetSkillProfile Skill { get; }
        private readonly uint incoming;
        internal uint FirstHp => World.Snapshot().Actors.Single(a => a.ActorId == First.ActorId).CurrentHp;
        internal Fixture(CharacterInitialProfile? profile = null)
        {
            Profile = profile ?? CharacterInitialProfile.Create(4);
            Profile = Profile with { CurrentHp = Math.Min(Profile.CurrentHp, Profile.MaxHp) };
            Require(PlayerOffensiveCacheSnapshot.TryCreate(Profile, out var cache), "Offensive fixture unavailable.");
            var ai = new SceneOrdinaryAiProfile(2, 4, 2, .5f, 45,
                SceneOrdinaryAiGuardDefault.V15Ordinary45, SceneOrdinaryAiReturnPolicy.GroupNoneBirth,
                new(false, true, false, false, false));
            var targetDefinition = AutomaticCombatTestData.Definition() with
            {
                ClientId = 1, TemplateLevel = 1,
                CandidateCombat = AutomaticCombatTestData.Definition().CandidateCombat! with
                { BiologyClientId = 1, DefenceBaseRaw = 0 }
            };
            Require(SceneBiologyPlayerCombatProfile.TryCreate(targetDefinition, out var targetProfile, out _),
                "Target fixture must qualify its full shared combat attribute core.");
            World = new(new("resource-isolation"), [new(1, 1, new(0, 0), IsOffensiveTarget: true,
                InitialMaxHp: 10000) { TargetCombatProfile = targetProfile },
                new(2, 2, new(0, 0), IsOffensiveTarget: true, InitialMaxHp: 10000, AiProfile: ai)],
                combatRandom: new FixedRandom());
            First = World.RegisterPlayer(1, 1, new(0, 0), Profile.CurrentHp, Profile.MaxHp, offensiveCache: cache);
            Second = World.RegisterPlayer(2, 2, new(0, 0), Profile.CurrentHp, Profile.MaxHp, offensiveCache: cache);
            var snapshot = World.Snapshot();
            incoming = snapshot.Actors.Single(a => a.PlacementId == 2).ActorId;
            var victim = snapshot.Actors.Single(a => a.PlacementId == 1);
            Require(World.TryGetBiologyCombatTarget(First, victim.ActorId, out var target), "Target fixture unavailable.");
            Target = target!;
            var definition = new CurrentTargetedSkillDefinition(51501, 4, 2010, 11241, 10, 0, 10, 0, 0, 1,
                new(100, 0, 0, 0, 0, 0, 0, 0, 0), "synthetic-spell", "synthetic-formula", []) { Presentation = new(0, 0, 1) };
            Skill = new(definition, new(1, 1, 100, 0, 100, 0, 0), cache!, [TimeSpan.Zero], 1, 0, 10, "synthetic-qualified");
        }
        internal ScenePlayerTargetSkillError? Begin(ScenePlayerLease source, Func<ScenePlayerSkillResourceCommit> commit,
            out ScenePlayerTargetSkillPlan? plan) => World.TryBeginPlayerTargetSkill(source, Target, TargetAttributes, Skill, commit, out plan);
        internal void DamageFirst(uint damage)
        {
            Require(World.TryDamage(First, incoming, 1, 100).Accepted, "Incoming damage engagement failed.");
            Require(World.TryBeginOrdinaryAttack(incoming, First, [TimeSpan.Zero], out var plan) is null && plan is not null,
                "Incoming damage reservation failed.");
            Require(World.TryCommitOrdinaryAttackSlice(plan!, 0, damage,
                (_, _, max, hp) => new ScenePersistedHealth<int>(0, hp, max), out _) is null, "Incoming damage failed.");
        }
    }
    private sealed class FixedRandom : ICandidateOrdinaryMeleeRandom
    { internal int Calls; public int Next(int upperBound) { Interlocked.Increment(ref Calls); return 0; } }
    private static void Require(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
}
