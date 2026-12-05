using System.Security.Cryptography;
using System.Text.Json;

namespace Impact.Persistence.Contracts;

// Owns canonical bytes and an independent immutable JsonElement. Caller mutations and
// transport retries cannot change the accepted semantic request or its fingerprint.
public sealed class FrozenArchiveRequest
{
    private readonly byte[] canonicalPayload;
    private readonly JsonElement fixedResults;
    private FrozenArchiveRequest(ArchiveRequestIdentity identity, JsonElement results, byte[] bytes)
    {
        Identity = identity;
        fixedResults = results;
        canonicalPayload = bytes;
        CanonicalPayloadHash = Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
    }

    public ArchiveRequestIdentity Identity { get; }
    public string CanonicalPayloadHash { get; }
    public int CanonicalPayloadByteCount => canonicalPayload.Length;
    public byte[] CopyCanonicalPayloadUtf8() => canonicalPayload.ToArray();
    public ArchiveSubmitBatch ToSubmitBatch() => new(Identity, fixedResults, CanonicalPayloadHash);

    public static FrozenArchiveRequest Create(ArchiveRequestIdentity identity, JsonElement fixedResults,
        ArchiveProtocolLimits? limits = null)
    {
        var configured = ArchiveJson.RequireLimits(limits);
        ArchiveValidation.ValidateIdentity(identity, configured);
        if (fixedResults.ValueKind != JsonValueKind.Object)
            throw new ArchiveProtocolException(ArchiveFailureCode.InvalidRequest, "Fixed results must be a versioned JSON object.");
        var resultBytes = ArchiveJson.Canonicalize(fixedResults, configured);
        var immutableResults = ArchiveJson.Parse(resultBytes, configured);
        var semantic = ArchiveJson.ToElement(new SemanticPayload("impact.archive.fixed-request.v1", identity, immutableResults), configured);
        return new(identity, immutableResults, ArchiveJson.Canonicalize(semantic, configured));
    }

    public static FrozenArchiveRequest Validate(ArchiveSubmitBatch request, ArchiveProtocolLimits? limits = null)
    {
        ArgumentNullException.ThrowIfNull(request);
        var configured = ArchiveJson.RequireLimits(limits);
        ArchiveValidation.RequireSha256(request.CanonicalPayloadHash);
        var frozen = Create(request.Identity, request.FixedResults, configured);
        ArchiveRequestHash.RequireSameHash(request.Identity.BatchId ?? request.Identity.OperationId!,
            frozen.CanonicalPayloadHash, request.CanonicalPayloadHash);
        return frozen;
    }

    private sealed record SemanticPayload(string HashDomain, ArchiveRequestIdentity Identity, JsonElement FixedResults);
}

public static class ArchiveRequestHash
{
    public static void RequireSameHash(string stableId, string expectedHash, string actualHash)
    {
        if (string.IsNullOrWhiteSpace(stableId) || stableId.Length > 1024 || stableId.Any(char.IsControl))
            throw new ArchiveProtocolException(ArchiveFailureCode.InvalidRequest, "A bounded stable request ID is required for replay comparison.");
        ArchiveValidation.RequireSha256(expectedHash);
        ArchiveValidation.RequireSha256(actualHash);
        if (!string.Equals(expectedHash, actualHash, StringComparison.Ordinal))
            throw new ArchiveProtocolException(ArchiveFailureCode.Conflict,
                "The stable request ID has different semantic content.");
    }

    public static void RequireSameRequest(ArchiveResolveReceipt original, ArchiveResolveReceipt candidate)
    {
        ArgumentNullException.ThrowIfNull(original);
        ArgumentNullException.ThrowIfNull(candidate);
        ArchiveValidation.ValidateIdentity(original.Identity);
        ArchiveValidation.ValidateIdentity(candidate.Identity);
        if (original.Identity != candidate.Identity)
            throw new ArchiveProtocolException(ArchiveFailureCode.Conflict, "The stable request identity has changed.");
        RequireSameHash(original.Identity.BatchId ?? original.Identity.OperationId!,
            original.CanonicalPayloadHash, candidate.CanonicalPayloadHash);
    }
}
