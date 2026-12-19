using System.Globalization;
using System.Text.Json;
using Impact.Server.Domain;
using Impact.Server.Domain.Quests;
using Impact.Server.Persistence.ClientData;

namespace Impact.Server.Persistence;

public sealed record CharacterExperienceReceipt(CharacterInitialProfile Before,
    CharacterInitialProfile Profile, ulong BaseReward, CharacterExperienceAdvance Advance)
{
    public ulong WeaponExpertCredited { get; init; }
    public IReadOnlyList<ExperienceRewardBreakdown> Rewards { get; init; } = [];
    public CharacterExperienceReceipt WithRewards(ExperienceRewardBreakdown character,
        ExperienceRewardBreakdown? expert = null)
    {
        if (character.Kind != ExperienceRewardKind.Character || character.ExpectedExperience != BaseReward
            || expert is not null && expert.Kind != ExperienceRewardKind.WeaponExpert)
            throw new InvalidDataException("Experience notification differs from its calculated award.");
        return this with { Rewards = expert is null
            ? [character.Credit(checked(BaseReward - Advance.DiscardedExperience))]
            : [character.Credit(checked(BaseReward - Advance.DiscardedExperience)), expert.Credit(WeaponExpertCredited)] };
    }
}

// A direct expert award has no ordinary XP/level advance. Its caller retains
// this exact proposal and publishes it only after common completion.
internal sealed record WeaponExpertExperienceReceipt(CharacterInitialProfile Before,
    CharacterInitialProfile Profile, uint ClassMask, short Branch,
    ExperienceRewardBreakdown Reward, bool AtCap);

