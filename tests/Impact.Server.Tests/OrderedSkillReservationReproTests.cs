using System.Reflection;
using Impact.Server.Domain;
using Impact.Server.Persistence.ClientData;

internal static class OrderedSkillReservationReproTests
{
    internal static void Run(ClientResourceCatalog resources)
    {
        DirectParticipant(resources);
        IndirectParticipant(resources);
        EmptyKeepingCut(resources);
        TrueStale(resources);
        ReplayBoundaries();
    }
    private static SelfSpellHitSourceTests.Fixture Fixture(ClientResourceCatalog resources, CountingRandom random)
        => new(resources, false, 1, 1, random);
    private static CombatEffectEntity Target(SelfSpellHitSourceTests.Fixture f)
        => f.Runtime.RegisteredOwners.Single(entity => entity.ActorId == f.Target.ActorId);
    private static IDisposable Hold(SelfSpellHitSourceTests.Fixture f, CombatEffectEntity owner)
    {
        var proposal = f.Runtime.PrepareBatch([new(121034, owner, owner, 1, 1, 100)], f.World.Snapshot().Elapsed);
        Require(proposal.Result.Accepted && proposal.CanCommit, "Actual current marker reservation could not prepare.");
        var reserve = (Func<CandidateEffectCommitReservation?>)typeof(CandidateEffectBatchProposal)
            .GetProperty("ReserveStorage", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(proposal)!;
        return reserve() ?? throw new InvalidOperationException("Actual effect participant reservation did not install.");
    }
    private static ScenePlayerTargetSkillPlan Cast(SelfSpellHitSourceTests.Fixture f, ScenePlayerTargetSkillProfile profile, Action resource)
    {
        Require(f.World.TryGetBiologyCombatTarget(f.Player, f.Target.ActorId, out var target), "Actual primary disappeared.");
        var error = f.World.TryBeginPlayerTargetSkill(f.Player, target!, f.Scene.CombatProfiles[47941].Attributes,
            profile, () => { resource(); return new(true); }, out var plan);
        Require(error is null && plan is not null, "Actual current ordered cast refused: " + error);
        return plan!;
    }
    private static uint Hp(SelfSpellHitSourceTests.Fixture f, uint actor)
        => f.World.Snapshot().Actors.Single(value => value.ActorId == actor).CurrentHp;
    private static void DirectParticipant(ClientResourceCatalog resources)
    {
        var random = new CountingRandom(); var f = Fixture(resources, random);
        var profile = f.Prepare(51801, false); var resourcesAccepted = 0;
        var plan = Cast(f, profile, () => resourcesAccepted++);
        var beforeHp = Hp(f, f.Target.ActorId); var beforeDraws = random.Calls;
        using (Hold(f, Target(f)))
        {
            for (var tick = 0; tick < 100; tick++) f.Step(10);
            Require(!f.HasCut(plan) && Hp(f, f.Target.ActorId) == beforeHp && random.Calls == beforeDraws
                && resourcesAccepted == 1 && f.Runtime.Snapshot(Target(f)).Count == 0,
                "A directly held effect participant consumed RNG, HP, effects or repeated resources.");
            f.AssertNoFaults();
            // This independent actor can still make a committed scene change.
            var other = f.Scene.SpawnTemporaryBiology(f.Player,
                new ClientSceneCatalog(resources.DatabasePath, resources.GameSha256, resources.PackageIndexSha256).GetBiologyDefinition(47941), 1).Single();
            Require(f.World.TryDamage(f.Player, other.ActorId, 1, 100).Change is { ActualDamage: 1 },
                "A's exact held participant blocked an unrelated live target.");
        }
        for (var tick = 0; tick < 300; tick++) f.Step(10);
        var cuts = f.World.Snapshot().PlayerSkillEvents!.Where(value => value.Plan.CastId == plan.CastId
            && value.Kind == SceneOrdinaryCombatEventKind.CutCommitted).ToArray();
        Require(cuts.Length == profile.HitOffsets.Count && cuts.Sum(value => (long)(value.HealthChange?.ActualDamage ?? 0)) > 0
            && resourcesAccepted == 1 && cuts.All(value => value.Plan.CastId == plan.CastId),
            "Releasing the actual reservation lost, replayed or recast the original admitted cuts.");
        f.AssertNoFaults();
        Console.WriteLine("ORDERED RESERVATION direct current51801: accepted once, held participant waits without RNG/HP/Buff/cancel, unrelated target progresses, original cast resumes exactly once.");
    }
    private static void IndirectParticipant(ClientResourceCatalog resources)
    {
        var random = new CountingRandom(); var f = Fixture(resources, random);
        var extra = f.Scene.SpawnTemporaryBiology(f.Player,
            new ClientSceneCatalog(resources.DatabasePath, resources.GameSha256, resources.PackageIndexSha256).GetBiologyDefinition(47941), 1).Single();
        var baseProfile = f.Prepare(51801, false);
        var indirect = f.Runtime.RegisteredOwners.Single(entity => entity.ActorId == extra.ActorId);
        var adapter = baseProfile.OrderedEffects!;
        var profile = baseProfile with { OrderedEffects = adapter with { ResolveApplications = (context, execution) =>
        {
            // A real child graph can reach a participant beyond the direct
            // primary. Stage an actual current pure attribute root there.
            Require(execution.ApplyBatch([new(121034, indirect, indirect, 1, 1, 100)]).Accepted,
                "The staged indirect participant root failed.");
            return adapter.ResolveApplications(context, execution);
        } } };
        var resourcesAccepted = 0; var plan = Cast(f, profile, () => resourcesAccepted++);
        var beforeHp = Hp(f, f.Target.ActorId); var initialDraws = random.Calls;
        using (Hold(f, indirect))
        {
            for (var tick = 0; tick < 100; tick++) f.Step(10);
            var fixedDraws = random.Calls;
            Require(fixedDraws > initialDraws && !f.HasCut(plan) && Hp(f, f.Target.ActorId) == beforeHp
                && f.Runtime.Snapshot(indirect).Count == 0 && resourcesAccepted == 1,
                "An indirectly held graph leaked effects/HP or failed to capture its first decisions.");
            for (var tick = 0; tick < 100; tick++) f.Step(10);
            Require(random.Calls == fixedDraws && !f.HasCut(plan) && resourcesAccepted == 1,
                "Repeated same-cut deferral redrew random decisions or repeated cast resources.");
            Require(f.World.TryDamage(f.Player, f.Target.ActorId, 17, 100).Change is { ActualDamage: 17 },
                "Independent committed HP could not advance while the indirect effect owner was held.");
            f.AssertNoFaults();
        }
        for (var tick = 0; tick < 300; tick++) f.Step(10);
        var cuts = f.World.Snapshot().PlayerSkillEvents!.Where(value => value.Plan.CastId == plan.CastId
            && value.Kind == SceneOrdinaryCombatEventKind.CutCommitted).ToArray();
        Require(cuts.Length == profile.HitOffsets.Count && cuts[0].HealthChange!.BeforeHp <= beforeHp - 17
            && resourcesAccepted == 1 && f.Runtime.Snapshot(indirect).Any(value => value.Definition.EffectId == 121034),
            "Released indirect cut failed to requalify current HP or publish its one actual graph.");
        f.AssertNoFaults();
        Console.WriteLine("ORDERED RESERVATION indirect graph: first RNG fixed, repeated waits do not redraw/publish, release requalifies newer HP and commits original cut once.");
    }
    private static void TrueStale(ClientResourceCatalog resources)
    {
        var random = new CountingRandom(); var f = Fixture(resources, random); var baseProfile = f.Prepare(51801, false);
        var adapter = baseProfile.OrderedEffects!; var changed = false;
        var profile = baseProfile with { OrderedEffects = adapter with { ResolveApplications = (context, execution) =>
        {
            var applications = adapter.ResolveApplications(context, execution);
            if (!changed)
            {
                changed = true;
                var revision = typeof(CandidateCombatEffectRuntime).GetField("revision", BindingFlags.Instance | BindingFlags.NonPublic)!;
                revision.SetValue(f.Runtime, checked((long)revision.GetValue(f.Runtime)! + 1));
            }
            return applications;
        } } };
        var accepted = 0; var hp = Hp(f, f.Target.ActorId); var plan = Cast(f, profile, () => accepted++);
        for (var tick = 0; tick < 100; tick++) f.Step(10);
        Require(!f.HasCut(plan) && Hp(f, f.Target.ActorId) == hp && accepted == 1
            && f.World.ReadPlayerTargetSkillFaults().Count == 1
            && f.World.ReadPlayerTargetSkillFaults().Single().Reason.Contains("effect-execution-stale", StringComparison.Ordinal),
            "A genuine changed execution revision was silently retried as a temporary reservation.");
        Console.WriteLine("ORDERED RESERVATION negative: genuine revision staleness still rejects before HP/effect publication.");
    }
    private static void EmptyKeepingCut(ClientResourceCatalog resources)
    {
        var random = new CountingRandom(); var f = new SelfSpellHitSourceTests.Fixture(resources, false, combatRandom: random);
        var core = PlayerCombatAttributeCore.FromProfile(f.Profile);
        var friend = f.World.RegisterPlayer(77, 77, new(f.Target.Position.X + 1, f.Target.Position.Y + 1),
            f.Profile.CurrentHp, f.Profile.MaxHp, f.Profile.Level, core.Defensive,
            ScenePlayerCombatAuthority.BufferedRuntimeAttributes(_ => { }, () => { }), core.Offensive, attributeProfile: f.Profile);
        Require(f.World.TryPrepareSpellParticipants(friend, f.Runtime, out _), "Keeping indirect friend did not join the real runtime.");
        var indirect = new CombatEffectEntity(friend.ActorId, friend.Token);
        var baseProfile = f.Prepare(52555, false); var adapter = baseProfile.OrderedEffects!;
        Require(baseProfile.KeepingArea, "The current Whip fixture lost its actual keeping area.");
        var profile = baseProfile with { OrderedEffects = adapter with { ResolveApplications = (context, execution) =>
        {
            Require(execution.ApplyBatch([new(121034, indirect, indirect, 1, 1, 100)]).Accepted,
                "Keeping indirect stage failed.");
            return adapter.ResolveApplications(context, execution);
        } } };
        var accepted = 0; var plan = Cast(f, profile, () => accepted++);
        using (Hold(f, indirect))
        {
            // Current motion can commit earlier non-EffectKey damage slices.
            // Find the particular effect cut that reaches the held child,
            // then verify that exact cut, not the whole earlier cast prefix.
            for (var tick = 0; tick < 200
                && Pending(f).GetType().GetProperty("OrderedRandomReplay")!.GetValue(Pending(f)) is null; tick++) f.Step(10);
            var pending = Pending(f);
            var replay = pending.GetType().GetProperty("OrderedRandomReplay")!.GetValue(pending);
            var slice = (int)pending.GetType().GetProperty("NextSlice")!.GetValue(pending)!;
            var cycle = (int)pending.GetType().GetProperty("KeepingCycle")!.GetValue(pending)!;
            Require(replay is not null, "Keeping fixture did not retain a genuinely blocked random cut: "
                + $"slice={slice}; cycle={cycle}; effectKeys={string.Join(',', profile.EffectKeys!)}; faults={f.FaultSummary}.");
            var heldHp = Hp(f, f.Target.ActorId); var heldDraws = random.Calls;
            var heldCuts = f.World.Snapshot().PlayerSkillEvents!.Count(value => value.Plan.CastId == plan.CastId
                && value.Kind == SceneOrdinaryCombatEventKind.CutCommitted);
            for (var tick = 0; tick < 20; tick++) f.Step(10);
            pending = Pending(f);
            Require(ReferenceEquals(replay, pending.GetType().GetProperty("OrderedRandomReplay")!.GetValue(pending))
                && (int)pending.GetType().GetProperty("NextSlice")!.GetValue(pending)! == slice
                && (int)pending.GetType().GetProperty("KeepingCycle")!.GetValue(pending)! == cycle
                && Hp(f, f.Target.ActorId) == heldHp && random.Calls == heldDraws
                && f.World.Snapshot().PlayerSkillEvents!.Count(value => value.Plan.CastId == plan.CastId
                    && value.Kind == SceneOrdinaryCombatEventKind.CutCommitted) == heldCuts
                && f.Runtime.Snapshot(indirect).All(value => value.Definition.EffectId != 121034),
                "The genuinely held keeping cut advanced, redrew or published HP/Buff before its reservation released.");
            Require(f.World.TryDamage(f.Player, f.Target.ActorId, Hp(f, f.Target.ActorId), 100).Change is { AfterHp: 0 },
                "Keeping primary could not leave the live recipient set.");
            f.Step(10);
            pending = Pending(f);
            Require(pending.GetType().GetProperty("OrderedRandomReplay")!.GetValue(pending) is null
                && ((int)pending.GetType().GetProperty("NextSlice")!.GetValue(pending)! != slice
                    || (int)pending.GetType().GetProperty("KeepingCycle")!.GetValue(pending)! != cycle),
                "A completed empty keeping cut carried its decisions into another cut or cycle.");
        }
        var fresh = f.Scene.SpawnTemporaryBiology(f.Player,
            new ClientSceneCatalog(resources.DatabasePath, resources.GameSha256, resources.PackageIndexSha256).GetBiologyDefinition(47941), 1).Single();
        var beforeDraws = random.Calls;
        for (var tick = 0; tick < 100; tick++) f.Step(10);
        Require(f.World.Snapshot().PlayerSkillEvents!.Any(value => value.Plan.CastId == plan.CastId
            && value.Plan.TargetActorId == fresh.ActorId && value.HealthChange?.ActualDamage > 0)
            && random.Calls > beforeDraws && accepted == 1,
            "A new keeping recipient/cut reused the previous empty cut's decisions or recast its resources.");
        f.AssertNoFaults();
        Console.WriteLine("ORDERED RESERVATION keeping empty cut: held child captures decisions, last victim departs, empty cut clears replay; fresh recipient gets fresh decisions in the same admitted cast.");
    }
    private static object Pending(SelfSpellHitSourceTests.Fixture f)
        => ((System.Collections.IDictionary)typeof(SharedSceneInstance).GetField("playerTargetSkills", BindingFlags.Instance | BindingFlags.NonPublic)!
            .GetValue(f.World)!)[f.Player] ?? throw new InvalidOperationException("Expected keeping cast was removed.");
    private static void ReplayBoundaries()
    {
        var calls = 0; var runtime = new CandidateCombatEffectRuntime(_ => new(null, "not used"), (_, _, _) => null,
            bound => { calls++; return 0; });
        var replay = new CandidateEffectRandomReplay();
        using (runtime.ReplayRandom(replay)) Require(runtime.BeginExecution(TimeSpan.Zero).Next(100) == 0, "Replay first draw failed.");
        using (runtime.ReplayRandom(replay)) Require(runtime.BeginExecution(TimeSpan.Zero).Next(100) == 0 && calls == 1, "Replay redrew.");
        try
        { using var scope = runtime.ReplayRandom(replay); runtime.BeginExecution(TimeSpan.Zero).Next(99); throw new InvalidOperationException("Changed domain accepted."); }
        catch (InvalidDataException error) { Require(error.Message == "effect-deferred-random-domain-changed", "Wrong domain diagnostic."); }
        Require(runtime.BeginExecution(TimeSpan.Zero).Next(99) == 0 && calls == 2, "Replay scope leaked into another actor/cut.");
        var keyed = new CandidateEffectRandomReplay(); var first = new CombatEffectEntity(1, Guid.NewGuid());
        var second = new CombatEffectEntity(2, Guid.NewGuid()); var replacement = first with { Incarnation = Guid.NewGuid() };
        var before = calls;
        using (runtime.ReplayRandom(keyed))
        { keyed.SelectRecipient(first); runtime.BeginExecution(TimeSpan.Zero).Next(100); keyed.SelectRecipient(second); runtime.BeginExecution(TimeSpan.Zero).Next(100); }
        using (runtime.ReplayRandom(keyed))
        {
            keyed.SelectRecipient(second); runtime.BeginExecution(TimeSpan.Zero).Next(100);
            keyed.SelectRecipient(replacement); runtime.BeginExecution(TimeSpan.Zero).Next(100);
        }
        Require(calls == before + 3, "A reordered/new-incarnation recipient inherited another actor's same-bound decision.");
        var bounded = new CandidateEffectRandomReplay();
        try
        { using var scope = runtime.ReplayRandom(bounded); var execution = runtime.BeginExecution(TimeSpan.Zero); for (var i = 0; i <= 4096; i++) execution.Next(100); throw new InvalidOperationException("Unbounded replay accepted."); }
        catch (InvalidDataException error) { Require(error.Message == "effect-deferred-random-budget-exceeded", "Wrong replay budget diagnostic."); }
        Console.WriteLine("ORDERED RESERVATION replay: bound changes reject, scope unwinds, reordered recipients retain only their own decisions, new incarnation/cut draws fresh, 4096-decision budget enforced.");
    }
    private sealed class CountingRandom : ICandidateOrdinaryMeleeRandom
    { internal int Calls; public int Next(int bound) { Calls++; return 0; } }
    private static void Require(bool value, string message) { if (!value) throw new InvalidOperationException(message); }
}
