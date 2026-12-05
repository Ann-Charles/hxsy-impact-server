using System.Buffers.Binary;
using System.Text;

namespace Impact.Server.Protocol;

public sealed class PacketWriter(ushort messageId)
{
    private readonly MemoryStream stream = new();

    public PacketWriter U16(ushort value)
    {
        Span<byte> bytes = stackalloc byte[2];
        BinaryPrimitives.WriteUInt16LittleEndian(bytes, value);
        stream.Write(bytes);
        return this;
    }

    public PacketWriter U32(uint value)
    {
        Span<byte> bytes = stackalloc byte[4];
        BinaryPrimitives.WriteUInt32LittleEndian(bytes, value);
        stream.Write(bytes);
        return this;
    }

    public PacketWriter Byte(byte value) { stream.WriteByte(value); return this; }
    public PacketWriter Raw(ReadOnlySpan<byte> value) { stream.Write(value); return this; }
    public PacketWriter String(string value)
    {
        var bytes = Encoding.UTF8.GetBytes(value);
        if (bytes.Length > ushort.MaxValue)
            throw new ArgumentOutOfRangeException(nameof(value));
        U16((ushort)bytes.Length);
        return Raw(bytes);
    }

    public byte[] Build()
    {
        var result = new byte[checked((int)stream.Length + 2)];
        BinaryPrimitives.WriteUInt16LittleEndian(result, messageId);
        stream.ToArray().CopyTo(result, 2);
        return result;
    }
}

public sealed class PacketReader(byte[] payload)
{
    private int position;
    public int Remaining => payload.Length - position;
    public PacketReader Fork() => new(payload.AsSpan(position).ToArray());
    public ushort U16() => BinaryPrimitives.ReadUInt16LittleEndian(Raw(2));
    public uint U32() => BinaryPrimitives.ReadUInt32LittleEndian(Raw(4));
    public byte Byte() => Raw(1)[0];
    public byte[] Raw(int count)
    {
        if (count < 0 || count > Remaining)
            throw new InvalidDataException("Truncated packet field.");
        var result = payload.AsSpan(position, count).ToArray();
        position += count;
        return result;
    }

    public string String() => Encoding.UTF8.GetString(Raw(U16()));
    public void End()
    {
        if (Remaining != 0)
            throw new InvalidDataException($"Unexpected trailing bytes: {Remaining}.");
    }
}