// The caller owns reward eligibility/idempotence and commit. This consumer neither
// opens a second connection/transaction nor sends packets/publishes scene state.
public sealed class CharacterExperienceStore(ClientCharacterGrowthCatalog growth,
    ClientStrengtheningAttributeCatalog equipment, IPlayerEquipmentContributionAdapter? activeEquipment = null)
{
    // A live host supplies an immutable source captured inside its scene gate;
    // the callback must not query/reenter the scene or perform transport.
    public void RegisterQuestRewards(QuestTransactionalEffects effects,
        Func<long, WeaponAttributePercentages?>? activeAttributeSource = null,
        ServerRuntimeConfiguration? configuration = null)
    {
        ArgumentNullException.ThrowIfNull(effects);
        effects.RegisterExperienceReward(ValidateQuestReward,
            (connection, transaction, character, effect) =>
            {
                var policy = configuration?.Capture(transaction);
                var original = ulong.Parse(effect.Arguments[0], CultureInfo.InvariantCulture);
                var detail = PlayerRewardMacroBonuses.Describe(ExperienceRewardKind.Character, ExperienceRewardSource.Quest,
                    original, policy?.Runtime.QuestExperienceBasisPoints ?? 10000, 0);
                var amount = detail.ExpectedExperience;
                ulong credited = 0;
                if (amount > 0)
                {
                    var receipt = ApplyRewardInTransaction(connection, transaction, character, amount, activeAttributeSource?.Invoke(character));
                    credited = checked(receipt.BaseReward - receipt.Advance.DiscardedExperience);
                }
                else ReadProfile(connection, transaction, character); // Zero scaling never bypasses recipient qualification.
                if (policy is not null) AuditReward(connection, transaction, character, "quest", original, amount, policy.Revision);
                return detail.Credit(credited);
            });
        effects.RegisterMemory(QuestNativeEffects.Experience, (context, effect) =>
        {
            var policy = configuration?.Current;
            var original = ulong.Parse(effect.Arguments[0], CultureInfo.InvariantCulture);
            var detail = PlayerRewardMacroBonuses.Describe(ExperienceRewardKind.Character, ExperienceRewardSource.Quest,
                original, policy?.Runtime.QuestExperienceBasisPoints ?? 10000, context.ExperienceBonus);
            var amount = detail.ExpectedExperience;
            ulong credited = 0;
            if (amount > 0)
            {
                var reward = PreviewReward(context.Profile, context.Inventory, amount, runtimeDetached: true);
                context.Profile = reward.Durable;
                credited = checked(reward.Receipt.BaseReward - reward.Receipt.Advance.DiscardedExperience);
                context.CreditedExperience = checked(context.CreditedExperience + credited);
            }
            context.ExperienceRewards.Add(detail.Credit(credited));
            if (policy is not null) context.Quests = context.Quests with
            { PendingExperienceAudits = [.. context.Quests.PendingExperienceAudits, new(Guid.NewGuid(), original, amount, policy.Revision)] };
        });
    }

    internal static void AuditReward(BusinessConnection connection, BusinessTransaction transaction,
        long character, string source, ulong original, ulong amount, long revision)
        => AuditRewards(connection, transaction, character, source, [(original, amount)], revision);

    internal static void AuditRewards(BusinessConnection connection, BusinessTransaction transaction,
        long character, string source, IReadOnlyList<(ulong Original, ulong Amount)> rewards, long revision)
    {
        if (rewards.Count == 0) return;
        using var command = connection.CreateCommand(); command.Transaction = transaction;
        command.CommandText = "INSERT INTO experience_reward_audit(character_id,source,base_amount,awarded_amount,config_revision) VALUES " +
            string.Join(',', Enumerable.Range(0, rewards.Count).Select(i => $"(@character,@source,@base{i},@amount{i},@revision)")) + ";";
        command.Parameters.AddWithValue("@character", character);
        command.Parameters.AddWithValue("@source", source);
        for (var i = 0; i < rewards.Count; i++)
        {
            command.Parameters.AddWithValue($"@base{i}", rewards[i].Original.ToString(CultureInfo.InvariantCulture));
            command.Parameters.AddWithValue($"@amount{i}", rewards[i].Amount.ToString(CultureInfo.InvariantCulture));
        }
        command.Parameters.AddWithValue("@revision", revision);
        command.ExecuteNonQuery();
    }

    public static string? ValidateQuestReward(QuestEffect effect) =>
        effect.Kind == QuestNativeEffects.Experience && effect.Arguments.Count == 1
            && uint.TryParse(effect.Arguments[0], NumberStyles.None, CultureInfo.InvariantCulture, out var amount)
            && amount is > 0 and <= int.MaxValue
        ? null : "Expected one positive base experience reward <=int.MaxValue.";

    public CharacterExperienceReceipt ApplyRewardInTransaction(BusinessConnection connection,
        BusinessTransaction transaction, long characterId, ulong amount,
        WeaponAttributePercentages? activeAttributePercentages = null)
    {
        var batch = BeginRewardBatch(connection, transaction, characterId, activeAttributePercentages);
        var result = batch.Apply(amount);
        batch.Save();
        return result;
    }

    // A bounded settlement can preserve each grant's rounding, level cap and
    // receipt while merging the permanent profile once in its caller's transaction.
    public RewardBatch BeginRewardBatch(BusinessConnection connection, BusinessTransaction transaction,
        long characterId, WeaponAttributePercentages? active = null)
        => BeginRewardBatch(connection, transaction, characterId, active, null);

    internal RewardBatch BeginRewardBatch(BusinessConnection connection, BusinessTransaction transaction,
        long characterId, WeaponAttributePercentages? active, Func<InventorySnapshot>? inventorySource,
        bool runtimeDetached = false, bool weaponExpertReward = false)
    {
        if (transaction.ReadOnly) throw new InvalidOperationException("Experience settlement needs a writable transaction.");
        var original = ReadProfile(connection, transaction, characterId, runtimeDetached);
        var durable = original;
        var live = active is null ? original : Rebuild(connection, transaction, characterId, original, active, inventorySource);
        return new(live, (amount, expertExperience) =>
        {
            var planned = PrepareReward(connection, transaction, characterId, durable, amount, active, inventorySource, runtimeDetached, weaponExpertReward, expertExperience);
            durable = planned.Durable;
            return planned.Receipt;
        }, () =>
        {
            if (durable != original) SaveProfile(connection, transaction, characterId, original, durable, runtimeDetached);
        });
    }

    public sealed class RewardBatch
    {
        private readonly Func<ulong, ulong?, CharacterExperienceReceipt> apply;
        private readonly Action save;
        private bool completed;
        public CharacterInitialProfile Profile { get; private set; }
        internal RewardBatch(CharacterInitialProfile profile, Func<ulong, ulong?, CharacterExperienceReceipt> apply, Action save)
        { Profile = profile; this.apply = apply; this.save = save; }
        public CharacterExperienceReceipt Apply(ulong amount, ulong? weaponExpertExperience = null)
        {
            if (completed) throw new InvalidOperationException("Experience batch is already saved.");
            var receipt = apply(amount, weaponExpertExperience); Profile = receipt.Profile; return receipt;
        }
        public void Save()
        {
            if (completed) throw new InvalidOperationException("Experience batch is already saved.");
            save(); completed = true;
        }
    }

    private (CharacterInitialProfile Durable, CharacterExperienceReceipt Receipt) PrepareReward(
        BusinessConnection connection, BusinessTransaction transaction, long characterId,
        CharacterInitialProfile before, ulong amount, WeaponAttributePercentages? activeAttributePercentages,
        Func<InventorySnapshot>? inventorySource = null, bool runtimeDetached = false, bool weaponExpertReward = false,
        ulong? weaponExpertExperience = null)
    {
        return PreviewReward(before, inventorySource?.Invoke() ?? InventoryStore.ReadSnapshot(connection, transaction, characterId),
            amount, activeAttributePercentages, runtimeDetached, weaponExpertReward, weaponExpertExperience);
    }

    internal (CharacterInitialProfile Durable, CharacterExperienceReceipt Receipt) PreviewReward(
        CharacterInitialProfile before, InventorySnapshot inventory, ulong amount,
        WeaponAttributePercentages? active = null, bool runtimeDetached = false, bool weaponExpertReward = false,
        ulong? weaponExpertExperience = null)
    {
        ulong expertCredited = 0;
        var starting = weaponExpertReward ? equipment.AdvanceWeaponExpert(before, weaponExpertExperience ?? amount, out expertCredited) : before;
        var result = CharacterGrowthProcessor.Process(starting, amount, growth.GetNormalExperienceRequired,
            profile => equipment.InitializeStatPoints(profile),
            profile => equipment.InitializeAdventureRoad(profile),
            profile => RebuildSnapshot(profile, inventory, null),
            active is null ? null : profile => RebuildSnapshot(profile, inventory, active),
            runtimeDetached, forcePermanentProjection:
                starting.WeaponExpert.Budget(starting.ClassMask) != before.WeaponExpert.Budget(before.ClassMask));
        return (result.Durable, new CharacterExperienceReceipt(before, result.Live, amount, result.Advance)
            { WeaponExpertCredited = expertCredited }.WithRewards(PlayerRewardMacroBonuses.Describe(
                ExperienceRewardKind.Character, ExperienceRewardSource.Direct, amount, 10000, 0)));
    }

    // Exact direct XP for the already selected main-profession branch. The
    // caller owns live eligibility, common admission, idempotence and saving.
    // Do not route this through ordinary growth with a zero/placeholder grant.
    internal (CharacterInitialProfile Durable, WeaponExpertExperienceReceipt Receipt) PreviewWeaponExpertExperience(
        CharacterInitialProfile before, InventorySnapshot inventory, ulong amount, ClientWeaponExpertCatalog catalog,
        WeaponAttributePercentages? active = null)
    {
        ArgumentNullException.ThrowIfNull(before);
        ArgumentNullException.ThrowIfNull(inventory);
        ArgumentNullException.ThrowIfNull(catalog);
        if (amount is 0 or > long.MaxValue)
            throw new InvalidDataException("weapon-expert-xp-positive-signed64-required");
        ValidateProfile(before);
        var state = before.WeaponExpert;
        state.Validate();
        if (before.Level < catalog.OpeningLevel)
            throw new InvalidDataException($"weapon-expert-xp-not-open/{catalog.OpeningLevel}");
        if (state.SelectedBranch is < 0 or > 1)
            throw new InvalidDataException("weapon-expert-xp-selected-branch-required");
        if (!state.Weapons.TryGetValue(before.ClassMask, out var branches))
            throw new InvalidDataException($"weapon-expert-xp-state-missing/{before.ClassMask}");
        _ = catalog.Route(before.ClassMask, state.SelectedBranch);
        var previous = branches[state.SelectedBranch];
        var threshold = catalog.Threshold(previous.Level);
        // Zero is the current data's local terminal policy, not a storage cap
        // or a claim that a character's ordinary level caps its expert level.
        if (threshold == 0)
            throw new InvalidDataException(previous.Experience == 0
                ? $"weapon-expert-xp-at-cap/{before.ClassMask}/{state.SelectedBranch}/{previous.Level}; no change"
                : "weapon-expert-xp-terminal-remainder-invalid");
        if (previous.Experience >= threshold)
            throw new InvalidDataException("weapon-expert-xp-remainder-invalid");
        if (amount > (ulong)long.MaxValue - previous.Experience)
            throw new InvalidDataException("weapon-expert-xp-overflow");
        try
        {
            // Existing threshold advancement preserves other professions,
            // the unselected branch, allocations and the switch cooldown.
            var after = equipment.AdvanceWeaponExpert(before, amount, out var credited);
            if (credited == 0 || after.WeaponExpert == state)
                throw new InvalidDataException("weapon-expert-xp-no-change");
            var current = after.WeaponExpert.Weapons[before.ClassMask][state.SelectedBranch];
            var atCap = catalog.Threshold(current.Level) == 0;
            var durable = current.Level == previous.Level ? after : RebuildSnapshot(after, inventory, null);
            durable = durable with { CurrentHp = Math.Min(before.CurrentHp, durable.MaxHp) };
            var live = active is null ? durable : RebuildSnapshot(durable, inventory, active);
            live = live with { CurrentHp = Math.Min(before.CurrentHp, live.MaxHp) };
            ValidateProfile(durable);
            ValidateProfile(live);
            var reward = new ExperienceRewardBreakdown(ExperienceRewardKind.WeaponExpert, ExperienceRewardSource.Direct,
                amount, 10000, 0, amount, amount).Credit(credited);
            return (durable, new(before, live, before.ClassMask, state.SelectedBranch, reward, atCap));
        }
        catch (OverflowException error)
        {
            throw new InvalidDataException("weapon-expert-xp-overflow", error);
        }
    }

    // Administrative level adjustment uses the same equipment projection and field patch as rewards.
    public CharacterInitialProfile SetLevelInTransaction(BusinessConnection connection,
        BusinessTransaction transaction, long characterId, ushort level,
        WeaponAttributePercentages? activeAttributePercentages = null)
    {
        var before = ReadProfile(connection, transaction, characterId);
        var proposed = PreviewSetLevel(before, InventoryStore.ReadSnapshot(connection, transaction, characterId),
            level, activeAttributePercentages);
        SaveProfile(connection, transaction, characterId, before, proposed.Durable);
        return proposed.Live;
    }

    internal (CharacterInitialProfile Durable, CharacterInitialProfile Live) PreviewSetLevel(
        CharacterInitialProfile before, InventorySnapshot inventory, ushort level, WeaponAttributePercentages? active = null)
    {
        if (level is < 1 or > CharacterExperiencePolicy.MaximumNormalLevel)
            throw new ArgumentOutOfRangeException(nameof(level));
        var after = before with
        {
            Level = level,
            Experience = 0,
            EquipmentAttributeBaseline = null,
            Provenance = level > 1 ? PlayerEquipmentAttributeBaseline.LevelGrowthProfileProvenance
                : before.ClassMask == 4 ? PlayerCombatCacheSnapshot.SupportedProfileProvenance
                : PlayerEquipmentAttributeBaseline.FallbackProfileProvenance
        };
        after = equipment.InitializeAdventureRoad(after, administrativeLevelChange: true);
        after = equipment.InitializeStatPoints(after, administrative: true);
        after = RebuildSnapshot(after, inventory, null);
        after = after with { CurrentHp = after.MaxHp };
        ValidateProfile(after);
        var live = active is null ? after : RebuildSnapshot(after, inventory, active);
        return (after, live with { CurrentHp = live.MaxHp });
    }

    private static CharacterInitialProfile ReadProfile(BusinessConnection connection,
        BusinessTransaction transaction, long characterId, bool runtimeDetached = false)
    {
        ArgumentNullException.ThrowIfNull(connection);
        ArgumentNullException.ThrowIfNull(transaction);
        if (characterId <= 0 || transaction.Connection != connection)
            throw new ArgumentException("Experience reward requires the caller's active character transaction.");
        using var read = connection.CreateCommand();
        read.Transaction = transaction;
        read.CommandText = """
            SELECT p.profile_json,c.class_id FROM character_profile_snapshots p
            JOIN characters c ON c.id=p.character_id WHERE p.character_id=@character;
            """;
        read.Parameters.AddWithValue("@character", characterId);
        string raw;
        CharacterInitialProfile before;
        using (var reader = read.ExecuteReader())
        {
            if (!reader.Read()) throw new InvalidDataException("Experience reward requires an existing character profile.");
            raw = reader.GetString(0);
            before = JsonSerializer.Deserialize<CharacterInitialProfile>(raw)
                ?? throw new InvalidDataException("Invalid persisted experience profile.");
            if (before.ClassMask != reader.GetInt64(1)) throw new InvalidDataException("Experience profile class identity differs.");
        }
        before = CharacterProfilePersistence.ProjectCurrentHp(connection, characterId, before);
        before = CharacterCurrencyStore.Hydrate(connection, transaction, characterId, before);
        ValidateProfile(runtimeDetached && before.CurrentHp == 0 ? before with { CurrentHp = 1 } : before);
        return before;
    }

    private CharacterInitialProfile Rebuild(BusinessConnection connection, BusinessTransaction transaction,
        long characterId, CharacterInitialProfile after, WeaponAttributePercentages? activeAttributePercentages,
        Func<InventorySnapshot>? inventorySource = null)
    {
        var inventory = inventorySource?.Invoke() ?? InventoryStore.ReadSnapshot(connection, transaction, characterId);
        return RebuildSnapshot(after, inventory, activeAttributePercentages);
    }

    private CharacterInitialProfile RebuildSnapshot(CharacterInitialProfile after, InventorySnapshot inventory,
        WeaponAttributePercentages? activeAttributePercentages)
    {
        if (activeAttributePercentages is null && activeEquipment is null)
            after = equipment.Rebuild(after, inventory).Profile;
        else
        {
            if (activeEquipment is null)
                throw new InvalidDataException("Live experience requires the qualified active-equipment adapter.");
            if (!activeEquipment.TryRebuild(after, inventory, activeAttributePercentages, out var projection, out var reason)
                || projection is null)
                throw new InvalidDataException(reason ?? "Active attributes could not be composed for experience.");
            after = projection.Profile;
        }
        return after;
    }

    public CharacterInitialProfile ProjectInTransaction(BusinessConnection connection, BusinessTransaction transaction,
        long characterId, WeaponAttributePercentages? active = null)
    {
        var profile = ReadProfile(connection, transaction, characterId);
        return active is null ? profile : Rebuild(connection, transaction, characterId, profile, active);
    }

    internal static void SaveProfile(BusinessConnection connection, BusinessTransaction transaction,
        long characterId, CharacterInitialProfile before, CharacterInitialProfile after, bool preserveHealth = false)
    {
        // The frozen reward baseline identifies this settlement's changes. Patch only
        // those fields, preserving independently saved health and unknown metadata.
        var fields = new Dictionary<string, object?>();
        void Changed<T>(string name, T oldValue, T newValue)
        {
            if (!EqualityComparer<T>.Default.Equals(oldValue, newValue)) fields.Add(name, newValue);
        }
        Changed(nameof(CharacterInitialProfile.Experience), before.Experience, after.Experience);
        Changed(nameof(CharacterInitialProfile.ClassMask), before.ClassMask, after.ClassMask);
        Changed(nameof(CharacterInitialProfile.SecondaryClassMask), before.SecondaryClassMask, after.SecondaryClassMask);
        Changed(nameof(CharacterInitialProfile.SecondaryClassUnlocked), before.SecondaryClassUnlocked, after.SecondaryClassUnlocked);
        Changed(nameof(CharacterInitialProfile.CharacterStateFlags), before.CharacterStateFlags, after.CharacterStateFlags);
        Changed(nameof(CharacterInitialProfile.WeaponClassChangeReadyUtcMs), before.WeaponClassChangeReadyUtcMs, after.WeaponClassChangeReadyUtcMs);
        Changed(nameof(CharacterInitialProfile.PacketField176), before.PacketField176, after.PacketField176);
        Changed(nameof(CharacterInitialProfile.SurvivalGhostMode), before.SurvivalGhostMode, after.SurvivalGhostMode);
        Changed(nameof(CharacterInitialProfile.HudPanelId), before.HudPanelId, after.HudPanelId);
        Changed(nameof(CharacterInitialProfile.QuestRevivePoint), before.QuestRevivePoint, after.QuestRevivePoint);
        Changed(nameof(CharacterInitialProfile.FashionAbilities), before.FashionAbilities, after.FashionAbilities);
        Changed(nameof(CharacterInitialProfile.NewbieBenefits), before.NewbieBenefits, after.NewbieBenefits);
        if (!before.QuestDisabledMissions.SequenceEqual(after.QuestDisabledMissions))
            fields.Add(nameof(CharacterInitialProfile.QuestDisabledMissions), after.QuestDisabledMissions);
        if ((before.QuestTrackingSlots is null) != (after.QuestTrackingSlots is null)
            || (before.QuestTrackingSlots is not null && after.QuestTrackingSlots is not null
                && !before.QuestTrackingSlots.SequenceEqual(after.QuestTrackingSlots)))
            fields.Add(nameof(CharacterInitialProfile.QuestTrackingSlots), after.QuestTrackingSlots);
        if (!before.UnlockedFeatures.SequenceEqual(after.UnlockedFeatures))
            fields.Add(nameof(CharacterInitialProfile.UnlockedFeatures), after.UnlockedFeatures);
        Changed(nameof(CharacterInitialProfile.WeaponExpert), before.WeaponExpert, after.WeaponExpert);
        Changed(nameof(CharacterInitialProfile.WeaponInfusion), before.WeaponInfusion, after.WeaponInfusion);
        Changed(nameof(CharacterInitialProfile.DivinePoints), before.DivinePoints, after.DivinePoints);
        Changed(nameof(CharacterInitialProfile.Mailbox), before.Mailbox, after.Mailbox);
        Changed(nameof(CharacterInitialProfile.Achievements), before.Achievements, after.Achievements);
        Changed(nameof(CharacterInitialProfile.Gathering), before.Gathering, after.Gathering);
        if (!before.UtilityAbilities.SequenceEqual(after.UtilityAbilities))
            fields.Add(nameof(CharacterInitialProfile.UtilityAbilities), after.UtilityAbilities);
        if (!before.QuestEidolonRewards.SequenceEqual(after.QuestEidolonRewards))
            fields.Add(nameof(CharacterInitialProfile.QuestEidolonRewards), after.QuestEidolonRewards);
        Changed(nameof(CharacterInitialProfile.QuestEidolonMinimumLevel), before.QuestEidolonMinimumLevel, after.QuestEidolonMinimumLevel);
        if (!before.EidolonGrowthRewards.OrderBy(p => p.Key).SequenceEqual(after.EidolonGrowthRewards.OrderBy(p => p.Key)))
            fields.Add(nameof(CharacterInitialProfile.EidolonGrowthRewards), after.EidolonGrowthRewards);
        Changed(nameof(CharacterInitialProfile.Level), before.Level, after.Level);
        Changed(nameof(CharacterInitialProfile.Provenance), before.Provenance, after.Provenance);
        Changed(nameof(CharacterInitialProfile.DerivedAttributePercentages), before.DerivedAttributePercentages, after.DerivedAttributePercentages);
        Changed(nameof(CharacterInitialProfile.EquipmentAttributeBaseline), before.EquipmentAttributeBaseline, after.EquipmentAttributeBaseline);
        if (!preserveHealth) Changed(nameof(CharacterInitialProfile.CurrentHp), before.CurrentHp, after.CurrentHp);
        Changed(nameof(CharacterInitialProfile.ActorFlags), before.ActorFlags, after.ActorFlags);
        Changed(nameof(CharacterInitialProfile.MaxHp), before.MaxHp, after.MaxHp);
        Changed(nameof(CharacterInitialProfile.PacketField180), before.PacketField180, after.PacketField180);
        Changed(nameof(CharacterInitialProfile.DerivedField32), before.DerivedField32, after.DerivedField32);
        Changed(nameof(CharacterInitialProfile.DerivedField36), before.DerivedField36, after.DerivedField36);
        Changed(nameof(CharacterInitialProfile.DerivedField40), before.DerivedField40, after.DerivedField40);
        Changed(nameof(CharacterInitialProfile.DerivedField48), before.DerivedField48, after.DerivedField48);
        Changed(nameof(CharacterInitialProfile.DerivedField52), before.DerivedField52, after.DerivedField52);
        Changed(nameof(CharacterInitialProfile.DerivedField56), before.DerivedField56, after.DerivedField56);
        Changed(nameof(CharacterInitialProfile.DerivedField60), before.DerivedField60, after.DerivedField60);
        Changed(nameof(CharacterInitialProfile.DerivedField72), before.DerivedField72, after.DerivedField72);
        Changed(nameof(CharacterInitialProfile.DerivedField76), before.DerivedField76, after.DerivedField76);
        Changed(nameof(CharacterInitialProfile.DerivedField80), before.DerivedField80, after.DerivedField80);
        if (!before.AdventureRoadNodes.SequenceEqual(after.AdventureRoadNodes))
            fields.Add(nameof(CharacterInitialProfile.AdventureRoadNodes), after.AdventureRoadNodes);
        Changed(nameof(CharacterInitialProfile.StatPoints), before.StatPoints, after.StatPoints);
        if (fields.Count != 0) CharacterProfilePersistence.Patch(connection, transaction, characterId, fields);
    }

    private static void ValidateProfile(CharacterInitialProfile profile)
    {
        bool initial = profile.Level == 1 && ((profile.ClassMask == 4
                && profile.Provenance == PlayerCombatCacheSnapshot.SupportedProfileProvenance)
            || (profile.ClassMask != 4 && profile.Provenance == PlayerEquipmentAttributeBaseline.FallbackProfileProvenance));
        bool grown = profile.Level is >= 2 and <= CharacterExperiencePolicy.MaximumNormalLevel
            && profile.Provenance == PlayerEquipmentAttributeBaseline.LevelGrowthProfileProvenance
            && profile.EquipmentAttributeBaseline is
            { IsLocalCandidate: true, CandidatePolicy: PlayerEquipmentAttributeBaseline.LevelGrowthCandidatePolicy }
            && PlayerEquipmentAttributeBaseline.HasQualifiedCapturedBaseline(profile);
        if ((!initial && !grown) || profile.ClassMask == 0 || profile.ClassMask > 0x100000
            || (profile.ClassMask & (profile.ClassMask - 1)) != 0 || profile.CurrentHp == 0 || profile.MaxHp == 0
            || !profile.HasQualifiedEudemonStage || profile.SurvivalGhostMode != ushort.MaxValue
            || (profile.EquipmentAttributeBaseline is not null
                && !PlayerEquipmentAttributeBaseline.HasQualifiedCapturedBaseline(profile)))
            throw new InvalidDataException("Experience reward requires a qualified living normal character profile.");
    }
}
