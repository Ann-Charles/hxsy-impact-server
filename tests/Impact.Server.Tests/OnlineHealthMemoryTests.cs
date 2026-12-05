using Impact.Server.Domain;

internal static class OnlineHealthMemoryTests
{
    public static void Run()
    {
        SharedSceneActor? observed = null;
        var retired = 0;
        var authority = ScenePlayerCombatAuthority.BufferedRuntimeAttributes(actor => observed = actor,
            () => throw new InvalidOperationException("Online HP attempted a storage barrier."),
            _ => throw new InvalidOperationException("Online HP acknowledged a database write."), () => retired++);
        var world = new SharedSceneInstance(new("S002"), []);
        var lease = world.RegisterPlayer(1, 1, new(10, 10), 100, 100, combatAuthority: authority);
        Require(world.TryChangePlayerHealth(lease, _ => 50, out var hurt)
            && hurt!.AfterHp == 50 && observed?.CurrentHp == 50, "HP did not publish to the memory owner.");
        Require(world.CheckpointPlayerHealth(lease), "Compatibility observation lost its lease.");
        Require(world.TryChangePlayerHealth(lease, _ => 0, out var killed)
            && killed!.Death is not null && observed?.CurrentHp == 0, "Death did not use the common HP entry.");
        var accepted = 0;
        try
        {
            world.TryRevivePlayer<bool>(lease, new(20, 20), _ => throw new InvalidDataException("Asset admission refused."), out _);
            throw new InvalidOperationException("Rejected revival succeeded.");
        }
        catch (InvalidDataException) { }
        Require(world.TryReadGmPlayer(lease, out var dead) && !dead!.IsAlive && dead.Position == new ScenePoint(10, 10),
            "Rejected revival changed the scene.");
        Require(world.TryRevivePlayer(lease, new(20, 20), actor =>
        {
            accepted++;
            return new ScenePersistedHealth<bool>(true, 1, actor.MaxHp);
        }, out var revive) && revive!.ScenePublished && revive.Change.AfterHp == 1
            && observed?.Position == new ScenePoint(20, 20), "Memory revival did not publish HP and its safe point.");
        Require(!world.TryRevivePlayer(lease, new(20, 20), actor =>
        {
            accepted++;
            return new ScenePersistedHealth<bool>(true, 1, actor.MaxHp);
        }, out _) && accepted == 1, "Repeated revival accepted the same life twice.");
        Require(world.DetachPlayer(lease) && retired == 1 && observed?.CurrentHp == 1,
            "Detach did not freeze the latest memory HP.");
        var replacement = world.RegisterPlayer(1, 1, new(30, 30), 100, 100);
        var staleCalled = false;
        Require(!world.TryChangePlayerHealth(lease, actor => { staleCalled = true; return 0; }, out _)
            && !staleCalled && world.TryReadGmPlayer(replacement, out var live) && live!.CurrentHp == 100,
            "Stale HP admission changed a replacement owner.");
    }

    private static void Require(bool value, string message)
    { if (!value) throw new InvalidOperationException(message); }
}
