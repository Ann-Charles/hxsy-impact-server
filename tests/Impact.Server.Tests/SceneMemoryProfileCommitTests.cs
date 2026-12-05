using Impact.Server.Domain;
using Impact.Server.Persistence.ClientData;

internal static class SceneMemoryProfileCommitTests
{
    // Source only until the next explicitly requested concentrated test phase.
    internal static Task Run()
    {
        var resources = new ClientResourceCatalog("work/runtime/sqlite/impact_client_18_0_1_58.db",
            ClientPlayerAttributeCatalog.CurrentGameSha256, ClientPlayerAttributeCatalog.CurrentPackageIndexSha256);
        var items = new ClientItemCatalog(new(resources.DatabasePath, resources.GameSha256, resources.PackageIndexSha256), resources);
        var catalog = new ClientStrengtheningAttributeCatalog(resources, items.GetItem, new(resources));
        var rebuilt = catalog.Rebuild(CharacterInitialProfile.Create(4),
            new InventorySnapshot([new(0, 30), new(1, 18, InventoryContainerKind.Equipment)], []));
        var profile = rebuilt.Profile with { CurrentHp = Math.Min(rebuilt.Profile.CurrentHp, rebuilt.Profile.MaxHp) };
        var world = new SharedSceneInstance(new("memory-profile-commit"), []);
        var lease = world.RegisterPlayer(17, 17, new(0, 0), profile.CurrentHp, profile.MaxHp, profile.Level,
            rebuilt.DefensiveCache, offensiveCache: rebuilt.OffensiveCache, attributeProfile: profile);
        var source = world.PlayerBuffAttributeSource(lease, BuffAttributeProducer.ItemRecovery, "max-hp")!;
        var factory = profile.AttributeBuildPlan!.CreateFactory(lease.ActorId);
        Require(world.ApplyPlayerBuffAttributeSnapshot(lease, BuffAttributeProducer.ItemRecovery, 1,
            [new(source, [factory.Create(source, 0, "basic.rate.hp", 100, PlayerAttributeBuildPlan.Add)])]),
            "The temporary HP source was not admitted.");
        Require(world.TryChangePlayerHealth(lease, actor => actor.MaxHp, out _), "The live HP fixture could not heal.");
        var boosted = world.Snapshot().Actors.Single(a => a.ActorId == lease.ActorId);
        Require(boosted.CurrentHp > profile.MaxHp, "The fixture did not distinguish live and permanent HP limits.");
        int accepts = 0;
        SceneMemoryProfileCommit? retained = null;
        Require(world.TryCommitPlayerMemoryEquipment(lease, (_, _, scope) =>
        {
            retained = scope;
            Require(SceneMemoryProfileCommit.IsActive, "The SQL exclusion scope was not entered.");
            var proposed = profile with { CurrentHp = scope.ProjectCurrentHp(profile) };
            scope.Commit(proposed, () => accepts++);
            try { scope.Commit(proposed, () => accepts++); throw new InvalidDataException("Scope reuse was accepted."); }
            catch (InvalidOperationException) { }
            return new ScenePersistedHealth<bool>(true, proposed.CurrentHp, proposed.MaxHp, proposed);
        }, out var receipt), "The memory equipment proposal was rejected.");
        var after = world.Snapshot().Actors.Single(a => a.ActorId == lease.ActorId);
        Require(accepts == 1 && after.CurrentHp == boosted.CurrentHp && after.MaxHp == boosted.MaxHp
            && receipt!.AppliedProfile!.CurrentHp == after.CurrentHp && receipt.AppliedProfile.MaxHp == after.MaxHp
            && profile.MaxHp < receipt.AppliedProfile.MaxHp,
            "Equipment acceptance clamped live HP to the permanent limit or returned an invalid runtime profile.");
        Require(!SceneMemoryProfileCommit.IsActive, "Memory scope leaked into later requests.");
        try { retained!.ProjectCurrentHp(profile); throw new InvalidDataException("Closed scope could be reused."); }
        catch (InvalidOperationException) { }

        var invalidPlan = new PlayerAttributeBuildPlan(profile, profile.AttributeBuildPlan.Sources.Select(s => s with
        {
            Contributions = s.Contributions.Select(c => c.Definition.Id == "baseline.level" ? c with { Value = 0 } : c).ToArray()
        }));
        var invalid = profile with { AttributeBuildPlan = invalidPlan };
        var frame = world.ReadPlayerAttributes(lease);
        try
        {
            world.TryCommitPlayerMemoryEquipment(lease, (_, _, scope) =>
            {
                scope.Commit(invalid, () => accepts++);
                return new ScenePersistedHealth<bool>(true, invalid.CurrentHp, invalid.MaxHp, invalid);
            }, out _);
            throw new InvalidOperationException("Invalid equipment sources were accepted.");
        }
        catch (InvalidDataException) { }
        Require(accepts == 1 && ReferenceEquals(frame, world.ReadPlayerAttributes(lease))
            && world.Snapshot().Actors.Single(a => a.ActorId == lease.ActorId).CurrentHp == after.CurrentHp,
            "Failed profile preflight accepted assets or changed the scene.");
        VerifyUnchangedCompilerPreflight();
        return Task.CompletedTask;
    }

    private static void VerifyUnchangedCompilerPreflight()
    {
        var factory = new PlayerAttributeFactory(91, PlayerAttributeMacroFactory.QualifiedDefinitions);
        var source = new AttributeSource(AttributeSourceKind.Buff, "test/future-frame");
        var now = DateTimeOffset.UtcNow;
        var update = new PlayerAttributeSourceUpdate(source,
            [factory.Create(source, 0, "basic.flat.attack", -1, PlayerAttributeBuildPlan.Add, now.AddMinutes(1))]);
        var core = PlayerCombatAttributeCore.FromProfile(CharacterInitialProfile.Create(4));
        factory.ApplyCompiledBatch([update], _ => core);
        var original = factory.ReadSnapshot(now);
        var accepted = false;
        try
        {
            factory.ApplyCompiledBatch([update], totals => totals.Any(t => t.Definition.Id == "basic.flat.attack")
                ? core : throw new InvalidDataException("future-expiry-rejected"), () => accepted = true);
            throw new InvalidOperationException("An invalid future compiler frame was accepted.");
        }
        catch (InvalidDataException) { }
        Require(!accepted && ReferenceEquals(original, factory.ReadSnapshot(now)),
            "Unchanged source rows bypassed the new compiler preflight or mutated the old frame.");
    }

    private static void Require(bool condition, string message)
    { if (!condition) throw new InvalidOperationException(message); }
}
