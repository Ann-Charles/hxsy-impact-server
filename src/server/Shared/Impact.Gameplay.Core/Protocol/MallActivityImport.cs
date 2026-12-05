using Impact.Server.Domain;

namespace Impact.Server.Protocol;

// Strict .58 catalog readers; account progress/claimed-state is deliberately not operational configuration.
public static class MallActivityImport
{
    public static MallActivityConfiguration Alchemy(byte[] payload)
    {
        using var reader = new BinaryReader(new MemoryStream(payload, false));
        try
        {
            if (reader.ReadUInt16() != 13481) throw new InvalidDataException("需要完整S13481目录。");
            var header1 = reader.ReadUInt16(); var header2 = reader.ReadUInt16();
            int[] widths = [2, 2, 2, 4, 2, 2, 2, 2, 2, 4, 4, 2, 2, 4, 2, 4];
            var vectors = new uint[16][];
            for (var i = 0; i < vectors.Length; i++)
            {
                var count = reader.ReadUInt16(); if (count > 200) throw new InvalidDataException("活动向量过长。");
                vectors[i] = new uint[count];
                for (var j = 0; j < count; j++) vectors[i][j] = widths[i] == 2 ? reader.ReadUInt16() : reader.ReadUInt32();
            }
            if (vectors.Take(10).Any(v => v.Length != vectors[0].Length) || vectors.Skip(10).Any(v => v.Length != vectors[10].Length))
                throw new InvalidDataException("活动并行向量长度不一致。");
            RequireEnd(reader);
            var rewards = Enumerable.Range(0, vectors[0].Length).Select(i => new MallAlchemyReward(
                (ushort)vectors[0][i], (ushort)vectors[1][i], (ushort)vectors[2][i], vectors[3][i], (ushort)vectors[4][i],
                (ushort)vectors[5][i], (ushort)vectors[6][i], (ushort)vectors[7][i], (ushort)vectors[8][i], vectors[9][i])).ToArray();
            var wishes = Enumerable.Range(0, vectors[10].Length).Select(i => new MallWishReward(vectors[10][i],
                (ushort)vectors[11][i], (ushort)vectors[12][i], vectors[13][i], (ushort)vectors[14][i], vectors[15][i])).ToArray();
            var result = new MallActivityConfiguration(header1, header2, rewards, wishes, []); result.Validate(); return result;
        }
        catch (EndOfStreamException error) { throw new InvalidDataException("活动目录截断。", error); }
    }

    public static MallHeroReward[] Hero(byte[] payload)
    {
        using var reader = new BinaryReader(new MemoryStream(payload, false));
        try
        {
            if (reader.ReadUInt16() != 46458) throw new InvalidDataException("需要完整S46458目录。");
            _ = reader.ReadUInt32(); var count = reader.ReadUInt16();
            if (count > 200) throw new InvalidDataException("远征奖励过长。");
            var rows = new MallHeroReward[count];
            for (var i = 0; i < count; i++) rows[i] = new(reader.ReadUInt32(), reader.ReadUInt32(), reader.ReadUInt32(),
                reader.ReadUInt32(), reader.ReadUInt32(), reader.ReadByte(), reader.ReadUInt32());
            var stateCount = reader.ReadUInt16();
            for (var i = 0; i < stateCount; i++) for (var field = 0; field < 6; field++) _ = reader.ReadUInt32();
            RequireEnd(reader); (MallActivityConfiguration.Empty() with { Hero = rows }).Validate(); return rows;
        }
        catch (EndOfStreamException error) { throw new InvalidDataException("远征目录截断。", error); }
    }
    private static void RequireEnd(BinaryReader reader)
    { if (reader.BaseStream.Position != reader.BaseStream.Length) throw new InvalidDataException("活动目录有尾随数据。"); }
}
