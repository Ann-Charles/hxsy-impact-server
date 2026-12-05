using Impact.Server.Domain;

namespace Impact.Server.Protocol;

// Impact .58 S35255 /14113DE10 ->1404372F0 ->140473880 case14.
// The client resolves the skill's original47 resource, raycasts the terrain,
// and uses original49 * .1 for event1025's native lifetime.
public static class GroundFieldPackets
{
    public const ushort AddMessage = 35255;
    public static byte[] Add(SceneGroundFieldPresentation field)
    {
        if (field.Key == 0 || field.SourceActorId == 0 || field.SkillId == 0 || string.IsNullOrEmpty(field.Effect)
            || !float.IsFinite(field.Position.X) || !float.IsFinite(field.Position.Y)
            || !float.IsFinite(field.SourcePosition.X) || !float.IsFinite(field.SourcePosition.Y))
            throw new ArgumentException("Qualified ground field identity, resource and coordinates are required.");
        return new PacketWriter(AddMessage).U32(field.Key).U16(field.SkillId).U32(field.SourceActorId)
            .U32(BitConverter.SingleToUInt32Bits(field.SourcePosition.X))
            .U32(BitConverter.SingleToUInt32Bits(field.SourcePosition.Y)).U32(0)
            .U32(BitConverter.SingleToUInt32Bits(field.Position.X)).U32(BitConverter.SingleToUInt32Bits(field.Position.Y))
            .U32(0).U32(uint.MaxValue).U16(0).U16(0).Byte(0).Build();
    }

}
