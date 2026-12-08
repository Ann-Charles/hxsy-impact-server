using System.Collections.Frozen;
using System.Collections.ObjectModel;
using System.Text.Json;
using Impact.Persistence.Contracts;
using Impact.Server.Persistence.Archive;
using Impact.Server.Domain;
using Impact.Server.Domain.Quests;
using Impact.Server.Persistence.ClientData;

namespace Impact.Server.Persistence;

public sealed record QuestEventCommit(bool Duplicate, IReadOnlyList<QuestProgress> Progress)
{
    public QuestClientSnapshot? ClientSnapshot { get; init; }
    public IReadOnlyList<GroundTreasure> Ground { get; init; } = [];
    public InventorySnapshot? BeforeInventory { get; init; }
    public InventorySnapshot? Inventory { get; init; }
    public IReadOnlyList<InventoryItem> DeliveredItems { get; init; } = [];
}
public sealed record NativeQuestCommit(QuestCommitResult Commit, CharacterInitialProfile? Before,
    CharacterInitialProfile? Profile, InventorySnapshot? BeforeInventory, InventorySnapshot? Inventory)
{
    public QuestClientSnapshot? ClientSnapshot { get; init; }
    public ulong CreditedExperience { get; init; }
    public IReadOnlyList<ExperienceRewardBreakdown> ExperienceRewards { get; init; } = [];
    public IReadOnlyList<IReadOnlyList<ulong>>? Hotbars { get; init; }
    public IReadOnlyList<uint> RemoveEffects { get; init; } = [];
    public CharacterInitialProfile? PersistentProfile { get; init; }
}

// Module business API, not a client request endpoint. Production definitions come from the
// hash-checked ClientQuestCatalog. Event producers own death/conversation and recipient qualification.
public sealed partial class NativeQuestStore
{
    private readonly BusinessDatabaseTarget databasePath;
    private bool memoryEnabled = true;
    private CharacterAssetCoordinator? MemoryAssets => memoryEnabled ? databasePath.Assets : null;
    internal BusinessDatabaseTarget DatabaseTarget => databasePath;
    private readonly Func<uint, QuestDefinition?> definitions;
    private readonly QuestTransactionalEffects effects;
    private readonly QuestRules rules;
    private readonly QuestEngine engine;
    private readonly Func<BusinessConnection, BusinessTransaction, long, uint?>? mainWeaponMask;
    private readonly bool? creationBoosted;
    private readonly SceneKnownEnchantState? enchantFacts;
    private readonly SceneBuffRemovalCommit? buffRemoval;
    private readonly ServerRuntimeConfiguration? configuration;
    private readonly Func<long, CharacterInitialProfile, InventorySnapshot, CharacterInitialProfile>? projectCommittedProfile;

    // Canonical production composition. Growth owns XP/level rules and equipment projection;
    // quests own eligibility, completion and one-shot reward commit. No network publication here.
    // Live callers must pass the immutable source captured by their scene gate and its qualified
    // adapter. Null activity is an explicit isolated no-activity path, not a live Fury fallback.
    public static NativeQuestStore CreateCurrent(BusinessDatabaseTarget databasePath, ClientResourceCatalog resources,
        InventoryStore inventory, ClientStrengtheningAttributeCatalog equipment,
        QuestItemRewardFactory? itemFactory = null,
        Func<BusinessConnection, BusinessTransaction, long, uint?>? mainWeaponMask = null,
        IPlayerEquipmentContributionAdapter? activeEquipment = null,
        Func<long, WeaponAttributePercentages?>? activeAttributeSource = null,
        QuestStarterEffects? starterEffects = null, ServerRuntimeConfiguration? configuration = null)
    {
        starterEffects ??= new(resources, inventory);
        itemFactory ??= starterEffects.ItemFactory;
        // V15 FMSCheckApproval 0x471156 compares executioner's primary WeaponType[0],
        // not the equipped instance. Current identity is the persisted profession mask.
        mainWeaponMask ??= ProfileWeaponIdentity;
        var effects = QuestTransactionalEffects.ForInventoryRewards(inventory, itemFactory);
        new QuestCurrencyRewards(resources).Register(effects);
        new CharacterExperienceStore(starterEffects.Growth, equipment, activeEquipment)
            .RegisterQuestRewards(effects, activeAttributeSource, configuration);
        effects.RegisterRevivePoint(resources);
        starterEffects.Register(effects);
        // Local CharacterStore supports ordinary level-one creation, with no boost operation.
        CharacterInitialProfile ProjectCommittedProfile(long character, CharacterInitialProfile profile, InventorySnapshot snapshot)
        {
            var activity = activeAttributeSource?.Invoke(character);
            if (activity is null) return equipment.Rebuild(profile, snapshot).Profile;
            if (activeEquipment is null || !activeEquipment.TryRebuild(profile, snapshot, activity,
                out var projection, out var reason) || projection is null)
                throw new InvalidDataException("quest-committed-attribute-projection-unavailable");
            return projection.Profile;
        }
        return new(databasePath, new ClientQuestCatalog(resources), effects, mainWeaponMask, creationBoosted: false,
            sceneEvents: starterEffects.SceneEvents, validateObservedBuff: new ClientQuestBuffCatalog(resources).Validate,
            configuration: configuration, projectCommittedProfile: ProjectCommittedProfile);
    }

    public NativeQuestStore(BusinessDatabaseTarget databasePath, ClientQuestCatalog catalog, QuestTransactionalEffects effects,
        Func<BusinessConnection, BusinessTransaction, long, uint?>? mainWeaponMask = null, bool? creationBoosted = null,
        ClientQuestSceneEventCatalog? sceneEvents = null, Func<uint, string?>? validateObservedBuff = null,
        ServerRuntimeConfiguration? configuration = null,
        Func<long, CharacterInitialProfile, InventorySnapshot, CharacterInitialProfile>? projectCommittedProfile = null)
        : this(databasePath, catalog.Get, effects, mainWeaponMask, creationBoosted, sceneEvents, validateObservedBuff, configuration,
            catalog.ValidateItemTransfer, projectCommittedProfile, catalog.Travel.Validate) { }

