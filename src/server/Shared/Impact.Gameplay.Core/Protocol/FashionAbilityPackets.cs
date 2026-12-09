using Impact.Server.Domain;

namespace Impact.Server.Protocol;

public sealed record FashionWashRequest(ushort PatternGroup, ushort PatternSlot, ushort PotionGroup, ushort PotionSlot);
public sealed record FashionChoiceRequest(ushort Part, ushort Tier, bool Accept);

public static class FashionAbilityPackets
{
    public const ushort Request = SharedWindowCommandPackets.RequestMessage, Reply = 50873;
    public static bool Handles(uint operation) => operation is 15 or 17 or 26;

    public static (uint Operation, FashionWashRequest? Wash, FashionChoiceRequest? Choice, ushort Preset) ReadCommand(PacketReader reader)
    {
        var (operation, body) = Read(reader);
        switch (operation)
        {
            case 15: return (operation, ReadWash(body), null, 0);
            case 17: return (operation, null, ReadChoice(body), 0);
            case 26:
                var preset = body.U16();
                body.End();
                return (operation, null, null, preset);
            default: throw new InvalidDataException($"fashion-operation/{operation}: unsupported");
        }
    }
    public static (uint Operation, PacketReader Body) Read(PacketReader reader)
    {
        uint size = reader.U32();
        if (size > 64 || size != reader.Remaining) throw new InvalidDataException("fashion-command-length-invalid");
        var inner = new PacketReader(reader.Raw(checked((int)size))); reader.End();
        return (inner.U32(), inner);
    }
    public static FashionWashRequest ReadWash(PacketReader reader)
    {
        var request = new FashionWashRequest(reader.U16(), reader.U16(), reader.U16(), reader.U16()); reader.End(); return request;
    }
    public static FashionChoiceRequest ReadChoice(PacketReader reader)
    {
        ushort part = reader.U16(), tier = reader.U16(); byte accepted = reader.Byte(); reader.End();
        if (part is < 31 or > 35 || tier > 2 || accepted > 1) throw new InvalidDataException("fashion-choice-invalid");
        return new(part, tier, accepted != 0);
    }
    // Inner builder's artificial message word is omitted; the native outer vector uses u32 byte length.
    private static byte[] Wrap(PacketWriter payload)
    {
        var bytes = payload.Build().AsSpan(2).ToArray();
        return new PacketWriter(Reply).U32(checked((uint)bytes.Length)).Raw(bytes).Build();
    }
    public static byte[] Pending(ushort part, ushort tier, uint combo) => Wrap(new PacketWriter(0).U32(18).U32(part).U32(tier).U32(combo));
    public static byte[] Active(ushort part, ushort tier, uint combo) => Wrap(new PacketWriter(0).U32(20).U32(part).U32(tier).U32(combo));
    public static byte[] PresetSwitched(ushort preset) => Wrap(new PacketWriter(0).U32(26).Byte(1).U16(preset));
    public static byte[] State(FashionAbilityState state, Func<uint, uint> effect)
    {
        state.Validate();
        var packet = new PacketWriter(0).U32(19).U16(state.SelectedPreset).U32(5);
        for (ushort preset = 0; preset < 5; preset++)
        {
            var entries = state.Entries.Where(e => e.Preset == preset).OrderBy(e => e.Part).ThenBy(e => e.Tier).ToArray();
            var active = entries.Where(e => e.ComboId != 0).ToArray(); var pending = entries.Where(e => e.PendingComboId != 0).ToArray();
            packet.U16(preset).U16(checked((ushort)active.Length));
            foreach (var row in active) packet.U16(row.Part).U16(row.Tier).U32(row.ComboId).U32(effect(row.ComboId));
            packet.U16(checked((ushort)pending.Length));
            foreach (var row in pending) packet.U16(row.Part).U16(row.Tier).U16(row.PendingComboId);
        }
        return Wrap(packet);
    }
}
