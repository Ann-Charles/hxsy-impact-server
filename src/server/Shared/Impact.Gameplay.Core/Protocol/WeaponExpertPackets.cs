using Impact.Server.Domain;

namespace Impact.Server.Protocol;

// Current .58 secondary bridge1414C5CF0, bound to xmmword141F5DFF0.high
// by140314FB0. Do not confuse other bridge objects' identical virtual slots.
public static class WeaponExpertPackets
{
    public const ushort ChangeRequest = 64683;
    public const ushort LearnRequest = 53947;
    public const ushort ResetRequest = 39924;
    public const ushort StateMessage = 59414;
    public const ushort LevelExperienceMessage = 25285;
    public const ushort ResetMessage = 5766;

    // Current140415A50: key1049 =1008+case41 writes player+3088 and
    // refreshes WeaponExpertWnd. Key23 writes PlayerData+100 and point UI.
    public static byte[] Selection(uint actorId, short branch)
    {
        if (actorId == 0 || branch is < -1 or > 1) throw new InvalidDataException("weapon-expert-selection-invalid");
        return new PacketWriter(ActorStatePackets.PropertyAbsoluteMessage).U32(actorId).U16(1049)
            .U32(BitConverter.SingleToUInt32Bits(branch)).Byte(0).Build();
    }
    public static byte[] Budget(uint actorId, int points)
    {
        if (actorId == 0 || points is < 0 or > 510) throw new InvalidDataException("weapon-expert-budget-invalid");
        return new PacketWriter(ActorStatePackets.PropertyAbsoluteMessage).U32(actorId).U16(23)
            .U32(BitConverter.SingleToUInt32Bits(points)).Byte(0).Build();
    }

    public static short ReadBranch(PacketReader reader)
    {
        var branch = unchecked((short)reader.U16()); reader.End();
        if (branch is < 0 or > 1) throw new InvalidDataException("weapon-expert-branch-invalid");
        return branch;
    }
    // Current140389770: u16 cardinality + (u32 original expert row ID,i16
    // signed rank delta). This is a delta command, not a replacement snapshot.
    public static IReadOnlyDictionary<uint, short> ReadLearn(PacketReader reader)
    {
        var count = reader.U16();
        if (count == 0 || count > 256 || reader.Remaining != count * 6)
            throw new InvalidDataException("weapon-expert-learn-layout");
        var result = new Dictionary<uint, short>();
        for (var i = 0; i < count; i++)
        {
            var id = reader.U32(); var change = unchecked((short)reader.U16());
            if (id == 0 || change == 0 || !result.TryAdd(id, change))
                throw new InvalidDataException("weapon-expert-learn-empty-or-duplicate");
        }
        reader.End(); return new System.Collections.ObjectModel.ReadOnlyDictionary<uint, short>(result);
    }

    // Current1411436D0 ->141090FB0; complete replacement of the entire native
    // map<uint class,map<short branch,{short level,i64 exp,map<uint,short>}>>.
    public static byte[] State(WeaponExpertState state)
    {
        state.Validate();
        var packet = new PacketWriter(StateMessage).U16(checked((ushort)state.Weapons.Count));
        foreach (var (mask, branches) in state.Weapons.OrderBy(pair => pair.Key))
        {
            packet.U32(mask).U16(checked((ushort)branches.Count));
            for (ushort branch = 0; branch < branches.Count; branch++)
            {
                var item = branches[branch];
                packet.U16(branch).U16(item.Level).U32((uint)item.Experience).U32((uint)(item.Experience >> 32))
                    .U16(checked((ushort)item.Allocation.Count));
                foreach (var (id, rank) in item.Allocation.OrderBy(pair => pair.Key)) packet.U32(id).U16(rank);
            }
        }
        return packet.Build();
    }
    // Current141143880; this message updates only the current main profession.
    public static byte[] LevelExperience(short branch, WeaponExpertBranch value)
    {
        if (branch is < 0 or > 1 || value.Level is 0 or > 255 || value.Experience > long.MaxValue)
            throw new InvalidDataException("weapon-expert-level-experience-invalid");
        return new PacketWriter(LevelExperienceMessage).U16(checked((ushort)branch)).U16(value.Level)
            .U32((uint)value.Experience).U32((uint)(value.Experience >> 32)).Build();
    }
    // Reader14108F750; consumer140425530 clears this current weapon branch's allocation.
    public static byte[] Reset(short branch)
    {
        if (branch is < 0 or > 1) throw new InvalidDataException("weapon-expert-reset-branch-invalid");
        return new PacketWriter(ResetMessage).U16(checked((ushort)branch)).Build();
    }
}
