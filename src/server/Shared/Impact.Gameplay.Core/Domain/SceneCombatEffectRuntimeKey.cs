namespace Impact.Server.Domain;

// A scene owns one runtime for a definition source and execution policy.
// ResourceHash retains the canonical resource-index identity; Policy must
// change when command/admission/baseline ownership semantics change.
public sealed record SceneCombatEffectRuntimeKey(string SourceSha256, string ResourceHash, string Policy)
{
    internal bool IsValid => SourceSha256 is { Length: 64 }
        && SourceSha256.All(Uri.IsHexDigit)
        && !string.IsNullOrWhiteSpace(ResourceHash) && !string.IsNullOrWhiteSpace(Policy);
}
