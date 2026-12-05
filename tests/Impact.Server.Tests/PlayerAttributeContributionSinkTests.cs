using Impact.Server.Domain;

internal static class PlayerAttributeContributionSinkTests
{
    public static Task Run()
    {
        var now = DateTimeOffset.UnixEpoch;
        var factory = new PlayerAttributeFactory(17, PlayerAttributeMacroFactory.QualifiedDefinitions);
        IPlayerAttributeContributionSink sink = factory;
        var profile = CharacterInitialProfile.Create(4);
        int calculations = 0;
        factory.CompileCombatCore(totals =>
        {
            calculations++;
            var flat = totals.SingleOrDefault(t => t.Definition.Id == "basic.flat.attack")?.Value ?? 0;
            return PlayerCombatAttributeCore.FromProfile(profile with { DerivedField72 = checked(profile.DerivedField72 + (uint)flat) });
        });
        var buff1 = new AttributeSource(AttributeSourceKind.Buff, "accepted-instance-1");
        var buff2 = new AttributeSource(AttributeSourceKind.Buff, "accepted-instance-2");
        var gear = new AttributeSource(AttributeSourceKind.Equipment, "equipped-instance");
        var level = new AttributeSource(AttributeSourceKind.Progression, "current-level");
        var add = new AttributeRule(AttributeMerge.Add, "Explicit test source addition");
        PlayerAttributeSourceUpdate State(AttributeSource source, int value, AttributeRule? rule = null)
            => new(source, [factory.Create(source, 0, "basic.flat.attack", value, rule ?? add)]);

        int before = calculations;
        var first = factory.ReadSnapshot(now);
        var changes = new[] { State(buff1, 2), State(buff2, 3), State(gear, 4), State(level, 5) };
        var receipt = sink.ApplyBatch(changes);
        var full = factory.ReadSnapshot(now);
        Require(receipt is { ChangedSources: 4, Published: true } && receipt.ActorId == 17
            && receipt.PublicationRevision == full.Revision && full.Revision == first.Revision + 1
            && calculations == before + 1 && full.Core!.MainWeaponAttack == profile.DerivedField72 + 14,
            "One multi-producer batch published/calculated intermediate states.");
        changes[0] = PlayerAttributeSourceUpdate.Remove(buff1);
        Require(full.Channels["basic.flat.attack"].Sources.Count == 4, "Caller mutated published source containers.");
        before = calculations;
        receipt = sink.ApplyBatch([State(buff1, 2), State(buff2, 3), State(gear, 4), State(level, 5)]);
        Require(!receipt.Published && receipt.ChangedSources == 0 && calculations == before
            && ReferenceEquals(full, factory.ReadSnapshot(now)), "A duplicate notification republished or accumulated sources.");
        var empty = sink.ApplyBatch([]);
        Require(!empty.Published && ReferenceEquals(full, factory.ReadSnapshot(now)), "An empty batch published a new state.");

        // Replace one complete state and withdraw another in one publication.
        receipt = sink.ApplyBatch([State(buff1, 7), PlayerAttributeSourceUpdate.Remove(buff2)]);
        var swapped = factory.ReadSnapshot(now);
        Require(receipt.ChangedSources == 2 && swapped.Channels["basic.flat.attack"].Value == 16
            && swapped.Channels["basic.flat.attack"].Sources.Count == 3 && full.Channels["basic.flat.attack"].Value == 14,
            "Refresh/withdraw accumulated old rows or mutated an old snapshot.");
        Expect(() => sink.ApplyBatch([State(buff1, 8), State(buff1, 9)]));
        Expect(() => sink.ApplyBatch([State(buff1, 8),
            new(buff2,
            [factory.Create(buff2, 0, "basic.flat.attack", 1, add) with { ActorId = 18 }])]));
        Require(ReferenceEquals(swapped, factory.ReadSnapshot(now)), "A failed member committed an earlier member.");

        // A policy transition is valid as a whole, although either individual
        // replacement would conflict with the remaining old Add policy.
        var maximum = new AttributeRule(AttributeMerge.Maximum, "Explicit accepted maximum policy");
        sink.ApplyBatch([State(buff1, 7, maximum), State(gear, 4, maximum), State(level, 5, maximum)]);
        Require(factory.ReadSnapshot(now).Channels["basic.flat.attack"].Value == 7,
            "Batch preflight evaluated an invalid intermediate state instead of its final state.");
        var latest = new AttributeRule(AttributeMerge.Latest, "Explicit accepted latest policy");
        sink.ApplyBatch([State(buff1, 7, latest), State(gear, 4, latest), State(level, 5, latest)]);
        var ordered = factory.ReadSnapshot(now);
        factory.ReplaceSource(buff1, [factory.Create(buff1, 0, "basic.flat.attack", 7, latest)]);
        Require(ReferenceEquals(ordered, factory.ReadSnapshot(now)) && ordered.Channels["basic.flat.attack"].Value == 5,
            "An identical retry changed Latest source precedence.");

        var raw = new[] { "opaque-original" };
        sink.ApplyBatch([new(buff2, [], [new("unmapped", null, "Pending macro", buff2, 123, 2, raw)])]);
        raw[0] = "mutated";
        var pending = factory.ReadSnapshot(now);
        receipt = sink.ApplyBatch([new(buff2, [], [new("unmapped", null, "Pending macro", buff2, 123, 2, ["opaque-original"])])]);
        Require(!receipt.Published && ReferenceEquals(pending, factory.ReadSnapshot(now))
            && pending.Diagnostics.Single(d => d.Source == buff2).RawParameters!.Single() == "opaque-original",
            "Diagnostic replay compared mutable container identity or exposed caller data.");
        sink.ApplyBatch([PlayerAttributeSourceUpdate.Remove(buff1),
            PlayerAttributeSourceUpdate.Remove(buff2),
            PlayerAttributeSourceUpdate.Remove(gear),
            PlayerAttributeSourceUpdate.Remove(level)]);
        var clean = factory.ReadSnapshot(now);
        Require(clean.Totals.Count == 0 && clean.CanCalculateCombat && !factory.RemoveSource(buff1),
            "Withdrawal left source contributions/diagnostics or republished an absent source.");
        Require(ReferenceEquals(clean, factory.ReadSnapshot(now)), "Unknown-source removal changed the exit.");
        var deadline = now.AddSeconds(1);
        var projection = new AttributeMacroProjection(
            [factory.Create(buff1, 0, "core.hit", 2, add, deadline)],
            [new(123, 2, 987654, "Unmapped test macro", ["opaque-projection"])]);
        sink.ApplyBatch([PlayerAttributeMacroFactory.CreateSourceUpdate(buff1, projection, deadline)]);
        Require(!factory.ReadSnapshot(now).CanCalculateCombat
            && factory.ReadSnapshot(now).Diagnostics.Single(d => d.EffectId == 123).RawParameters!.Single() == "opaque-projection"
            && factory.ReadSnapshot(deadline).CanCalculateCombat,
            "Macro projection preparation lost its source gap or expiration boundary.");
        return Task.CompletedTask;
    }

    private static void Require(bool condition, string message) { if (!condition) throw new Exception(message); }
    private static void Expect(Action action)
    {
        try { action(); } catch (InvalidDataException) { return; }
        throw new Exception("Expected atomic batch rejection.");
    }
}