    // Alternate resolver permits isolated fixtures; the host must not resolve definitions from client packets.
    public NativeQuestStore(BusinessDatabaseTarget databasePath, Func<uint, QuestDefinition?> definitions, QuestTransactionalEffects effects,
        Func<BusinessConnection, BusinessTransaction, long, uint?>? mainWeaponMask = null, bool? creationBoosted = null,
        ClientQuestSceneEventCatalog? sceneEvents = null, Func<uint, string?>? validateObservedBuff = null,
        ServerRuntimeConfiguration? configuration = null,
        Func<QuestDefinition, QuestInstruction, string?>? validateItemTransfer = null,
        Func<long, CharacterInitialProfile, InventorySnapshot, CharacterInitialProfile>? projectCommittedProfile = null,
        Func<uint, string?>? validateAreaTravel = null)
    {
        this.databasePath = databasePath;
        this.definitions = definitions;
        this.effects = effects;
        this.mainWeaponMask = mainWeaponMask;
        this.creationBoosted = creationBoosted;
        this.configuration = configuration;
        this.projectCommittedProfile = projectCommittedProfile;
        rules = QuestNativeRules.Create(effects.Validate, sceneEvents is null ? null : sceneEvents.Validate, validateObservedBuff, validateItemTransfer, validateAreaTravel);
        engine = new(rules);
    }

    private NativeQuestStore(NativeQuestStore source, SceneKnownEnchantState? state, SceneBuffRemovalCommit? removal)
    {
        databasePath = source.databasePath; definitions = source.definitions; effects = source.effects;
        rules = source.rules; engine = source.engine; mainWeaponMask = source.mainWeaponMask; creationBoosted = source.creationBoosted;
        enchantFacts = state is null ? null : new(state.IsComplete, new ReadOnlyDictionary<uint, ushort>(state.Stacks.ToDictionary()));
        buffRemoval = removal;
        configuration = source.configuration;
        projectCommittedProfile = source.projectCommittedProfile;
        memoryEnabled = source.memoryEnabled;
    }

    // Snapshot must come from the qualified scene owner, captured under the
    // same gate as a live reward commit. No client supplied Buff counts.
    public NativeQuestStore WithEnchantFacts(SceneKnownEnchantState state, SceneBuffRemovalCommit? removal = null) => new(this, state, removal);
    internal NativeQuestStore ForDurableReplay() => new(this, enchantFacts, buffRemoval) { memoryEnabled = false };
    private NativeQuestStore ForRemoteMemory() => new(this, enchantFacts, buffRemoval) { memoryEnabled = true };

    public IReadOnlyList<uint> BuffsToRecycle(uint mission) => Definition(mission).Scripts[QuestPhase.Objective].Instructions
        .Where(i => i.Name == "CheckBuff" && i.Arguments.Count == 8 && i.Arguments[7] == "1")
        .Select(i => uint.Parse(i.Arguments[1], System.Globalization.CultureInfo.InvariantCulture)).Distinct().ToArray();

    public IReadOnlyList<QuestDiagnostic> Check(uint missionId)
    {
        var definition = Definition(missionId);
        var diagnostics = rules.Check(definition).ToList();
        foreach (var instruction in definition.Scripts[QuestPhase.Objective].Instructions.Where(i => i.Name == "NPCTalk" && i.Arguments.Count == 0))
            if (definition.FinishNpcId == 0) diagnostics.Add(new(QuestPhase.Objective, instruction.Slot, instruction.Name, "Turn-in NPC is not mapped."));
        foreach (var instruction in definition.Scripts[QuestPhase.AcceptCondition].Instructions.Where(i => i.Name == "If_CheckWeapon"))
            if (mainWeaponMask is null) diagnostics.Add(new(QuestPhase.AcceptCondition, instruction.Slot, instruction.Name, "Main-weapon identity provider is not configured."));
        foreach (var instruction in definition.Scripts[QuestPhase.AcceptCondition].Instructions.Where(i => i.Name == "If_CheckCreateLevelUp"))
            if (creationBoosted is null) diagnostics.Add(new(QuestPhase.AcceptCondition, instruction.Slot, instruction.Name, "Creation mode is not qualified."));
        return diagnostics.AsReadOnly();
    }

    public QuestDefinition GetDefinition(uint missionId) => Definition(missionId);

    public QuestProgress? Get(long accountId, long characterId, uint missionId)
    {
        if (TryMemory(accountId, characterId, out var state)) return state!.Quests.Progress.GetValueOrDefault(missionId);
        return databasePath.Archive is { } archive
            ? archive.Invoke<QuestProgress?>(ArchiveBusinessOperation.QuestRead, new { missionId }, accountId, characterId)
            : new QuestStore(databasePath).Get(accountId, characterId, missionId);
    }

    public IReadOnlyList<QuestProgress> GetAll(long accountId, long characterId)
    {
        if (TryMemory(accountId, characterId, out var state)) return state!.Quests.Progress.Values.OrderBy(p => p.MissionId).ToArray();
        if (databasePath.Archive is { } archive)
            return archive.Invoke<QuestProgress[]>(ArchiveBusinessOperation.QuestRead, new { }, accountId, characterId);
        using var db = BusinessDatabase.Open(databasePath); using var tx = db.BeginTransaction(deferred: true, readOnly: true);
        BusinessDatabase.RequireOwner(db, tx, accountId, characterId);
        return ReadProgress(db, tx, characterId);
    }

