using Impact.Server.Persistence;
using Impact.Server.Persistence.ClientData;
namespace Impact.Server.Protocol;

// Impact .58: C56951/op41; S50873/op46 progress, op47 row states.
public static class NewbieBenefitPackets
{
    public const ushort Request = SharedWindowCommandPackets.RequestMessage;
    public const uint ClaimOperation = 41;
    public static bool IsClaim(byte[] plaintext)
        => plaintext.Length >= 2 && new PacketReader(plaintext).U16() == Request
            && SharedWindowCommandPackets.ReadOperation(plaintext) == ClaimOperation;

    public static uint[] ReadClaim(PacketReader reader)
    {
        var length = reader.U32();
        if (length != reader.Remaining || length < 6 || length > SharedWindowCommandPackets.MaximumPayloadBytes) throw new InvalidDataException("newbie-benefit-command-length-invalid");
        var body = new PacketReader(reader.Raw(checked((int)length))); reader.End();
        if (body.U32() != ClaimOperation) throw new InvalidDataException("shared-window-operation-not-supported");
        var count = body.U16();
        if (count == 0 || count > 512 || body.Remaining != count * 4) throw new InvalidDataException("newbie-benefit-claim-count-invalid");
        var ids = Enumerable.Range(0, count).Select(_ => body.U32()).ToArray(); body.End();
        if (ids.Any(id => id == 0) || ids.Distinct().Count() != ids.Length) throw new InvalidDataException("newbie-benefit-claim-ids-invalid");
        return ids;
    }
    public static byte[][] Snapshot(ClientNewbieBenefitCatalog catalog, CharacterAssetSnapshot state)
    {
        var groups = state.Profile.NewbieBenefits.Groups.OrderBy(p => p.Key).ToArray();
        var progress = new PacketWriter(0).U32(46).U16(checked((ushort)groups.Length));
        foreach (var (id, value) in groups) progress.U16(id).U32(0).U32(value.TotalDays).U32(value.ConsecutiveDays);
        progress.Byte(1);
        var rows = catalog.Definitions.Values.OrderBy(r => r.Id).ToArray();
        var states = new PacketWriter(0).U32(47).U16(checked((ushort)rows.Length));
        foreach (var row in rows) states.U32(row.Id).U16(catalog.State(state, row));
        states.Byte(1);
        return [Wrap(progress), Wrap(states)];
    }
    private static byte[] Wrap(PacketWriter writer)
    {
        var bytes = writer.Build().AsSpan(2).ToArray();
        return new PacketWriter(50873).U32(checked((uint)bytes.Length)).Raw(bytes).Build();
    }
}
