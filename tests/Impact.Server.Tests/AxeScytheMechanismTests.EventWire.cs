using System.Text.Json.Nodes;
using Impact.Map.Runtime;
using Impact.Persistence.Contracts;
using Impact.Server.Domain;
using Impact.Server.Persistence.ClientData;
using Impact.Service.Contracts;

internal static partial class AxeScytheMechanismTests
{
    private static void VerifyEventSourceWire(ClientResourceCatalog resources, CharacterInitialProfile profile,
        InventorySnapshot inventory, string source)
    {
        var view = MapAssetProjection.CreateView(profile, inventory, 0, new Dictionary<ushort, ushort>());
        var game = new ServiceInstanceIdentity(ServiceKind.Game, Guid.NewGuid(), Guid.NewGuid());
        var gateway = new ServiceInstanceIdentity(ServiceKind.Gateway, Guid.NewGuid(), Guid.NewGuid());
        var seed = new MapActorSeed(new(new(1, 1), game, 1, "event-wire-source"),
            new(gateway, 1, Guid.NewGuid(), ClientEndpoint.Zone), 1, 0, 1, 0,
            view.Profile, new(0, 0, 0, 0), view.EquipmentView, view.AttributeSources, view.EquipmentEvents,
            view.RegisteredSkills!, new(10, 10), profile.CurrentHp, resources.GameSha256, resources.PackageIndexSha256);
        var request = new MapReserveActorRequest(Guid.NewGuid(), seed);
        var encoded = ArchiveJson.ToElement(request);
        var restored = ArchiveJson.DeserializeValue<MapReserveActorRequest>(encoded);
        Require(ArchiveJson.Canonicalize(encoded).SequenceEqual(
            ArchiveJson.Canonicalize(ArchiveJson.ToElement(restored))),
            "Actual Map reservation changed its canonical source fingerprint: " + source);
        var catalogs = new MapGameplayCatalogs(resources,
            new ClientDataCatalog(resources.DatabasePath, resources.GameSha256, resources.PackageIndexSha256));
        var transferred = new MapAssetView(restored.Seed.Profile, restored.Seed.EquipmentView,
            restored.Seed.AttributeSources, restored.Seed.EquipmentEvents, 0);
        var rebound = catalogs.FreezeTransferredAssetView(transferred);
        Require(rebound.EquipmentEvents.Count == view.EquipmentEvents.Count, "Transferred source count changed: " + source);
        for (var index = 0; index < rebound.EquipmentEvents.Count; index++)
        {
            var incoming = restored.Seed.EquipmentEvents[index];
            var blocked = false;
            try { _ = incoming.Program; } catch (InvalidOperationException) { blocked = true; }
            var local = rebound.EquipmentEvents[index];
            Require(blocked && ReferenceEquals(local, catalogs.EquipmentEvents.Get(local.SourceEffectId ?? local.EffectId))
                && local.Program.Gaps.Count == 0,
                "Transferred program was executable or failed canonical local rebinding: " + source);
        }
        if (view.EquipmentEvents.Count != 0)
        {
            var tampered = JsonNode.Parse(encoded.GetRawText())!;
            tampered["seed"]!["equipmentEvents"]![0]!["sourceDefinitionHash"] = new string('0', 64);
            var changed = ArchiveJson.DeserializeValue<MapReserveActorRequest>(
                System.Text.Json.JsonSerializer.SerializeToElement(tampered));
            var refused = false;
            try { _ = catalogs.FreezeTransferredAssetView(transferred with { EquipmentEvents = changed.Seed.EquipmentEvents }); }
            catch (InvalidDataException) { refused = true; }
            Require(refused, "Changed current-source fingerprint was accepted: " + source);
            Require(!encoded.GetProperty("seed").GetProperty("equipmentEvents")[0].TryGetProperty("program", out _),
                "Process-local commands/delegates entered the public event source wire: " + source);
        }
        Console.WriteLine($"EVENT WIRE {source} sources={view.EquipmentEvents.Count}: actual admission roundtrip, local rebind and fingerprint refusal passed.");
    }
}
