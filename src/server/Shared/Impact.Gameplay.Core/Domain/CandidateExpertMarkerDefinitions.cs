namespace Impact.Server.Domain;

// Current Catalog identities qualify the narrow permanent-swap dependency
// category. Membership alone never makes an ordinary admission condition live.
internal sealed record CandidateExpertMarkerDefinitions(string ExpertSha256, string ExpertResourceHash,
    string EffectSha256, string EffectResourceHash, IReadOnlySet<uint> Effects);
