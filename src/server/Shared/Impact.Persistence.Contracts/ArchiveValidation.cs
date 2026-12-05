using System.Text.Json;

namespace Impact.Persistence.Contracts;

public static class ArchiveValidation
{
    public static void ValidateEnvelope(ArchiveEnvelope envelope, ArchiveProtocolLimits? limits = null)
    {
        ArgumentNullException.ThrowIfNull(envelope);
        var configured = ArchiveJson.RequireLimits(limits);
        if (envelope.ContractVersion != ArchiveProtocol.CurrentVersion)
            throw new ArchiveProtocolException(ArchiveFailureCode.Incompatible, "Unsupported Archive contract version.");
        RequireEnum(envelope.Kind);
        RequireGuid(envelope.CorrelationId);
        RequireGuid(envelope.GameInstanceId);
        RequireGuid(envelope.TransportSessionId);
        if (envelope.ArchiveInstanceId.HasValue) RequireGuid(envelope.ArchiveInstanceId.Value);
        if (envelope.RecoveryGameInstanceId.HasValue && envelope.RecoveryGameInstanceId != envelope.GameInstanceId)
            throw Invalid("Recovery identity must identify the caller, not replace the producer.");
        if (envelope.Payload.ValueKind != JsonValueKind.Object) throw Invalid("Archive message payload must be an object.");
        ArchiveJson.ValidateValue(envelope.Payload, configured);
        switch (envelope.Kind)
        {
            case ArchiveMessageKind.Hello:
                ValidateHello(ArchiveJson.Deserialize<ArchiveHello>(envelope.Payload, configured), configured);
                break;
            case ArchiveMessageKind.HelloChallenge:
                var challenge = ArchiveJson.Deserialize<ArchiveHelloChallenge>(envelope.Payload, configured);
                ValidateChallenge(challenge, configured);
                RequireMatchingArchive(envelope, challenge.ArchiveInstanceId);
                break;
            case ArchiveMessageKind.HelloProof:
                RequireBase64(ArchiveJson.Deserialize<ArchiveHelloProof>(envelope.Payload, configured).Proof, 32);
                break;
            case ArchiveMessageKind.HelloAccepted:
                var accepted = ArchiveJson.Deserialize<ArchiveHelloAccepted>(envelope.Payload, configured);
                RequireGuid(accepted.ArchiveInstanceId);
                RequireMatchingArchive(envelope, accepted.ArchiveInstanceId);
                RequireText(accepted.ArchiveBuild, configured.MaximumIdentifierLength);
                RequireText(accepted.ReadinessReason, configured.MaximumDiagnosticLength);
                RequireCapabilities(accepted.Capabilities);
                RequireRevision(accepted.SchemaRevision);
                RequireBase64(accepted.AuthenticationProof, 32);
                if (accepted.NegotiatedContractVersion != ArchiveProtocol.CurrentVersion)
                    throw new ArchiveProtocolException(ArchiveFailureCode.Incompatible, "Negotiated Archive contract is unsupported.");
                break;
            case ArchiveMessageKind.HealthRequest:
                _ = ArchiveJson.Deserialize<ArchiveHealthRequest>(envelope.Payload, configured);
                break;
            case ArchiveMessageKind.HealthResponse:
                var health = ArchiveJson.Deserialize<ArchiveHealthResponse>(envelope.Payload, configured);
                RequireGuid(health.ArchiveInstanceId);
                RequireMatchingArchive(envelope, health.ArchiveInstanceId);
                RequireText(health.ReadinessReason, configured.MaximumDiagnosticLength);
                RequireCapabilities(health.Capabilities);
                RequireRevision(health.SchemaRevision);
                break;
            case ArchiveMessageKind.Failure:
                var failure = ArchiveJson.Deserialize<ArchiveFailure>(envelope.Payload, configured);
                RequireEnum(failure.Code);
                RequireText(failure.Diagnostic, configured.MaximumDiagnosticLength);
                break;
            case ArchiveMessageKind.SubmitBatch:
                var batch = ArchiveJson.Deserialize<ArchiveSubmitBatch>(envelope.Payload, configured);
                _ = FrozenArchiveRequest.Validate(batch, configured);
                RequireCaller(envelope, batch.Identity);
                break;
            case ArchiveMessageKind.ResolveReceipt:
                var resolve = ArchiveJson.Deserialize<ArchiveResolveReceipt>(envelope.Payload, configured);
                ValidateIdentity(resolve.Identity, configured);
                RequireSha256(resolve.CanonicalPayloadHash);
                RequireCaller(envelope, resolve.Identity);
                break;
            case ArchiveMessageKind.Receipt:
                var receipt = ArchiveJson.Deserialize<ArchiveReceipt>(envelope.Payload, configured);
                ValidateIdentity(receipt.Identity, configured);
                RequireSha256(receipt.CanonicalPayloadHash);
                RequireEnum(receipt.Status);
                RequireCaller(envelope, receipt.Identity);
                if (receipt.Diagnostic is not null) RequireText(receipt.Diagnostic, configured.MaximumDiagnosticLength);
                if (receipt.Status == ArchiveReceiptStatus.Committed)
                {
                    if (!receipt.AssetVersion.HasValue || receipt.AssetVersion < receipt.Identity.ExpectedAssetVersion
                        || receipt.LastSequence != receipt.Identity.LastSequence)
                        throw Invalid("Committed receipt must carry the exact request prefix and actual asset version.");
                }
                else if (receipt.AssetVersion.HasValue || receipt.LastSequence.HasValue)
                    throw Invalid("A non-Committed status cannot acknowledge a saved prefix or version.");
                break;
            case ArchiveMessageKind.OwnerRequest:
                var ownerRequest = ArchiveJson.Deserialize<ArchiveOwnerRequest>(envelope.Payload, configured);
                RequireEnum(ownerRequest.Action);
                ValidateOwner(ownerRequest.Owner, configured, acquired: ownerRequest.Action != ArchiveOwnerAction.Acquire);
                if (ownerRequest.ExpectedAssetVersion < 0 || ownerRequest.LastCommittedSequence < 0)
                    throw Invalid("Owner versions and sequence watermarks cannot be negative.");
                break;
            case ArchiveMessageKind.OwnerReceipt:
                var ownerReceipt = ArchiveJson.Deserialize<ArchiveOwnerReceipt>(envelope.Payload, configured);
                ValidateOwner(ownerReceipt.Owner, configured, acquired: false);
                RequireEnum(ownerReceipt.Status);
                if (ownerReceipt.Diagnostic is not null) RequireText(ownerReceipt.Diagnostic, configured.MaximumDiagnosticLength);
                if (ownerReceipt.AssetVersion < 0 || ownerReceipt.LastCommittedSequence < 0 || ownerReceipt.LeaseUntilUtcMilliseconds < 0)
                    throw Invalid("Owner results cannot contain negative watermarks or lease deadlines.");
                if (ownerReceipt.Status is ArchiveOwnerStatus.Granted or ArchiveOwnerStatus.Renewed)
                {
                    ValidateOwner(ownerReceipt.Owner, configured);
                    if (!ownerReceipt.AssetVersion.HasValue || !ownerReceipt.LastCommittedSequence.HasValue
                        || !ownerReceipt.LeaseUntilUtcMilliseconds.HasValue || ownerReceipt.LeaseUntilUtcMilliseconds == 0)
                        throw Invalid("A granted owner result requires its actual version, prefix and lease deadline.");
                }
                break;
            case ArchiveMessageKind.ColdRead:
            case ArchiveMessageKind.TypedOperation:
            case ArchiveMessageKind.RpcResult:
                // Concrete operation/argument DTOs are a closed executor registry,
                // validated by that owner before any PG work is admitted.
                break;
            case ArchiveMessageKind.ConfirmReceipt:
                var confirm = ArchiveJson.Deserialize<ArchiveConfirmReceipt>(envelope.Payload, configured);
                ValidateIdentity(confirm.Identity, configured);
                RequireSha256(confirm.CanonicalPayloadHash);
                RequireCaller(envelope, confirm.Identity);
                if (confirm.AssetVersion < confirm.Identity.ExpectedAssetVersion
                    || confirm.LastSequence != confirm.Identity.LastSequence)
                    throw Invalid("Receipt confirmation must match the exact committed prefix.");
                break;
            case ArchiveMessageKind.ConfirmedReceipt:
                var confirmed = ArchiveJson.Deserialize<ArchiveConfirmedReceipt>(envelope.Payload, configured);
                ValidateIdentity(confirmed.Identity, configured);
                RequireSha256(confirmed.CanonicalPayloadHash);
                RequireCaller(envelope, confirmed.Identity);
                if (confirmed.ConfirmedSequence < confirmed.Identity.LastSequence)
                    throw Invalid("Confirmed prefix is older than the original request.");
                break;
            case ArchiveMessageKind.PayloadChunk:
                ArchivePayloadChunk.Validate(ArchiveJson.Deserialize<ArchivePayloadChunk>(envelope.Payload, configured), configured);
                break;
            default: throw Invalid("Unknown Archive message kind.");
        }
    }

