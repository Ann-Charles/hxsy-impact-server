using System.Buffers.Binary;

namespace Impact.Server.Domain;

public static class CharacterBodyType
{
    // Impact .58 1403C3970 / 1404ACE56: ModelModifier at appearance+24, bits36..37.
    public static uint Read(ReadOnlySpan<byte> appearance)
    {
        if (appearance.Length != 32) throw new InvalidDataException("Body type requires current 32-byte appearance.");
        return (uint)((BinaryPrimitives.ReadUInt64LittleEndian(appearance[24..]) >> 36) & 3);
    }

    // V15 Mission 54B2E0 maps the first three resource selectors. Current
    // S002 event38 adds selector78 for the fourth current body/model family.
    public static bool TryEventSelector(uint selector, out uint body)
    {
        body = selector switch { 37 => 0u, 38 => 1u, 77 => 2u, 78 => 3u, _ => selector };
        return body <= 3;
    }
}
