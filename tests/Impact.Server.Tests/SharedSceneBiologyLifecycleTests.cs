using Impact.Server.Domain;

internal static class SharedSceneBiologyLifecycleTests
{
    public static async Task Run()
    {
        VerifyEligibility();
        await VerifyOrdinaryCleanup();
        VerifyBossActualExecutionDeadline();
        VerifyUnmappedAndPlayerIsolation();
    }

    private static void VerifyEligibility()
    {
        var fields = Enumerable.Repeat("", 71).ToArray();
        fields[10] = "5";
        var definition = new SceneBiologyDefinition(40323, "Synthetic", null, "0", fields,
            TemplateCategory: 0);
        Require(SceneBiologyDeathCleanupProfile.Create(definition) is { IsBoss: false },
            "A current type5/ordinary category did not qualify for candidate cleanup.");
        foreach (var category in new[] { 4, 11 })
            Require(SceneBiologyDeathCleanupProfile.Create(definition with { TemplateCategory = category }) is { IsBoss: true },
                "Candidate Boss category4/11 was not kept separate from interaction type.");
        foreach (var category in new int?[] { null, -1 })
            Require(SceneBiologyDeathCleanupProfile.Create(definition with { TemplateCategory = category }) is null,
                "An unknown/negative category silently acquired an ordinary cleanup policy.");
        foreach (var clientId in new uint[] { 63499, 63500 })
            Require(SceneBiologyDeathCleanupProfile.Create(definition with { ClientId = clientId }) is null,
                "A special template acquired the ordinary death policy.");
        foreach (var type in new[] { "", "2", "3", "15" })
        {
            var unsupported = fields.ToArray();
            unsupported[10] = type;
            Require(SceneBiologyDeathCleanupProfile.Create(definition with { RawFields = unsupported }) is null,
                "A static object/NPC or unknown interaction acquired ordinary monster cleanup.");
        }
        Expect<ArgumentOutOfRangeException>(() => new SharedSceneInstance(new("S002"), [],
            policy: new(BiologyDeathDelayMilliseconds: -1)));
        Expect<ArgumentOutOfRangeException>(() => new LocalSceneState(1, new(BossCorpseSeconds: 0)));
    }

    private static async Task VerifyOrdinaryCleanup()
    {
        var clock = new Clock();
        var world = new SharedSceneInstance(new("S002"), [Placement(new(false))], clock);
        var player = world.RegisterPlayer(1, 1, new(0, 0), 100, 100);
        var actor = world.Snapshot().Actors.Single(actor => actor.Kind == SceneActorKind.Biology);
        var results = await Task.WhenAll(Enumerable.Range(0, 12)
            .Select(_ => Task.Run(() => world.TryDamage(player, actor.ActorId, 100, 1))));
        Require(results.Count(result => result.Accepted) == 1
            && results.Count(result => result.Change?.Death is not null) == 1,
            "Concurrent lethal commits created more than one biology death.");
        var record = world.ReadBiologyDeaths().Single();
        Require(record.Death.ActorId == actor.ActorId && record.Death.KillerActorId == player.ActorId
            && record.DiedAt == TimeSpan.Zero && record.Incarnation != Guid.Empty
            && record.Phase == SceneBiologyDeathPhase.AwaitingCleanup
            && record.NotificationReadyAt is null && record.FinalActor is { CurrentHp: 0, MaxHp: 100 },
            "Death did not capture a single immutable authority terminal state.");
        var deadSnapshot = world.Snapshot();
        Require(world.ReadBiologyDeathNotifications().Count == 0,
            "A consumer could acknowledge a death before its first cleanup phase was ready.");
        clock.Advance(TimeSpan.FromMilliseconds(499));
        Require(world.Snapshot().Actors.Any(actor => actor.ActorId == record.Death.ActorId)
            && world.ReadBiologyDeaths().Single().Phase == SceneBiologyDeathPhase.AwaitingCleanup,
            "Ordinary cleanup ran before the death+500ms deadline.");
        // Disconnecting the observer never resets or postpones the world deadline.
        Require(world.UnregisterPlayer(player), "The owned player lease could not leave.");
        clock.Advance(TimeSpan.FromMilliseconds(1));
        var retired = world.Snapshot();
        var completed = world.ReadBiologyDeaths().Single();
        Require(retired.Actors.Count == 0 && retired.RetiredBiology?.Single() == record.FinalActor
            && completed.Phase == SceneBiologyDeathPhase.Removed
            && completed.NotificationReadyAt == TimeSpan.FromMilliseconds(500)
            && completed.RemovedAt == completed.NotificationReadyAt,
            "Due ordinary death did not retire the live entry and preserve its final state.");
        Require(world.ReadBiologyDeathNotifications().Single() == completed
            && world.ReadBiologyDeathNotifications(completed.Death.Sequence).Count == 0,
            "Ready notifications skipped a due death or ignored the consumer cursor.");
        Require(deadSnapshot.Actors.Single(actor => actor.Kind == SceneActorKind.Biology).CurrentHp == 0
            && record.Phase == SceneBiologyDeathPhase.AwaitingCleanup,
            "Previously returned death records or actor snapshots mutated during cleanup.");
        clock.Advance(TimeSpan.FromDays(1));
        world.RegisterPlayer(2, 2, new(0, 0), 100, 100);
        Require(world.Snapshot().Actors.All(actor => actor.Kind == SceneActorKind.Player)
            && world.ReadBiologyDeaths().Single() == completed
            && world.ReadBiologyDeaths(completed.Death.Sequence).Count == 0,
            "Later AOI/login/time advancement revived a retired actor or repeated a death phase.");
        Expect<NotSupportedException>(() => ((IList<SceneBiologyDeathRecord>)world.ReadBiologyDeaths())[0] = record);
        Expect<ArgumentOutOfRangeException>(() => world.ReadBiologyDeaths(-1));
    }

