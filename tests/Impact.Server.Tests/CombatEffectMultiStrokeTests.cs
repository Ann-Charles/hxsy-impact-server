using Impact.Server.Domain;
using Impact.Server.Persistence.ClientData;
using Microsoft.Data.Sqlite;

internal static class CombatEffectMultiStrokeTests
{
    private sealed class Rolls(params int[] values) : ICandidateOrdinaryMeleeRandom
    {
        public int Count { get; private set; }
        public int Next(int upperBound) => values[Count++];
    }

    public static void Run(ClientCombatEffectProgramCatalog catalog)
    {
        CandidateMultiStrokePart[] parts = [new(100, 15), new(70, 50), new(40, 50)];
        var rolls = new Rolls(99, 70, 0);
        var hits = CombatDamageCalculator.Resolve(new MultiStrokeDamageRequest(101, 1, parts), rolls).ToArray();
        Require(hits.SequenceEqual([15]) && rolls.Count == 2, "Probability boundary or cascade changed.");
        rolls = new(99, 99, 79);
        hits = CombatDamageCalculator.Resolve(new MultiStrokeDamageRequest(101, 2, parts), rolls).ToArray();
        Require(hits.SequenceEqual([15, 50, 50]), "Stack-scaled probabilities or float truncation changed.");

        var source = new CombatEffectEntity(81, Guid.NewGuid());
        var target = new CombatEffectEntity(82, Guid.NewGuid());
        var template = catalog.Get(51601).Program!;
        var shield = catalog.Get(51709).Program! with
        {
            Definition = catalog.Get(51709).Program!.Definition with { EffectId = 900071, ConflictGroup = 0, Macros = [] },
            Shields = [new(1, 3, 50, 0, 0, 0, 0)], Conditions = [], Once = []
        };
        var multi = template with
        {
            Definition = template.Definition with { EffectId = 900072, ConflictGroup = 0, Macros = [], Flags = 0 },
            Conditions = [], Once = [new CandidateEffectMultiStrokeCommand(1, 900072,
                [new(100, 50), new(100, 25), new(100, 10)])]
        };
        var draws = 0;
        var runtime = new CandidateCombatEffectRuntime(id => new(id == 900071 ? shield : multi, null),
            (_, _, _) => null, _ => { draws++; return 0; });
        runtime.RegisterOwner(source, SceneKnownEnchantState.KnownEmpty);
        runtime.RegisterOwner(target, SceneKnownEnchantState.KnownEmpty);
        Require(runtime.Apply(900071, source, target, 1, 1, 100, TimeSpan.Zero).Accepted, "Shield install failed.");
        var scene = new object();
        Require(runtime.PrepareBatch([], TimeSpan.Zero).TryCommitForScene(scene, () => { }), "Scene binding failed.");
        var execution = runtime.BeginExecution(TimeSpan.Zero);
        Require(execution.AbsorbDamage(target, 101) == 50, "Primary shield damage changed.");
        var application = new CandidateCombatEffectApplication(900072, source, target, 1, 1, -1)
        { AttackContext = new(source, target, 101, CandidateOrdinaryMeleeOutcome.Critical, 1000) };
        Require(execution.ApplyBatch([application]).Accepted, "MultiStroke execution refused.");
        var proposal = execution.Seal();
        var captured = proposal.Result.WorldActions.Select(a => ((CandidateEffectMultiStrokeHit)a.Command).Damage).ToArray();
        Require(captured.SequenceEqual([25, 12, 10]) && draws == 3, "Secondary shield hits or captured critical basis changed.");
        Require(runtime.ShieldSnapshot(target).Single().RemainingHits == 3, "Preparation mutated live shield.");
        try { proposal.TryCommitForScene(scene, () => throw new SqliteException("multi acceptance busy", 5)); }
        catch (SqliteException) { }
        Require(proposal.CanCommit && runtime.ShieldSnapshot(target).Single().RemainingHits == 3, "Busy consumed live state.");
        Require(proposal.TryCommitForScene(scene, () => { }) && runtime.ShieldSnapshot(target).Count == 0
            && draws == 3, "Retry rerolled or failed secondary shield consumption.");
        var missing = runtime.BeginExecution(TimeSpan.Zero);
        Require(!missing.ApplyBatch([application with { AttackContext = null }]).Accepted && !missing.Seal().CanCommit,
            "Missing attack context was treated as zero damage success.");
        var immune = runtime.BeginExecution(TimeSpan.Zero);
        Require(immune.ApplyBatch([application with { AttackContext = application.AttackContext! with
            { CanReceiveDamage = false } }]).Accepted && immune.Seal().Result.WorldActions.Count == 0 && draws == 3,
            "Immune target drew a chain or consumed a shield.");
    }

    private static void Require(bool value, string message)
    { if (!value) throw new InvalidOperationException(message); }
}
