namespace Impact.Server.Domain;

// Evidence: Impact 18.0.1.58 SHA-256
// 798360b01a81bb1dd5b38d5b05488cbb6282e9ff70926ea626ad2cab46c247b4.
// The official snapshot is confirmed only for the observed level-one class mask 4.
public sealed record CharacterInitialProfile(
    uint ClassMask,
    ushort Level,
    uint CurrentHp,
    uint MaxHp,
    uint PacketField136Bits,
    byte PacketField140,
    uint ActorFlags,
    uint PacketField820,
    uint PacketField824,
    uint PacketField828,
    ushort PacketField832,
    IReadOnlyDictionary<ushort, ulong> ExtendedProperties,
    string Provenance)
{
    // Shared local base policy; equipment adds percentage points to this value.
    public const float BaseCriticalDamagePercent = 150f;

    // Current player data +144, initialized by S4038 object +240; current-level remainder.
    public ulong Experience { get; init; }
    public CharacterAchievements Achievements { get; init; } = CharacterAchievements.Empty;
    public PlayerStatPoints StatPoints { get; init; } = new();
    public NewbieBenefitState NewbieBenefits { get; init; } = new();
    public FashionAbilityState FashionAbilities { get; init; } = new();
    // Active combat equipment preset page (0 = page 1, 4 = page 2, 5 = page 3).
    public ushort ActiveEquipmentGroup { get; init; }
    // Current S4038 second class-vector word; PlayerData+1964, 140346990 index1.
    // Zero means no secondary class has been selected. Older JSON remains readable.
    public uint SecondaryClassMask { get; init; }
    // Candidate durable server state; unlock is independent of level and selection.
    public bool SecondaryClassUnlocked { get; init; }
    // S4038 object+172 -> initialization+164 -> PlayerData+2192.
    // Null preserves compatibility with profiles created before this mapping.
    public uint? CharacterStateFlags { get; init; }
    [System.Text.Json.Serialization.JsonIgnore]
    public uint EffectiveCharacterStateFlags => CharacterStateFlags
        ?? (SecondaryClassUnlocked || SecondaryClassMask != 0 ? 1u : 0u);
    public long WeaponClassChangeReadyUtcMs { get; init; }
    // Current S52112 stores grid positions, not skill IDs. Older profiles have
    // no selection; the road owner initializes the center at the opening level.
    public IReadOnlyList<uint> AdventureRoadNodes { get; init; } = [];
    // Complete durable submodule state, hydrated and patched through the same
    // PG profile/asset transaction as other residual module facts.
    public WeaponExpertState WeaponExpert { get; init; } = WeaponExpertState.Empty;
    public WeaponInfusionState WeaponInfusion { get; init; } = WeaponInfusionState.Empty;
    // Server-owned quest rewards, independent of global client UI availability.
    public IReadOnlyList<string> UnlockedFeatures { get; init; } = [];
    // Explicitly learned non-profession utility registrations. This module fact
    // is restored through the normal profile/Archive snapshot; IDs remain catalog keys.
    public IReadOnlyList<InitialPlayerAbility> UtilityAbilities { get; init; } = [];
    // Monotonic quest grant sources, materialized into the existing account
    // roster in the same Archive profile transaction. Retesting preserves rewards.
    public IReadOnlyList<uint> QuestEidolonRewards { get; init; } = [];
    public ushort QuestEidolonMinimumLevel { get; init; }
    public IReadOnlyDictionary<uint, EidolonGrowthReward> EidolonGrowthRewards { get; init; } = new Dictionary<uint, EidolonGrowthReward>();
    // Per-character monthly candidate; durable module fact, not a coin-map
    // balance or Impact property23 (which belongs to weapon expert points).
    public DivinePointProgress DivinePoints { get; init; } = DivinePointProgress.Empty;
    public GatheringProgress Gathering { get; init; } = GatheringProgress.Empty;
    public CharacterMailbox Mailbox { get; init; } = CharacterMailbox.Empty;

    // .58 CoinWnd 1409FD0F0 reads key5 from the current guild member +88,
    // not ExtendedProperties[5]. This is an in-memory snapshot hydrated from the currency
    // table; null means no guild-state producer supplied it. It is not persisted in JSON.
    public ulong? GuildMemberCurrency { get; init; }

    public Impact.Server.Domain.Quests.QuestRevivePoint? QuestRevivePoint { get; init; }

    // .58 S4038+176 -> initialization+168 -> PlayerData+2188, absolute key1045:
    // character Eudemon stage, not a death-state sentinel. Keep the persisted
    // offset name so existing JSON remains readable. Stage -1 is not unlocked.
    public ushort PacketField176 { get; init; } = ushort.MaxValue;
    [System.Text.Json.Serialization.JsonIgnore]
    public short EudemonStage => unchecked((short)PacketField176);
    [System.Text.Json.Serialization.JsonIgnore]
    public bool HasQualifiedEudemonStage => EudemonStage is >= -1 and <= 4;
    // +178 is independently logged as SurvivalGhost Mode by 1403C3970.
    public ushort SurvivalGhostMode { get; init; } = ushort.MaxValue;
    public uint PacketField180 { get; init; } = ClassMask == 4 ? 3060u : 0u;
    public IReadOnlyList<uint> QuestDisabledMissions { get; init; } = [];
    // Null is an older profile without a preference; [] explicitly hides all.
    public IReadOnlyList<Quests.QuestTrackingSlot>? QuestTrackingSlots { get; init; }

    // .58 S4038 +844 -> init state +820 -> PlayerData +3210. HUD looks this up in C_Panel.ini
    // before updating name/level/HP. ID 1 is the table's initial default (panel0000); ID 0 is absent.
    // The initializer also supplies the required default for already-saved JSON profiles.
    public ushort HudPanelId { get; init; } = 1;
    // Unlocked C_Panel.ini IDs published via S36235 (mode 2/0) into PlayerData+0xf30.
    // Null preserves compatibility with profiles created before ChangePanelWnd support.
    public IReadOnlyList<ushort>? UnlockedHudPanels { get; init; }
    [System.Text.Json.Serialization.JsonIgnore]
    public IReadOnlyList<ushort> EffectiveUnlockedHudPanels => (UnlockedHudPanels ?? [])
        .Append((ushort)1)
        .Append(HudPanelId == 0 ? (ushort)1 : HudPanelId)
        .Distinct()
        .OrderBy(id => id)
        .ToArray();

    // Set by a qualified equipment rebuild, never inferred from fallback HP.
    // Persist the captured core identity so later cache/resource validation can
    // distinguish a supplied candidate from an unqualified raw profile.
    public PlayerEquipmentAttributeBaseline? EquipmentAttributeBaseline { get; init; }

    // Recreated from canonical level/equipment data in the owning transaction.
    // Never persist actor IDs, runtime Buffs or a second static-data copy.
    [System.Text.Json.Serialization.JsonIgnore]
    public PlayerAttributeBuildPlan? AttributeBuildPlan
    {
        get => attributePlanState.Plan;
        init => attributePlanState = new(value, attributePlanState.PanelFlatAdjustments);
    }

    // Clones retain the immutable plan and panel projection. Neither is stored
    // in JSON or participates in durable/profile value equality.
    private readonly AttributePlanState attributePlanState = new(null);
    private sealed class AttributePlanState(PlayerAttributeBuildPlan? plan,
        EquipmentAttributeValues? panelFlatAdjustments = null) : IEquatable<AttributePlanState>
    {
        public PlayerAttributeBuildPlan? Plan { get; } = plan;
        public EquipmentAttributeValues? PanelFlatAdjustments { get; } = panelFlatAdjustments;
        public bool Equals(AttributePlanState? other) => other is not null;
        public override bool Equals(object? obj) => obj is AttributePlanState;
        public override int GetHashCode() => 0;
    }

    // Qualified total equipment + active-effect rates for the client's normal
    // EquipmentWnd calculation. S57191 keys1337..1342, PlayerData+1624..1644.
    // Null means no mapped producer; an explicit zero snapshot clears old rates.
    public WeaponAttributePercentages? DerivedAttributePercentages { get; init; }
    // Compiled display-only residual for native keys1343..1348. Not a second
    // combat contribution or a durable role fact; rebuilt with the attribute core.
    [System.Text.Json.Serialization.JsonIgnore]
    public EquipmentAttributeValues? NativePanelFlatAdjustments
    {
        get => attributePlanState.PanelFlatAdjustments;
        init => attributePlanState = new(attributePlanState.Plan, value);
    }

    // S8825 defaults are a local baseline policy, not a copy of the equipped official character.
    // .58 EquipmentWnd confirms +36 Defence and +40 Dodge (signed int32 UI reads).
    // B19: +72/+76 are two weapon damage values, +32 Critical, +80 Speed;
    // float +48/+52/+56 are CriticalDamage/HitRate/Healing percentages.
    // Weapon selection and the final equipment/effect formula still require validation.
    // Keep stored offset names and unsigned wire values compatible with old JSON rows.
    public uint DerivedField32 { get; init; } = ClassMask == 4 ? 4u : 0u;
    public uint DerivedField36 { get; init; } = ClassMask == 4 ? 58u : 1u;
    public uint DerivedField40 { get; init; } = ClassMask == 4 ? 49u : 0u;
    public float DerivedField48 { get; init; } = BaseCriticalDamagePercent;
    public float DerivedField52 { get; init; } = 0f;
    public float DerivedField56 { get; init; } = 100f;
    public ushort DerivedField60 { get; init; } = PacketField140;
    // Reader gives a float; 0x1404D08C0 multiplies it by 0.01 before writing the base movement rate.
    // This field is independent of the percentage at +68.
    public float DerivedField64 { get; init; } = BitConverter.UInt32BitsToSingle(PacketField136Bits) * 100f;
    public float DerivedField68 { get; init; } = 100f;
    public uint DerivedField72 { get; init; } = 190u;
    public uint DerivedField76 { get; init; } = 190u;
    public uint DerivedField80 { get; init; } = ClassMask == 4 ? 4u : 0u;

    public static CharacterInitialProfile Create(uint classMask)
    {
        if (classMask == 0 || classMask > 0x100000 || (classMask & (classMask - 1)) != 0)
            throw new ArgumentOutOfRangeException(nameof(classMask), "Expected one supported local class bit.");

        if (classMask != 4)
            return new(classMask, 1, 1, 1, 0x41000000, 10, 0, 0, 0, 0, 0,
                new Dictionary<ushort, ulong>(), PlayerEquipmentAttributeBaseline.FallbackProfileProvenance);

        // +152/+156 are current/max HP, proved by the HpValue/MaxHp UI and component getters.
        // The 4038 snapshot has current HP greater than its max field; official 8825 later refreshes max HP.
        // The local character panel displays 362/351; HP and combat rules still require alignment.
        // +136 is float bits and +140 becomes a float scaled by 0.1; names remain pending.
        // +144 is copied to actor-control flags; individual flag meanings remain pending.
        ushort[] keys = [1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 16, 17, 18, 19, 20, 21, 22, 23, 25, 26, 27, 101];
        return new(classMask, 1, 362, 351, 0x4109999A, 20, 0x01010000, 0, 0, 0, 0,
            keys.ToDictionary(key => key, _ => 0UL), "Impact58ObservedLevelOneClass4");
    }
}