    public static void ValidateHello(ArchiveHello hello, ArchiveProtocolLimits? limits = null)
    {
        ArgumentNullException.ThrowIfNull(hello);
        var configured = ArchiveJson.RequireLimits(limits);
        RequireGuid(hello.DeploymentId);
        RequireText(hello.GameBuild, configured.MaximumIdentifierLength);
        RequireEnum(hello.Channel);
        if (hello.SupportedContractVersions is null || hello.SupportedContractVersions.Length is 0 or > 16
            || hello.SupportedContractVersions.Any(version => version <= 0)
            || hello.SupportedContractVersions.Distinct().Count() != hello.SupportedContractVersions.Length)
            throw Invalid("Hello requires a bounded, unique list of positive contract versions.");
        RequireRevision(hello.RequiredSchemaRevision);
        if (hello.CatalogSha256 is not null) RequireSha256(hello.CatalogSha256);
        if (hello.ResourceIndexSha256 is not null) RequireSha256(hello.ResourceIndexSha256);
        if (hello.PolicyVersion is not null) RequireText(hello.PolicyVersion, configured.MaximumIdentifierLength);
    }

    public static void ValidateChallenge(ArchiveHelloChallenge challenge, ArchiveProtocolLimits? limits = null)
    {
        ArgumentNullException.ThrowIfNull(challenge);
        var configured = ArchiveJson.RequireLimits(limits);
        RequireGuid(challenge.ArchiveInstanceId);
        RequireText(challenge.ArchiveBuild, configured.MaximumIdentifierLength);
        if (challenge.NegotiatedContractVersion != ArchiveProtocol.CurrentVersion)
            throw new ArchiveProtocolException(ArchiveFailureCode.Incompatible, "Unsupported challenge contract version.");
        RequireBase64(challenge.Nonce, ArchiveProtocol.AuthenticationNonceBytes);
        if (challenge.ExpiresUtcMilliseconds <= 0) throw Invalid("Challenge requires a positive expiry timestamp.");
    }

