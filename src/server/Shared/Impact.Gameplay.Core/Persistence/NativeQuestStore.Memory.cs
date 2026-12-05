using System.Collections.Frozen;
using Impact.Server.Domain;
using Impact.Server.Domain.Quests;

namespace Impact.Server.Persistence;

public sealed partial class NativeQuestStore
{
    internal CharacterInitialProfile ProjectMemoryProfile(long character, CharacterInitialProfile profile, InventorySnapshot inventory)
        => projectCommittedProfile?.Invoke(character, profile, inventory) ?? profile;
    private bool TryMemory(long account, long character, out CharacterAssetSnapshot? state)
    {
        state = null;
        if (MemoryAssets is not { } assets) return false;
        if (!assets.TryRead(account, character, out state))
            throw new CharacterAssetUnavailableException("Task owner is not ready in character memory.");
        return true;
    }

    private QuestNativeFacts MemoryFacts(uint mission, CharacterInitialProfile profile, InventorySnapshot inventory,
        CharacterQuestAssetState tasks, bool requireEnchants = true)
    {
        if (requireEnchants && NeedsEnchantFacts(mission) && enchantFacts is not { IsComplete: true })
            throw new InvalidDataException($"mission={mission}: complete authoritative Buff facts are unavailable.");
        if (mainWeaponMask is not null && !mainWeaponMask.Equals(ProfileWeaponIdentity))
            throw new InvalidDataException("An alternate SQL main-weapon provider has no qualified memory adapter.");
        var equipment = inventory.Containers.Where(c => c.Kind == InventoryContainerKind.Equipment).Select(c => c.Id).ToHashSet();
        return new(mission, profile.Level, mainWeaponMask is null ? null : profile.ClassMask,
            tasks.Progress.ToDictionary(p => p.Key, p => p.Value.Status), OwnedItems(inventory),
            inventory.Items.Where(i => equipment.Contains(i.ContainerId)).Select(i => i.TemplateId).ToFrozenSet(),
            tasks.Objectives.Where(p => p.Key.MissionId == mission).ToDictionary(p => p.Key.SourceSlot, p => p.Value))
        { CreationBoosted = creationBoosted, DisabledMissions = profile.QuestDisabledMissions.ToFrozenSet(), Enchants = enchantFacts };
    }

    internal QuestClientSnapshot ReadMemorySnapshot(CharacterInitialProfile profile, InventorySnapshot inventory, CharacterQuestAssetState tasks)
    {
        var progress = tasks.Progress.Values.OrderBy(p => p.MissionId).ToArray();
        var active = progress.Where(p => p.Status is QuestStatus.Active or QuestStatus.Ready).ToArray();
        IReadOnlyDictionary<int, long> Counts(uint mission) => tasks.Objectives.Where(p => p.Key.MissionId == mission)
            .ToDictionary(p => p.Key.SourceSlot, p => p.Value);
        return new(progress, profile.QuestDisabledMissions.ToArray(), active.SelectMany(task => Definition(task.MissionId)
            .Scripts[QuestPhase.Objective].Instructions.Where(i => i.Name == "MonsterKilled")
            .GroupBy(i => QuestNativeRules.U(i.Arguments[0])).Select(group => new QuestClientMonsterGoal(task.MissionId,
                group.Key, group.Max(i => Counts(task.MissionId).GetValueOrDefault(i.Slot))))).ToArray())
        { ObjectiveCounts = active.ToDictionary(p => p.MissionId, p => Counts(p.MissionId)), InventoryGoals = InventoryGoals(progress, inventory, Counts),
            TrackingSlots = QuestTracking.Project(profile.QuestTrackingSlots, progress, profile.QuestDisabledMissions) };
    }

