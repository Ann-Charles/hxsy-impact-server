using Impact.Server.Domain;
using Impact.Service.Contracts;

namespace Impact.Server.Persistence;

public sealed record CharacterAssetBufferStatus(long LocalSequence, long PersistedSequence,
    long OldestUnsavedMilliseconds, long RetainedRecords, long EstimatedRetainedBytes,
    bool Saving, bool Quarantined)
{
    public long PendingRetainedRecords { get; init; }
    public long EstimatedPendingBytes { get; init; }
}
public sealed class CharacterAssetCapacityException(string message, bool retryAfterSave) : CharacterAssetUnavailableException(message)
{
    public bool RetryAfterSave { get; } = retryAfterSave;
}

public sealed partial class CharacterAssetCoordinator
{
    // Conservative accounting units, not a claim about exact CLR heap size.
    // Reserve space for the next frozen snapshot and copied receipt lists too.
    // Many stack/wallet updates retain one current value, not N queued actions.
    private readonly record struct RetainedSize(long Records, long Bytes)
    {
        public static RetainedSize operator +(RetainedSize left, RetainedSize right)
            => new(checked(left.Records + right.Records), checked(left.Bytes + right.Bytes));
    }

    public CharacterAssetBufferStatus? BufferStatus(long character)
    {
        if (!entries.TryGetValue(character, out var e)) return null;
        lock (Gate(e))
        {
            if (!e.Loaded || e.Retired) return null;
            var size = Retained(e, e.Inventory!, e.Profile!, e.Recovery, [], [], []);
            var pending = PendingRetained(e, StateSize(e.Inventory!, e.Profile!, e.Recovery) + QuestSize(e.Quests)
                + AppearanceSize(e.Appearance), [], [], [], []);
            return new(e.Sequence, e.Persisted, e.Sequence == e.Persisted ? 0 : Math.Max(0, Environment.TickCount64 - e.DirtyAt),
                size.Records, size.Bytes, e.Saving is not null, e.Quarantined)
                { PendingRetainedRecords = pending.Records, EstimatedPendingBytes = pending.Bytes };
        }
    }

    private void RequireRetainedCapacity(Entry e, InventorySnapshot inventory, CharacterInitialProfile profile,
        ItemRecoveryState recovery, IReadOnlyList<DeferredMonsterReward>? deaths = null,
        IReadOnlyList<GroundTreasure>? added = null, IReadOnlyList<GroundTreasure>? removed = null,
        CharacterQuestAssetState? quests = null, IReadOnlyList<StrengtheningAssetReceipt>? strengthening = null,
        CommonOperationCapacityClass capacityClass = CommonOperationCapacityClass.Data, long proposalBytes = 0)
    {
        if (profile.GuildMemberCurrency != e.Profile!.GuildMemberCurrency)
            throw new InvalidDataException("Shared guild member currency requires its coordinated durable owner, not a character memory batch.");
        var size = Retained(e, inventory, profile, recovery, deaths ?? [], added ?? [], removed ?? [], quests, strengthening);
        var current = StateSize(inventory, profile, recovery) + QuestSize(quests ?? e.Quests) + AppearanceSize(e.Appearance);
        var pending = PendingRetained(e, current, deaths ?? [], added ?? [], removed ?? [], strengthening ?? []);
        var completionReserve = capacityClass == CommonOperationCapacityClass.Data
            ? Math.Min(options.MaximumRetainedAssetBytes / 2,
                checked(current.Bytes * 2 + Math.Min(options.MaximumPendingAssetBytes, options.MaximumRetainedAssetBytes / 8) + 8192)) : 0;
        if (size.Records > options.MaximumRetainedAssetRecords
            || checked(size.Bytes + proposalBytes + completionReserve) > options.MaximumRetainedAssetBytes
            || pending.Records > options.MaximumPendingAssetRecords || pending.Bytes > options.MaximumPendingAssetBytes)
            throw new CharacterAssetCapacityException($"Character retained asset capacity reached before admission: character={e.Character}, records={size.Records}, bytes={size.Bytes}, pending_records={pending.Records}, pending_bytes={pending.Bytes}, proposal_bytes={proposalBytes}, completion_reserve={completionReserve}.",
                e.Sequence > e.Persisted || e.CommonHistory.Count != 0);
    }

    private static RetainedSize PendingRetained(Entry e, RetainedSize current,
        IReadOnlyList<DeferredMonsterReward> deaths, IReadOnlyList<GroundTreasure> added,
        IReadOnlyList<GroundTreasure> removed, IReadOnlyList<StrengtheningAssetReceipt> strengthening)
    {
        // Completed missions and other durable state are resident data, not a
        // database backlog. Keep an independent absolute bound on total state;
        // pending growth/receipts get the smaller pressure budget.
        var baseline = StateSize(e.SavedInventory!, e.SavedProfile!, e.SavedRecovery) + QuestSize(e.SavedQuests)
            + AppearanceSize(e.SavedAppearance);
        var pendingDeaths = e.Deaths.Count + (long)deaths.Count;
        var pendingGround = e.GroundAdded.Count + (long)e.GroundRemoved.Count + added.Count + removed.Count;
        var pendingStrengthening = e.StrengtheningOperations.Count + (long)strengthening.Count;
        // Protocol replay history and copies of an already saved immutable
        // snapshot are not unsaved business data. Their independent absolute
        // memory budget is retained above; backlog measures one semantic delta.
        return new(checked(Math.Max(0, current.Records - baseline.Records) + pendingDeaths + pendingGround + pendingStrengthening),
            checked(Math.Max(0, current.Bytes - baseline.Bytes) + pendingDeaths * 96 + pendingGround * 384 + pendingStrengthening * 192));
    }

