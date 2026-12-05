using Impact.Server.Domain;
using Impact.Server.Persistence.ClientData;

internal static partial class WeaponGemBusinessTests
{
    private static void VerifySharedEffects(ClientResourceCatalog resources)
    {
        var effects = new ClientCombatEffectCatalog(resources);
        var commands = new ClientEffectCommandFactory(effects, new(resources));
        var now = DateTimeOffset.UnixEpoch;
        foreach (var kind in new[] { AttributeSourceKind.Equipment, AttributeSourceKind.Passive, AttributeSourceKind.Buff })
        {
            var source = new PlayerAttributeFactory(1, PlayerAttributeMacroFactory.QualifiedDefinitions);
            source.CompileCombatCore(_ => PlayerCombatAttributeCore.FromProfile(CharacterInitialProfile.Create(4)
                with { DerivedField72 = 100, DerivedField32 = 0, DerivedField48 = 100 }));
            var target = new PlayerAttributeFactory(2, PlayerAttributeMacroFactory.QualifiedDefinitions);
            var producer = new AttributeSource(kind, "jade-aspect/" + kind);
            var outgoing = effects.Get(115086).Definition!;
            outgoing = outgoing with { EventMacroSlots = [], Macros = outgoing.Macros.Where(m => m.Kind == 2185).ToArray() };
            var incoming = effects.Get(115220).Definition!;
            foreach (var pair in new[] { (source, outgoing), (target, incoming) })
            {
                Require(commands.Compile(pair.Item2).Gaps.Count == 0, "Current aspect command decoder is incomplete.");
                var projected = PlayerAttributeMacroFactory.Project(pair.Item2, producer, pair.Item1, now.AddSeconds(1));
                Require(projected.Complete, "Current aspect attribute projection is incomplete.");
                PlayerAttributeMacroFactory.ReplaceCompleteSource(pair.Item1, producer, projected);
            }
            var outgoingFrame = source.ReadSnapshot(now); var incomingFrame = target.ReadSnapshot(now);
            int Damage(byte aspect) => CombatDamageCalculator.Resolve(new PlayerSkillDamageRequest(
                new(1, 1, 100, 0, 100, 0, 0), new(1, 1, 0, 0), new(100, 0, 0, 0, 0, 0, 0, 0, 0) { SkillAspect = aspect },
                CandidatePlayerTargetSkillBranch.NormalPlayerToOrdinaryBiologyEmptyCombatEffects,
                CandidatePlayerMeleeParameters.V15Defaults,
                new(outgoingFrame, new(SkillElement: 0, TargetAttribute: 0, TargetCategory: "ordinary"), now),
                new(incomingFrame, new(SkillElement: 0, AttackerCategory: "hostile-player"), now)), new GemRolls()).ResolvedDamage;
            Require(Damage(0) == 100 && Damage(1) == 105 && Damage(2) == 100 && Damage(3) == 120,
                "Sun/Moon/Star modifiers leaked across aspects or used the wrong received sign.");
            Require(source.ReadSnapshot(now.AddSeconds(1)).Modifiers.Aspect(false, 3) == 0
                && target.ReadSnapshot(now.AddSeconds(1)).Modifiers.Aspect(true, 1) == 0
                && outgoingFrame.Modifiers.Aspect(false, 3) == 20,
                "Aspect expiry failed to remove only its source or mutated a captured frame.");
        }
        var clock = new GemClock(); var world = new SharedSceneInstance(new("jade-team"), [], clock);
        var team = new PlayerTeamMemberships(); team.Set(1, 88); team.Set(2, 88); world.BindTeamMemberships(team);
        var items = new ClientItemCatalog(new(resources.DatabasePath, resources.GameSha256, resources.PackageIndexSha256), resources);
        var baseline = new ClientStrengtheningAttributeCatalog(resources, items.GetItem, new(resources))
            .Rebuild(CharacterInitialProfile.Create(4), new([new(0, 30), new(1, 32, InventoryContainerKind.Equipment)], []));
        ScenePlayerLease Player(uint id, ScenePoint at) => world.RegisterPlayer(id, id, at, baseline.Profile.MaxHp, baseline.Profile.MaxHp,
            baseline.Profile.Level, baseline.DefensiveCache, offensiveCache: baseline.OffensiveCache, attributeProfile: baseline.Profile);
        var a = Player(1, new(10, 10)); var b = Player(2, new(11, 10)); var stranger = Player(3, new(12, 10));
        var programs = new CurrentSkillEffectCatalog(resources).Programs;
        var runtime = world.CreateOrdinarySpellEffectRuntime(programs.Get, new GemRolls());
        Require(world.TryPrepareSpellParticipants(a, runtime, out _, 30), "Gem scene participants were unavailable.");
        var owner = new CombatEffectEntity(a.ActorId, a.Token);
        var trigger = new ClientEquipmentEventCatalog(resources).Get(115113)!;
        for (var i = 0; i < 4; i++)
        {
            var proposal = runtime.PrepareBatch([new(trigger.EffectId, owner, owner, 1, 1, trigger.DurationTenths)
                { ProgramOverride = trigger.Program }], world.Snapshot().Elapsed);
            Require(proposal.Result.Accepted && world.TryCommitCombatEffectState(proposal),
                "Actual gem event graph failed: " + proposal.Result.Reason);
            clock.Advance(TimeSpan.FromMilliseconds(101)); world.Snapshot(); world.Snapshot();
            Console.WriteLine($"Jade round {i}: caster={string.Join(',', runtime.Snapshot(owner).Select(e => $"{e.Definition.EffectId}:{e.Stack}"))}; friend={string.Join(',', runtime.Snapshot(new(b.ActorId,b.Token)).Select(e => $"{e.Definition.EffectId}:{e.Stack}"))}; faults={string.Join(';', world.ReadCombatEffectFaults().Select(f => f.Reason))}");
        }
        bool Has(ScenePlayerLease lease, uint id) => runtime.RegisteredOwners.Contains(new(lease.ActorId, lease.Token)) && runtime.Snapshot(new(lease.ActorId, lease.Token)).Any(i => i.Definition.EffectId == id);
        Require(Has(a, 115115) && Has(b, 115115) && !Has(stranger, 115115) && !Has(a, 115113),
            "Gem stack threshold did not clear the caster buff and publish to the exact nearby party.");
        Require(world.ReadPlayerAttributes(b)!.Modifiers.Aspect(false, 1) == 5
            && world.ReadPlayerAttributes(b)!.Modifiers.Aspect(false, 2) == 5
            && world.ReadPlayerAttributes(b)!.Modifiers.Aspect(false, 3) == 5,
            "All-aspect child did not enter the common live attribute snapshot.");
        clock.Advance(TimeSpan.FromSeconds(16)); world.Snapshot();
        Require(!Has(a, 115115) && !Has(b, 115115) && world.ReadPlayerAttributes(b)!.Modifiers.Aspect(false, 1) == 0,
            "Party child expiry left a gem buff or damage contribution active.");
        Console.WriteLine("Current jade graph: stack threshold, signed caster removal, nearby team publication, aspect damage and expiry PASS.");
    }
    private sealed class GemRolls : ICandidateOrdinaryMeleeRandom { public int Next(int bound) => 0; }
    private sealed class GemClock : TimeProvider
    {
        private long ticks;
        public override long TimestampFrequency => TimeSpan.TicksPerSecond;
        public override long GetTimestamp() => ticks;
        public override DateTimeOffset GetUtcNow() => DateTimeOffset.UnixEpoch.AddTicks(ticks);
        public void Advance(TimeSpan by) => ticks += by.Ticks;
    }
}
