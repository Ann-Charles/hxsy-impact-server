using Impact.Server.Domain;
using Impact.Server.Hosting;
using Impact.Server.Persistence.ClientData;

internal static class SelfSpellHitEventRiderTests
{
    internal static void Run(ClientResourceCatalog resources)
    {
        VerifyCurrentHeaderFamily(resources);
        VerifyAtomicInstallAndRejection(resources);
        VerifyActualAttackAndClocks(resources);
        VerifySourceWithdrawal(resources);
    }

    private static SelfSpellHitSourceTests.Fixture Fixture(ClientResourceCatalog resources)
        => new(resources, withRoadSource: false, classMask: 1, expertBranch: 1);
    private static TimeSpan At(SelfSpellHitSourceTests.Fixture f) => f.World.Snapshot().Elapsed;
    private static void Commit(SelfSpellHitSourceTests.Fixture f, CandidateEffectBatchProposal proposal)
        => Require(proposal.Result.Accepted && f.World.TryCommitCombatEffectState(proposal),
            "Event self rider proposal failed: " + proposal.Result.Reason);
    private static CandidateEffectBatchProposal Prepare(SelfSpellHitSourceTests.Fixture f)
        => f.Prepare(51804, self: true).SelfEffects!(At(f));

    private static void VerifyCurrentHeaderFamily(ClientResourceCatalog resources)
    {
        var definitions = new ClientCombatEffectCatalog(resources);
        var programs = new ClientCombatEffectProgramCatalog(definitions, new(resources));
        var program = programs.Get(51845).Program;
        Require(program is { Gaps.Count: 0, EventProgram.Trigger: 2 } &&
            (program.EventProgram.Program.Definition.Flags & 0x200) != 0
            && program.EventProgram.Program.Once.OfType<CandidateEffectTriggeredSpellCommand>().Any(),
            "The actual self event source lost its complete header or execution capability.");
        // This sibling proves the shared raw flag family only. Its ordinary
        //2182/2214 commands have independent consumers/gaps; do not claim its
        // complete gameplay merely because its event header is supported.
        var sibling = definitions.Get(11042).Definition!;
        var siblingProgram = programs.Get(11042).Program!;
        Console.WriteLine("SELF2215 EVENT sibling11042 retained full-program diagnostics: " + string.Join(';', siblingProgram.Gaps));
        var headerOnly = programs.CommandFactory.DecodeEventProgram(sibling with { Macros = [] });
        Require(headerOnly.Program.Definition.Flags == 0x1200 && (headerOnly.Program.Definition.Flags & 0x200) != 0,
            "The same current raw event header failed its isolated flag qualification.");
        var root = definitions.Get(51845).Definition!;
        Require(root.Kind == 1 && root.EventMacroSlots.SequenceEqual(new[] { 1 })
            && programs.Get(51845).Program!.EventProgram is { DurationTenths: 1, CooldownTenths: 30, Probability: 100 } value
            && value.Program.Definition is { Kind: 2, PeriodTenths: 1, Flags: 0x1200 },
            "Current event lifetime/period/cooldown or raw flags were normalized incorrectly.");
        var bad = root.RawFields.ToArray(); bad[48] = (0x1200 | 0x40000000).ToString(System.Globalization.CultureInfo.InvariantCulture);
        Require(programs.CommandFactory.Compile(root with { RawFields = bad }).Gaps.Count != 0,
            "Unknown event header flags were silently treated as a supported capability.");
        Console.WriteLine("SELF2215 EVENT header: current51845/11042 same flag family; existing0x200 repeat lifecycle retained; unknown flag rejected.");
    }

