namespace Impact.CaptureKeySearch;

internal static class SelfTests
{
    internal static void Run()
    {
        byte[] rfcKey = Convert.FromHexString("0102030405");
        byte[] expected = Convert.FromHexString(
            "B2396305F03DC027CCC3524A0A1118A86982944F18FC82D589C403A47A0D0919");
        Require(Rc4SeedSearch.Keystream(rfcKey, 32).AsSpan().SequenceEqual(expected), "RFC 6229 offsets 0 and 16");

        Span<byte> key = stackalloc byte[5];
        Span<byte> alias = stackalloc byte[5];
        uint[] seeds = [0, 1, 0x123456, 0xFFFFFF];
        string[] expectedKeys = ["2627F68597", "2923BE84E1", "D8B6394C6D", "232B2E854C"];
        for (int index = 0; index < seeds.Length; index++)
        {
            Rc4SeedSearch.GenerateKey(seeds[index], key);
            Require(key.SequenceEqual(Convert.FromHexString(expectedKeys[index])), "Weak rand sequence");
            for (uint high = 0; high < 256; high++)
            {
                Rc4SeedSearch.GenerateKey(seeds[index] | high << 24, alias);
                Require(key.SequenceEqual(alias), "Seed high-byte invariance");
            }
        }

        const uint knownSeed = 0x123456;
        Rc4SeedSearch.GenerateKey(knownSeed, key);
        byte[] stream = Rc4SeedSearch.Keystream(key, 96);
        SearchResult shortMatch = Rc4SeedSearch.Search(stream.AsSpan(0, 2).ToArray(), 0, knownSeed - 32, 65, 3);
        Require(shortMatch.Candidates.Any(candidate => candidate.Seed == knownSeed), "Two-byte candidate recovery");
        foreach (int skip in new[] { 0, 2, 64 })
        {
            byte[] target = stream.AsSpan(skip, 32).ToArray();
            SearchResult result = Rc4SeedSearch.Search(target, skip, knownSeed - 32, 65, 3);
            Require(result.Candidates.Any(candidate => candidate.Seed == knownSeed), "Synthetic seed recovery");
            foreach (Candidate candidate in result.Candidates)
                Require(candidate.KeyHex == Convert.ToHexString(key), "Synthetic candidate key");
        }

        Rc4SeedSearch.GenerateKey(Rc4SeedSearch.SeedSpace - 1, key);
        SearchResult last = Rc4SeedSearch.Search(Rc4SeedSearch.Keystream(key, 6), 0,
            Rc4SeedSearch.SeedSpace - 1, 1, 8);
        Require(last.Candidates.Length == 1 && last.Candidates[0].Seed == Rc4SeedSearch.SeedSpace - 1,
            "Final seed and short partition");

        Span<byte> permutation = stackalloc byte[256];
        byte[] wrong = expected.AsSpan(0, 6).ToArray();
        wrong[0] ^= 1;
        Require(!Rc4SeedSearch.Matches(rfcKey, wrong, 0, permutation), "First-byte rejection");
        wrong[0] ^= 1;
        wrong[1] ^= 1;
        Require(!Rc4SeedSearch.Matches(rfcKey, wrong, 0, permutation), "Second-byte rejection");
        Console.WriteLine("Self-test passed: RFC 6229, rand aliases, interval recovery, offsets and early rejection.");
    }

    private static void Require(bool condition, string check)
    {
        if (!condition)
            throw new InvalidOperationException($"Self-test failed: {check}.");
    }
}
