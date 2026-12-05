using System.Security.Cryptography;

namespace Impact.Service.Transport;

// Context/canonicalization is protocol-specific; nonce generation, HMAC and
// constant-time verification have exactly one implementation for both wires.
public static class TransportMessageAuthentication
{
    public const int MinimumKeyBytes = 32;
    public const int NonceBytes = 32;
    public static string CreateNonce() => Convert.ToBase64String(RandomNumberGenerator.GetBytes(NonceBytes));
    public static void ValidateKey(ReadOnlySpan<byte> key)
    {
        if (key.Length < MinimumKeyBytes || key.Length > 4096)
            throw new ArgumentException("Service authentication requires a bounded key of at least 32 bytes.", nameof(key));
    }
    public static string CreateProof(ReadOnlySpan<byte> context, ReadOnlySpan<byte> key)
    { ValidateKey(key); return Convert.ToBase64String(HMACSHA256.HashData(key, context)); }
    public static bool VerifyProof(ReadOnlySpan<byte> context, ReadOnlySpan<byte> key, string? proof)
    {
        ValidateKey(key);
        if (proof is null || proof.Length != 44) return false;
        Span<byte> presented = stackalloc byte[32];
        return Convert.TryFromBase64String(proof, presented, out var count) && count == presented.Length
            && CryptographicOperations.FixedTimeEquals(HMACSHA256.HashData(key, context), presented);
    }
}
