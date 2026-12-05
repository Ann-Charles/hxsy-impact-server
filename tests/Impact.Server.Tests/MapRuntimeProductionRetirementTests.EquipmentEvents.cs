using Impact.Map.Runtime;
using Impact.Persistence.Contracts;
using Impact.Server.Domain;
using Impact.Server.Persistence.ClientData;
using Impact.Service.Contracts;

internal static partial class MapRuntimeProductionRetirementTests
{
    private static void VerifyTransferredEquipmentEventPrograms(ClientResourceCatalog resources, ClientItemCatalog items)
    {
        var data = new ClientDataCatalog("work/runtime/sqlite/impact_client_18_0_1_58.db",
            resources.GameSha256, resources.PackageIndexSha256);
        var catalogs = new MapGameplayCatalogs(resources, data);
        var equipped = StarterInventory.ForClass(4).Select((entry, index) =>
            InventoryItemFactory.CreateBase(items.GetItem(entry.TemplateId)!, 1) with
            { InstanceId = index + 1, ContainerId = entry.ContainerId, Slot = entry.Slot, BindFlags = entry.BindFlags }).ToArray();
        var inventory = new InventorySnapshot([new(0, 30), new(1, 32, InventoryContainerKind.Equipment)], equipped);
        var permanent = new ClientStrengtheningAttributeCatalog(resources, items.GetItem, new(resources))
            .Rebuild(CharacterInitialProfile.Create(4), inventory);
        var source = MapAssetProjection.CreateView(permanent.Profile, inventory, 1);
        var original = source.EquipmentEvents.FirstOrDefault(value => value.DurationTenths > 0
            && value.Program.BasicAttributes.Count > 0)
            ?? throw new InvalidDataException("Current starter set lacks its real timed attribute event fixture.");
        var transported = ArchiveJson.DeserializeValue<MapAssetView>(ArchiveJson.ToElement(source));
        var raw = transported.EquipmentEvents.Single(value => value.EffectId == original.EffectId);
        var unboundRejected = false;
        try { _ = raw.Program; } catch (InvalidOperationException) { unboundRejected = true; }
        Require(original.Program.Definition.RuntimeProgram is not null && unboundRejected,
            "The event fixture did not cross the real public codec/runtime identity boundary.");
        var rebound = catalogs.FreezeTransferredAssetView(transported);
        var actual = rebound.EquipmentEvents.Single(value => value.EffectId == original.EffectId);
        Require(actual.Program.Definition.RuntimeProgram is not null
            && ReferenceEquals(actual, rebound.Profile.AttributeBuildPlan!.EquipmentEvents.Single(value => value.EffectId == actual.EffectId))
            && ArchiveJson.Canonicalize(ArchiveJson.ToElement(raw)).AsSpan()
                .SequenceEqual(ArchiveJson.Canonicalize(ArchiveJson.ToElement(actual))),
            "Canonical event rebind changed public values or failed to install its local pinned program in the attribute plan.");

        var owner = new CombatEffectEntity(1, Guid.NewGuid());
        var runtime = new CandidateCombatEffectRuntime(catalogs.TargetSkills.Effects.Programs.Get, (_, _, _) => null, _ => 0);
        runtime.RegisterOwner(owner, SceneKnownEnchantState.KnownEmpty, CandidateEffectControlSnapshot.KnownEmpty);
        CandidateCombatEffectApplication Apply(EquipmentEffectEvent value) => new(value.EffectId, owner, owner, 1, 1, value.DurationTenths)
            { ProgramOverride = value.Program };
        var overrideRejected = false;
        try { _ = runtime.PrepareBatch([Apply(raw)], TimeSpan.Zero); }
        catch (InvalidOperationException) { overrideRejected = true; }
        Require(overrideRejected, "An unbound transferred event exposed an executable override.");
        var applied = runtime.ApplyBatch([Apply(actual)], TimeSpan.Zero);
        Require(applied.Accepted && runtime.Snapshot(owner).Count == 1
            && runtime.AttributeSources(owner).Single().BasicAttributes.SequenceEqual(actual.Program.BasicAttributes),
            "A real codec-roundtripped event failed to execute or lost its timed attribute consumer after canonical rebind.");
        Require(runtime.Advance(TimeSpan.FromMilliseconds(actual.DurationTenths * 100L + 1)).Accepted
            && runtime.Snapshot(owner).Count == 0, "A rebound event lost its canonical expiration/rollback program.");

        var game = Identity(ServiceKind.Game); var map = Identity(ServiceKind.Map);
        var authority = new CharacterOwnerIdentity(new(1, 1), game, 1, "event-transfer-fixture");
        var actor = new SceneActorIdentity(new("event-transfer-map", 0, 1, map), 1, Guid.NewGuid(), Guid.NewGuid());
        var identity = new CommonOperationIdentity(Guid.NewGuid(), Guid.NewGuid(), authority, actor,
            new("event-transfer", 1, 1, new('a', 64), 1), CommonConsistency.OrdinaryMemory, null);
        var update = new MapAssetUpdate(identity.OperationId, authority, actor, 1, 2, 0, 1)
            { EquipmentEvents = source.EquipmentEvents };
        var increment = ArchiveJson.DeserializeValue<MapAssetUpdate>(ArchiveJson.ToElement(update));
        var replaced = catalogs.FreezeTransferredAssetView(MapAssetProjection.ApplyUpdate(rebound, 0, identity, increment));
        Require(ReferenceEquals(actual, replaced.EquipmentEvents.Single(value => value.EffectId == actual.EffectId)),
            "A typed event replacement bypassed canonical qualification or lost stable cached event identity.");
        EquipmentEffectEvent ForgedProgram(CurrentCombatEffectDefinition definition) => new(original.EffectId,
            original.Trigger, original.Probability, original.DurationTenths, original.CooldownTenths,
            original.Program with { Definition = definition })
            { RequiresPhysicalCritical = original.RequiresPhysicalCritical, SourceEffectId = original.SourceEffectId };
        var rawFields = original.Program.Definition.RawFields.ToArray(); rawFields[0] = "0";
        foreach (var forged in new[]
        {
            raw with { Probability = raw.Probability == 100 ? (byte)99 : (byte)(raw.Probability + 1) },
            ForgedProgram(original.Program.Definition with { SourceSha256 = new('0', 64) }),
            ForgedProgram(original.Program.Definition with { ResourceHash = new('0', 16) }),
            ForgedProgram(original.Program.Definition with { RawFields = rawFields })
        })
            RejectBusinessSource(() => catalogs.FreezeTransferredAssetView(transported with { EquipmentEvents = [forged] }),
                "a changed transferred event header, hash or source row");
    }
}