    // Capture history, closed branches and live counters together. S18443 replaces the
    // native history map, so a profile read from another instant cannot be combined here.
    public QuestClientSnapshot ReadClientSnapshot(long accountId, long characterId)
    {
        if (TryMemory(accountId, characterId, out var state)) return ReadMemorySnapshot(state!.Profile, state.Inventory, state.Quests);
        if (databasePath.Archive is { } archive)
            return archive.Invoke<QuestClientSnapshot>(ArchiveBusinessOperation.QuestFactsRead, new { }, accountId, characterId);
        using var db = BusinessDatabase.Open(databasePath); using var tx = db.BeginTransaction(deferred: true, readOnly: true);
        BusinessDatabase.RequireOwner(db, tx, accountId, characterId);
        return ReadClientSnapshot(db, tx, characterId);
    }

    public IReadOnlyList<QuestClientInventoryGoal> ReadInventoryGoals(long accountId, long characterId)
    {
        if (TryMemory(accountId, characterId, out var state)) return ReadMemorySnapshot(state!.Profile, state.Inventory, state.Quests).InventoryGoals;
        if (databasePath.Archive is { } archive)
            return archive.Invoke<QuestClientInventoryGoal[]>(ArchiveBusinessOperation.QuestInventoryGoalsRead, new { }, accountId, characterId);
        using var db = BusinessDatabase.Open(databasePath); using var tx = db.BeginTransaction(deferred: true, readOnly: true);
        BusinessDatabase.RequireOwner(db, tx, accountId, characterId);
        var facts = new QuestReadContext(this, db, tx, characterId);
        var tasks = facts.Progress;
        facts.EnsureCounts(tasks.Where(p => p.Status is QuestStatus.Active or QuestStatus.Ready)
            .Where(p => Definition(p.MissionId).Scripts[QuestPhase.Objective].Instructions.Any(QuestItemTransfers.IsTransfer)).Select(p => p.MissionId));
        var held = tasks.Any(p => p.Status is QuestStatus.Active or QuestStatus.Ready
            && QuestNativeRules.RegisteredObjectives(Definition(p.MissionId)).Any(i => i.Name is "ItemCollect" or "MonsterTreasureGot"));
        return InventoryGoals(tasks, held ? facts.Inventory : new([], []), mission => facts.Counts(mission));
    }

    private IReadOnlyList<QuestClientInventoryGoal> InventoryGoals(IReadOnlyList<QuestProgress> progress,
        InventorySnapshot inventory, Func<uint, IReadOnlyDictionary<int, long>> counts)
    {
        var owned = OwnedItems(inventory);
        var result = new List<QuestClientInventoryGoal>();
        foreach (var task in progress.Where(p => p.Status is QuestStatus.Active or QuestStatus.Ready))
            foreach (var instruction in QuestNativeRules.RegisteredObjectives(Definition(task.MissionId)))
            {
                if (instruction.Name == "TeachingComplete" && instruction.Arguments.Count == 2)
                {
                    result.Add(new(task.MissionId, 29, QuestNativeRules.U(instruction.Arguments[0]),
                        QuestNativeRules.U(instruction.Arguments[0]), checked((ushort)Math.Min(1, counts(task.MissionId).GetValueOrDefault(instruction.Slot)))));
                    continue;
                }
                if (instruction.Name == "NPCTalk" && instruction.Arguments.Count == 2)
                {
                    var npc = QuestNativeRules.U(instruction.Arguments[0]);
                    result.Add(new(task.MissionId, (byte)QuestItemTransferKind.Talk, npc, npc,
                        checked((ushort)Math.Min(1, counts(task.MissionId).GetValueOrDefault(instruction.Slot)))));
                    continue;
                }
                if (instruction.Name == "AreaTravel" && instruction.Arguments.Count == 1)
                {
                    var target = ClientQuestTravelCatalog.PmsTarget(QuestNativeRules.U(instruction.Arguments[0]));
                    result.Add(new(task.MissionId, 7, target, target,
                        checked((ushort)Math.Min(1, counts(task.MissionId).GetValueOrDefault(instruction.Slot)))));
                    continue;
                }
                if (QuestItemTransfers.IsTransfer(instruction) && instruction.Arguments.Count == 4)
                {
                    var transfer = QuestItemTransfers.From(Definition(task.MissionId), instruction, task.Revision);
                    result.Add(new(task.MissionId, (byte)transfer.Kind, transfer.NpcId, transfer.ItemId,
                        checked((ushort)Math.Min(1, counts(task.MissionId).GetValueOrDefault(instruction.Slot)))));
                    continue;
                }
                if (instruction.Name is not ("MonsterTreasureGot" or "ItemCollect")) continue;
                var item = QuestNativeRules.U(instruction.Arguments[instruction.Name == "MonsterTreasureGot" ? 2 : 0]);
                var kind = instruction.Name == "MonsterTreasureGot" ? (byte)2 : (byte)10;
                result.Add(new(task.MissionId, kind, QuestNativeRules.U(instruction.Arguments[0]), item,
                    checked((ushort)Math.Min(ushort.MaxValue, owned.GetValueOrDefault(item)))));
            }
        return result.Distinct().ToArray();
    }

    private static Dictionary<uint, long> OwnedItems(InventorySnapshot snapshot)
    {
        var bags = snapshot.Containers.Where(c => c.Kind == InventoryContainerKind.Bag).Select(c => c.Id).ToHashSet();
        return snapshot.Items.Where(i => bags.Contains(i.ContainerId)).GroupBy(i => i.TemplateId)
            .ToDictionary(g => g.Key, g => g.Sum(i => (long)i.Quantity));
    }

