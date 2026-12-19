using System.Collections.ObjectModel;
using Impact.Server.Domain;
using Impact.Service.Contracts;

namespace Impact.Map.Runtime;

// The actor baseline is a Map projection, never a second character inventory.
// Replacement facets are relative to one actor incarnation and projection
// revision. AssetRevision remains the Game save/order watermark only.
public sealed record MapAssetUpdate(Guid OperationId, CharacterOwnerIdentity Owner, SceneActorIdentity Actor,
    long ExpectedAssetRevision, long AssetRevision, long ExpectedProjectionRevision, long ProjectionRevision)
{
    public CharacterInitialProfile? Profile { get; init; }
    public InventorySnapshot? EquipmentView { get; init; }
    public IReadOnlyList<PlayerAttributeSourceUpdate>? AttributeSources { get; init; }
    public IReadOnlyList<EquipmentEffectEvent>? EquipmentEvents { get; init; }
    public IReadOnlyDictionary<ushort, ushort>? RegisteredSkills { get; init; }
    public int? SceneEventProductionAllowance { get; init; }
    public uint? NextInventoryExpiryUtcSeconds { get; init; }
    public IReadOnlyList<GroundTreasure> GroundAdded { get; init; } = [];
    public IReadOnlyList<GroundTreasure> GroundRemoved { get; init; } = [];
    public byte[][] QuestFrames { get; init; } = [];
    public byte[][] BusinessFrames { get; init; } = [];
    public MapGameSceneChange? SceneChange { get; init; }
}

public static class MapAssetProjection
{
    private static readonly IReadOnlyDictionary<ushort, ulong> NoProperties =
        new ReadOnlyDictionary<ushort, ulong>(new Dictionary<ushort, ulong>());
    private static readonly PlayerStatPoints NoStatPoints = new();
    private static readonly FashionAbilityState NoFashion = new();
    private static readonly IReadOnlyDictionary<uint, EidolonGrowthReward> NoEidolonGrowth =
        new ReadOnlyDictionary<uint, EidolonGrowthReward>(new Dictionary<uint, EidolonGrowthReward>());

    public static MapAssetView CreateView(CharacterInitialProfile profile, InventorySnapshot inventory, long assetRevision,
        IReadOnlyDictionary<ushort, ushort>? skills = null, int allowance = 4096)
    {
        var plan = profile.AttributeBuildPlan;
        return Freeze(new(Profile(profile), Equipment(inventory), plan?.Sources ?? [], plan?.EquipmentEvents ?? [], assetRevision)
        {
            RegisteredSkills = skills,
            SceneEventProductionAllowance = allowance,
            NextInventoryExpiryUtcSeconds = NextBagExpiry(inventory)
        });
    }

    private static uint NextBagExpiry(InventorySnapshot inventory)
    {
        var bags = inventory.Containers.Where(c => c.Kind == InventoryContainerKind.Bag).Select(c => c.Id).ToHashSet();
        return inventory.Items.Where(item => bags.Contains(item.ContainerId) && item.ExpiresUtcSeconds != 0)
            .Select(item => item.ExpiresUtcSeconds).DefaultIfEmpty(0u).Min();
    }

    // XP, balances, ordinary bags, UI choices and online HP have no Map
    // authority here. Passive contributions have already been compiled by
    // their Game producers; Map retains only skill-swap allocations it reads.
    public static CharacterInitialProfile Profile(CharacterInitialProfile value) => value with
    {
        CurrentHp = 0,
        Experience = 0,
        ExtendedProperties = NoProperties,
        GuildMemberCurrency = null,
        WeaponClassChangeReadyUtcMs = 0,
        QuestDisabledMissions = Array.Empty<uint>(),
        QuestTrackingSlots = null,
        AdventureRoadNodes = Array.Empty<uint>(),
        StatPoints = NoStatPoints,
        FashionAbilities = NoFashion,
        AttributeBuildPlan = null,
        NativePanelFlatAdjustments = null,
        DivinePoints = DivinePointProgress.Empty,
        Mailbox = CharacterMailbox.Empty,
        Achievements = CharacterAchievements.Empty,
        QuestEidolonRewards = Array.Empty<uint>(),
        QuestEidolonMinimumLevel = 0,
        EidolonGrowthRewards = NoEidolonGrowth,
        UtilityAbilities = Array.AsReadOnly(value.UtilityAbilities.ToArray()),
        UnlockedFeatures = Array.AsReadOnly(value.UnlockedFeatures.ToArray()),
        WeaponInfusion = value.WeaponInfusion.Freeze(),
        WeaponExpert = (value.WeaponExpert with
        {
            ChangeReadyUtcMs = 0,
            Weapons = new ReadOnlyDictionary<uint, IReadOnlyList<WeaponExpertBranch>>(value.WeaponExpert.Weapons.ToDictionary(
                pair => pair.Key, pair => (IReadOnlyList<WeaponExpertBranch>)Array.AsReadOnly(pair.Value.Select(branch =>
                    branch with { Experience = 0 }).ToArray())))
        }).Freeze()
    };

