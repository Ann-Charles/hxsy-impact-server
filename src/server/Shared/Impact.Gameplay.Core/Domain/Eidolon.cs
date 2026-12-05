namespace Impact.Server.Domain;

// Draft local business policy. These models are not a claim about native S-message layouts.
public sealed record EidolonDefinition(uint ClientId, string Title, string Name)
{
    // Current original column3; M/N model interpretation is a summon candidate.
    // Retain the unknown static field's dictionary status.
    public string SceneModelRaw { get; init; } = string.Empty;
}

public sealed record EidolonSceneChange(ushort Slot, uint PartnerClientId, ushort Level, bool Summon)
{
    public byte Star { get; init; } = 1;
}
public sealed record EidolonSceneAppearance(uint PartnerClientId, uint PictureId, float RunSpeed, uint TemplateHp)
{
    public EidolonSceneCombat? Combat { get; init; }
    public EidolonSceneGreeting? Greeting { get; init; }
    public string? GreetingIssue { get; init; }
}
public sealed record EidolonSceneGreeting(ushort ActionId, TimeSpan Duration);
public sealed record EidolonSceneCombat(SceneMonsterSkillProfile Skills, SceneBiologyPlayerCombatProfile Attributes);
// Six current growth-table values, before separate guardian/equipment effects.
public sealed record EidolonBaseAttributes(int Attack, int Critical, int Speed, int MaxHp, int Defence, int Evasion);
public sealed record SceneEidolonState(ushort Slot, uint PartnerClientId, uint ActorId, Guid Incarnation)
{
    public Guid SummonOperationId { get; init; }
}
public sealed record EidolonComboBinding(string ClientKey, uint PartnerClientId, uint WeaponClassMask,
    ushort SkillId, string SourceSha256);
public sealed record SceneEidolonComboSource(SceneEidolonState Eidolon, EidolonComboBinding Binding,
    IReadOnlyList<ushort> CooldownSkills);
public enum EidolonRetirementReason { OwnerDied = 1, ActorDied = 2, ActorUnavailable = 3 }
public sealed record SceneEidolonRetirement(ScenePlayerLease Owner, SceneEidolonState Eidolon,
    EidolonRetirementReason Reason);
public sealed record EidolonKeyDefinition(uint ItemId, uint PartnerClientId, ushort RequiredLevel, uint ClassMask);
public sealed record EidolonWashDefinition(uint ItemId, byte Star, ushort RequiredLevel, uint ClassMask);
public sealed record EidolonState(uint PartnerClientId, ushort Level, byte Star,
    IReadOnlyDictionary<byte, uint> Guardians)
{
    public uint Experience { get; init; }
    public long GrowthVersion { get; init; }
}
public sealed record EidolonGrowthReward(long OwnerEpoch, long BaseVersion, long Version, ushort Level, uint Experience);
public sealed record EidolonTeamSlot(byte Slot, uint PartnerClientId);
public sealed record EidolonSummon(uint PartnerClientId, long CharacterId, byte TeamSlot,
    Guid SessionId, long ExpiresUtcMs);
public sealed record EidolonWashCandidate(Guid OperationId, uint PartnerClientId, byte Star,
    uint AbilityClientId, long CharacterId, Guid SessionId, long ExpiresUtcMs);
public sealed record EidolonSnapshot(IReadOnlyList<EidolonState> Owned,
    IReadOnlyList<EidolonTeamSlot> Team, IReadOnlyList<EidolonSummon> Active,
    IReadOnlyList<EidolonWashCandidate> Pending);
public sealed record EidolonItemResult(InventorySnapshot Before, InventorySnapshot After, EidolonSnapshot State);

// Implement only after the current-version guardian pool and weights have evidence.
// The client never supplies the candidate ability. A null resolver disables rolling before consumption.
public interface IEidolonGuardianRoller
{
    uint Roll(EidolonState eidolon, byte star);
}

public enum EidolonError
{
    UnsupportedDefinition, InvalidItem, RequirementNotMet, AlreadyOwned, NotOwned,
    InvalidSlot, DuplicateTeamMember, EmptyTeamSlot, Busy, InvalidSession, InvalidTime,
    UnsupportedGuardianPool, InvalidCandidate, InvalidStar, PendingWash, StaleWash
}

public sealed class EidolonOperationException(EidolonError error) : Exception($"Eidolon operation rejected: {error}.")
{
    public EidolonError Error { get; } = error;
}
