using Impact.Service.Transport;

namespace Impact.Persistence.Contracts;

public static class ArchiveAuthentication
{
    public const int MinimumKeyBytes = 32;
    public const int NonceBytes = ArchiveProtocol.AuthenticationNonceBytes;

    public static string CreateChallengeNonce() => TransportMessageAuthentication.CreateNonce();

    public static string CreateProof(ArchiveHello hello, ArchiveHelloChallenge challenge,
        Guid gameInstanceId, Guid transportSessionId, ReadOnlySpan<byte> key)
    {
        ValidateInputs(hello, challenge, gameInstanceId, transportSessionId, key);
        return TransportMessageAuthentication.CreateProof(Context(hello, challenge, gameInstanceId, transportSessionId), key);
    }

    // The host must separately consume each nonce once and enforce a monotonic challenge
    // deadline/session registration. This helper proves identity; it cannot grant ownership.
    public static bool VerifyProof(ArchiveHello hello, ArchiveHelloChallenge challenge,
        Guid gameInstanceId, Guid transportSessionId, ReadOnlySpan<byte> key, string proof)
    {
        ValidateInputs(hello, challenge, gameInstanceId, transportSessionId, key);
        if (proof is null || proof.Length != 44) return false;
        return TransportMessageAuthentication.VerifyProof(Context(hello, challenge, gameInstanceId, transportSessionId), key, proof);
    }

    public static string CreateServiceProof(ArchiveHello hello, ArchiveHelloChallenge challenge,
        ArchiveHelloAccepted accepted, Guid gameInstanceId, Guid transportSessionId, ReadOnlySpan<byte> key)
    {
        ValidateInputs(hello, challenge, gameInstanceId, transportSessionId, key);
        var bytes = ArchiveJson.Canonicalize(ArchiveJson.ToElement(new ServiceProofContext(
            "impact.archive.service-auth.v2", gameInstanceId, transportSessionId, hello, challenge,
            accepted with { AuthenticationProof = "" })));
        return TransportMessageAuthentication.CreateProof(bytes, key);
    }

    public static bool VerifyServiceProof(ArchiveHello hello, ArchiveHelloChallenge challenge,
        ArchiveHelloAccepted accepted, Guid gameInstanceId, Guid transportSessionId, ReadOnlySpan<byte> key)
    {
        if (accepted.AuthenticationProof is null || accepted.AuthenticationProof.Length != 44) return false;
        ValidateInputs(hello, challenge, gameInstanceId, transportSessionId, key);
        var context = ArchiveJson.Canonicalize(ArchiveJson.ToElement(new ServiceProofContext(
            "impact.archive.service-auth.v2", gameInstanceId, transportSessionId, hello, challenge,
            accepted with { AuthenticationProof = "" })));
        return TransportMessageAuthentication.VerifyProof(context, key, accepted.AuthenticationProof);
    }

    private static byte[] Context(ArchiveHello hello, ArchiveHelloChallenge challenge,
        Guid gameInstanceId, Guid transportSessionId)
        => ArchiveJson.Canonicalize(ArchiveJson.ToElement(new ProofContext("impact.archive.auth.v1",
            ArchiveProtocol.CurrentVersion, gameInstanceId, transportSessionId, hello, challenge)));

    private static void ValidateInputs(ArchiveHello hello, ArchiveHelloChallenge challenge,
        Guid gameInstanceId, Guid transportSessionId, ReadOnlySpan<byte> key)
    {
        if (key.Length < MinimumKeyBytes || key.Length > 4096)
            throw new ArgumentException("Archive service authentication requires a bounded key of at least 32 bytes.", nameof(key));
        ArchiveValidation.ValidateHello(hello);
        ArchiveValidation.ValidateChallenge(challenge);
        if (!hello.SupportedContractVersions.Contains(challenge.NegotiatedContractVersion))
            throw new ArchiveProtocolException(ArchiveFailureCode.Incompatible, "Challenge selected a contract absent from the original Hello.");
        if (gameInstanceId == Guid.Empty || transportSessionId == Guid.Empty)
            throw new ArchiveProtocolException(ArchiveFailureCode.InvalidRequest, "Authentication requires nonempty process and transport identities.");
    }

    private sealed record ProofContext(string Domain, int ContractVersion, Guid GameInstanceId,
        Guid TransportSessionId, ArchiveHello Hello, ArchiveHelloChallenge Challenge);
    private sealed record ServiceProofContext(string Domain, Guid GameInstanceId, Guid TransportSessionId,
        ArchiveHello Hello, ArchiveHelloChallenge Challenge, ArchiveHelloAccepted Accepted);
}