    private static void VerifyBossActualExecutionDeadline()
    {
        var clock = new Clock();
        var world = new SharedSceneInstance(new("S002"), [Placement(new(true))], clock);
        var player = world.RegisterPlayer(1, 1, new(0, 0), 100, 100);
        var actor = world.Snapshot().Actors.Single(actor => actor.Kind == SceneActorKind.Biology);
        Require(world.TryDamage(player, actor.ActorId, 100, 1).Accepted, "Boss fixture did not die.");
        // First dispatch is very late. Boss second deadline is 100+30, never 0+30.
        clock.Advance(TimeSpan.FromSeconds(100));
        world.Snapshot();
        var first = world.ReadBiologyDeaths().Single();
        Require(first.Phase == SceneBiologyDeathPhase.CorpseRetention
            && first.NotificationReadyAt == TimeSpan.FromSeconds(100) && first.RemovedAt is null
            && world.Snapshot().Actors.Any(row => row.ActorId == actor.ActorId && !row.IsAlive),
            "A late first Boss dispatch skipped retention or used the death timestamp.");
        clock.Advance(TimeSpan.FromMilliseconds(29999));
        Require(world.Snapshot().Actors.Any(row => row.ActorId == actor.ActorId),
            "Boss retention expired before actual first dispatch+30s.");
        clock.Advance(TimeSpan.FromMilliseconds(1));
        var final = world.ReadBiologyDeaths().Single();
        Require(final.Phase == SceneBiologyDeathPhase.Removed && final.RemovedAt == TimeSpan.FromSeconds(130)
            && final.NotificationReadyAt == TimeSpan.FromSeconds(100)
            && world.Snapshot().Actors.All(row => row.ActorId != actor.ActorId),
            "Boss second phase repeated readiness or failed to retire its exact incarnation.");
        var other = new SharedSceneInstance(new("S002", 1), [Placement(new(true))], new Clock());
        var otherPlayer = other.RegisterPlayer(1, 1, new(0, 0), 100, 100);
        var otherActor = other.Snapshot().Actors.Single(row => row.Kind == SceneActorKind.Biology);
        other.TryDamage(otherPlayer, otherActor.ActorId, 100, 1);
        Require(otherActor.ActorId == actor.ActorId && other.ReadBiologyDeaths().Single().Incarnation != final.Incarnation,
            "Same numeric actor IDs across worlds shared a death incarnation.");
    }

    private static void VerifyUnmappedAndPlayerIsolation()
    {
        var clock = new Clock();
        var world = new SharedSceneInstance(new("S002"), [Placement(null)], clock);
        var player = world.RegisterPlayer(1, 1, new(0, 0), 100, 100);
        var actor = world.Snapshot().Actors.Single(row => row.Kind == SceneActorKind.Biology);
        world.TryDamage(player, actor.ActorId, 100, 1);
        clock.Advance(TimeSpan.FromDays(1));
        Require(world.Snapshot().Actors.Any(row => row.ActorId == actor.ActorId && !row.IsAlive)
            && world.ReadBiologyDeaths().Single() is { Phase: SceneBiologyDeathPhase.Unscheduled, NotificationReadyAt: null },
            "Unknown death capability silently retired or scheduled an actor.");
        Require(world.ReadBiologyDeathNotifications().Count == 0,
            "An unsupported death acquired a generator-ready notification.");
        Require(world.TryCommitPlayerHealth(player, row => new ScenePersistedHealth<int>(0, 0, row.MaxHp), out _),
            "Player death fixture could not commit HP.");
        Require(world.ReadBiologyDeaths().Count == 1 && world.Snapshot().Actors.Any(row => row.ActorId == player.ActorId),
            "A player death entered monster cleanup or removed a player lease.");
        Require(world.TryCommitPlayerHealth(player, row =>
        {
            Expect<InvalidOperationException>(() => world.ReadBiologyDeaths());
            return new ScenePersistedHealth<int>(0, row.CurrentHp, row.MaxHp);
        }, out _), "Death journal bypassed persistence callback reentry protection.");
    }

    private static LocalScenePlacement Placement(SceneBiologyDeathCleanupProfile? profile) =>
        new(1, 40323, new(0, 0), IsOffensiveTarget: true, InitialMaxHp: 100, DeathCleanupProfile: profile);

    private sealed class Clock : TimeProvider
    {
        private long timestamp;
        public override long TimestampFrequency => TimeSpan.TicksPerSecond;
        public override long GetTimestamp() => Interlocked.Read(ref timestamp);
        public void Advance(TimeSpan value) => Interlocked.Add(ref timestamp, value.Ticks);
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
    }

    private static void Expect<T>(Action action) where T : Exception
    {
        try { action(); }
        catch (T) { return; }
        throw new Exception($"Expected {typeof(T).Name}");
    }
}
