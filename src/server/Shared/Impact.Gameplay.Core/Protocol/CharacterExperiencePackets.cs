using System.Buffers.Binary;
using Impact.Server.Domain;
using Impact.Server.Persistence;

namespace Impact.Server.Protocol;

// Current Impact .58 S19201: actor u32, property u16, value u64. Property1048
// writes PlayerData+144 and refreshes the experience UI using C_Level[Level+1].
public static class CharacterExperiencePackets
{
    public const ushort ExperienceMessage = 19201;
    public const ushort ExperienceProperty = 1048;
    public const ushort LevelUpMessage = 9190;

    // .58 S9190 reader 0x141134320, callback 0x14116D060. Mode0 sets
    // absolute level, plays s90351/sound210 on a change, and sets current HP.
    public static byte[] LevelUp(uint actorId, ushort level, uint currentHp)
    {
        if (actorId == 0) throw new ArgumentOutOfRangeException(nameof(actorId));
        if (level == 0 || level > short.MaxValue) throw new ArgumentOutOfRangeException(nameof(level));
        if (currentHp > int.MaxValue) throw new ArgumentOutOfRangeException(nameof(currentHp));
        return new PacketWriter(LevelUpMessage).U32(actorId).Byte(0).U16(level).U32(currentHp)
            .U32(0).Build(); // Object+44 is read but unused by the normal level-up consumer; semantics pending.
    }

    // PacketWriter.Build prefixes the body with the two-byte message ID only.
    // Own S9190 must match the frozen actor/level; Map supplies the final HP
    // after temporary attributes and growth. Other actors' frames are untouched.
    public static bool TryNormalizeLevelUp(ReadOnlySpan<byte> frame, uint actorId, ushort committedLevel,
        uint currentHp, out byte[]? normalized)
    {
        normalized = null;
        if (frame.Length < 2) throw new InvalidDataException("A committed native frame has no message header.");
        if (BinaryPrimitives.ReadUInt16LittleEndian(frame) != LevelUpMessage) return false;
        if (frame.Length < 6) throw new InvalidDataException("A level-up frame has no complete actor identity.");
        if (BinaryPrimitives.ReadUInt32LittleEndian(frame[2..]) != actorId) return false;
        const int ordinaryLength = 2 + 4 + 1 + 2 + 4 + 4;
        if (actorId == 0 || frame.Length != ordinaryLength || frame[6] != 0
            || BinaryPrimitives.ReadUInt16LittleEndian(frame[7..]) != committedLevel
            || BinaryPrimitives.ReadUInt32LittleEndian(frame[9..]) > int.MaxValue
            || BinaryPrimitives.ReadUInt32LittleEndian(frame[13..]) != 0)
            throw new InvalidDataException("Own committed level-up frame differs from its fixed ordinary actor/level layout.");
        normalized = LevelUp(actorId, committedLevel, currentHp);
        return true;
    }

    public static byte[] Experience(uint actorId, ulong value)
    {
        if (actorId == 0 || value > long.MaxValue) throw new ArgumentOutOfRangeException(nameof(value));
        return new PacketWriter(ExperienceMessage).U32(actorId).U16(ExperienceProperty)
            .U32((uint)value).U32((uint)(value >> 32)).Build();
    }

    // Call once after commit. Do not precede S9190 with a level delta: the
    // native old/new comparison would suppress presentation. Reentry uses S4038.
    public static IReadOnlyList<byte[]> CommittedTransition(uint actorId, CharacterExperienceReceipt receipt)
    {
        ArgumentNullException.ThrowIfNull(receipt);
        if (actorId == 0) throw new ArgumentOutOfRangeException(nameof(actorId));
        var packets = new List<byte[]>();
        if (receipt.Advance.LeveledUp)
        {
            if (receipt.Profile.Level != receipt.Before.Level + 1)
                throw new InvalidDataException("An ordinary reward can publish only one committed level increment.");
            packets.Add(LevelUp(actorId, receipt.Profile.Level, receipt.Profile.CurrentHp));
            packets.Add(InitialStatsPackets.DerivedStats(receipt.Profile));
        }
        packets.Add(Experience(actorId, receipt.Profile.Experience));
        return packets;
    }
}