    private static void VerifyAtomicInstallAndRejection(ClientResourceCatalog resources)
    {
        var f = Fixture(resources);
        Require(f.Frame.CanCalculateCombat && f.Frame.Skills.HitEffects.Any(hit => hit.SpellGroup == 51804 && hit.EffectId == 51845 && hit.DurationTenths == 300)
            && f.Frame.Totals.SelectMany(total => total.Sources).Any(row => row.Source.Kind == AttributeSourceKind.Passive && row.EffectId == 50750),
            "The actual dual right60 frame omitted its real50750 self2215 grant.");
        var proposal = Prepare(f);
        Require(proposal.Result.Accepted && proposal.Result.Outcomes.Any(outcome => outcome.Application.EffectId == 51804 && outcome.Accepted)
            && proposal.Result.Outcomes.Any(outcome => outcome.Application.EffectId == 51845 && outcome.Accepted)
            && new uint[] { 51804, 120512, 51127, 51845 }.All(id => !f.Roots.Contains(id)),
            "Parent and exact event rider were not staged together without early publication: " + proposal.Result.Reason);
        var parent = proposal.Result.Outcomes.First(outcome => outcome.Application.EffectId == 51804).Application;
        var rider = proposal.Result.Outcomes.First(outcome => outcome.Application.EffectId == 51845).Application;
        var failed = f.Runtime.PrepareSelfAttributeBatch([parent, new(999999, f.Self, f.Self, 1, 1, 300)], [rider], At(f));
        Require(!failed.Result.Accepted && new uint[] { 51804, 120512, 51127, 51845 }.All(id => !f.Roots.Contains(id)),
            "A failed parent graph leaked part of the root or its event rider.");
        Commit(f, proposal);
        Require(new uint[] { 51804, 120512, 51127, 51845 }.All(f.Roots.Contains),
            "The full current parent/root graph or its bound event rider was lost.");
        Require(!proposal.TryCommit(() => { }), "The same event self proposal committed twice.");
        var target = f.Runtime.RegisteredOwners.Single(owner => owner.ActorId == f.Target.ActorId);
        var attack = new CandidateEffectAttackContext(f.Self, target, 100, CandidateOrdinaryMeleeOutcome.Hit, f.Target.CurrentHp);
        foreach (var negative in new[] { attack with { ResolvedDamage = 0 }, attack with { Outcome = CandidateOrdinaryMeleeOutcome.Miss },
            attack with { CanReceiveDamage = false }, attack with { HpAfter = 0 }, attack with { OutgoingProcDepth = 1 } })
        {
            var empty = f.Runtime.PrepareAttackMacros(negative, At(f));
            Require(empty.Result.Accepted && empty.Result.WorldActions.Count == 0 && empty.Result.Transitions.Count == 0,
                "A failed/Miss/zero-resolved/lethal/derived attack executed an outgoing event: " + empty.Result.Reason);
        }
        f.AssertNoFaults();
        Console.WriteLine("SELF2215 EVENT same proposal: actualDual right60/root51804+120512+51127+rider51845; rollback, one commit and negative post-hit gates passed.");
    }

    private static void VerifyActualAttackAndClocks(ClientResourceCatalog resources)
    {
        var f = Fixture(resources); Commit(f, Prepare(f));
        var rider = f.Runtime.Snapshot(f.Self).Single(instance => instance.Definition.EffectId == 51845);
        var keys = new HashSet<uint>();
        void Collect()
        {
            foreach (var field in f.World.Snapshot().GroundFields.Where(field => field.SkillId == 51812 && field.SourceActorId == f.Player.ActorId))
                keys.Add(field.Key);
        }
        void Step(int milliseconds)
        { for (var elapsed = 0; elapsed < milliseconds; elapsed += 10) { f.Step(10); Collect(); } }
        void Cast()
        {
            var executable = f.Prepare(51801, self: false);
            Require(f.World.TryGetBiologyCombatTarget(f.Player, f.Target.ActorId, out var target), "The actual event test target disappeared.");
            var error = f.World.TryBeginPlayerTargetSkill(f.Player, target!, f.Scene.CombatProfiles[47941].Attributes,
                executable, () => new(true), out _);
            Require(error is null, "The actual ordinary parent cast was refused: " + error);
        }
        Cast();
        for (var tick = 0; tick < 300 && keys.Count == 0; tick++) Step(10);
        Require(keys.Count == 1, "The first real parent hit did not produce exactly one current51812 field.");
        var targetOwner = f.Runtime.RegisteredOwners.Single(owner => owner.ActorId == f.Target.ActorId);
        var projection = f.Runtime.Snapshot(targetOwner).Single(instance => instance.Definition.EffectId == 51845);
        var eventProgram = f.Services.Effects.Programs.Get(51845).Program!.EventProgram!;
        var repeat = f.Runtime.PrepareBatch([new(51845, f.Self, targetOwner, projection.Level, 1, eventProgram.DurationTenths)
            { ProgramOverride = eventProgram.Program }], At(f));
        Require(repeat.Result.Accepted && repeat.Result.Outcomes.Single() is { Accepted: false, Reason: "effect-definition-rejects-repeat" }
            && repeat.Result.Transitions.Count == 0 && repeat.Result.WorldActions.Count == 0
            && f.Runtime.Snapshot(targetOwner).Any(instance => instance.InstanceId == projection.InstanceId),
            "Current0x200 failed to reject a repeated still-live event projection.");
        var firstAt = At(f);
        Step(1000);
        var childCuts = f.World.Snapshot().PlayerSkillEvents!.Where(cut => cut.Plan.Source == f.Player
            && cut.Plan.Profile.Definition.SkillId == 51812 && cut.Plan.TargetActorId == f.Target.ActorId
            && cut.HealthChange?.ActualDamage > 0).ToArray();
        Require(childCuts.Length > 0 && childCuts.All(cut => cut.Plan.OutgoingProcDepth == 1)
            && f.Runtime.Snapshot(targetOwner).All(instance => instance.InstanceId != projection.InstanceId)
            && keys.Count == 1, "Actual51812 damage, event projection expiry or nonrecursive outgoing depth failed.");
        var positive = new CandidateEffectAttackContext(f.Self, targetOwner, 100, CandidateOrdinaryMeleeOutcome.Hit,
            f.World.Snapshot().Actors.Single(actor => actor.ActorId == f.Target.ActorId).CurrentHp);
        var cooling = f.Runtime.PrepareAttackMacros(positive, At(f));
        Require(cooling.Result.Accepted && cooling.Result.WorldActions.Count == 0,
            "The event ignored its real three-second owner cooldown.");
        while (At(f) < firstAt + TimeSpan.FromMilliseconds(3100)) Step(10);
        Cast();
        for (var tick = 0; tick < 300 && keys.Count < 2; tick++) Step(10);
        Require(keys.Count == 2, "A real post-cooldown parent hit could not trigger again after event projection expiry.");
        while (At(f) <= rider.ExpiresAt!.Value + TimeSpan.FromSeconds(5)) Step(100);
        Require(!f.Roots.Contains(51845) && f.World.Snapshot().GroundFields.All(field => field.SkillId != 51812),
            "The temporary self source or its independently timed field did not expire.");
        var lastKeys = keys.Count;
        Cast(); Step(2500);
        Require(keys.Count == lastKeys, "An expired self event source created another triggered field.");
        f.AssertNoFaults();
        Console.WriteLine("SELF2215 EVENT actual attack: exact51812/source/target positive HP, one field per CD, short projection expiry, no derived recursion, retrigger after3s and full timed cleanup passed.");
    }

