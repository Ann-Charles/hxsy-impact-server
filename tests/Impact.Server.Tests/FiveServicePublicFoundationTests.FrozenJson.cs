using System.Text;
using System.Text.Json.Serialization;
using Impact.Persistence.Contracts;

internal static partial class FiveServicePublicFoundationTests
{
    // Source only in this implementation batch; execute with the existing
    // authenticated RPC group at the next concentrated verification window.
    private static void FrozenJsonBoundaries()
    {
        var limits = new ArchiveProtocolLimits();
        var mutable = new[] { 7, 11, 19 };
        var value = ArchiveJson.Freeze(new { Values = mutable, Text = "中文", Number = -0.0 }, limits);
        var originalHash = value.Sha256;
        mutable[0] = 999;
        var leaked = value.CopyEncodedBytes(); leaked[0] = 0;
        Require(value.Element.GetProperty("values")[0].GetInt32() == 7 && value.Sha256 == originalHash,
            "Frozen RPC value retained mutable DTO/caller bytes instead of its owned original.");
        var wrapper = ArchiveJson.ComposeObject(limits,
            ("z", value), ("a", ArchiveJson.Freeze(3, limits)));
        Require(wrapper.CopyCanonicalBytes().AsSpan().SequenceEqual(ArchiveJson.Canonicalize(wrapper.Element, limits))
            && ArchiveJson.ParseFrozen(wrapper.CopyEncodedBytes(), limits).Sha256 == wrapper.Sha256,
            "Frozen composition changed canonical ordering, Unicode, number bytes or independent receive hash.");
        Invalid(() => ArchiveJson.ComposeObject(limits, ("x", value), ("x", value)));
        Invalid(() => ArchiveJson.ParseFrozen(Encoding.UTF8.GetBytes("{\"x\":0,\"x\":1}"), limits));
        Invalid(() => ArchiveJson.ParseFrozen(Encoding.UTF8.GetBytes("\"\\uD800\""), limits));
        Invalid(() => ArchiveJson.Freeze(new[] { 1, 2 }, limits with { MaximumArrayLength = 1 }));
        Invalid(() => ArchiveJson.Freeze(new { A = 1, B = 2 }, limits with { MaximumObjectProperties = 1 }));
        Invalid(() => ArchiveJson.Freeze(new string('x', 129), limits with { MaximumStringBytes = 128 }));
        Invalid(() => ArchiveJson.Freeze(new { Id = 7, Unexpected = true }).DeserializeValue<FrozenRequiredValue>());
        Invalid(() => ArchiveJson.Freeze(new { }).DeserializeValue<FrozenRequiredValue>());

        var nodeLimits = limits with { MaximumJsonNodes = 16 };
        var child = ArchiveJson.Freeze(new int[8], nodeLimits); // nine nodes individually fit.
        Invalid(() => ArchiveJson.ComposeObject(nodeLimits, ("a", child), ("b", child)));
        var depthLimits = limits with { MaximumJsonDepth = 2 };
        var deep = ArchiveJson.Freeze(new { A = 0 }, depthLimits);
        Invalid(() => ArchiveJson.ComposeObject(depthLimits, ("nested", deep)));
        Invalid(() => ArchiveJson.ComposeObject(limits with { MaximumArrayLength = 1 }, ("changedLimits", value)));

        var byteLimits = limits with { MaximumFrameBytes = 1024, MaximumPayloadBytes = 1024, MaximumStringBytes = 1024 };
        var bytesChild = ArchiveJson.Freeze(new string('a', 600), byteLimits);
        Require(bytesChild.EncodedLength == 602, "Writer scratch reservation became the actual payload byte count.");
        Invalid(() => ArchiveJson.ComposeObject(byteLimits, ("a", bytesChild), ("b", bytesChild)));
        Invalid(() => ArchiveJson.Freeze(new string('\\', 600), byteLimits));

        // Preserve the accepted input spelling. Canonical expansion has 65
        // digits, while the original "1e64" satisfies the 32-character bound.
        var exponentLimits = limits with { MaximumNumberCharacters = 32, MaximumAbsoluteNumberExponent = 64 };
        var exponent = ArchiveJson.ParseFrozen(Encoding.UTF8.GetBytes("1e64"), exponentLimits);
        var exponentWrapper = ArchiveJson.ComposeObject(exponentLimits, ("n", exponent));
        Require(ArchiveJson.ParseFrozen(exponentWrapper.CopyEncodedBytes(), exponentLimits).Sha256 == exponentWrapper.Sha256,
            "Canonical byte reuse expanded a valid raw number into a forbidden wire number.");
        Console.WriteLine("Frozen JSON source: immutable ownership, exact canonical/raw bytes, aggregate budgets and strict fields covered.");

        static void Invalid(Action action)
        {
            try { action(); }
            catch (ArchiveProtocolException error) when (error.Code == ArchiveFailureCode.InvalidRequest) { return; }
            throw new InvalidOperationException("Frozen JSON bypassed an existing or aggregate validation boundary.");
        }
    }

    private sealed class FrozenRequiredValue
    {
        [JsonRequired] public int Id { get; init; }
    }
}