    internal CharacterAssetMutation<NativeQuestCommit> PlanOperationMemory(CharacterAssetMutationContext source,
        long account, long character, uint mission, QuestOperation operation, bool refreshBeforeTurnIn = false,
        Func<CharacterInitialProfile, IReadOnlyList<uint>, CharacterInitialProfile>? projectLive = null, double experienceBonus = 0,
        Guid? sourceIdentity = null, long? capturedUtcMs = null)
    {
        var definition = Definition(mission);
        var before = source.State;
        var previous = before.Quests.Progress.GetValueOrDefault(mission);
        var diagnostics = Check(mission);
        QuestContext Context(QuestMemoryEffectsContext c) => new(account, character, new Dictionary<string, long>())
        { Native = MemoryFacts(mission, c.Profile, c.Inventory, c.Quests) };
        var context = new QuestMemoryEffectsContext(character, source)
        { ExperienceBonus = experienceBonus, SourceIdentity = sourceIdentity, CapturedUtcMs = capturedUtcMs };
        var delivery = previous;
        if (refreshBeforeTurnIn && operation == QuestOperation.TurnIn && previous?.Status == QuestStatus.Active
            && engine.Plan(definition, Context(context), previous, QuestOperation.Refresh).Plan?.Next == QuestStatus.Ready)
            delivery = previous with { Status = QuestStatus.Ready };
        var planning = diagnostics.Count == 0 ? engine.Plan(definition, Context(context), delivery, operation)
            : new QuestPlanResult(null, diagnostics, "Unsupported or malformed mission.");
        if (planning.Plan is not { } plan)
            return new(before.Inventory, before.Profile, new(new(previous, planning), before.Profile, before.Profile, before.Inventory, before.Inventory)) { Changed = false };
        var recycle = plan.Effects.Where(e => e.Kind == QuestNativeEffects.RecycleBuff).Select(e => QuestNativeRules.U(e.Arguments.Single())).Distinct().ToArray();
        if (recycle.Length != 0 && projectLive is null) throw new InvalidDataException("Buff recycling requires the qualified memory scene owner.");
        // Provisional progress stays local to the proposal, just as the SQL FK
        // parent is private until its transaction commits.
        if (operation == QuestOperation.Accept)
        {
            var provisional = context.Quests.Progress.ToDictionary(); provisional[mission] = new(mission, QuestStatus.Active, 1);
            context.Quests = context.Quests with { Progress = provisional };
        }
        effects.ApplyMemory(context, plan.Effects.Where(e => e.Kind != QuestNativeEffects.RecycleBuff).ToArray());
        if (operation == QuestOperation.TurnIn)
            context.Quests = context.Quests with { Objectives = context.Quests.Objectives.Where(p => p.Key.MissionId != mission).ToDictionary(),
                SceneBuffs = context.Quests.SceneBuffs.Where(p => !recycle.Contains(p.Key)).ToDictionary() };
        if (operation == QuestOperation.Accept)
        { plan = engine.FinalizeAcceptance(definition, Context(context), plan); planning = new(plan, [], null); }
        var progress = new QuestProgress(mission, plan.Next, checked((previous?.Revision ?? 0) + 1));
        var states = context.Quests.Progress.ToDictionary(); states[mission] = progress;
        context.Quests = context.Quests with { Progress = states };
        var persistent = context.Profile;
        if (projectCommittedProfile is not null)
        {
            persistent = projectCommittedProfile(character, persistent, context.Inventory);
            if (persistent.AttributeBuildPlan is null || persistent.Level != context.Profile.Level || persistent.ClassMask != context.Profile.ClassMask)
                throw new InvalidDataException("quest-memory-attribute-profile-mismatch");
        }
        var live = projectLive?.Invoke(persistent, recycle) ?? persistent;
        var result = new NativeQuestCommit(new(progress, planning), before.Profile, live, before.Inventory, context.Inventory)
        { ClientSnapshot = ReadMemorySnapshot(persistent, context.Inventory, context.Quests), CreditedExperience = context.CreditedExperience,
            ExperienceRewards = context.ExperienceRewards.ToArray(),
            Hotbars = plan.Effects.Any(e => e.Kind == QuestNativeEffects.Buff) ? context.Quests.Hotbars : null, RemoveEffects = recycle,
            PersistentProfile = persistent };
        return new(context.Inventory, persistent, result) { Quests = context.Quests, Location = context.Location };
    }