    public IReadOnlyList<QuestItemTransfer> GetItemTransfers(long accountId, long characterId, uint npcId)
    {
        if (databasePath.IsArchive && MemoryAssets is null)
            return ArchiveMemoryOperation.Run(databasePath, accountId, characterId,
                () => ForRemoteMemory().GetItemTransfers(accountId, characterId, npcId));
        if (TryMemory(accountId, characterId, out var state))
            return GetItemTransfersMemory(state!, npcId);
        using var db = BusinessDatabase.Open(databasePath); using var tx = db.BeginTransaction(deferred: true, readOnly: true);
        BusinessDatabase.RequireOwner(db, tx, accountId, characterId);
        var facts = new QuestReadContext(this, db, tx, characterId);
        var candidates = facts.Progress.Where(p => p.Status == QuestStatus.Active).OrderBy(p => p.MissionId)
            .Where(p => Check(p.MissionId).Count == 0).SelectMany(p => Definition(p.MissionId).Scripts[QuestPhase.Objective].Instructions
                .Where(QuestItemTransfers.IsTransfer).Select(i => QuestItemTransfers.From(Definition(p.MissionId), i, p.Revision)))
            .Where(t => t.NpcId == npcId).ToArray();
        facts.EnsureCounts(candidates.Select(t => t.MissionId));
        return candidates.Where(t => facts.Counts(t.MissionId).GetValueOrDefault(t.Slot) < 1
            && (t.Kind != QuestItemTransferKind.Give || facts.Owned.GetValueOrDefault(t.ItemId) >= t.Quantity)).ToArray();
    }

    // Called after the scene owner revalidates the one-use NPC menu/target. Inventory,
    // source-slot PMS and readiness commit together; a rejected/stale selection does nothing.
    public QuestEventCommit ExecuteItemTransfer(long accountId, long characterId, uint npcId, QuestItemTransfer selected)
    {
        if (databasePath.IsArchive && MemoryAssets is null)
            return ArchiveMemoryOperation.Run(databasePath, accountId, characterId,
                () => ForRemoteMemory().ExecuteItemTransfer(accountId, characterId, npcId, selected));
        if (MemoryAssets is { } assets) return assets.Mutate(accountId, characterId,
            source => PlanItemTransferMemory(source, accountId, characterId, npcId, selected));
        using var db = BusinessDatabase.OpenForCharacter(databasePath, characterId); using var tx = db.BeginTransaction(deferred: false);
        BusinessDatabase.RequireOwner(db, tx, accountId, characterId);
        var facts = new QuestReadContext(this, db, tx, characterId);
        var previous = facts.Progress.SingleOrDefault(p => p.MissionId == selected.MissionId);
        if (previous?.Status != QuestStatus.Active || previous.Revision != selected.Revision || npcId != selected.NpcId
            || Check(selected.MissionId).Count != 0) throw new InvalidDataException("Stale or unqualified task item menu.");
        var definition = Definition(selected.MissionId);
        var instruction = definition.Scripts[QuestPhase.Objective].Instructions.SingleOrDefault(i => i.Slot == selected.Slot);
        if (instruction is null || !QuestItemTransfers.IsTransfer(instruction)
            || QuestItemTransfers.From(definition, instruction, previous.Revision) != selected
            || facts.Counts(selected.MissionId).GetValueOrDefault(selected.Slot) != 0)
            throw new InvalidDataException("Task item selection differs from the authoritative objective.");
        var before = facts.Inventory;
        var effect = new QuestEffect(selected.Kind == QuestItemTransferKind.Give ? QuestNativeEffects.ConsumeItem : QuestNativeEffects.GrantItem,
            instruction.Arguments.Skip(2).ToArray());
        if (selected.Kind != QuestItemTransferKind.Talk)
        {
            effects.Apply(db, tx, characterId, [effect]);
            facts.ReloadInventory();
        }
        using (var save = Command(db, tx, characterId, """
            INSERT INTO character_quest_objectives(character_id,mission_id,source_slot,count) VALUES(@character,@mission,@slot,1);
            """))
        {
            save.Parameters.AddWithValue("@mission", (long)selected.MissionId); save.Parameters.AddWithValue("@slot", selected.Slot);
            save.ExecuteNonQuery();
        }
        facts.Counts(selected.MissionId)[selected.Slot] = 1;
        var context = new QuestContext(accountId, characterId, new Dictionary<string, long>())
        { Native = facts.Facts(selected.MissionId) };
        var plan = engine.Plan(definition, context, previous, QuestOperation.Refresh).Plan
            ?? throw new InvalidDataException("Task item readiness could not be planned.");
        var current = previous with { Status = plan.Next, Revision = checked(previous.Revision + 1) };
        QuestStore.Write(db, tx, characterId, current);
        facts.Update(current);
        var after = facts.Inventory;
        var clientSnapshot = facts.Snapshot();
        tx.Commit(); return new(false, [current]) { BeforeInventory = before, Inventory = after, ClientSnapshot = clientSnapshot };
    }

    public QuestPlanResult PreviewAcceptance(long accountId, long characterId, uint missionId)
        => PreviewAcceptances(accountId, characterId, [missionId])[missionId];

    // Diagnostic only: identify a genuinely eligible task hidden by whole-chain
    // backend qualification. This method never produces an acceptance plan.
    public bool AcceptancePrerequisitesMet(long accountId, long characterId, uint missionId)
    {
        if (databasePath.IsArchive && MemoryAssets is null)
            return ArchiveMemoryOperation.Run(databasePath, accountId, characterId,
                () => ForRemoteMemory().AcceptancePrerequisitesMet(accountId, characterId, missionId));
        var definition = Definition(missionId);
        if (rules.Check(definition).Any(d => d.Phase == QuestPhase.AcceptCondition)) return false;
        if (TryMemory(accountId, characterId, out var state))
        {
            var memoryFacts = MemoryFacts(missionId, state!.Profile, state.Inventory, state.Quests, requireEnchants: false);
            return !memoryFacts.DisabledMissions.Contains(missionId) && rules.Evaluate(definition, QuestPhase.AcceptCondition,
                new(accountId, characterId, new Dictionary<string, long>()) { Native = memoryFacts });
        }
        using var db = BusinessDatabase.Open(databasePath); using var tx = db.BeginTransaction(deferred: true, readOnly: true);
        BusinessDatabase.RequireOwner(db, tx, accountId, characterId);
        var facts = ReadFacts(db, tx, characterId, missionId, requireEnchants: false);
        return !facts.DisabledMissions.Contains(missionId) && rules.Evaluate(definition, QuestPhase.AcceptCondition,
            new(accountId, characterId, new Dictionary<string, long>()) { Native = facts });
    }