    private static RetainedSize QuestSize(CharacterQuestAssetState value) => new(value.RetainedRecords, value.EstimatedRetainedBytes);
    private static RetainedSize AppearanceSize(CharacterAppearance? value) => value is null ? new(0, 0) : new(1, 96);

    private static RetainedSize Retained(Entry e, InventorySnapshot inventory, CharacterInitialProfile profile,
        ItemRecoveryState recovery, IReadOnlyList<DeferredMonsterReward> deaths,
        IReadOnlyList<GroundTreasure> added, IReadOnlyList<GroundTreasure> removed,
        CharacterQuestAssetState? quests = null, IReadOnlyList<StrengtheningAssetReceipt>? strengthening = null)
    {
        var current = StateSize(inventory, profile, recovery) + QuestSize(quests ?? e.Quests) + AppearanceSize(e.Appearance);
        var saved = StateSize(e.SavedInventory!, e.SavedProfile!, e.SavedRecovery) + QuestSize(e.SavedQuests)
            + AppearanceSize(e.SavedAppearance);
        var frozen = e.FrozenBatch is { AfterProfile: { } frozenProfile } batch
            ? StateSize(batch.After, frozenProfile, batch.AfterRecovery) + QuestSize(batch.AfterQuests)
                + AppearanceSize(batch.AfterAppearance) : current;
        // A successful old save can advance the baseline while newer changes
        // remain. Reserve that baseline and the next freeze before admission.
        var baselineReserve = new RetainedSize(Math.Max(saved.Records, Math.Max(current.Records, frozen.Records)),
            Math.Max(saved.Bytes, Math.Max(current.Bytes, frozen.Bytes)));
        var freezeReserve = new RetainedSize(Math.Max(current.Records, frozen.Records), Math.Max(current.Bytes, frozen.Bytes));
        long pendingDeaths = e.Deaths.Count + (long)deaths.Count;
        long pendingGround = e.GroundAdded.Count + (long)e.GroundRemoved.Count + added.Count + removed.Count;
        long copiedDeaths = Math.Max(e.FrozenBatch?.Deaths.Count ?? 0, pendingDeaths);
        long copiedGround = Math.Max(e.FrozenBatch is { } frozenBatch
            ? frozenBatch.GroundAdded.Count + (long)frozenBatch.GroundRemoved.Count : 0, pendingGround);
        long histories = e.DeathHistory.Count + (long)e.SeenDeaths.Count + e.RemovedGround.Count
            + 2L * deaths.Count + removed.Count;
        long pendingStrengthening = e.StrengtheningOperations.Count + (long)(strengthening?.Count ?? 0);
        long copiedStrengthening = Math.Max(e.FrozenBatch?.StrengtheningOperations.Count ?? 0, pendingStrengthening);
        long qualification = e.EquipmentEligibility?.Eidolons.Count ?? 0;
        return current + baselineReserve + freezeReserve + new RetainedSize(pendingDeaths + copiedDeaths + pendingGround + copiedGround + histories
            + pendingStrengthening + copiedStrengthening + qualification,
            checked((pendingDeaths + copiedDeaths) * 96 + (pendingGround + copiedGround) * 384 + histories * 48
                + (pendingStrengthening + copiedStrengthening) * 192 + qualification * 48
                + (e.Instances.Count + (long)e.GroundIds.Count) * 16 + 2048 + e.CommonRetainedBytes));
    }

    private static RetainedSize StateSize(InventorySnapshot inventory, CharacterInitialProfile profile, ItemRecoveryState recovery)
    {
        long branches = 0, allocations = 0;
        foreach (var weapon in profile.WeaponExpert.Weapons.Values)
            foreach (var branch in weapon) { branches++; allocations += branch.Allocation.Count; }
        long profileEntries = profile.ExtendedProperties.Count + (long)profile.AdventureRoadNodes.Count
            + profile.QuestDisabledMissions.Count + (profile.QuestTrackingSlots?.Count ?? 0) + profile.FashionAbilities.Entries.Count
            + profile.WeaponExpert.Weapons.Count + branches + allocations + profile.UnlockedFeatures.Count
            + profile.WeaponInfusion.Weapons.Count + profile.WeaponInfusion.Weapons.Values.Sum(s => (long)s.Count * 4)
            + profile.WeaponInfusion.PartnerStars.Count
            + profile.UtilityAbilities.Count + profile.QuestEidolonRewards.Count + profile.EidolonGrowthRewards.Count
            + profile.Achievements.Completed.Count + profile.Achievements.Titles.Count + 1;
        long records = 1 + inventory.Containers.Count + (long)inventory.Items.Count
            + recovery.Effects.Count + recovery.Cooldowns.Count + profileEntries + profile.Mailbox.Messages.Count * 2L;
        long bytes = 1024 + inventory.Containers.Count * 64L + inventory.Items.Count * 256L
            + recovery.Effects.Count * 96L + recovery.Cooldowns.Count * 48L + profileEntries * 64
            + (long)profile.Provenance.Length * 2 + profile.UnlockedFeatures.Sum(feature => (long)feature.Length * 2) + profile.Mailbox.EstimatedRetainedBytes;
        return new(records, bytes);
    }
}
