using Impact.Server.Domain;
using Impact.Server.Persistence.ClientData;
using System.Text.Json;

// Pure in-memory regression only. No account, PG schema, native session or
// source-data copy is created. The synthetic one-cut attack isolates the
// current canonical1021 program; it is not a Boss/client acceptance result.
internal static class SharedSceneMonsterSiphonTests
{
    internal static Task Run()
    {
        var resources = new ClientResourceCatalog(ClientResourceIdentity.DatabasePath(Directory.GetCurrentDirectory()),
            ClientResourceIdentity.GameSha256, ClientResourceIdentity.PackageIndexSha256);
        var effects = new CurrentSkillEffectCatalog(resources);
        var siphon = effects.Programs.Get(86584).Program;
        Require(siphon is { Gaps.Count: 0 }
            && siphon.Once.OfType<CandidateEffectSiphonCommand>().SingleOrDefault()
                is { MinimumRate: 5, MaximumRate: 5 },
            "The selected current1021 program no longer matches this focused mechanism case.");

        Verify(memoryOwner: true, hp: 1000, replaceLease: false);
        Verify(memoryOwner: false, hp: 1000, replaceLease: false);
        Verify(memoryOwner: true, hp: 1000, replaceLease: true);
        Verify(memoryOwner: true, hp: 5, replaceLease: false);
        return Task.CompletedTask;

        void Verify(bool memoryOwner, uint hp, bool replaceLease)
        {
            var clock = new AutomaticCombatTestData.Clock(useVirtualUtc: true);
            var random = new SiphonDraws();
            var definition = new CurrentTargetedSkillDefinition(500, 0, 2011, 5, 30, 0, 4, 0, 0, 3,
                new(0, 100, 100, 0, 0, 0, 0, 0, 0), "mechanism-spell", "mechanism-formula",
                Array.AsReadOnly(Enumerable.Repeat("", 87).ToArray()))
            {
                TargetMode = 4, EffectIds = [86584],
                RootEffects = new(100, 20, "Pure one-cut mechanism case using current canonical1021 program")
            };
            var action = new SceneMonsterSkillAction(definition, [TimeSpan.FromMilliseconds(200)], [1],
                TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(3), []) { EffectKeys = [true] };
            var profile = new SceneMonsterSkillProfile(40323, 1, [new(100, 100, 500, 0, [])],
                new Dictionary<ushort, SceneMonsterSkillAction> { [500] = action }, new(3, 3, 20, 0, 130, 0, 0), 1, [])
            {
                Effects = new(effects.GetRuntimeKey(SharedSceneInstance.OrdinarySpellRuntimePolicy), effects.Programs.Get)
            };
            var placement = AutomaticCombatTestData.Placement(position: new(100, 100))
                with { AutomaticCombatProfile = null, MonsterSkills = profile };
            var world = new SharedSceneInstance(new("S002"), [placement], clock,
                combatRandom: random, collision: SceneCollisionTests.OpenMap());
            ScenePlayerCombatAuthority Authority() => memoryOwner
                ? ScenePlayerCombatAuthority.BufferedRuntimeAttributes(_ => { }, () => { })
                : ScenePlayerCombatAuthority.QualifiedRuntimeAttributes((_, before, after) => new(true, after, before.MaxHp));
            var lease = world.RegisterPlayer(1, 1, new(101, 100), hp, 1000,
                combatCache: AutomaticCombatTestData.Cache, combatAuthority: Authority());
            var monster = world.Snapshot().Actors.Single(actor => actor.Kind == SceneActorKind.Biology).ActorId;
            Require(world.TryDamage(lease, monster, 40, 10) is { Accepted: true, Change.ActualDamage: 40 },
                "Pure NPC wound/threat setup did not commit its requested real HP loss.");
            Require(world.DispatchMonsterSkills() is { Started: 1, CommittedCuts: 0 },
                "The isolated NPC did not reserve its one real scheduled skill.");
            if (replaceLease)
            {
                world.UnregisterPlayer(lease);
                var replacement = world.RegisterPlayer(1, 1, new(101, 100), hp, 1000,
                    combatCache: AutomaticCombatTestData.Cache, combatAuthority: Authority());
                Require(replacement.Token != lease.Token, "Replacement reused the old scene lease.");
            }
            clock.Advance(TimeSpan.FromMilliseconds(200));
            var result = world.DispatchMonsterSkills();
            var snapshot = world.Snapshot();
            var npc = snapshot.Actors.Single(actor => actor.ActorId == monster);
            var victim = snapshot.Actors.Single(actor => actor.ActorId == lease.ActorId);
            if (replaceLease)
            {
                // Ordinary AI return/recovery remains independent. Check the
                // exact siphon journal, rather than forbidding that lifecycle.
                Require(result.CommittedCuts == 0 && victim.CurrentHp == hp
                    && !snapshot.PlayerEffectDamageEvents!.Any(change => change.Source.ActorId == monster),
                    "Old pending siphon damaged/healed through a replacement player incarnation.");
                return;
            }
            if (!memoryOwner)
            {
                Require(result.CommittedCuts == 0 && result.Faults.Count > 0
                    && npc.CurrentHp == 60 && victim.CurrentHp == hp,
                    "Rejected nonmemory recipient published leading damage or NPC healing.");
                return;
            }
            Require(result.CommittedCuts == 1 && result.Faults.Count == 0,
                "The common NPC siphon cut failed: " + string.Join(';', result.Faults.Select(fault => fault.Reason)));
            var cut = snapshot.MonsterSkillEvents.Single(value => value.SourceId == monster
                && value.Kind == SceneOrdinaryCombatEventKind.CutCommitted);
            Require(cut.Health is { ActualDamage: > 0 } health
                && health.BeforeHp == hp && health.AfterHp == victim.CurrentHp,
                "NPC leading hit did not retain its exact actual HP receipt.");
            var leading = cut.Health!;
            var expected = leading.AfterHp == 0 ? 0u
                : Math.Min(40u, Math.Min(leading.AfterHp, checked((uint)((long)leading.ActualDamage * 5 / 100))));
            Require(hp == 5 || expected > 0, "The positive case did not exercise an actual nonzero siphon budget.");
            var recoveries = snapshot.PlayerEffectDamageEvents!.Where(change => change.Source.ActorId == monster
                && change.TargetActorId == monster && change.Presentation.EffectId == 86584).ToArray();
            // A lethal hit loses this sole target while the NPC is already at
            // its birth point. UpdateActors may complete the normal Return and
            // restore HP; that is separate from the exact siphon journal.
            var naturalReturn = leading.AfterHp == 0 && npc.CurrentHp == npc.MaxHp
                && npc.AiState is { Phase: SceneOrdinaryAiPhase.Roam, ReturnCompletions: 1 };
            var diagnostic = JsonSerializer.Serialize(new { memoryOwner, hp, replaceLease, ExpectedSiphon = expected,
                Source = new { monster, cut.Incarnation, npc.CurrentHp, npc.MaxHp, npc.AiState },
                Victim = new { lease.ActorId, lease.Token, victim.CurrentHp }, Leading = leading, NaturalReturn = naturalReturn,
                Recoveries = recoveries.Select(change => new { change.Source, change.TargetActorId,
                    change.TargetIncarnation, change.HealthChange, change.Presentation }) });
            Console.WriteLine("MONSTER SIPHON MECHANISM CASE " + diagnostic);
            Require(cut.Target == lease && victim.CurrentHp == hp - leading.ActualDamage
                && (npc.CurrentHp == 60 + expected || expected == 0 && naturalReturn)
                && (expected == 0 ? recoveries.Length == 0 : recoveries.Length == 1
                    && recoveries[0].HealthChange is { ActualDamage: 0 } recovery
                    && recovery.ActualHealing == expected && recovery.BeforeHp == 60 && recovery.AfterHp == npc.CurrentHp
                    && recoveries[0].Source.Token != Guid.Empty
                    && recoveries[0].Source.Token == cut.Incarnation
                    && recoveries[0].Source.Token == recoveries[0].TargetIncarnation),
                "Siphon used resolved whole damage, healed a lethal cut, damaged the victim twice or published a wrong NPC recovery: " + diagnostic);
            var npcHp = npc.CurrentHp;
            var victimHp = victim.CurrentHp;
            Require(world.DispatchMonsterSkills().CommittedCuts == 0
                && world.Snapshot().Actors.Single(actor => actor.ActorId == monster).CurrentHp == npcHp
                && world.Snapshot().Actors.Single(actor => actor.ActorId == lease.ActorId).CurrentHp == victimHp,
                "A repeated observer/dispatch replayed the committed leading hit or siphon recovery.");
        }
    }

    private static void Require(bool condition, string reason)
    { if (!condition) throw new InvalidOperationException(reason); }

    // Retain the existing deterministic value1 for wider domains, while the
    // canonical fixed5/5 siphon still draws from [0,1) and must receive0.
    // Do not weaken the runtime's exclusive-upper-bound provider contract.
    private sealed class SiphonDraws : ICandidateOrdinaryMeleeRandom
    {
        public int Next(int upperBound)
        {
            Require(upperBound > 0, "The focused siphon random domain must be positive.");
            return upperBound == 1 ? 0 : 1;
        }
    }
}