    public QuestCommitResult Execute(long accountId, long characterId, uint missionId, QuestOperation operation) =>
        ExecuteWithReceipt(accountId, characterId, missionId, operation, captureClientSnapshot: false).Commit;

    // Before/after profiles and inventory are captured inside the reward transaction. Return only
    // after commit; callers may publish only a successful receipt, never re-read a racing snapshot
    // and attribute some other transaction's level/HP/XP changes to this delivery.
    public NativeQuestCommit ExecuteWithReceipt(long accountId, long characterId, uint missionId, QuestOperation operation,
        Action<CharacterInitialProfile>? validateCommittedProfile = null, bool refreshBeforeTurnIn = false, bool captureClientSnapshot = true)
    {
        if (databasePath.IsArchive && MemoryAssets is null)
            return ArchiveMemoryOperation.Run(databasePath, accountId, characterId,
                () => ForRemoteMemory().ExecuteWithReceipt(accountId, characterId, missionId, operation,
                    validateCommittedProfile, refreshBeforeTurnIn, captureClientSnapshot));
        if (MemoryAssets is { } assets)
            return assets.Mutate(accountId, characterId, source => PlanOperationMemory(source, accountId, characterId, missionId,
                operation, refreshBeforeTurnIn, (profile, remove) =>
                { if (remove.Count != 0) throw new InvalidDataException("Live Buff recycling needs the scene memory commit entry."); validateCommittedProfile?.Invoke(profile); return profile; }));
        var definition = Definition(missionId);
        var diagnostics = Check(missionId);
        if (diagnostics.Count != 0)
            return new(new(new QuestStore(databasePath).Get(accountId, characterId, missionId), new(null, diagnostics, "Unsupported or malformed mission.")), null, null, null, null);
        CharacterInitialProfile? before = null, after = null;
        InventorySnapshot? beforeInventory = null, afterInventory = null;
        IReadOnlyList<IReadOnlyList<ulong>>? hotbars = null;
        ulong creditedExperience = 0;
        var experienceRewards = new List<ExperienceRewardBreakdown>();
        QuestClientSnapshot? clientSnapshot = null;
        var commit = new QuestStore(databasePath).Execute(accountId, characterId, definition, engine, operation,
            (_, _) => new Dictionary<string, long>(), (db, tx, planned) =>
            {
                var recycle = planned.Where(e => e.Kind == QuestNativeEffects.RecycleBuff)
                    .Select(e => uint.Parse(e.Arguments.Single(), System.Globalization.CultureInfo.InvariantCulture)).Distinct().ToArray();
                if (recycle.Length != 0)
                {
                    if (buffRemoval is null) throw new InvalidDataException("Buff recycling requires an atomic qualified effect-owner commit.");
                    buffRemoval.Authorize(characterId, recycle);
                    foreach (var effect in recycle) ItemUseStore.RemoveSceneBuff(db, tx, characterId, effect);
                }
                creditedExperience = effects.Apply(db, tx, characterId, planned.Where(e => e.Kind != QuestNativeEffects.RecycleBuff).ToArray(), experienceRewards);
                if (operation == QuestOperation.TurnIn)
                {
                    using var clear = Command(db, tx, characterId, "DELETE FROM character_quest_objectives WHERE character_id=@character AND mission_id=@mission;");
                    clear.Parameters.AddWithValue("@mission", (long)missionId); clear.ExecuteNonQuery();
                }
                after = ReadProfile(db, tx, characterId);
                afterInventory = InventoryStore.ReadSnapshot(db, tx, characterId);
                // AttributeBuildPlan is deliberately absent from persisted JSON. Rebuild
                // its runtime inputs from the FINAL transaction profile/inventory, after
                // every reward macro, before the scene preflight and SQLite commit.
                if (projectCommittedProfile is not null)
                {
                    var projected = projectCommittedProfile(characterId, after, afterInventory);
                    if (projected.AttributeBuildPlan is null || projected.Level != after.Level
                        || projected.ClassMask != after.ClassMask)
                        throw new InvalidDataException("quest-committed-attribute-profile-mismatch");
                    // The durable profile contains permanent sources. The live
                    // receipt also contains the captured temporary percentages.
                    after = projected;
                }
                if (planned.Any(e => e.Kind == QuestNativeEffects.Buff)) hotbars = QuestStarterEffects.ReadHotbars(db, tx, characterId);
                // A live host can validate the exact cache/profile contract before SQLite commit,
                // rather than reject an already durable reward while publishing to the scene.
                validateCommittedProfile?.Invoke(after);
            }, (db, tx) =>
            {
                configuration?.Capture(tx);
                var profile = ReadProfile(db, tx, characterId);
                var snapshot = InventoryStore.ReadSnapshot(db, tx, characterId);
                before ??= profile; beforeInventory ??= snapshot;
                return ReadFacts(db, tx, characterId, missionId, profile, snapshot);
            }, refreshBeforeTurnIn, (db, tx) =>
            {
                if (captureClientSnapshot) clientSnapshot = ReadClientSnapshot(db, tx, characterId, after, afterInventory);
            });
        return new(commit, before, after ?? before, beforeInventory, afterInventory ?? beforeInventory)
        { Hotbars = hotbars, CreditedExperience = creditedExperience, ExperienceRewards = experienceRewards.ToArray(), ClientSnapshot = clientSnapshot };
    }

