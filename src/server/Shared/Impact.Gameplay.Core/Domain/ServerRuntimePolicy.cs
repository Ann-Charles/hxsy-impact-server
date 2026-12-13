using System.Text.Json.Serialization;

namespace Impact.Server.Domain;

// Explicit local operating policy, never a replacement for canonical client definitions.
public sealed record ServerRuntimePolicy(
    [property: JsonRequired] int DropLifetimeMilliseconds = 120000, [property: JsonRequired] float DropVisibilityRadius = 80,
    [property: JsonRequired] int RewardRetryMilliseconds = 5000,
    [property: JsonRequired] uint MallUnitPrice = 50, [property: JsonRequired] ushort MallNewArrivalCount = 6, [property: JsonRequired] uint MallInitialCredits = 10000,
    [property: JsonRequired] float SpawnRadius = 100, [property: JsonRequired] float DespawnRadius = 140, [property: JsonRequired] int MaximumVisibleActors = 128,
    [property: JsonRequired] int TickMilliseconds = 500, [property: JsonRequired] int ReentryDelayMilliseconds = 2000,
    [property: JsonRequired] int AutomaticCombatTickMilliseconds = 100,
    [property: JsonRequired] int QuestExperienceBasisPoints = 10000, [property: JsonRequired] int MonsterExperienceBasisPoints = 10000)
{
    // Optional for existing schema21 JSON; absent fields retain these local defaults.
    // Compatibility setting for retired-checkpoint retry cadence (zero = 5 s).
    // Online HP is always memory-only, including with older nonzero settings.
    public int HealthCheckpointMilliseconds { get; init; } = 0;
    public int HealthCheckpointBatchSize { get; init; } = 256;
    // Explicit local default; not inferred as an official server formula.
    public uint GatheringExperiencePerHarvest { get; init; } = 30;
    public int DeathSettlementBatchSize { get; init; } = 16;
    public int GroundCleanupMilliseconds { get; init; } = 10000;
    public int GroundCleanupBatchSize { get; init; } = 128;
    // Explicit user-selected local defaults; existing configuration JSON keeps
    // working and subsequent edits use the shared revision/snapshot/GM API.
    public DivinePointAccumulationPolicy DivinePoints { get; init; } = new();
    public MailboxPolicy Mailbox { get; init; } = new();
    public void Validate()
    {
        if (GatheringExperiencePerHarvest > 1000000) throw new InvalidDataException("Gather experience policy exceeds its bound.");
        if (DivinePoints is null) throw new InvalidDataException("Missing divine point runtime policy.");
        DivinePoints.Validate();
        if (Mailbox is null) throw new InvalidDataException("Missing mailbox runtime policy.");
        Mailbox.Validate();
        static bool Positive(float value) => float.IsFinite(value) && value > 0;
        if (DropLifetimeMilliseconds is < 1000 or > 86400000 || !Positive(DropVisibilityRadius)
            || DropVisibilityRadius is < 3.6f or > 4096
            || RewardRetryMilliseconds is < 100 or > 60000 || MallUnitPrice is 0 or > int.MaxValue
            || MallNewArrivalCount > 32767 || MallInitialCredits > int.MaxValue
            || !Positive(SpawnRadius) || !Positive(DespawnRadius) || DespawnRadius < SpawnRadius || DespawnRadius > 4096
            || MaximumVisibleActors is < 1 or > 4096
            || TickMilliseconds is < 20 or > 10000 || ReentryDelayMilliseconds is < 0 or > 60000
            || AutomaticCombatTickMilliseconds is < 20 or > 1000
            || (HealthCheckpointMilliseconds != 0 && HealthCheckpointMilliseconds is < 100 or > 3600000)
            || HealthCheckpointBatchSize is < 1 or > 4096
            || DeathSettlementBatchSize is < 1 or > 128
            || GroundCleanupMilliseconds is < 1000 or > 3600000
            || GroundCleanupBatchSize is < 1 or > 4096
            || QuestExperienceBasisPoints is < 0 or > 1000000 || MonsterExperienceBasisPoints is < 0 or > 1000000)
            throw new InvalidDataException("Invalid runtime policy: check drop, mall, scene and experience bounds.");
    }

    public LocalScenePolicy ApplyTo(LocalScenePolicy source) => source with
    {
        SpawnRadius = SpawnRadius,
        DespawnRadius = DespawnRadius,
        MaximumVisibleActors = MaximumVisibleActors,
        TickMilliseconds = TickMilliseconds,
        ReentryDelayMilliseconds = ReentryDelayMilliseconds,
        AutomaticCombatTickMilliseconds = AutomaticCombatTickMilliseconds
    };

    // Exact fixed-point scaling, rounded down once per base reward. Zero disables this reward source.
    public static ulong ScaleExperience(ulong amount, int basisPoints)
    {
        if (basisPoints is < 0 or > 1000000) throw new ArgumentOutOfRangeException(nameof(basisPoints));
        var scaled = (UInt128)amount * (uint)basisPoints / 10000;
        if (scaled > long.MaxValue) throw new InvalidDataException("Scaled experience exceeds the signed64 reward boundary.");
        return (ulong)scaled;
    }
}
