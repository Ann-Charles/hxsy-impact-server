using Impact.Server.Domain;
using Impact.Server.Persistence.ClientData;

internal static class BuffAttributeContributionTests
{
    public static Task Run()
    {
        VerifyWatermarksAndReconciliation();
        VerifySceneLifecycleAndAtomicBatch();
        return Task.CompletedTask;
    }

    private static PlayerAttributeFactory Factory(uint actor, CharacterInitialProfile profile)
    {
        var factory = new PlayerAttributeFactory(actor,
            PlayerAttributeMacroFactory.QualifiedDefinitions.Concat(BuffAttributeProjection.Definitions));
        factory.CompileCombatCore(_ => PlayerCombatAttributeCore.FromProfile(profile));
        return factory;
    }

    private static void VerifyWatermarksAndReconciliation()
    {
        var profile = CharacterInitialProfile.Create(4);
        var factory = Factory(7, profile);
        var owner = new CombatEffectEntity(7, Guid.NewGuid());
        var bridge = new BuffAttributeContributionBridge(owner, factory);
        var source = bridge.Source(BuffAttributeProducer.Combat, "first");
        var second = bridge.Source(BuffAttributeProducer.Combat, "second");
        PlayerAttributeSourceUpdate State(AttributeSource id, double value) => new(id,
            [factory.Create(id, 0, "core.hit", value, PlayerAttributeMacroFactory.EquipmentAdd)]);
        var before = factory.ReadSnapshot(DateTimeOffset.UnixEpoch);
        var applied = bridge.ApplySnapshot(owner, BuffAttributeProducer.Combat, 1, [State(source, 3), State(second, 5)]);
        var active = factory.ReadSnapshot(DateTimeOffset.UnixEpoch);
        Require(applied.ChangedSources == 2 && active.Revision == before.Revision + 1
            && active.Channels["core.hit"].Value == 8, "A complete batch did not publish exactly one additive snapshot.");
        Require(!bridge.ApplySnapshot(owner, BuffAttributeProducer.Combat, 1, [State(source, 3), State(second, 5)]).Published
            && ReferenceEquals(active, factory.ReadSnapshot(DateTimeOffset.UnixEpoch)), "Replay stacked or published a new version.");
        Expect(() => bridge.ApplySnapshot(owner, BuffAttributeProducer.Combat, 1, [State(source, 9)]));
        Expect(() => bridge.ApplySnapshot(owner with { Incarnation = Guid.NewGuid() }, BuffAttributeProducer.Combat, 2, []));
        var invalid = State(second, 5) with { Contributions = [State(second, 5).Contributions[0] with { ActorId = 99 }] };
        Expect(() => bridge.ApplySnapshot(owner, BuffAttributeProducer.Combat, 2, [State(source, 20), invalid]));
        Require(ReferenceEquals(active, factory.ReadSnapshot(DateTimeOffset.UnixEpoch)), "A failed batch published its valid first source.");
        Require(!bridge.ApplySnapshot(owner, BuffAttributeProducer.Combat, 2, [State(source, 3), State(second, 5)]).Published
            && ReferenceEquals(active, factory.ReadSnapshot(DateTimeOffset.UnixEpoch)), "A newer identical notification changed the attribute version.");
        bridge.ApplySnapshot(owner, BuffAttributeProducer.Combat, 3, []);
        var removed = factory.ReadSnapshot(DateTimeOffset.UnixEpoch);
        Expect(() => bridge.ApplySnapshot(owner, BuffAttributeProducer.Combat, 1, [State(source, 3)]));
        Require(!removed.Channels.ContainsKey("core.hit"), "An old add resurrected a removed source.");

        // Deliberately corrupt the sink behind the producer, then replay its
        // authoritative empty state. Also reconcile a previous incarnation.
        factory.ReplaceSource(source, State(source, 3).Contributions);
        Require(bridge.ApplySnapshot(owner, BuffAttributeProducer.Combat, 3, []).Published
            && !factory.ReadSnapshot(DateTimeOffset.UnixEpoch).Channels.ContainsKey("core.hit"),
            "A same-version replay relied on a cached sent-source list.");
        var orphan = new AttributeSource(AttributeSourceKind.Buff, "old-incarnation/orphan");
        var equipment = new AttributeSource(AttributeSourceKind.Equipment, "equipment-instance");
        factory.ReplaceSource(orphan, State(orphan, 8).Contributions);
        factory.ReplaceSource(equipment, State(equipment, 4).Contributions);
        bridge.Reconcile();
        Require(factory.ReadSources(AttributeSourceKind.Buff).Count == 0
            && factory.ReadSnapshot(DateTimeOffset.UnixEpoch).Channels["core.hit"].Value == 4,
            "Reconciliation retained orphan Buff contributions or removed equipment.");
        bridge.Retire();
        Expect(() => bridge.ApplySnapshot(owner, BuffAttributeProducer.Combat, 4, []));
    }

