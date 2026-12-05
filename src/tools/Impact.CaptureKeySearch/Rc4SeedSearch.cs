using System.Collections.Concurrent;
using System.Diagnostics;
using System.Runtime.CompilerServices;

namespace Impact.CaptureKeySearch;

internal sealed record Candidate(uint Seed, string KeyHex);

internal sealed record SearchResult(
    int SchemaVersion,
    int SeedBits,
    uint Start,
    uint Count,
    int Workers,
    int TargetLength,
    int SkipKeystreamBytes,
    uint SearchedCount,
    double ElapsedSeconds,
    Candidate[] Candidates);

internal static class Rc4SeedSearch
{
    internal const uint SeedSpace = 1u << 24;

    internal static SearchResult Search(byte[] target, int skip, uint start, uint count, int workers)
    {
        if (target.Length is < 2 or > 32 || skip is < 0 or > 64)
            throw new ArgumentException("Target length must be 2..32 bytes and skip must be 0..64.");
        if (start >= SeedSpace || count == 0 || (ulong)start + count > SeedSpace || workers <= 0)
            throw new ArgumentException("Invalid seed interval or worker count.");

        int partitions = (int)Math.Min((uint)workers, count);
        var candidates = new ConcurrentBag<Candidate>();
        var stopwatch = Stopwatch.StartNew();
        Parallel.For(0, partitions, new ParallelOptions { MaxDegreeOfParallelism = partitions }, partition =>
        {
            uint begin = start + (uint)((ulong)count * (uint)partition / (uint)partitions);
            uint end = start + (uint)((ulong)count * (uint)(partition + 1) / (uint)partitions);
            SearchPartition(target, skip, begin, end, candidates);
        });
        stopwatch.Stop();
        return new SearchResult(1, 24, start, count, partitions, target.Length, skip, count,
            stopwatch.Elapsed.TotalSeconds, candidates.OrderBy(candidate => candidate.Seed).ToArray());
    }

    private static void SearchPartition(byte[] target, int skip, uint begin, uint end,
        ConcurrentBag<Candidate> candidates)
    {
        // Allocate scratch space once per partition, never once per candidate.
        Span<byte> permutation = stackalloc byte[256];
        Span<byte> key = stackalloc byte[5];
        for (uint seed = begin; seed < end; seed++)
        {
            GenerateKey(seed, key);
            if (Matches(key, target, skip, permutation))
                candidates.Add(new Candidate(seed, Convert.ToHexString(key)));
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static void GenerateKey(uint seed, Span<byte> key)
    {
        for (int index = 0; index < 5; index++)
        {
            seed = unchecked(214013u * seed + 2531011u);
            key[index] = unchecked((byte)(seed >> 16));
        }
    }

    internal static bool Matches(ReadOnlySpan<byte> key, ReadOnlySpan<byte> target, int skip,
        Span<byte> permutation)
    {
        Initialize(key, permutation);
        int i = 0;
        int j = 0;
        // This selects the observed stream offset; the client itself uses no RC4 drop.
        for (int offset = 0; offset < skip; offset++)
            Next(permutation, ref i, ref j);
        if (Next(permutation, ref i, ref j) != target[0])
            return false;
        if (Next(permutation, ref i, ref j) != target[1])
            return false;
        for (int offset = 2; offset < target.Length; offset++)
        {
            if (Next(permutation, ref i, ref j) != target[offset])
                return false;
        }
        return true;
    }

    internal static byte[] Keystream(ReadOnlySpan<byte> key, int length)
    {
        Span<byte> permutation = stackalloc byte[256];
        Initialize(key, permutation);
        byte[] result = new byte[length];
        int i = 0;
        int j = 0;
        for (int offset = 0; offset < result.Length; offset++)
            result[offset] = Next(permutation, ref i, ref j);
        return result;
    }

    private static void Initialize(ReadOnlySpan<byte> key, Span<byte> permutation)
    {
        for (int index = 0; index < 256; index++)
            permutation[index] = (byte)index;
        int j = 0;
        int keyIndex = 0;
        for (int i = 0; i < 256; i++)
        {
            byte value = permutation[i];
            j = (j + value + key[keyIndex]) & 255;
            permutation[i] = permutation[j];
            permutation[j] = value;
            keyIndex++;
            if (keyIndex == key.Length)
                keyIndex = 0;
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static byte Next(Span<byte> permutation, ref int i, ref int j)
    {
        i = (i + 1) & 255;
        byte value = permutation[i];
        j = (j + value) & 255;
        permutation[i] = permutation[j];
        permutation[j] = value;
        return permutation[(permutation[i] + value) & 255];
    }
}
