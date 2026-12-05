using System.Security.Cryptography;
using System.Text.Json;
using Impact.Server.Domain;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Protocol;

internal static partial class FiveServiceLiveProtocolTests
{
    private sealed record BossOrdinaryGeometry(long Owner, long AssetVersionAtRead, string InventorySha256,
        InventoryContainer Container, InventoryItem? MainHand, ushort NativeLevel, BossNativeFrame AdmissionFrame,
        float DefaultBaseRange, float? BaseRange, float EntryEffectiveBase, float ConservativeBaseRange,
        string? DefinitionProvenance, string Boundary);

    private static BossOrdinaryGeometry ReadBossOrdinaryGeometry(Role role, InventorySnapshot inventory,
        ClientMainWeaponCatalog weapons, long assetVersionAtRead, BossNativeFrame admissionFrame)
    {
        ArgumentNullException.ThrowIfNull(role);
        ArgumentNullException.ThrowIfNull(inventory);
        ArgumentNullException.ThrowIfNull(weapons);
        ArgumentNullException.ThrowIfNull(admissionFrame);
        InvalidDataException Gap(string reason) => new($"ordinary-geometry: owner={role.Character.Id}, "
            + $"assetVersionAtRead={assetVersionAtRead}: {reason}");
        if (assetVersionAtRead < 0) throw Gap("the actual inventory read-boundary asset version is unavailable");
        if (admissionFrame.Observer != role.Character.Id || admissionFrame.Opcode != ZoneCharacterPackets.StateMessage)
            throw Gap("the supplied admission frame is not this owner's original S4038");
        var packet = Convert.FromHexString(admissionFrame.Hex);
        var reader = new PacketReader(packet);
        if (reader.U16() != ZoneCharacterPackets.StateMessage || reader.U32() != role.Character.Id)
            throw Gap("the original S4038 opcode/actor differs from its recorded observer");
        // Current S4038 has three length-prefixed strings before the level.
        // Never borrow a fixed character-name offset or a learned skill level.
        reader.String(); reader.String(); reader.String();
        reader.U32(); reader.Byte(); reader.U32();
        var level = reader.U16();
        if (level is 0 or > byte.MaxValue) throw Gap($"native level{level} is outside the current player profile range");
        if (role.Character.ClassId <= 0) throw Gap("the retained character has no positive class mask");
        if (inventory.Containers.Select(value => value.Id).Distinct().Count() != inventory.Containers.Count)
            throw Gap("inventory container identities are ambiguous");
        var groups = inventory.Containers.Where(value => value.Kind == InventoryContainerKind.Equipment
            && value.GroupId == 0).ToArray();
        if (groups.Length != 1 || groups[0].Capacity <= 6)
            throw Gap("a unique equipment group0 with current main/sub slots5/6 is required");
        var container = groups[0];
        var equipped = inventory.Items.Where(value => value.ContainerId == container.Id).ToArray();
        if (equipped.Any(value => value.CharacterId != role.Character.Id || value.Slot >= container.Capacity)
            || equipped.Select(value => value.Slot).Distinct().Count() != equipped.Length)
            throw Gap($"equipment container{container.Id} has a foreign owner, invalid slot or duplicate address");
        var mains = equipped.Where(value => value.Slot == 5).ToArray();
        if (mains.Length > 1) throw Gap($"equipment container{container.Id}/slot5 is ambiguous");
        var main = mains.SingleOrDefault();
        var defaultRange = weapons.GetDefaultOrdinaryRange();
        if (!float.IsFinite(defaultRange) || defaultRange < 0)
            throw Gap("the qualified C_Parameter85 default ordinary range is not finite and nonnegative");
        float? weaponRange = null;
        string? provenance = null;
        if (main is not null)
        {
            if (main.InstanceId <= 0 || main.TemplateId == 0 || main.Quantity != 1)
                throw Gap($"main instance{main.InstanceId}/template{main.TemplateId} requires a real identity and quantity1");
            if (!weapons.TryGetDefinition(main.TemplateId, out var definition, out var reason))
                throw Gap($"main template{main.TemplateId} has no qualified current weapon definition: {reason}");
            if (definition.ItemId != main.TemplateId || definition.WeaponClassMask != checked((uint)role.Character.ClassId)
                || definition.TemplateClassMask != 0 && (definition.TemplateClassMask & checked((uint)role.Character.ClassId)) == 0
                || level < definition.RequiredLevel || definition.MaximumLevel != 0 && level > definition.MaximumLevel)
                throw Gap($"main instance{main.InstanceId}/template{main.TemplateId} does not select native class{role.Character.ClassId}/level{level}");
            if (main.Field58 != definition.MaximumDurability || main.Durability > definition.MaximumDurability
                || unchecked((short)main.Durability) < 0)
                throw Gap($"main instance{main.InstanceId} has durability{main.Durability}/field58={main.Field58}, definition maximum{definition.MaximumDurability}");
            if (main.ExpiresUtcSeconds != 0 && main.ExpiresUtcSeconds <= DateTimeOffset.UtcNow.ToUnixTimeSeconds())
                throw Gap($"main instance{main.InstanceId} is already expired at geometry capture");
            if (!float.IsFinite(definition.BaseRange) || definition.BaseRange < 0)
                throw Gap($"main template{main.TemplateId} has an invalid qualified ordinary base range");
            weaponRange = definition.BaseRange;
            provenance = definition.Provenance;
        }
        var effective = main is { Durability: > 0 } ? weaponRange!.Value : defaultRange;
        // Combat wear can change nonzero durability to zero. Both branches use
        // these same catalog values, so the minimum remains a conservative
        // spatial bound without repeated PG reads or fabricated live cache.
        var conservative = main is { Durability: > 0 } ? MathF.Min(defaultRange, weaponRange!.Value) : defaultRange;
        var inventoryBytes = JsonSerializer.SerializeToUtf8Bytes(new
        {
            Containers = inventory.Containers.OrderBy(value => value.Id).ToArray(),
            Items = inventory.Items.OrderBy(value => value.ContainerId).ThenBy(value => value.Slot)
                .ThenBy(value => value.InstanceId).ToArray()
        });
        return new(role.Character.Id, assetVersionAtRead, Convert.ToHexString(SHA256.HashData(inventoryBytes)),
            container, main, level, admissionFrame, defaultRange, weaponRange, effective, conservative, provenance,
            "The supplied asset version labels the real inventory read boundary; InventorySnapshot carries no version and this helper does not assert atomicity across separate reads. "
            + "Native level comes only from this connection's supplied original owner S4038. Geometry uses the current qualified weapon/default catalog, not full offensive/effect qualification. "
            + "EntryEffectiveBase is the captured durability branch; ConservativeBaseRange also covers wear to zero. No weapon or already-zero durability uses the qualified default. "
            + "Add the actual player and Boss body radii plus the existing public ordinary1.5 padding to obtain the respective total R. "
            + "Equipment/instance/slot changes, repair, expiry or native-level changes invalidate this capture; original Map admission and native outcomes remain authoritative. No PG reads, profile construction or gameplay result is performed here.");
    }
}
