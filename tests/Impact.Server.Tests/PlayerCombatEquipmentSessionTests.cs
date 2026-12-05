using Impact.Server.Domain;
using Impact.Server.Persistence.ClientData;

internal static partial class PlayerTargetSkillSessionTests
{
    public static async Task VerifyCombatEquipmentSnapshotReuse()
    {
        var resources = new ClientResourceCatalog(Canonical, GameHash, IndexHash);
        var map = new ClientSceneCatalog(Canonical, GameHash, IndexHash).GetMap(2)!;
        var f = new Fixture(resources, map, equip: false);
        await using var wire = await Transport.Open(f);
        await wire.Enter();
        var bare = wire.ReadEquipment();
        Require(bare.Capability is null && bare.UnarmedCapability is not null, "Login did not qualify the actual empty main hand.");
        var rebuilds = f.Contributions.RebuildCalls;
        for (var i = 0; i < 100; i++)
            Require(ReferenceEquals(wire.ReadEquipment().UnarmedCapability, bare.UnarmedCapability), "Repeated battle reads rebuilt the unarmed capability.");
        Require(f.Contributions.RebuildCalls == rebuilds, "Repeated battle reads recomputed equipment contributions.");
        await wire.Move(new(0, 0, 0), new(0, 0, 2)); await wire.Drain();
        Require(ReferenceEquals(wire.ReadEquipment().UnarmedCapability, bare.UnarmedCapability)
            && f.Contributions.RebuildCalls == rebuilds, "Bag movement invalidated the equipment projection.");
        await wire.Move(new(0, 0, 2), new(1, 0, 5)); await wire.Drain();
        var armed = wire.ReadEquipment();
        Require(armed.Capability is { ActionId: 1320 } && f.Contributions.RebuildCalls > rebuilds,
            "Equipment commit did not replace the empty-hand combat snapshot.");
        rebuilds = f.Contributions.RebuildCalls;
        for (var i = 0; i < 100; i++)
            Require(ReferenceEquals(wire.ReadEquipment().Capability, armed.Capability), "Stable equipped battle reads rebuilt the weapon capability.");
        Require(f.Contributions.RebuildCalls == rebuilds, "Stable equipped battle reads recomputed equipment contributions.");
        await wire.Move(new(1, 0, 5), new(0, 0, 0)); await wire.Drain();
        var removed = wire.ReadEquipment();
        Require(removed.Capability is null && removed.UnarmedCapability is not null && f.Contributions.RebuildCalls > rebuilds,
            "Removing equipment left its armed action or contributions cached.");
    }
}
