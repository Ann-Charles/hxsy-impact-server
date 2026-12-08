using Impact.Server.Domain;

namespace Impact.Server.Protocol;

// Impact .58 / 798360b01a81bb1dd5b38d5b05488cbb6282e9ff70926ea626ad2cab46c247b4.
public sealed record StrengtheningRequest(ushort Kind, uint EquipmentCtfs, ushort EquipmentGroup,
    ushort EquipmentSlot, ushort MaterialGroup, ushort MaterialSlot,
    IReadOnlyList<(ushort, ushort)> Pairs, ushort Quantity, ushort TargetLevel);

public static class StrengtheningPackets
{
    public const ushort RequestMessage = 64136;
    public const ushort RejectedMessage = 64776;
    public const ushort ResultMessage = 28001;
    public const ushort GoldMessage = 30580;
    public const ushort Kind = 7;

    // 140388DD0: two arrays of u16, interleaved. UI 140CC36F0 uses N=2/-1 sentinels.
    public static StrengtheningRequest Parse(PacketReader reader)
    {
        var kind = reader.U16();
        var ctfs = reader.U32();
        var equipmentGroup = reader.U16();
        var equipmentSlot = reader.U16();
        var materialGroup = reader.U16();
        var materialSlot = reader.U16();
        var count = reader.U16();
        if (count > 256 || reader.Remaining != count * 4 + 4)
            throw new InvalidDataException("Malformed generic processing array payload.");
        var pairs = new List<(ushort, ushort)>();
        for (var index = 0; index < count; index++) pairs.Add((reader.U16(), reader.U16()));
        var quantity = reader.U16();
        var target = reader.U16();
        reader.End();
        return new(kind, ctfs, equipmentGroup, equipmentSlot, materialGroup, materialSlot,
            pairs.AsReadOnly(), quantity, target);
    }

    public static bool Supported(StrengtheningRequest request) => request.Kind == Kind &&
        request.EquipmentCtfs is 1 or 6 or 7 or 8 && request.Pairs.Count == 2 &&
        request.Pairs.All(pair => pair == (ushort.MaxValue, ushort.MaxValue));

    // CTFS1 resolves bag (kind 0); client StrengtheningWnd jump table (0x140cbcefc in .63)
    // maps CTFS 6, 7, and 8 identically to equipment container lookup (kind 1).
    // CTFS is a selector enumeration and must NOT be used directly as inventory kind.
    public static InventoryAddress EquipmentAddress(StrengtheningRequest request) => new(
        request.EquipmentCtfs switch { 1 => (ushort)0, 6 or 7 or 8 => (ushort)1, _ => throw new InvalidDataException("Unsupported strengthening CTFS.") },
        request.EquipmentGroup, request.EquipmentSlot);
    public static InventoryAddress MaterialAddress(StrengtheningRequest request) => new(0, request.MaterialGroup, request.MaterialSlot);

    // S64776 reader14108F750, callback14116F920 -> 140432C70/UI300 clears pending.
    public static byte[] Rejected(ushort kind = Kind) => new PacketWriter(RejectedMessage).U16(kind).Build();

    // Zone ordinal720 / factory1410F2820; reader1411376A0. Absolute extended property,
    // callback141173B00 -> 14042BA30 updates PlayerData's u16/u64 map (gold key1).
    public static byte[] Gold(ulong balance) => CurrencyPackets.Balance(1, balance);

    // S28001 reader14113E320, callback14116F950 -> 140433070/UI298.
    // +44/+46 remain local zeros, not fabricated error or equipment address fields.
    public static byte[] Result(StrengtheningResult result)
    {
        var before = result.Before.Items.Single(item => item.InstanceId == result.Equipment.InstanceId);
        var gain = result.Equipment.StrengthLevel == before.StrengthLevel
            ? Math.Max(0, result.Equipment.StrengthPotential - before.StrengthPotential) : 0;
        return new PacketWriter(ResultMessage).U16(Kind).U32(result.Promotions > 0 ? 1u : 0u)
            .U16(checked((ushort)result.Attempts)).U16(checked((ushort)result.Promotions))
            .U16(0).U16(0).U16(checked((ushort)gain)).U16(result.Equipment.StrengthPotential).Build();
    }
}