    internal CharacterAssetMutation<(IReadOnlyList<QuestProgress> Changed, QuestClientSnapshot Snapshot)> PlanRefreshMemory(
        CharacterAssetMutationContext source, long account, long character)
    {
        var tasks = source.State.Quests;
        var states = tasks.Progress.ToDictionary();
        var counts = tasks.Objectives.ToDictionary();
        var changed = new List<QuestProgress>();
        foreach (var previous in states.Values.Where(p => p.Status is QuestStatus.Active or QuestStatus.Ready).ToArray())
        {
            if (Check(previous.MissionId).Count != 0 || NeedsEnchantFacts(previous.MissionId) && enchantFacts is not { IsComplete: true }) continue;
            var definition = Definition(previous.MissionId);
            var facts = MemoryFacts(previous.MissionId, source.State.Profile, source.State.Inventory,
                tasks with { Progress = states, Objectives = counts });
            var initial = QuestNativeRules.MissingAcceptedTalkObjectives(definition, facts.ObjectiveCounts);
            if (initial.Count != 0)
            {
                var missionCounts = facts.ObjectiveCounts.ToDictionary();
                foreach (var slot in initial) { counts[new(previous.MissionId, slot)] = 1; missionCounts[slot] = 1; }
                facts = facts with { ObjectiveCounts = missionCounts };
            }
            var plan = engine.Plan(definition, new(account, character, new Dictionary<string, long>())
            { Native = facts }, previous, QuestOperation.Refresh).Plan;
            if (plan is null || plan.Next == previous.Status && initial.Count == 0) continue;
            var next = previous with { Status = plan.Next, Revision = checked(previous.Revision + 1) };
            states[previous.MissionId] = next; changed.Add(next);
        }
        var after = changed.Count == 0 ? tasks : tasks with { Progress = states, Objectives = counts };
        return new(source.State.Inventory, source.State.Profile, (changed, ReadMemorySnapshot(source.State.Profile, source.State.Inventory, after)))
        { Changed = changed.Count != 0, Quests = after };
    }

    internal CharacterAssetMutation<QuestEventCommit> PlanItemTransferMemory(CharacterAssetMutationContext source, long account,
        long character, uint npc, QuestItemTransfer selected)
    {
        var tasks = source.State.Quests; var previous = tasks.Progress.GetValueOrDefault(selected.MissionId);
        if (previous?.Status != QuestStatus.Active || previous.Revision != selected.Revision || npc != selected.NpcId || Check(selected.MissionId).Count != 0)
            throw new InvalidDataException("Stale or unqualified task item menu.");
        var definition = Definition(selected.MissionId);
        var instruction = definition.Scripts[QuestPhase.Objective].Instructions.SingleOrDefault(i => i.Slot == selected.Slot);
        var key = new QuestObjectiveKey(selected.MissionId, selected.Slot);
        if (instruction is null || !QuestItemTransfers.IsTransfer(instruction)
            || QuestItemTransfers.From(definition, instruction, previous.Revision) != selected || tasks.Objectives.GetValueOrDefault(key) != 0)
            throw new InvalidDataException("Task item selection differs from the authoritative objective.");
        var context = new QuestMemoryEffectsContext(character, source);
        if (selected.Kind != QuestItemTransferKind.Talk)
            effects.ApplyMemory(context, [new(selected.Kind == QuestItemTransferKind.Give ? QuestNativeEffects.ConsumeItem : QuestNativeEffects.GrantItem,
                instruction.Arguments.Skip(2).ToArray())]);
        var counts = context.Quests.Objectives.ToDictionary(); counts[key] = 1;
        context.Quests = context.Quests with { Objectives = counts };
        var plan = engine.Plan(definition, new(account, character, new Dictionary<string, long>())
            { Native = MemoryFacts(selected.MissionId, context.Profile, context.Inventory, context.Quests) }, previous, QuestOperation.Refresh).Plan
            ?? throw new InvalidDataException("Task item readiness could not be planned.");
        var current = previous with { Status = plan.Next, Revision = checked(previous.Revision + 1) };
        var states = context.Quests.Progress.ToDictionary(); states[current.MissionId] = current;
        context.Quests = context.Quests with { Progress = states };
        return new(context.Inventory, context.Profile, new(false, [current])
        { BeforeInventory = source.State.Inventory, Inventory = context.Inventory,
            ClientSnapshot = ReadMemorySnapshot(context.Profile, context.Inventory, context.Quests) }) { Quests = context.Quests };
    }