    public static InventorySnapshot Equipment(InventorySnapshot value)
    {
        var containers = value.Containers.Where(container => container.Kind is InventoryContainerKind.Equipment or InventoryContainerKind.WeaponGem)
            .OrderBy(container => container.Id).ToArray();
        var ids = containers.Select(container => container.Id).ToHashSet();
        return new(Array.AsReadOnly(containers), Array.AsReadOnly(value.Items.Where(item => ids.Contains(item.ContainerId))
            .OrderBy(item => item.ContainerId).ThenBy(item => item.Slot).ToArray()));
    }

    public static MapAssetView Freeze(MapAssetView value)
    {
        var profile = Profile(value.Profile);
        var plan = value.AttributeSources.Count == 0 ? null : new PlayerAttributeBuildPlan(profile,
            value.AttributeSources, Array.AsReadOnly(value.EquipmentEvents.ToArray()));
        return value with
        {
            Profile = profile with { AttributeBuildPlan = plan },
            EquipmentView = Equipment(value.EquipmentView),
            AttributeSources = plan?.Sources ?? [],
            EquipmentEvents = plan?.EquipmentEvents ?? Array.AsReadOnly(value.EquipmentEvents.ToArray()),
            RegisteredSkills = value.RegisteredSkills is { } skills
                ? new ReadOnlyDictionary<ushort, ushort>(skills.ToDictionary()) : null,
            GroundAdded = Array.AsReadOnly(value.GroundAdded.ToArray()),
            GroundRemoved = Array.AsReadOnly(value.GroundRemoved.ToArray()),
            QuestFrames = value.QuestFrames.Select(frame => frame.ToArray()).ToArray(),
            BusinessFrames = value.BusinessFrames.Select(frame => frame.ToArray()).ToArray()
        };
    }

    public static MapAssetUpdate CreateUpdate(CommonOperationIdentity identity, MapAssetView before, MapAssetView after,
        long expectedProjectionRevision)
    {
        before = Freeze(before); after = Freeze(after with { RegisteredSkills = after.RegisteredSkills ?? before.RegisteredSkills });
        if (expectedProjectionRevision < 0 || before.AssetRevision < 0 || after.AssetRevision < before.AssetRevision)
            throw new InvalidDataException("Map projection update moved its Game watermark backwards.");
        var profile = ProfilesEqual(before.Profile, after.Profile) ? null : Profile(after.Profile);
        var equipment = InventoryEqual(before.EquipmentView, after.EquipmentView) ? null : after.EquipmentView;
        var plansEqual = before.Profile.AttributeBuildPlan?.Equals(after.Profile.AttributeBuildPlan)
            ?? after.Profile.AttributeBuildPlan is null;
        var sources = plansEqual ? null : after.AttributeSources;
        var events = before.EquipmentEvents.SequenceEqual(after.EquipmentEvents) ? null : after.EquipmentEvents;
        var skills = DictionariesEqual(before.RegisteredSkills, after.RegisteredSkills) ? null : after.RegisteredSkills;
        var allowance = before.SceneEventProductionAllowance == after.SceneEventProductionAllowance
            ? (int?)null : after.SceneEventProductionAllowance;
        var expiry = before.NextInventoryExpiryUtcSeconds == after.NextInventoryExpiryUtcSeconds
            ? (uint?)null : after.NextInventoryExpiryUtcSeconds;
        var changed = profile is not null || equipment is not null || sources is not null || events is not null
            || skills is not null || allowance is not null || expiry is not null;
        return new(identity.OperationId, identity.Owner, identity.Actor, before.AssetRevision, after.AssetRevision,
            expectedProjectionRevision, changed ? checked(expectedProjectionRevision + 1) : expectedProjectionRevision)
        {
            Profile = profile,
            EquipmentView = equipment,
            AttributeSources = sources,
            EquipmentEvents = events,
            RegisteredSkills = skills,
            SceneEventProductionAllowance = allowance,
            NextInventoryExpiryUtcSeconds = expiry,
            GroundAdded = after.GroundAdded,
            GroundRemoved = after.GroundRemoved,
            QuestFrames = after.QuestFrames,
            BusinessFrames = after.BusinessFrames,
            SceneChange = after.SceneChange
        };
    }

