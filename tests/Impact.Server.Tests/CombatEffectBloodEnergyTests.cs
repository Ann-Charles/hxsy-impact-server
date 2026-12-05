using Impact.Server.Domain;
using Impact.Server.Hosting;
using Impact.Server.Persistence.ClientData;
using Microsoft.Data.Sqlite;

internal static class CombatEffectBloodEnergyTests
{
    private sealed class FixedRandom : ICandidateOrdinaryMeleeRandom
    {
        public int Calls { get; private set; }
        public int Next(int bound) { Calls++; return 0; }
    }
    public static void Run(ClientCombatEffectProgramCatalog catalog, ClientResourceCatalog resources)
    {
        var template = catalog.Get(121003).Program!.Definition;
        CandidateCombatEffectProgram Make(uint id, params CandidateEffectOnceCommand[] commands)
            => new(template with { EffectId = id, ConflictGroup = 0, Flags = 0, PeriodTenths = 0,
                RawMaximumStack = 1, Macros = [] }, [], [], commands, []);
        var choices = Enumerable.Range(1, 5).Select(i => new CandidateBloodSoulChoice((uint)(900080 + i), 1)).ToArray();
        var drain = new CandidateEffectBloodEnergyCommand(1, -1, 55469, 55470, 99, true);
        var graph = choices.ToDictionary(c => c.EffectId, c => Make(c.EffectId));
        graph[900086] = Make(900086, new CandidateEffectBloodEnergyCommand(1, 7, 0, 0, 0, true));
        graph[900087] = Make(900087, new CandidateEffectBloodSoulCommand(1, 1, choices.Take(3).ToArray()),
            new CandidateEffectBloodSoulCommand(2, 4, choices.Skip(3).ToArray()));
        graph[900088] = Make(900088, drain) with { Forms = [new(1, 8)], PeriodicCommands = [drain],
            Definition = template with { EffectId = 900088, ConflictGroup = 55469, Flags = 0, PeriodTenths = 10, Macros = [] } };
        graph[900089] = Make(900089, new CandidateEffectBloodEnergyCommand(1, 2, 0, 0, 0, true));
        graph[900090] = Make(900090, new CandidateEffectBloodSoulCommand(1, 1,
            [new(121063, 1), new(121064, 1), new(121065, 1)]));
        graph[900091] = Make(900091, new CandidateEffectBloodEnergyCommand(1, -5, 0, 0, 0, true));
        var owner = new CombatEffectEntity(91, Guid.NewGuid());
        CandidateCombatEffectRuntime Create()
        {
            var result = new CandidateCombatEffectRuntime(id => graph.TryGetValue(id, out var program)
                ? new(program, null) : catalog.Get(id), (_, _, _) => null, _ => 0);
            result.RegisterOwner(owner, SceneKnownEnchantState.KnownEmpty);
            result.RegisterProfession(owner, 131072);
            Require(result.Apply(900086, owner, owner, 1, 1, -1, TimeSpan.Zero).Accepted, "Blood gain failed.");
            return result;
        }
        var runtime = Create();
        var frozen = runtime.PrepareBatch([new(900087, owner, owner, 1, 1, -1)], TimeSpan.Zero);
        Require(frozen.Result.Accepted && runtime.ProfessionResource(owner)!.BloodEnergy == 7, "Preparation consumed live resource.");
        try { frozen.TryCommit(() => throw new SqliteException("blood admission busy", 5)); }
        catch (SqliteException) { }
        Require(frozen.CanCommit && runtime.ProfessionResource(owner)!.BloodEnergy == 7, "Busy lost the captured graph.");
        Require(frozen.TryCommit(() => { }) && runtime.ProfessionResource(owner) is { BloodEnergy: 1, BloodSoulConsumptionSequence: 1 }
            && runtime.Snapshot(owner).Single().Definition.EffectId == 900083,
            "Three souls selected the wrong child, consumed twice or lost odd energy.");
        Require(runtime.Apply(900087, owner, owner, 1, 1, -1, TimeSpan.Zero).Suppressed
            && runtime.ProfessionResource(owner)!.BloodEnergy == 1, "Empty-soul admission changed state.");
        var high = Create();
        Require(high.Apply(900089, owner, owner, 1, 1, -1, TimeSpan.Zero).Accepted
            && high.Apply(900087, owner, owner, 1, 1, -1, TimeSpan.Zero).Accepted
            && high.ProfessionResource(owner) is { BloodEnergy: 1, BloodSoulConsumptionSequence: 1 }
            && high.Snapshot(owner).Single().Definition.EffectId == 900084, "High-soul command pair selected/consumed twice.");
        var burst = Create();
        Require(burst.Apply(900088, owner, owner, 1, 1, -2, TimeSpan.Zero).Accepted
            && burst.ProfessionResource(owner) is { BloodEnergy: 6, Forms: 128 }, "Burst initial debit/form failed.");
        Require(burst.Apply(900086, owner, owner, 1, 1, -1, TimeSpan.Zero).Accepted
            && burst.ProfessionResource(owner)!.BloodEnergy == 6, "Burst accepted forbidden positive gain.");
        for (var second = 1; second <= 6; second++) Require(burst.Advance(TimeSpan.FromSeconds(second)).Accepted, "Burst clock failed.");
        Require(burst.ProfessionResource(owner) is { BloodEnergy: 0, Forms: 0 } && burst.Snapshot(owner).Count == 0,
            "Exhausted resource did not remove its type group/form/clock.");
        var toggle = Create();
        Require(toggle.Apply(900088, owner, owner, 1, 1, -2, TimeSpan.Zero).Accepted
            && toggle.Apply(900088, owner, owner, 1, 1, -2, TimeSpan.Zero).Accepted
            && toggle.ProfessionResource(owner) is { BloodEnergy: 6, Forms: 0 }, "Toggle spent another unit or left burst form.");
        var variables = new ClientSpellVariableCatalog(resources);
        var spell = PlayerSkillWhipHook.Read(variables.GetByClientId(52992)!);
        Require(spell.CastGain == 1 && spell.HitEffects.Select(h => h.EffectId).SequenceEqual(new uint[] { 121012, 121059 })
            && spell.HitEffects.All(h => h.DurationTenths == 0), "Whip variable first/ordered/padded units changed.");
        var attributes = new PlayerAttributeFactory(1, PlayerAttributeMacroFactory.QualifiedDefinitions);
        attributes.CompileCombatCore(_ => PlayerCombatAttributeCore.FromProfile(CharacterInitialProfile.Create(4)));
        var hp = catalog.Get(121013).Program!.Once.OfType<CandidateEffectPeriodicHealthAction>().Single();
        var random = new FixedRandom();
        var recovered = CombatDamageCalculator.Resolve(new PeriodicHealthDamageRequest(hp, 1,
            new(attributes.ReadSnapshot(DateTimeOffset.UnixEpoch), new(), DateTimeOffset.UnixEpoch))
            { TargetMaxHp = 99 }, random);
        Require(recovered.SignedChange == 2 && !recovered.Critical && random.Calls == 1,
            "Fixed maxHP recovery rounded instead of truncating or omitted its bound-one roll.");
        var guarded = Create();
        Require(guarded.Apply(900091, owner, owner, 1, 1, -1, TimeSpan.Zero).Accepted, "Guard fixture energy failed.");
        var refused = guarded.PrepareBatch([new(900090, owner, owner, 1, 1, -1)], TimeSpan.Zero);
        Require(!refused.Result.Accepted && refused.Result.Reason!.Contains("blood-soul-staged-health-scene-owner-unavailable")
            && guarded.ProfessionResource(owner)!.BloodEnergy == 2 && guarded.Snapshot(owner).Count == 0,
            "Missing staged scene HP owner spent souls or published a partial child.");
    }
    private static void Require(bool value, string message)
    { if (!value) throw new InvalidOperationException(message); }
}
