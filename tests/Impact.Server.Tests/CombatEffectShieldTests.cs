using Impact.Server.Domain;
using Impact.Server.Persistence.ClientData;
using Microsoft.Data.Sqlite;

internal static class CombatEffectShieldTests
{
    public static void Run(ClientCombatEffectProgramCatalog catalog)
    {
        var template = catalog.Get(51709).Program!;
        CandidateCombatEffectProgram Make(uint id, params CandidateEffectTimesShieldCommand[] shields)
            => template with { Definition = template.Definition with { EffectId = id, ConflictGroup = 0, Flags = 0, Macros = [] },
                Shields = shields, Once = [], Conditions = [] };
        var graph = new Dictionary<uint, CandidateCombatEffectProgram>
        {
            [900061] = Make(900061, new CandidateEffectTimesShieldCommand(1, 2, 20, 900063, 1, 900064, 5)),
            [900062] = Make(900062, new CandidateEffectTimesShieldCommand(1, 1, 50, 0, 0, 0, 0)),
            [900063] = Make(900063), [900064] = Make(900064)
        };
        var bearer = new CombatEffectEntity(71, Guid.NewGuid());
        var source = new CombatEffectEntity(72, Guid.NewGuid());
        CandidateCombatEffectRuntime Create()
        {
            var runtime = new CandidateCombatEffectRuntime(id => new(graph[id], null), (_, _, _) => null, _ => 0);
            runtime.RegisterOwner(bearer, SceneKnownEnchantState.KnownEmpty);
            runtime.RegisterOwner(source, SceneKnownEnchantState.KnownEmpty);
            return runtime;
        }
        var runtime = Create();
        Require(runtime.Apply(900061, source, bearer, 9, 1, 20, TimeSpan.Zero).Accepted, "Shield install failed.");
        Require(runtime.Apply(900062, source, bearer, 9, 1, 20, TimeSpan.Zero).Accepted, "Stronger shield install failed.");
        Require(runtime.PreviewShieldDamage(bearer, 101) == 50 && runtime.ShieldSnapshot(bearer).Count == 2,
            "Root HP eligibility preview consumed the shield before its actual hit.");
        var execution = runtime.BeginExecution(TimeSpan.Zero);
        Require(execution.AbsorbDamage(bearer, 101) == 50, "Shield percentages stacked or rounded instead of truncating.");
        var strongest = execution.Seal();
        Require(runtime.ShieldSnapshot(bearer).Count == 2, "Preparation consumed live hits before HP acceptance.");
        Require(strongest.TryCommit(() => { }) && runtime.ShieldSnapshot(bearer).Single().RemainingHits == 2,
            "The selected stronger shield failed removal or consumed the weaker shield.");
        execution = runtime.BeginExecution(TimeSpan.Zero);
        Require(execution.AbsorbDamage(bearer, 101) == 80, "Weaker shield did not use native integer truncation.");
        var prepared = execution.Seal();
        try { prepared.TryCommit(() => throw new SqliteException("shield acceptance busy", 5)); }
        catch (SqliteException) { }
        Require(runtime.ShieldSnapshot(bearer).Single().RemainingHits == 2 && prepared.CanCommit,
            "Failed HP acceptance consumed a shield or destroyed its captured proposal.");
        Require(prepared.TryCommit(() => { }), "Same shield proposal retry failed.");
        Require(runtime.Apply(900061, source, bearer, 9, 1, 20, TimeSpan.FromMilliseconds(500)).Accepted
            && runtime.ShieldSnapshot(bearer).Single().RemainingHits == 1, "Refresh replenished consumed hits.");
        execution = runtime.BeginExecution(TimeSpan.FromMilliseconds(500));
        Require(execution.AbsorbDamage(bearer, 101) == 80 && execution.Seal().TryCommit(() => { }), "Final shield hit failed.");
        var child = runtime.Snapshot(bearer).Single(i => i.Definition.EffectId == 900063);
        Require(runtime.ShieldSnapshot(bearer).Count == 0 && child.Caster == bearer && child.Level == 1
            && child.Stack == 1 && child.ExpiresAt == TimeSpan.FromMilliseconds(600),
            "Break follow-up lost bearer, literal level/stack or tenths duration.");
        var expiry = Create();
        Require(expiry.Apply(900061, source, bearer, 9, 1, 10, TimeSpan.Zero).Accepted
            && expiry.Advance(TimeSpan.FromSeconds(1)).Accepted, "Timed shield expiry failed.");
        Require(expiry.ShieldSnapshot(bearer).Count == 0 && expiry.Snapshot(bearer).Single()
            is { Definition.EffectId: 900064, Level: 1, Stack: 1 } expired
            && expired.ExpiresAt == TimeSpan.FromMilliseconds(1500), "Expiry emitted the break effect or wrong child duration.");
        graph[900065] = Make(900065, new CandidateEffectTimesShieldCommand(1, 1, 100, 0, 0, 0, 0));
        var full = Create();
        Require(full.Apply(900065, source, bearer, 1, 1, 10, TimeSpan.Zero).Accepted, "Full shield install failed.");
        execution = full.BeginExecution(TimeSpan.Zero);
        Require(execution.AbsorbDamage(bearer, 100) == 0 && execution.Seal().TryCommit(() => { })
            && full.ShieldSnapshot(bearer).Count == 0, "100% absorption skipped hit consumption because HP stayed unchanged.");
    }
    private static void Require(bool valid, string reason) { if (!valid) throw new Exception(reason); }
}