    public IReadOnlyDictionary<int, long> ReadObjectives(long accountId, long characterId, uint missionId)
    {
        if (TryMemory(accountId, characterId, out var state)) return state!.Quests.Objectives.Where(p => p.Key.MissionId == missionId)
            .ToDictionary(p => p.Key.SourceSlot, p => p.Value);
        if (databasePath.Archive is { } archive)
            return archive.Invoke<Dictionary<int, long>>(ArchiveBusinessOperation.QuestObjectivesRead, new { missionId }, accountId, characterId);
        using var db = BusinessDatabase.Open(databasePath); using var tx = db.BeginTransaction(deferred: true, readOnly: true);
        BusinessDatabase.RequireOwner(db, tx, accountId, characterId);
        return ReadCounts(db, tx, characterId, missionId);
    }

    // Inventory/equipment goals are authoritative snapshots, not event counters. Refresh
    // them after a successful inventory mutation and before opening an NPC reward window.
    public IReadOnlyList<QuestProgress> RefreshActive(long accountId, long characterId)
    {
        if (databasePath.IsArchive && MemoryAssets is null)
            return ArchiveMemoryOperation.Run(databasePath, accountId, characterId,
                () => ForRemoteMemory().RefreshActive(accountId, characterId));
        if (MemoryAssets is { } assets) return assets.Mutate(accountId, characterId,
            source => PlanRefreshMemory(source, accountId, characterId)).Changed;
        using var db = BusinessDatabase.OpenForCharacter(databasePath, characterId); using var tx = db.BeginTransaction(deferred: false);
        BusinessDatabase.RequireOwner(db, tx, accountId, characterId);
        var changed = RefreshActive(db, tx, accountId, characterId);
        tx.Commit(); return changed;
    }

    // Stable shared-scene death journal consumer. The host supplies its owned player actor ID;
    // this first policy credits only the direct killer. Party/share qualification is separate.
    public QuestEventCommit? RecordOwnedDeath(long accountId, long characterId, uint ownedPlayerActorId, SceneBiologyDeathRecord record,
        SceneInstanceKey? scene = null, long nowUtcMs = 0, Func<int>? draw100 = null)
        => RecordOwnedDeaths(accountId, characterId, ownedPlayerActorId, [record], scene, nowUtcMs, draw100)[0];

    public ServerRuntimePolicy RuntimePolicy => configuration?.Current.Runtime ?? new ServerRuntimePolicy();

    public IReadOnlyList<QuestEventCommit?> RecordOwnedDeaths(long accountId, long characterId, uint ownedPlayerActorId,
        IReadOnlyList<SceneBiologyDeathRecord> records, SceneInstanceKey? scene = null, long nowUtcMs = 0, Func<int>? draw100 = null,
        Func<Guid, Func<int>>? deathDraw = null, Func<Guid, uint, Func<InventoryItem>, InventoryItem>? prepareItem = null,
        ScenePlayerLease? ownedLease = null)
    {
        if (databasePath.IsArchive && MemoryAssets is null)
            return ArchiveMemoryOperation.Run(databasePath, accountId, characterId,
                () => ForRemoteMemory().RecordOwnedDeaths(accountId, characterId, ownedPlayerActorId, records,
                    scene, nowUtcMs, draw100, deathDraw, prepareItem, ownedLease));
        if (records.Count > RuntimePolicy.DeathSettlementBatchSize)
            throw new ArgumentOutOfRangeException(nameof(records), "Quest death batch exceeds the runtime bound.");
        foreach (var record in records)
            if (ownedPlayerActorId == 0 || record.Incarnation == Guid.Empty || record.Death.Sequence <= 0
                || record.FinalActor.Kind != SceneActorKind.Biology || record.FinalActor.IsAlive
                || record.FinalActor.ActorId != record.Death.ActorId || record.FinalActor.BiologyId == 0)
                throw new ArgumentException("Invalid authoritative biology death.", nameof(records));
        if (!records.Any(r => r.Death.KillerActorId == ownedPlayerActorId)) return records.Select(_ => (QuestEventCommit?)null).ToArray();
        if (MemoryAssets is { } assets)
        {
            if (scene is null) throw new InvalidDataException("Memory task deaths need their authoritative scene.");
            if (ownedLease is null || ownedLease.Value.ActorId != ownedPlayerActorId
                || records.Any(r => r.Death.KillerActorId == ownedPlayerActorId && r.KillerLease != ownedLease))
                throw new InvalidDataException("Memory task deaths require their current qualified killer lease.");
            return assets.Mutate(accountId, characterId, source => PlanOwnedDeathsMemory(source, accountId, characterId, ownedPlayerActorId,
                records, scene.Value, nowUtcMs, deathDraw ?? (draw100 is null ? null : _ => draw100), prepareItem),
                results => databasePath.GroundTreasures.Commit(results.Where(r => r is not null).SelectMany(r => r!.Ground).ToArray(), [], () => { }, pending: true));
        }
        using var db = BusinessDatabase.OpenForCharacter(databasePath, characterId); using var tx = db.BeginTransaction(deferred: false);
        configuration?.Capture(tx);
        var facts = new QuestReadContext(this, db, tx, characterId);
        var results = records.Select(record => record.Death.KillerActorId != ownedPlayerActorId ? null
            : RecordOwnedDeathInTransaction(db, tx, accountId, characterId, record, scene, nowUtcMs,
                deathDraw?.Invoke(record.Incarnation) ?? draw100, prepareItem, facts)).ToArray();
        tx.Commit();
        return results;
    }

