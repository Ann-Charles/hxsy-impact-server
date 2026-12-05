using Impact.Server.Domain;
using Impact.Server.Persistence.ClientData;

internal static class WhipRefundLateDispatchTests
{
    public static void Run(ClientResourceCatalog resources)
    {
        var effects = new CurrentSkillEffectCatalog(resources);
        foreach (var delay in new[] { 500, 1000 })
        for (var souls = 1; souls <= 5; souls++)
        {
            var clock = new Clock();
            var scene = new SharedSceneInstance(new($"whip-refund-late-{delay}-{souls}"), [], clock);
            var player = scene.RegisterPlayer(1, 1, new(1, 1), 351, 351);
            var self = new CombatEffectEntity(player.ActorId, player.Token);
            Require(scene.TrySelectCombatEffectRuntime(effects.GetRuntimeKey(SharedSceneInstance.OrdinarySpellRuntimePolicy),
                random => scene.CreateOrdinarySpellEffectRuntime(effects.Programs.Get, random), out var runtime)
                && scene.TryPrepareSpellParticipants(self, runtime!, out _)
                && scene.RegisterPlayerProfession(player, runtime!, 131072), "Late refund scene owner unavailable.");
            var effect = (uint)(121110 + souls);
            var proposal = runtime!.PrepareBatch([new(effect, self, self, 1, 1, 1)], TimeSpan.Zero);
            Require(proposal.Result.Accepted && scene.TryCommitCombatEffectState(proposal), "Late refund original grant failed.");
            var immediate = runtime.ProfessionResource(self)!.BloodEnergy;
            var instance = runtime.Snapshot(self).Single(item => item.Definition.EffectId == effect);
            var originalLifetime = instance.ExpiresAt - instance.AppliedAt;
            Require(immediate == souls && originalLifetime == TimeSpan.FromMilliseconds(100), "Late refund initial state changed.");
            clock.Advance(TimeSpan.FromMilliseconds(delay)); scene.Snapshot();
            var after = runtime.ProfessionResource(self)!.BloodEnergy;
            Require(after == souls && runtime.Snapshot(self).Count == 0 && scene.ReadCombatEffectFaults().Count == 0,
                $"Late refund doubled/requeued: effect={effect}; delay={delay}; immediate={immediate}; after={after}.");
            clock.Advance(TimeSpan.FromMilliseconds(1000)); scene.Snapshot();
            Require(runtime.ProfessionResource(self)!.BloodEnergy == souls && runtime.Snapshot(self).Count == 0
                && scene.ReadCombatEffectFaults().Count == 0, "A settled late refund replayed on another scene frame.");
            Console.WriteLine($"LATE REFUND effect={effect} souls={souls} once={immediate} originalLifetimeMs={originalLifetime!.Value.TotalMilliseconds} stepMs={delay} after={after} active=0 replay=0 faults=0");
        }
    }
    private static void Require(bool value, string message) { if (!value) throw new InvalidOperationException(message); }
    private sealed class Clock : TimeProvider
    {
        private long ticks;
        public override long TimestampFrequency => TimeSpan.TicksPerSecond;
        public override long GetTimestamp() => ticks;
        public void Advance(TimeSpan elapsed) => ticks += elapsed.Ticks;
    }
}