    public static bool HasProjectionChanges(MapAssetUpdate value) => value.Profile is not null || value.EquipmentView is not null
        || value.AttributeSources is not null || value.EquipmentEvents is not null || value.RegisteredSkills is not null
        || value.SceneEventProductionAllowance is not null || value.NextInventoryExpiryUtcSeconds is not null;

    public static bool HasSceneMutations(MapGameSceneChange? value) => value is not null &&
        (value.Capabilities is not null || value.CurrentHp is not null || value.GodMode is not null || value.Position is not null || value.PositionEpoch is not null
        || value.Recovery is not null || value.ItemBuffs is not null || value.RemoveEffects.Count != 0
        || value.StartItemCast is not null || value.RecoveryTicks.Count != 0 || value.ResetFury || value.ToolRemoval is not null
            || value.SelfItem is not null || value.EventStep is not null || value.Transfer is not null || value.Production is not null
            || value.Eidolon is not null);

    public static MapAssetView ApplyUpdate(MapAssetView current, long projectionRevision, CommonOperationIdentity identity,
        MapAssetUpdate update)
    {
        if (update.OperationId != identity.OperationId || update.Owner != identity.Owner || update.Actor != identity.Actor
            || update.ExpectedProjectionRevision != projectionRevision || update.ExpectedAssetRevision < 0
            || update.ExpectedAssetRevision > current.AssetRevision || update.AssetRevision < current.AssetRevision
            || update.ProjectionRevision != (HasProjectionChanges(update) ? checked(projectionRevision + 1) : projectionRevision))
            throw new InvalidDataException("Map increment differs from its exact owner, actor baseline or monotonic Game watermark.");
        var view = current with
        {
            Profile = update.Profile ?? current.Profile,
            EquipmentView = update.EquipmentView ?? current.EquipmentView,
            AttributeSources = update.AttributeSources ?? current.AttributeSources,
            EquipmentEvents = update.EquipmentEvents ?? current.EquipmentEvents,
            RegisteredSkills = update.RegisteredSkills ?? current.RegisteredSkills,
            SceneEventProductionAllowance = update.SceneEventProductionAllowance ?? current.SceneEventProductionAllowance,
            NextInventoryExpiryUtcSeconds = update.NextInventoryExpiryUtcSeconds ?? current.NextInventoryExpiryUtcSeconds,
            AssetRevision = update.AssetRevision,
            GroundAdded = update.GroundAdded,
            GroundRemoved = update.GroundRemoved,
            QuestFrames = update.QuestFrames,
            BusinessFrames = update.BusinessFrames,
            SceneChange = update.SceneChange
        };
        return Freeze(view);
    }

    public static bool CombatInputsEqual(MapAssetView left, MapAssetView right) => AttributeInputsEqual(left, right)
        && InventoryEqual(left.EquipmentView, right.EquipmentView);
    public static bool AttributeInputsEqual(MapAssetView left, MapAssetView right) => ProfilesEqual(left.Profile, right.Profile)
        && (left.Profile.AttributeBuildPlan?.Equals(right.Profile.AttributeBuildPlan) ?? right.Profile.AttributeBuildPlan is null);
    // All profile collections above are normalized to stable empty values;
    // WeaponExpertState implements structural branch/allocation equality.
    // The immutable runtime AttributeBuildPlan is compared separately.
    private static bool ProfilesEqual(CharacterInitialProfile left, CharacterInitialProfile right) =>
        left.UnlockedFeatures.SequenceEqual(right.UnlockedFeatures)
        && left.UtilityAbilities.SequenceEqual(right.UtilityAbilities)
        && left with { UnlockedFeatures = right.UnlockedFeatures, UtilityAbilities = right.UtilityAbilities } == right;
    private static bool InventoryEqual(InventorySnapshot left, InventorySnapshot right) => left.Containers.SequenceEqual(right.Containers)
        && left.Items.SequenceEqual(right.Items);
    private static bool DictionariesEqual(IReadOnlyDictionary<ushort, ushort>? left, IReadOnlyDictionary<ushort, ushort>? right)
        => left is null ? right is null : right is not null && left.Count == right.Count
            && left.All(pair => right.TryGetValue(pair.Key, out var value) && pair.Value == value);
}
