using Impact.Server.Domain;

// Pure scene-memory reproduction of a zero-time command carrier and its
// separately finite prop. No account, service, PG, native client or ID fixture.
internal static class FixedEmitterAdmissionLifetimeTests
{
    private const uint Carrier = 900501, Removal = 900502;

    public static Task Run()
    {
        FreshFiniteEmitterSurvivesProposalAndRebase();
        DependentPetRetainsItsParentDeadlineGate();
        RemovedOrUnqualifiedEmitterCannotUseAdmission();
        return Task.CompletedTask;
    }

    private static void FreshFiniteEmitterSurvivesProposalAndRebase()
    {
        var scenario = new Scenario(ownedPet: false);
        var proposal = scenario.Prepare(0);
        Require(proposal.Result.Accepted && proposal.Result.WorldActions.Count == 1,
            "Fresh zero-time fixed carrier was mistaken for an expired lifetime-owning Buff: " + proposal.Result.Reason);
        var command = (CandidateEffectSummonCommand)proposal.Result.WorldActions.Single().Command;
        Require(command.LifetimeTenths == 60 && command.SourceEffectId == Carrier
            && command.SourceInstanceId is { } source
            && proposal.Result.Transitions.Any(t => t.Owner == scenario.Target
                && t.Change.Kind == CandidateEffectChangeKind.Added && t.Change.Before.InstanceId == source),
            "Explicit finite prop lifetime or exact current carrier identity was lost.");
        Require(scenario.Runtime.Snapshot(scenario.Target).Count == 0,
            "Preparation published its detached carrier before the scene commit.");
        using var reservation = proposal.ReserveStorage?.Invoke();
        var rebased = reservation?.Rebase();
        Require(rebased is { Result.Accepted: true } && rebased.Result.WorldActions.Single().Command == command,
            "The common storage rebase lost the exact admitted carrier or repeated its summon command.");

        // The ordinary nonzero parent path remains supported as well.
        var finite = new Scenario(ownedPet: false).Prepare(10);
        Require(finite.Result.Accepted && finite.Result.WorldActions.Count == 1,
            "An ordinary live finite source was rejected by the zero-time admission repair.");
    }

    private static void DependentPetRetainsItsParentDeadlineGate()
    {
        var zero = new Scenario(ownedPet: true).Prepare(0);
        Require(!zero.Result.Accepted && zero.Result.Reason?.StartsWith("owned-summon-final-source-retired/") == true
            && zero.Result.WorldActions.Count == 0,
            "An ordinary owned pet acquired the independent fixed-prop lifetime permission.");
        var live = new Scenario(ownedPet: true).Prepare(10);
        Require(live.Result.Accepted && live.Result.WorldActions.Count == 1,
            "A genuinely live dependent pet source stopped qualifying.");
    }

    private static void RemovedOrUnqualifiedEmitterCannotUseAdmission()
    {
        var scenario = new Scenario(ownedPet: false);
        var removed = scenario.Prepare(0, removeAfterAdmission: true);
        Require(!removed.Result.Accepted && removed.Result.Reason?.StartsWith("owned-summon-final-source-retired/") == true
            && removed.Result.WorldActions.Count == 0 && scenario.Runtime.Snapshot(scenario.Target).Count == 0,
            "An explicitly removed source survived by citing an earlier admission transition.");
        var incomplete = new Scenario(ownedPet: false, completeEmitterProfile: false).Prepare(0);
        Require(!incomplete.Result.Accepted && incomplete.Result.WorldActions.Count == 0,
            "An unqualified emitter profile acquired a zero-time carrier permission.");
    }

    private sealed class Scenario
    {
        internal CandidateCombatEffectRuntime Runtime { get; }
        internal CombatEffectEntity Caster { get; }
        internal CombatEffectEntity Target { get; }
        private readonly TimeSpan at = TimeSpan.FromSeconds(5);

        internal Scenario(bool ownedPet, bool completeEmitterProfile = true)
        {
            var world = new SharedSceneInstance(new("fixed-emitter-admission"), [], new Clock());
            world.UseScheduledSnapshots();
            var profile = CharacterInitialProfile.Create(4);
            var core = PlayerCombatAttributeCore.FromProfile(profile);
            ScenePlayerLease Register(uint id) => world.RegisterPlayer(id, id, new(0, 0), profile.CurrentHp,
                profile.MaxHp, profile.Level, core.Defensive, offensiveCache: core.Offensive);
            var source = Register(1); var target = Register(2);
            Caster = new(source.ActorId, source.Token); Target = new(target.ActorId, target.Token);
            var biology = new SceneBiologyDefinition(60001, "finite-prop", null, "", [], 1, 1);
            var emitter = new SceneMonsterSkillProfile(biology.ClientId, 0, [],
                new Dictionary<ushort, SceneMonsterSkillAction>(), null, null, [])
                { BirthEffectEmitterOnly = completeEmitterProfile };
            var summon = new CandidateEffectSummonCommand(1, biology, 1, 60, false)
            {
                SourceEffectId = Carrier, FixedEmitterProfile = ownedPet ? null : emitter,
                OwnedType = ownedPet ? (ushort)9 : (ushort)0,
                UseCharacterLevel = false,
                ResolveOwnedDefinition = ownedPet ? (_, _) => biology : null
            };
            var macro = new CurrentCombatEffectMacro(1, ownedPet ? 2077u : 1070u, [],
                new(ownedPet ? 2077u : 1070u, []));
            var programs = new Dictionary<uint, CandidateCombatEffectProgram>
            {
                [Carrier] = Program(Carrier, [macro], [summon]),
                [Removal] = Program(Removal, [], [new CandidateEffectRemoveCommand(1, [Carrier])])
            };
            Runtime = new(id => programs.TryGetValue(id, out var program) ? new(program, null) : new(null, "missing-test-program"),
                (_, _, _) => null, _ => 0);
            Require(world.TryCommitCombatEffectState(Runtime.PrepareOwnerRegistrations(new[] { Caster, Target }
                .Select(entity => new CandidateEffectOwnerRegistration(entity, SceneKnownEnchantState.KnownEmpty,
                    CandidateEffectControlSnapshot.KnownEmpty))))
                && world.RegisterPlayerProfession(source, Runtime, 4), "Exact scene/runtime owner binding failed.");
        }

        internal CandidateEffectBatchProposal Prepare(int duration, bool removeAfterAdmission = false)
        {
            var inputs = new List<CandidateCombatEffectApplication> { new(Carrier, Caster, Target, 1, 1, duration) };
            if (removeAfterAdmission) inputs.Add(new(Removal, Caster, Target, 1, 1, -1));
            return Runtime.PrepareBatch(inputs, at);
        }

        private static CandidateCombatEffectProgram Program(uint id, IReadOnlyList<CurrentCombatEffectMacro> macros,
            IReadOnlyList<CandidateEffectOnceCommand> once)
            => new(new(id, id.ToString(), 1, 1, 0, 0, 0, 0, 1, macros, [], 0, 0,
                new('a', 64), new('b', 64), Enumerable.Repeat("", 63).ToArray()), [], [], once, []);
    }

    private sealed class Clock : TimeProvider
    {
        public override long TimestampFrequency => TimeSpan.TicksPerSecond;
        public override long GetTimestamp() => 0;
    }

    private static void Require(bool condition, string message)
    { if (!condition) throw new InvalidOperationException(message); }
}
