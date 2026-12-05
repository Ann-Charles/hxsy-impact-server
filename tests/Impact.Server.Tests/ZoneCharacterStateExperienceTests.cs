using System.Buffers.Binary;
using System.Text;
using Impact.Server.Domain;
using Impact.Server.Persistence;
using Impact.Server.Protocol;

internal static class ZoneCharacterStateExperienceTests
{
    internal static Task Run()
    {
        // Variable-length UTF8 names precede the scalar layout; packet-object
        // +240 is not wire byte240. Verify the real slot and both adjacent u64s.
        foreach (var name in new[] { "Xp", "经验重入" })
        {
            var character = new Character(17, 3, 0, name, 4,
                Enumerable.Range(0, 32).Select(value => (byte)value).ToArray());
            var profile = CharacterInitialProfile.Create(4);
            var baseline = ZoneCharacterPackets.State(character, profile with { Experience = 0 });
            var experienceOffset = 75 + Encoding.UTF8.GetByteCount(name);
            Require(profile.Experience == 0 && ZoneCharacterPackets.State(character).SequenceEqual(baseline),
                "The default own-player state changed its zero-XP initialization.");
            foreach (var experience in new ulong[] { 0, uint.MaxValue, 1UL << 32, 0x1122334455667788UL, ulong.MaxValue })
            {
                var packet = ZoneCharacterPackets.State(character, profile with { Experience = experience });
                Require(BinaryPrimitives.ReadUInt16LittleEndian(packet) == ZoneCharacterPackets.StateMessage
                    && packet.Length == baseline.Length
                    && BinaryPrimitives.ReadUInt64LittleEndian(packet.AsSpan(experienceOffset, 8)) == experience,
                    "The S4038 own-player XP lost its upper DWORD, changed order or shifted its wire slot.");
                Require(packet.AsSpan(0, experienceOffset).SequenceEqual(baseline.AsSpan(0, experienceOffset))
                    && packet.AsSpan(experienceOffset + 8).SequenceEqual(baseline.AsSpan(experienceOffset + 8))
                    && BinaryPrimitives.ReadUInt64LittleEndian(packet.AsSpan(experienceOffset - 8, 8)) == 0
                    && BinaryPrimitives.ReadUInt64LittleEndian(packet.AsSpan(experienceOffset + 8, 8)) == 0,
                    "Writing XP changed +232/+256, the appearance or a following state/collection field.");
                if (experience == 0x1122334455667788UL)
                    Require(packet.AsSpan(experienceOffset, 8).SequenceEqual(
                        new byte[] { 0x88, 0x77, 0x66, 0x55, 0x44, 0x33, 0x22, 0x11 }),
                        "The XP field no longer writes little-endian low DWORD before high DWORD.");
            }
        }
        return Task.CompletedTask;
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
