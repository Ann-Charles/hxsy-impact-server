using Impact.Server.Domain;
using Impact.Server.Protocol;

internal static class CombatEffectDepartedCasterTests
{
    public static Task Run()
    {
        var clock = new Clock();
        var world = new SharedSceneInstance(new("departed-caster"), [], clock);
        var source = world.RegisterPlayer(1, 1, new(10, 10), 100, 100);
        var target = world.RegisterPlayer(2, 2, new(12, 10), 100, 100);
        var caster = new CombatEffectEntity(source.ActorId, source.Token);
        var victim = new CombatEffectEntity(target.ActorId, target.Token);
        var dot = Program(1, 10) with
        {
            Start = [new(1, 1, CandidateEffectElementField.ReceivedSpellRate, 7, true)],
            PeriodicHealth = [new(1, 100, 100)], PeriodicHealthBasis = _ => 10,
            // This source-dependent end command must not target a replacement character.
            End = [new CandidateEffectGrudgeCommand(2, 1, 0, 0, 0, false)]
        };
        var healthy = Program(2, 10) with { End = [new CandidateEffectRemoveCommand(1, [3])] };
        var programs = new[] { dot, healthy, Program(3, 0) }.ToDictionary(p => p.Definition.EffectId);
        var runtime = new CandidateCombatEffectRuntime(id => new(programs[id], null), (_, _, _) => null, _ => 0);
        Require(world.TryCommitCombatEffectState(runtime.PrepareOwnerRegistrations([
            new(caster, SceneKnownEnchantState.KnownEmpty, CandidateEffectControlSnapshot.KnownEmpty),
            new(victim, SceneKnownEnchantState.KnownEmpty, CandidateEffectControlSnapshot.KnownEmpty)])), "Registration failed.");
        var applied = runtime.PrepareBatch([new(1, caster, victim, 1, 1, 30),
            new(2, victim, victim, 1, 1, 10), new(3, victim, victim, 1, 1, 100)], TimeSpan.Zero);
        var bindings = CurrentOrdinaryEffectBuffBindings.Resolve(applied.Result, _ => 33, "Synthetic source lifetime reproduction");
        Require(world.TryCommitCombatEffectState(applied, bindings), "Initial effects failed.");
        Require(world.UnregisterPlayer(source), "Source departure failed.");
        // Reuse the same actor ID with a new incarnation, as in reconnect/character selection.
        var replacement = world.RegisterPlayer(1, 1, new(10, 10), 100, 100);
        var replacementOwner = new CombatEffectEntity(replacement.ActorId, replacement.Token);
        Require(replacement.Token != source.Token, "Replacement reused the old lease.");
        Require(world.TryCommitCombatEffectState(runtime.PrepareOwnerRegistrations([
            new(replacementOwner, SceneKnownEnchantState.KnownEmpty, CandidateEffectControlSnapshot.KnownEmpty)])), "Replacement binding failed.");
        clock.Advance(TimeSpan.FromSeconds(1));
        var first = world.Snapshot();
        Require(!runtime.IsClockFaulted(victim), "Departed caster froze the recipient clock.");
        Require(runtime.Snapshot(victim).Select(e => e.Definition.EffectId).SequenceEqual(new uint[] { 1 }),
            "A departed source prevented a live source's expiry/end command.");
        Require(first.CombatBuffs!.Active.Count == 1 && runtime.Snapshot(victim).Single().Caster == caster,
            "Orphan effect lost its captured source or unrelated buff removal.");
        Require(runtime.ElementState(victim).Get(CandidateEffectElementField.ReceivedSpellRate, 1) == 7,
            "Target contributions ended before their remaining duration.");
        clock.Advance(TimeSpan.FromSeconds(1)); world.Snapshot();
        clock.Advance(TimeSpan.FromSeconds(1));
        var final = world.Snapshot();
        Require(runtime.Snapshot(victim).Count == 0 && final.CombatBuffs!.Active.Count == 0
            && runtime.ElementState(victim).Get(CandidateEffectElementField.ReceivedSpellRate, 1) == 0,
            "Orphan expiry failed to remove lifecycle, display or stat contributions.");
        Require(runtime.Snapshot(replacementOwner).Count == 0 && final.WorldEffectEvents.Count == 0,
            "Departed source emitted health/world commands or rebound to the replacement.");
        return Task.CompletedTask;
    }

    private static CandidateCombatEffectProgram Program(uint id, uint period)
        => new(new(id, id.ToString(), 0, 1, 0, period, 0, 0, 1, [], [], 0, 0,
            new('a', 64), new('b', 64), Enumerable.Repeat("", 63).ToArray()), [], [], [], []);
    private sealed class Clock : TimeProvider
    {
        private long ticks;
        public override long TimestampFrequency => TimeSpan.TicksPerSecond;
        public override long GetTimestamp() => ticks;
        public void Advance(TimeSpan time) => ticks += time.Ticks;
    }
    private static void Require(bool value, string reason) { if (!value) throw new InvalidOperationException(reason); }
}