    internal CharacterAssetMutation<QuestEventCommit> PlanEventMemory(CharacterAssetMutationContext source, long account, long character,
        QuestObjectiveCredit credit, InventorySnapshot? inventory = null, CharacterInitialProfile? profile = null)
    {
        if (!Enum.IsDefined(credit.Kind) || credit.SourceId == Guid.Empty || credit.TemplateId == 0) throw new ArgumentException("Invalid authoritative task credit.");
        inventory ??= source.State.Inventory; profile ??= source.State.Profile;
        var tasks = source.State.Quests; var key = new QuestEventReceiptKey(credit.Kind, credit.SourceId);
        if (tasks.EventReceipts.TryGetValue(key, out var prior))
        {
            if (prior != credit.TemplateId) throw new InvalidDataException("Task source replay identity differs.");
            return new(inventory, profile, new(true, [])) { Changed = false };
        }
        var states = tasks.Progress.ToDictionary(); var counts = tasks.Objectives.ToDictionary(); var changed = new List<QuestProgress>();
        foreach (var previous in states.Values.Where(p => p.Status == QuestStatus.Active).ToArray())
        {
            var definition = Definition(previous.MissionId);
            if (Check(previous.MissionId).Count != 0) continue;
            var matched = QuestNativeRules.RegisteredObjectives(definition).Where(i => QuestNativeRules.Matches(definition, i, credit)).ToArray();
            var didChange = false;
            foreach (var instruction in matched)
            {
                var objective = new QuestObjectiveKey(previous.MissionId, instruction.Slot);
                var maximum = QuestNativeRules.EventTarget(instruction); var current = counts.GetValueOrDefault(objective);
                if (current >= maximum) continue;
                counts[objective] = checked(current + 1); didChange = true;
            }
            if (!didChange) continue;
            var nextTasks = tasks with { Progress = states, Objectives = counts };
            var plan = !NeedsEnchantFacts(previous.MissionId) || enchantFacts is { IsComplete: true }
                ? engine.Plan(definition, new(account, character, new Dictionary<string, long>())
                    { Native = MemoryFacts(previous.MissionId, profile, inventory, nextTasks) }, previous, QuestOperation.Refresh).Plan : null;
            var next = previous with { Status = plan?.Next ?? previous.Status, Revision = checked(previous.Revision + 1) };
            states[previous.MissionId] = next; changed.Add(next);
        }
        if (changed.Count == 0) return new(inventory, profile, new(false, [])) { Changed = false };
        var receipts = tasks.EventReceipts.ToDictionary(); receipts.Add(key, credit.TemplateId);
        var after = tasks with { Progress = states, Objectives = counts, EventReceipts = receipts, ReceiptOrder = [.. tasks.ReceiptOrder, key] };
        return new(inventory, profile, new(false, changed) { ClientSnapshot = ReadMemorySnapshot(profile, inventory, after) }) { Quests = after };
    }
}
