using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Impact.Service.Contracts;

namespace Impact.Persistence.Contracts;

// Modern Login service boundary only. Existing Game v2 call/hash is unchanged;
// account roots have no character participants or role-asset baseline.
public sealed record ArchiveServiceAccountCall(ArchiveBusinessOperation Operation,
    ServiceInstanceIdentity OriginalProducer, string SourceBuildHash, string ScopeHash,
    Guid OperationId, string CanonicalPayloadHash,
    JsonElement Arguments, ArchiveBusinessCallMode Mode = ArchiveBusinessCallMode.Execute,
    int PayloadSchemaVersion = ArchiveProtocol.CurrentPayloadSchemaVersion)
{
    public void Validate(bool requireArguments)
    {
        OriginalProducer.RequireKind(ServiceKind.Login);
        if (Operation is not (ArchiveBusinessOperation.AccountRegister or ArchiveBusinessOperation.AccountAuthenticate)
            || OperationId == Guid.Empty || Mode is not (ArchiveBusinessCallMode.Execute or ArchiveBusinessCallMode.Resolve or ArchiveBusinessCallMode.Confirm)
            || PayloadSchemaVersion != ArchiveProtocol.CurrentPayloadSchemaVersion)
            throw new ArchiveProtocolException(ArchiveFailureCode.InvalidRequest, "Invalid closed Login account operation.");
        ArchiveValidation.RequireSha256(CanonicalPayloadHash);
        ArchiveValidation.RequireSha256(SourceBuildHash); ArchiveValidation.RequireSha256(ScopeHash);
        ArchiveJson.ValidateValue(Arguments);
        if (Arguments.ValueKind != JsonValueKind.Object || Arguments.GetRawText().Length > 4096)
            throw new ArchiveProtocolException(ArchiveFailureCode.InvalidRequest, "Account arguments require a bounded object.");
        if (requireArguments && (Arguments.EnumerateObject().Count() != 2
            || !Arguments.TryGetProperty("account", out var account) || account.ValueKind != JsonValueKind.String
            || !Arguments.TryGetProperty("password", out var password) || password.ValueKind != JsonValueKind.String
            || account.GetString()!.Length > 256 || password.GetString()!.Length > 256))
            throw new ArchiveProtocolException(ArchiveFailureCode.InvalidRequest, "Account authentication requires exactly its bounded credentials.");
        if (!requireArguments && Arguments.EnumerateObject().Any())
            throw new ArchiveProtocolException(ArchiveFailureCode.InvalidRequest, "Resolve/Confirm must not retain credential arguments.");
        if (requireArguments && ScopeHash != ArchiveServiceAccountHash.ComputeScope(Arguments.GetProperty("account").GetString()!))
            throw new ArchiveProtocolException(ArchiveFailureCode.InvalidRequest, "The account scope does not match its fixed credentials.");
    }

    public override string ToString() => $"ArchiveServiceAccountCall({Operation}, {OperationId}, {Mode}, credentials redacted)";
}

public static class ArchiveServiceAccountHash
{
    public static string ComputeScope(string account)
    {
        if (!AccountCredentialPolicy.ValidAccount(account)) throw new ArgumentException("A credential scope requires its valid case-sensitive account.");
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes("impact.login.account.v1\0" + account))).ToLowerInvariant();
    }
    public static string Compute(ArchiveServiceAccountCall call) => Convert.ToHexString(SHA256.HashData(
        ArchiveJson.Canonicalize(ArchiveJson.ToElement(new
        {
            call.PayloadSchemaVersion, call.Operation, call.OriginalProducer, call.SourceBuildHash,
            call.ScopeHash, call.OperationId, call.Arguments
        })))).ToLowerInvariant();
}