    private QuestEventCommit RecordOwnedDeathInTransaction(BusinessConnection db, BusinessTransaction tx,
        long accountId, long characterId, SceneBiologyDeathRecord record, SceneInstanceKey? scene, long nowUtcMs, Func<int>? draw100,
        Func<Guid, uint, Func<InventoryItem>, InventoryItem>? prepareItem, QuestReadContext shared)
    {
        var result = RecordEvent(db, tx, accountId, characterId,
            new(QuestObjectiveEventKind.MonsterKilled, record.Incarnation, record.FinalActor.BiologyId), shared);
        if (!result.Duplicate && !record.IsToolRemoval)
        {
            InventorySnapshot? before = null;
            var ground = new List<GroundTreasure>();
            var delivered = new List<InventoryItem>();
            foreach (var task in shared.Progress.Where(p => p.Status == QuestStatus.Active))
            {
                var definition = Definition(task.MissionId);
                var dropGoals = definition.Scripts[QuestPhase.Objective].Instructions
                    .Where(i => i.Name == "MonsterTreasureGot" && i.Arguments.Count == 4
                        && uint.TryParse(i.Arguments[0], out var biology) && biology == record.FinalActor.BiologyId).ToArray();
                if (dropGoals.Length == 0) continue;
                if (Check(task.MissionId).Count != 0) continue;
                // Ground eligibility only needs the held-item facts. An unknown
                // unrelated Buff snapshot must not stop the death producer.
                foreach (var goal in dropGoals.GroupBy(i => QuestNativeRules.U(i.Arguments[2])).Select(g => g.First()))
                {
                    var item = QuestNativeRules.U(goal.Arguments[2]);
                    var registered = QuestNativeRules.RegisteredObjectives(definition)
                        .First(i => i.Name == "MonsterTreasureGot" && i.Arguments[2] == goal.Arguments[2]);
                    if (shared.Owned.GetValueOrDefault(item) >= QuestNativeRules.U(registered.Arguments[3])) continue;
                    var roll = draw100?.Invoke() ?? Random.Shared.Next(100);
                    if (roll is < 0 or >= 100) throw new InvalidDataException("Quest drop draw must be in [0,100).");
                    // V15 uses ratio >= rand(100), including its inclusive boundary.
                    if (QuestNativeRules.U(goal.Arguments[1]) < roll) continue;
                    if (scene is null) throw new InvalidDataException("Quest ground drop needs the authoritative scene identity.");
                    var prototype = prepareItem is null ? effects.CreateItemPrototype(item, characterId)
                        : prepareItem(record.Incarnation, item, () => effects.CreateItemPrototype(item, characterId));
                    before ??= shared.Inventory;
                    if (InventoryRewardDelivery.DeliverOrDrop(db, tx, characterId, prototype,
                        () => effects.DeliverItem(db, tx, characterId, prototype), scene.Value,
                        record.FinalActor.Position, nowUtcMs, configuration?.Capture(tx).Runtime) is { } dropped) ground.Add(dropped);
                    else { delivered.Add(prototype); shared.ReloadInventory(); }
                }
            }
            if (before is not null)
                result = result with { Ground = ground.AsReadOnly(), DeliveredItems = delivered.AsReadOnly(), BeforeInventory = before,
                    Inventory = shared.Inventory };
        }
        return result;
    }

    // One server event credits all matching ACTIVE missions in one transaction. A receipt is
    // retained even when no mission matches, so an old death cannot be replayed after acceptance.
    public QuestEventCommit RecordEvent(long accountId, long characterId, QuestObjectiveCredit credit)
    {
        if (databasePath.IsArchive && MemoryAssets is null)
            return ArchiveMemoryOperation.Run(databasePath, accountId, characterId,
                () => ForRemoteMemory().RecordEvent(accountId, characterId, credit));
        if (MemoryAssets is { } assets) return assets.Mutate(accountId, characterId,
            source => PlanEventMemory(source, accountId, characterId, credit));
        using var db = BusinessDatabase.OpenForCharacter(databasePath, characterId); using var tx = db.BeginTransaction(deferred: false);
        var facts = new QuestReadContext(this, db, tx, characterId);
        var result = RecordEvent(db, tx, accountId, characterId, credit, facts);
        if (result.Progress.Count != 0) result = result with { ClientSnapshot = facts.Snapshot() };
        tx.Commit(); return result;
    }

    // Caller-owned transaction: event credit rolls back with its inventory/effects.
    public QuestEventCommit RecordEvent(BusinessConnection db, BusinessTransaction tx,
        long accountId, long characterId, QuestObjectiveCredit credit)
        => RecordEvent(db, tx, accountId, characterId, credit, new(this, db, tx, characterId));

    private QuestEventCommit RecordEvent(BusinessConnection db, BusinessTransaction tx,
        long accountId, long characterId, QuestObjectiveCredit credit, QuestReadContext facts)
    {
        if (!Enum.IsDefined(credit.Kind) || credit.SourceId == Guid.Empty || credit.TemplateId == 0)
            throw new ArgumentException("Invalid server objective credit.", nameof(credit));
        facts.RequireOwner(accountId);
        using var receipt = Command(db, tx, characterId, """
            INSERT INTO character_quest_event_receipts(character_id,event_kind,source_id,template_id)
            VALUES(@character,@kind,@source,@template) ON CONFLICT DO NOTHING;
            """);
        receipt.Parameters.AddWithValue("@kind", (int)credit.Kind);
        receipt.Parameters.AddWithValue("@source", credit.SourceId.ToString("N"));
        receipt.Parameters.AddWithValue("@template", (long)credit.TemplateId);
        if (receipt.ExecuteNonQuery() == 0)
        {
            receipt.CommandText = "SELECT template_id FROM character_quest_event_receipts WHERE character_id=@character AND event_kind=@kind AND source_id=@source;";
            if ((long)receipt.ExecuteScalar()! != credit.TemplateId) throw new InvalidDataException("Replayed event identity differs.");
            return new(true, []);
        }
        var active = facts.Progress.Where(p => p.Status == QuestStatus.Active)
            .Select(p => (Previous: p, Definition: Definition(p.MissionId)))
            .Select(p => (p.Previous, p.Definition, Instructions: p.Definition.Scripts[QuestPhase.Objective].Instructions
                .Where(i => QuestNativeRules.Matches(p.Definition, i, credit)).ToArray()))
            .Where(p => p.Instructions.Length != 0 && rules.Check(p.Definition).Count == 0).ToArray();
        facts.EnsureCounts(active.Select(p => p.Previous.MissionId));
        var changed = new List<QuestProgress>();
        foreach (var (previous, definition, instructions) in active)
        {
            var counts = facts.Counts(definition.Id);
            var updated = false;
            foreach (var instruction in instructions)
            {
                var current = counts.GetValueOrDefault(instruction.Slot);
                if (current >= QuestNativeRules.EventTarget(instruction)) continue;
                using var save = Command(db, tx, characterId, """
                    INSERT INTO character_quest_objectives(character_id,mission_id,source_slot,count) VALUES(@character,@mission,@slot,@count)
                    ON CONFLICT(character_id,mission_id,source_slot) DO UPDATE SET count=excluded.count;
                    """);
                save.Parameters.AddWithValue("@mission", (long)definition.Id);
                save.Parameters.AddWithValue("@slot", instruction.Slot);
                save.Parameters.AddWithValue("@count", checked(current + 1)); save.ExecuteNonQuery();
                counts[instruction.Slot] = checked(current + 1); updated = true;
            }
            if (!updated) continue;
            var context = new QuestContext(accountId, characterId, new Dictionary<string, long>())
            { Native = facts.Facts(definition.Id, requireEnchants: false) };
            var plan = engine.Plan(definition, context, previous, QuestOperation.Refresh).Plan
                ?? throw new InvalidDataException("Active event refresh could not be planned.");
            var progress = new QuestProgress(definition.Id, plan.Next, checked(previous.Revision + 1));
            QuestStore.Write(db, tx, characterId, progress); facts.Update(progress); changed.Add(progress);
        }
        return new(false, changed.AsReadOnly());
    }