    private static void VerifySceneLifecycleAndAtomicBatch()
    {
        var resources = new ClientResourceCatalog("work/runtime/sqlite/impact_client_18_0_1_58.db",
            ClientPlayerAttributeCatalog.CurrentGameSha256, ClientPlayerAttributeCatalog.CurrentPackageIndexSha256);
        var catalog = new ClientCombatEffectProgramCatalog(new(resources), new(resources));
        var original = catalog.Get(120679).Program!;
        var raw = original.Definition.RawFields.ToArray(); raw[40] = "3";
        var layered = original with
        {
            Definition = original.Definition with { RawMaximumStack = 3, RawFields = raw },
            Once = []
        };
        var profile = CharacterInitialProfile.Create(4);
        var core = PlayerCombatAttributeCore.FromProfile(profile);
        var clock = new Clock();
        var world = new SharedSceneInstance(new("buff-attributes"), [], clock);
        ScenePlayerLease Register(uint id) => world.RegisterPlayer(id, id, new(0, 0), profile.CurrentHp,
            profile.MaxHp, profile.Level, core.Defensive, offensiveCache: core.Offensive);
        var lease = Register(1);
        var other = Register(2);
        var owner = new CombatEffectEntity(lease.ActorId, lease.Token);
        var target = new CombatEffectEntity(other.ActorId, other.Token);
        var runtime = new CandidateCombatEffectRuntime(id => id == layered.Definition.EffectId ? new(layered, null) : catalog.Get(id),
            (_, _, _) => null, _ => 0);
        runtime.RegisterOwner(owner, SceneKnownEnchantState.KnownEmpty, CandidateEffectControlSnapshot.KnownEmpty);
        runtime.RegisterOwner(target, SceneKnownEnchantState.KnownEmpty, CandidateEffectControlSnapshot.KnownEmpty);
        var channel = BuffAttributeProjection.ElementId(CandidateEffectElementField.SelfSpellRate, 4);
        CandidateEffectBatchProposal Grant(CombatEffectEntity entity, int stacks = 1, int duration = 10) =>
            runtime.PrepareBatch([new(layered.Definition.EffectId, entity, entity, 1, stacks, duration)], world.Snapshot().Elapsed);
        Require(world.TryCommitCombatEffectState(Grant(owner, 2)) && world.ReadPlayerAttributes(lease)!.Channels[channel].Value == 3,
            "The source projection multiplied a non-linear Start command by its stack count.");
        Require(world.TryCommitCombatEffectState(Grant(owner)) && world.ReadPlayerAttributes(lease)!.Channels[channel].Value == 6,
            "A positive Reset lost its actual accumulated contribution.");
        var stable = world.ReadPlayerAttributes(lease)!;
        Require(world.TryCommitCombatEffectState(runtime.PrepareOwnerRegistrations([]))
            && ReferenceEquals(stable, world.ReadPlayerAttributes(lease)), "A no-change producer notification republished attributes.");

        // Bind the completed attribute module while Buffs are active. Transfer
        // must preserve them, rather than clearing a still-live runtime source.
        var replacementFactory = Factory(1, profile);
        Require(world.BindPlayerAttributeFactory(lease, replacementFactory)
            && world.ReadPlayerAttributes(lease)!.Channels[channel].Value == 6,
            "Binding the attribute module dropped active Buff contributions.");
        Require(world.TryCommitCombatEffectState(runtime.PrepareRemoval(owner, [layered.Definition.EffectId]))
            && !world.ReadPlayerAttributes(lease)!.Channels.ContainsKey(channel), "Removal left a contribution.");
        Require(world.TryCommitCombatEffectState(Grant(owner)), "Expiry fixture grant failed.");
        var pending = runtime.PrepareRemoval(owner, [layered.Definition.EffectId]);
        clock.Advance(TimeSpan.FromSeconds(1));
        Require(!world.TryCommitCombatEffectState(pending) && runtime.Snapshot(owner).Count == 0
            && !world.ReadPlayerAttributes(lease)!.Channels.ContainsKey(channel), "Expiry retained sources or committed a stale proposal.");

        var invalidFactory = Factory(2, profile);
        invalidFactory.CompileCombatCore(totals => totals.Any(t => t.Definition.Id == channel)
            ? throw new InvalidDataException("fixture compiler rejects this channel") : core);
        Require(world.BindPlayerAttributeFactory(other, invalidFactory), "Rejecting compiler fixture failed to bind.");
        var firstFrame = world.ReadPlayerAttributes(lease);
        var secondFrame = world.ReadPlayerAttributes(other);
        var batch = runtime.PrepareBatch([new(layered.Definition.EffectId, owner, owner, 1, 1, 10),
            new(layered.Definition.EffectId, target, target, 1, 1, 10)], world.Snapshot().Elapsed);
        Require(!world.TryCommitCombatEffectState(batch) && runtime.Snapshot(owner).Count == 0 && runtime.Snapshot(target).Count == 0
            && ReferenceEquals(firstFrame, world.ReadPlayerAttributes(lease))
            && ReferenceEquals(secondFrame, world.ReadPlayerAttributes(other)), "A later player's failure published the earlier player's batch.");

        Require(world.TryCommitCombatEffectState(Grant(owner, duration: -2)), "Death fixture grant failed.");
        Require(world.TryCommitPlayerHealth(lease, a => new ScenePersistedHealth<bool>(true, 0, a.MaxHp), out _)
            && runtime.Snapshot(owner).Count == 0 && !world.ReadPlayerAttributes(lease)!.Channels.ContainsKey(channel),
            "Death left its transient Buff or attribute contribution.");
        var reentered = Register(1);
        Require(world.ReadPlayerAttributes(lease) is null && world.ReadPlayerAttributes(reentered)!.Channels.Count == 0
            && !world.ApplyPlayerBuffAttributeSnapshot(lease, BuffAttributeProducer.Combat, 100, []),
            "Reconnect inherited transient contributions or accepted the previous lease.");
        Require(world.ReconcilePlayerBuffAttributes(reentered), "Login reconciliation failed.");
    }

    private sealed class Clock : TimeProvider
    {
        private long timestamp;
        public override long TimestampFrequency => TimeSpan.TicksPerSecond;
        public override long GetTimestamp() => timestamp;
        public override DateTimeOffset GetUtcNow() => DateTimeOffset.UnixEpoch.AddTicks(timestamp);
        public void Advance(TimeSpan value) => timestamp += value.Ticks;
    }
    private static void Require(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
    private static void Expect(Action action)
    {
        try { action(); }
        catch (InvalidDataException) { return; }
        throw new InvalidOperationException("Expected a rejected Buff contribution batch.");
    }
}
