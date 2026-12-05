namespace Impact.Server.Protocol;

// .58 / 798360b01a81bb1dd5b38d5b05488cbb6282e9ff70926ea626ad2cab46c247b4.
// S554: factory1410E5C00 -> reader141137E50 -> dispatch141170590
// -> vtable1414C4BD0+504 -> consumer140410E10. Not S36408.
public static class EidolonPackets
{
    public const ushort AddMessage = 62569;
    public const ushort StateMessage = 554;
    public const ushort AttributeMessage = 2962;
    public const ushort StarAttribute = 22;
    public const ushort SummonSkill = 62029;
    // Protocol's special biology template, not an item/partner success exception.
    public const ushort ActorTemplate = 63500;

    // Current factory1410D5490 -> reader14112DB80 -> dispatch14116F650
    // -> bridge+856/140408430 ->1403BEE50. The last DWORD is the
    // C_Partner key; the earlier DWORD is the account-local runtime identity.
    public static byte[] AddTeamMember(ushort slot, uint partner)
    {
        if (slot >= 4 || partner is 0 or > ushort.MaxValue) throw new ArgumentOutOfRangeException(nameof(partner));
        return new PacketWriter(AddMessage).U16(slot).U32(partner).U32(partner).Byte(0).Build();
    }

    public static byte[] Level(ushort slot, ushort level)
    {
        if (slot >= 4 || level == 0) throw new ArgumentOutOfRangeException(nameof(slot));
        return new PacketWriter(AttributeMessage).U16(slot).U16(0).U32(level).String(string.Empty).Build();
    }
    // Current partner property selector2 writes the XP cache at +60.
    public static byte[] Experience(ushort slot, uint experience) => new PacketWriter(AttributeMessage)
        .U16(slot).U16(2).U32(experience).String(string.Empty).Build();
    // S1109 current reader/consumer140408E30. Type69 item points and quantities
    // are local feed bookkeeping; the frame also refreshes the native teaching UI.
    public static byte[] Feed(ushort slot, uint item, uint points, ushort quantity, uint total)
        => new PacketWriter(1109).U16(slot).U32(item).U32(points).U16(quantity).U32(total).U16(0).Build();

    // Current 140409410 -> 1404F7470 selector22 stores partner+530.
    // The six growth getters use this 1..4 value to select C_Partner's star band.
    public static byte[] Star(ushort slot, byte star)
    {
        if (slot >= 4 || star is < 1 or > 4) throw new ArgumentOutOfRangeException(nameof(star));
        return new PacketWriter(AttributeMessage).U16(slot).U16(StarAttribute).U32(star).String(string.Empty).Build();
    }

    // These selectors write the non-bank partner's native final-stat cache.
    // Current 1404F7470: 5/+204 attack, 6/+208 critical, 7/+212 speed,
    // 4/+216 HP, 8/+220 defence, 9/+224 evasion. Growth inputs remain
    // distinct from unimplemented guardian/equipment contributions.
    public static byte[][] BaseAttributes(ushort slot, Impact.Server.Domain.EidolonBaseAttributes attributes)
    {
        if (slot >= 4 || attributes.Attack < 0 || attributes.Critical < 0 || attributes.Speed < 0
            || attributes.MaxHp <= 0 || attributes.Defence < 0 || attributes.Evasion < 0)
            throw new ArgumentOutOfRangeException(nameof(attributes));
        return [Attribute(5, attributes.Attack), Attribute(6, attributes.Critical), Attribute(7, attributes.Speed),
            Attribute(4, attributes.MaxHp), Attribute(8, attributes.Defence), Attribute(9, attributes.Evasion)];

        byte[] Attribute(ushort key, int value) => new PacketWriter(AttributeMessage).U16(slot).U16(key)
            .U32(checked((uint)value)).String(string.Empty).Build();
    }

    public static byte[][] TeamSnapshot(Impact.Server.Domain.EidolonSnapshot snapshot,
        Func<Impact.Server.Domain.EidolonState, Impact.Server.Domain.EidolonBaseAttributes> attributes)
    {
        var frames = new List<byte[]>();
        foreach (var team in snapshot.Team.OrderBy(value => value.Slot))
        {
            var owned = snapshot.Owned.SingleOrDefault(value => value.PartnerClientId == team.PartnerClientId)
                ?? throw new InvalidDataException("Eidolon team initialization contains an unowned partner.");
            frames.Add(AddTeamMember(team.Slot, owned.PartnerClientId));
            frames.Add(Level(team.Slot, owned.Level));
            frames.Add(Experience(team.Slot, owned.Experience));
            frames.Add(Star(team.Slot, owned.Star));
            frames.AddRange(BaseAttributes(team.Slot, attributes(owned)));
            frames.Add(Status(team.Slot, false));
        }
        // Map never auto-resummons across owner generations or scene transfer.
        frames.Add(State(false, 0));
        return frames.ToArray();
    }

    public static byte[] State(bool active, ushort slot, uint comboCooldownTenths = 0)
    {
        if (slot >= 4) throw new ArgumentOutOfRangeException(nameof(slot));
        return new PacketWriter(StateMessage).Byte(active ? (byte)1 : (byte)0)
            .U16(slot).U32(comboCooldownTenths).Build();
    }

    // Reader14112E700; 140409410 -> 1404F7470 selector3 writes partner+8.
    // Current UI sends operation0 for active status1/2, otherwise operation1.
    public static byte[] Status(ushort slot, bool active)
    {
        if (slot >= 4) throw new ArgumentOutOfRangeException(nameof(slot));
        return new PacketWriter(AttributeMessage).U16(slot).U16(3).U32(active ? 1u : 0u).String(string.Empty).Build();
    }
}
