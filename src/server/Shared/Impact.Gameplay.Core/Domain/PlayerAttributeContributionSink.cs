namespace Impact.Server.Domain;

// Producers submit the complete accepted state of each source. An empty state
// withdraws that source, including its diagnostics. Lifecycle admission stays
// with the producer; this interface never decodes a Buff or equipment ID.
public sealed record PlayerAttributeSourceUpdate(AttributeSource Source,
    IReadOnlyList<PlayerAttributeContribution> Contributions,
    IReadOnlyList<PlayerAttributeDiagnostic>? Diagnostics = null)
{
    public static PlayerAttributeSourceUpdate Remove(AttributeSource source) => new(source, []);
}

public sealed record PlayerAttributeBatchResult(uint ActorId, Guid Generation,
    long PublicationRevision, int ChangedSources)
{
    public bool Published => ChangedSources != 0;
}

public interface IPlayerAttributeContributionSink
{
    PlayerAttributeBatchResult ApplyBatch(IEnumerable<PlayerAttributeSourceUpdate> updates);
}