    public static void ValidateIdentity(ArchiveRequestIdentity identity, ArchiveProtocolLimits? limits = null)
    {
        ArgumentNullException.ThrowIfNull(identity);
        var configured = ArchiveJson.RequireLimits(limits);
        RequireEnum(identity.OperationKind);
        RequireGuid(identity.ProducerGameInstanceId);
        ValidateOwner(identity.Owner, configured);
        if (identity.PayloadSchemaVersion != ArchiveProtocol.CurrentPayloadSchemaVersion
            || identity.CanonicalizationVersion != ArchiveProtocol.CurrentCanonicalizationVersion)
            throw new ArchiveProtocolException(ArchiveFailureCode.Incompatible, "Unsupported payload schema or canonicalization version.");
        if (identity.ExpectedAssetVersion < 0 || identity.FirstSequence < 0 || identity.LastSequence < identity.FirstSequence)
            throw Invalid("Archive request version or sequence range is invalid.");
        if (identity.OperationKind == ArchiveOperationKind.DurableOperation)
        {
            RequireIdentifier(identity.OperationId, configured.MaximumIdentifierLength);
            if (identity.BatchId is not null) RequireIdentifier(identity.BatchId, configured.MaximumIdentifierLength);
        }
        else
        {
            RequireIdentifier(identity.BatchId, configured.MaximumIdentifierLength);
            if (identity.OperationId is not null) throw Invalid("Ordinary batch identity cannot masquerade as a strict operation.");
        }
    }