    private static void VerifySourceWithdrawal(ClientResourceCatalog resources)
    {
        var f = Fixture(resources); Commit(f, Prepare(f));
        var rider = f.Runtime.Snapshot(f.Self).Single(instance => instance.Definition.EffectId == 51845);
        var items = new ClientItemCatalog(new(resources.DatabasePath, resources.GameSha256, resources.PackageIndexSha256), resources);
        var strengthening = new ClientStrengtheningAttributeCatalog(resources, items.GetItem, new(resources));
        var removed = strengthening.Rebuild(f.Profile with { WeaponExpert = f.Profile.WeaponExpert with { SelectedBranch = -1 } }, f.Inventory).Profile;
        Require(f.World.TryCommitPlayerMemoryEquipment(f.Player, (_, _, scope) =>
        {
            var proposed = removed with { CurrentHp = scope.ProjectCurrentHp(removed) };
            scope.Commit(proposed, () => { });
            return new ScenePersistedHealth<bool>(true, proposed.CurrentHp, proposed.MaxHp, proposed);
        }, out _), "The actual expert withdrawal failed its common profile commit.");
        f.Step(100);
        Require(!f.Frame.Skills.HitEffects.Any(hit => hit.SpellGroup == 51804 && hit.EffectId == 51845),
            "Withdrawing the actual expert source retained its self-hit grant.");
        Commit(f, Prepare(f));
        var old = f.Runtime.Snapshot(f.Self).Single(instance => instance.Definition.EffectId == 51845);
        Require(old.InstanceId == rider.InstanceId && old.ExpiresAt == rider.ExpiresAt,
            "A withdrawn source reinstalled/refreshed the already granted timed event.");
        while (At(f) <= rider.ExpiresAt!.Value + TimeSpan.FromMilliseconds(100)) f.Step(100);
        Commit(f, Prepare(f));
        Require(!f.Roots.Contains(51845) && new uint[] { 51804, 120512, 51127 }.All(f.Roots.Contains),
            "Source withdrawal either re-granted the event or removed the ordinary legal self spell.");
        f.AssertNoFaults();
        Console.WriteLine("SELF2215 EVENT source withdrawal: no new grant/refresh; an already granted timed instance keeps its original deadline then expires; ordinary self spell remains legal.");
    }
    private static void Require(bool value, string message)
    { if (!value) throw new InvalidOperationException(message); }
}
