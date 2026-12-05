using Impact.Server.Domain;
using Impact.Server.Persistence.ClientData;

// Pure source-ledger/time-view regression. No SharedSceneInstance, runtime
// owner registration, account, database fixture or native session is created.
internal static class BiologyEffectSourceOwnershipTests
{
    internal static Task Run()
    {
        var resources = new ClientResourceCatalog(ClientResourceIdentity.DatabasePath(Directory.GetCurrentDirectory()),
            ClientResourceIdentity.GameSha256, ClientResourceIdentity.PackageIndexSha256);
        var program = new CurrentSkillEffectCatalog(resources).Programs.Get(50435).Program?.EventProgram?.Program
            ?? throw new InvalidOperationException("The current event projection is unavailable.");
        Require(program.Gaps.Count == 0 && program.BasicAttributes.Any(macro => macro.Kind == 2034),
            "The current native finite2034 event projection is unavailable.");
        // Actor/incarnation is the original B2 source identity. This is only a
        // value-level ownership test, never another actual source registration.
        var owner = new CombatEffectEntity(3221226356, Guid.Parse("a1af74dc-2df6-4ff4-98e5-ad881106b7fe"));
        var factory = new PlayerAttributeFactory(owner.ActorId,
            PlayerAttributeMacroFactory.QualifiedDefinitions.Concat(BuffAttributeProjection.Definitions));
        var bridge = new BuffAttributeContributionBridge(owner, factory);
        var instance = new CandidateCombatEffectInstance(Guid.Parse("69b1cfa0-c040-4d8f-8b3e-5ac09b34048d"),
            program.Definition, owner, 80, 1, TimeSpan.Zero, TimeSpan.FromSeconds(6));
        var source = bridge.Source(BuffAttributeProducer.Combat, instance.InstanceId.ToString("N"));
        var expiry = DateTimeOffset.UnixEpoch.AddSeconds(6);
        var projection = PlayerAttributeMacroFactory.Project(program.Definition with
            { Macros = program.BasicAttributes, EventMacroSlots = [] }, source, factory, expiry, biologyOwner: true);
        Require(projection.Complete && projection.Contributions.Count > 0,
            "The current event macro did not produce real qualified source rows.");
        bridge.ApplySnapshot(owner, BuffAttributeProducer.Combat, 1, [new(source, projection.Contributions)]);
        var before = factory.ReadSnapshot(expiry.AddTicks(-1));
        Require(bridge.QualifiesCombatAttributeSource(owner, instance, before, instance.ExpiresAt!.Value - TimeSpan.FromTicks(1)),
            "The finite source failed before its real deadline.");
        var at = factory.ReadSnapshot(expiry);
        var after = factory.ReadSnapshot(expiry.AddSeconds(1));
        var legacyEffectiveOnly = at.Totals.Any(total => total.Sources.Any(row => row.Source.Kind == AttributeSourceKind.Buff
            && row.EffectId == instance.Definition.EffectId));
        Require(!legacyEffectiveOnly && factory.ReadSources(AttributeSourceKind.Buff).Contains(source)
            && factory.OwnsSourceRows(source, instance.Definition.EffectId)
            && bridge.QualifiesCombatAttributeSource(owner, instance, at, TimeSpan.FromSeconds(6))
            && bridge.QualifiesCombatAttributeSource(owner, instance, after, TimeSpan.FromSeconds(7)),
            "ReadSnapshot swept formal rows, retained expired values or rejected the exact installed source at its deadline.");
        Require(!bridge.QualifiesCombatAttributeSource(owner, instance with { InstanceId = Guid.NewGuid() }, before, TimeSpan.FromSeconds(5))
            && !bridge.QualifiesCombatAttributeSource(owner, instance with { InstanceId = Guid.NewGuid() }, after, TimeSpan.FromSeconds(7))
            && !bridge.QualifiesCombatAttributeSource(owner with { Incarnation = Guid.NewGuid() }, instance, after, TimeSpan.FromSeconds(7)),
            "A different instance or actor generation borrowed the same effect's source rows.");
        factory.RemoveSource(source);
        Require(!bridge.QualifiesCombatAttributeSource(owner, instance, after, TimeSpan.FromSeconds(7)),
            "A bridge's old accepted list stood in for the actual removed factory sink.");
        var foreign = bridge.Source(BuffAttributeProducer.Fury, instance.InstanceId.ToString("N"));
        factory.ReplaceSource(foreign, projection.Contributions.Select(row => row with { Source = foreign }));
        Require(!bridge.QualifiesCombatAttributeSource(owner, instance, factory.ReadSnapshot(expiry), TimeSpan.FromSeconds(6)),
            "Another producer with the same effect/instance suffix replaced the Combat source proof.");
        factory.ReplaceSource(source, [], [new("source-proof-gap", null, "Diagnostics are not compiled rows", source,
            instance.Definition.EffectId, ExpiresAt: expiry)]);
        Require(factory.ReadSources(AttributeSourceKind.Buff).Contains(source)
            && !factory.OwnsSourceRows(source, instance.Definition.EffectId)
            && !bridge.QualifiesCombatAttributeSource(owner, instance, factory.ReadSnapshot(expiry), TimeSpan.FromSeconds(6)),
            "An expired diagnostic-only source was accepted as an installed attribute producer.");
        Console.WriteLine("Biology source time-view: canonical2034 finite rows, deadline exclusion without sweep, exact instance/incarnation/producer, removed and diagnostic-only sink rejection PASS.");
        return Task.CompletedTask;
    }

    private static void Require(bool condition, string reason)
    { if (!condition) throw new InvalidOperationException(reason); }
}
