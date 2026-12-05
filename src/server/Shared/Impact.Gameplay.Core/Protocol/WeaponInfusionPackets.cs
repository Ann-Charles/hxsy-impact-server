using Impact.Server.Domain;

namespace Impact.Server.Protocol;

// Impact .58 C58517 Zone384:1403AD2F0. S34466 Zone962:
// 141142E70/1410921F0 ->14042AF50 -> WeaponExpertWnd event1348.
public static class WeaponInfusionPackets
{
    public const ushort RequestMessage = 58517;
    public const ushort StateMessage = 34466;

    public static WeaponInfusionRequest Read(PacketReader reader)
    {
        var request = new WeaponInfusionRequest(reader.U16(), reader.U16(), reader.U16()); reader.End();
        if (request.Slot >= 8 || request.Tier >= 3) throw new InvalidDataException("weapon-infusion-request-layout");
        return request;
    }

    public static byte[] State(uint actorId, WeaponInfusionState state)
    {
        if (actorId == 0) throw new InvalidDataException("weapon-infusion-state-actor-invalid");
        state.Validate();
        var writer = new PacketWriter(StateMessage).U32(actorId).U16(1).U32(actorId)
            .U16(checked((ushort)state.Weapons.Count));
        foreach (var (mask, slots) in state.Weapons.OrderBy(p => p.Key))
        {
            writer.U32(mask).U16(checked((ushort)slots.Count));
            foreach (var (slot, partners) in slots.OrderBy(p => p.Key))
            {
                writer.U16(slot);
                foreach (var partner in partners) writer.U16(partner);
                // Current reader layout is confirmed; this field's business
                // meaning is unresolved. Preserve zero rather than invent it.
                writer.U32(0);
            }
        }
        return writer.Build();
    }
}