    private QuestDefinition Definition(uint id)
    {
        var definition = definitions(id) ?? throw new InvalidDataException($"Unknown current mission {id}.");
        return id != 0 && definition.Id == id ? definition : throw new InvalidDataException("Mission resolver identity differs.");
    }

    private QuestNativeFacts ReadFacts(BusinessConnection db, BusinessTransaction tx, long character, uint mission,
        CharacterInitialProfile? profile = null, InventorySnapshot? snapshot = null, bool requireEnchants = true)
    {
        if (requireEnchants && NeedsEnchantFacts(mission)
            && enchantFacts is not { IsComplete: true })
            throw new InvalidDataException($"mission={mission}: complete authoritative Buff facts are unavailable.");
        profile ??= ReadProfile(db, tx, character);
        snapshot ??= InventoryStore.ReadSnapshot(db, tx, character);
        // Current mapped main bag only; warehouse and auxiliary groups need their own verified scope.
        var equipment = snapshot.Containers.Where(c => c.Kind == InventoryContainerKind.Equipment).Select(c => c.Id).ToHashSet();
        var owned = OwnedItems(snapshot);
        var states = ReadProgress(db, tx, character).ToDictionary(p => p.MissionId, p => p.Status);
        return new(mission, profile.Level, WeaponIdentity(db, tx, character, profile),
            new ReadOnlyDictionary<uint, QuestStatus>(states), new ReadOnlyDictionary<uint, long>(owned),
            snapshot.Items.Where(i => equipment.Contains(i.ContainerId)).Select(i => i.TemplateId).ToFrozenSet(), ReadCounts(db, tx, character, mission))
        { CreationBoosted = creationBoosted, DisabledMissions = profile.QuestDisabledMissions.ToFrozenSet(), Enchants = enchantFacts };
    }

    private bool NeedsEnchantFacts(uint mission) => Definition(mission).Scripts[QuestPhase.Objective].Instructions.Any(i => i.Name == "CheckBuff");

    private static CharacterInitialProfile ReadProfile(BusinessConnection db, BusinessTransaction tx, long character)
    {
        using var command = Command(db, tx, character, """
            SELECT p.profile_json,c.class_id FROM character_profile_snapshots p
            JOIN characters c ON c.id=p.character_id WHERE p.character_id=@character;
            """);
        using var reader = command.ExecuteReader();
        if (!reader.Read()) throw new InvalidDataException("Native quests require a persisted profile.");
        var profile = JsonSerializer.Deserialize<CharacterInitialProfile>(reader.GetString(0))
            ?? throw new InvalidDataException("Invalid native quest profile.");
        if (profile.Level == 0 || profile.ClassMask != reader.GetInt64(1))
            throw new InvalidDataException("Native quest profile identity or level differs.");
        reader.Close();
        profile = CharacterProfilePersistence.ProjectCurrentHp(db, character, profile);
        return CharacterCurrencyStore.Hydrate(db, tx, character, profile);
    }

    private static IReadOnlyList<QuestProgress> ReadProgress(BusinessConnection db, BusinessTransaction tx, long character)
    {
        using var command = Command(db, tx, character, "SELECT mission_id,status,revision FROM character_quests WHERE character_id=@character;");
        using var reader = command.ExecuteReader(); var result = new List<QuestProgress>();
        while (reader.Read()) result.Add(new(checked((uint)reader.GetInt64(0)), (QuestStatus)reader.GetInt32(1), reader.GetInt64(2)));
        return result;
    }

    private static IReadOnlyDictionary<int, long> ReadCounts(BusinessConnection db, BusinessTransaction tx, long character, uint mission)
    {
        using var command = Command(db, tx, character, "SELECT source_slot,count FROM character_quest_objectives WHERE character_id=@character AND mission_id=@mission;");
        command.Parameters.AddWithValue("@mission", (long)mission);
        using var reader = command.ExecuteReader(); var counts = new Dictionary<int, long>();
        while (reader.Read()) counts.Add(reader.GetInt32(0), reader.GetInt64(1));
        return new ReadOnlyDictionary<int, long>(counts);
    }

    private static BusinessCommand Command(BusinessConnection db, BusinessTransaction tx, long character, string sql)
    {
        var command = db.CreateCommand(); command.Transaction = tx; command.CommandText = sql;
        command.Parameters.AddWithValue("@character", character); return command;
    }
}