    public static void ValidateOwner(ArchiveOwnerIdentity owner, ArchiveProtocolLimits? limits = null, bool acquired = true)
    {
        ArgumentNullException.ThrowIfNull(owner);
        var configured = ArchiveJson.RequireLimits(limits);
        if (owner.AccountId <= 0 || owner.CharacterId <= 0 || owner.OwnerEpoch < (acquired ? 1 : 0))
            throw Invalid("Archive owner requires positive account/character identity and a valid epoch.");
        RequireIdentifier(owner.OwnerToken, configured.MaximumIdentifierLength);
    }

    public static void RequireSha256(string hash)
    {
        if (hash is null || hash.Length != 64 || hash.Any(character => character is not (>= '0' and <= '9') and not (>= 'a' and <= 'f')))
            throw Invalid("SHA-256 must use 64 lowercase hexadecimal characters.");
    }

    private static void RequireCaller(ArchiveEnvelope envelope, ArchiveRequestIdentity identity)
    {
        if (!envelope.RecoveryGameInstanceId.HasValue && identity.ProducerGameInstanceId != envelope.GameInstanceId)
            throw Invalid("An original request must retain the authenticated producer identity.");
        // A shaped recovery identity is not an authorization. Resume/fence remains the host's duty.
    }
    private static void RequireMatchingArchive(ArchiveEnvelope envelope, Guid instance)
    {
        if (envelope.ArchiveInstanceId.HasValue && envelope.ArchiveInstanceId != instance)
            throw Invalid("Archive envelope and response instance identities disagree.");
    }
    private static void RequireCapabilities(ArchiveCapability[] capabilities)
    {
        if (capabilities is null || capabilities.Length > 32 || capabilities.Distinct().Count() != capabilities.Length)
            throw Invalid("Archive capabilities must be a bounded unique list.");
        foreach (var capability in capabilities) RequireEnum(capability);
    }
    private static void RequireGuid(Guid id) { if (id == Guid.Empty) throw Invalid("Archive process, session and correlation identities must be nonempty."); }
    private static void RequireRevision(int revision) { if (revision < 0) throw Invalid("Schema revision cannot be negative."); }
    private static void RequireIdentifier(string? value, int maximum)
    {
        RequireText(value, maximum);
        if (value!.Any(char.IsWhiteSpace)) throw Invalid("Stable identifiers cannot contain whitespace.");
    }
    private static void RequireText(string? value, int maximum)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Length > maximum || value.Any(char.IsControl))
            throw Invalid("Archive text fields must be nonempty, bounded and free of control characters.");
    }
    private static void RequireBase64(string? value, int bytes)
    {
        if (value is null || value.Length != ((bytes + 2) / 3) * 4) throw Invalid("Archive proof or nonce length is invalid.");
        Span<byte> result = stackalloc byte[bytes];
        if (!Convert.TryFromBase64String(value, result, out var count) || count != bytes)
            throw Invalid("Archive proof or nonce is not valid Base64.");
    }
    private static void RequireEnum<T>(T value) where T : struct, Enum
    { if (!Enum.IsDefined(value)) throw Invalid("Archive enum value is not declared by this contract."); }
    private static ArchiveProtocolException Invalid(string diagnostic) => new(ArchiveFailureCode.InvalidRequest, diagnostic);
}
