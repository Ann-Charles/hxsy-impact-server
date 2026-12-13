using Impact.Server.Domain;
using Impact.Server.Domain.Quests;
using Impact.Server.Persistence;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Protocol;
using Impact.Map.Runtime;

namespace Impact.Server.Hosting;

internal sealed record GameQuestWindow(uint MissionId, ushort State, uint ActorId, uint BiologyId,
    SceneNpcInteractionContext? Authority = null);
internal sealed record GameQuestBusinessSession(GameQuestWindow? Window = null,
    NpcDialogueContext? Menu = null, NpcShopContext? ShopContext = null,
    SceneNpcInteractionContext? BankContext = null)
{
    internal uint NextTargetActorId => Menu?.ActorId ?? Window?.ActorId ?? ShopContext?.ActorId ?? BankContext?.ActorId ?? 0;
}
internal sealed record GameQuestSceneFacts(Guid SourceId, uint PlayerActorId, uint CurrentHp,
    uint CurrentMaxHp, ushort Level, float Fury, SceneKnownEnchantState Enchants,
    SharedSceneActor? TalkingTarget, SceneNpcInteractionContext? Npc)
{
    public long CapturedUtcMs { get; init; }
    public double ExperienceBonus { get; init; }
    public IReadOnlyDictionary<ushort, ushort> RegisteredSkills { get; init; } = new Dictionary<ushort, ushort>();
    internal static GameQuestSceneFacts Capture(MapGameBusinessRequest source, MapGameNpcFact? npc,
        IReadOnlyDictionary<ushort, ushort> skills) => new(source.OperationId, source.Binding.Actor.ActorId,
            source.Facts.CurrentHp, source.Facts.MaxHp, source.Facts.Level, source.Facts.FuryPercent,
            source.Facts.Enchants, npc?.Actor, npc?.Authority)
        { CapturedUtcMs = source.Facts.CapturedUtcMs, RegisteredSkills = skills, ExperienceBonus = source.Facts.QuestExperienceBonus };
}
internal sealed record GameQuestBusinessResult(GameQuestBusinessSession NextSession, byte[][] Frames,
    SceneNpcInteractionContext? NpcAuthority = null)
{
    public IReadOnlyList<uint> RemoveEffects { get; init; } = [];
    public IReadOnlyList<QuestSceneAssetEvent> SceneEvents { get; init; } = [];
    public IReadOnlyList<QuestSceneTransferAsset> SceneTransfers { get; init; } = [];
}

// Pure proposal against one immutable role source and authenticated Map facts.
// The caller adopts session capabilities and frames after both common owners
// complete; no coordinator reentry, SQL query or live scene operation occurs here.
internal sealed class GameQuestBusiness(QuestSessionServices services, ClientNpcInteractionCatalog npcCatalog,
    InventoryStore inventory, ClientSkillCatalog? skills = null)
{
    internal static bool Handles(ushort message) => message is QuestPackets.OperationMessage
        or NpcInteractionPackets.InteractMessage or NpcInteractionPackets.SelectMessage or QuestTeachingPackets.CompleteRequest;

    internal static byte[][] PrepareChanges(QuestEventCommit? credit) => credit?.ClientSnapshot is { } snapshot
        ? ProgressFrames(snapshot, credit.Progress.Select(p => p.MissionId)).ToArray() : [];

    internal static byte[][] PrepareRefresh(CharacterAssetSnapshot before, QuestClientSnapshot snapshot)
    {
        var completed = checked((ushort)snapshot.Progress.Count(value => value.Status == QuestStatus.Completed));
        // S18443 also replaces native trace preferences. Live updates must use
        // S13039, including newly disabled alternatives and changed held-item goals.
        return [.. snapshot.Progress.Where(value => before.Quests.Progress.GetValueOrDefault(value.MissionId) != value)
                .OrderBy(value => value.MissionId).Select(value => QuestPackets.Progress(value, completed)),
            .. snapshot.DisabledMissions.Except(before.Profile.QuestDisabledMissions).Order()
                .Select(value => QuestPackets.Disabled(value, completed)),
            .. snapshot.MonsterGoals.Select(value => QuestPackets.MonsterGoal(value.MissionId, value.MonsterId, value.Count, completed)),
            .. snapshot.InventoryGoals.Select(value => QuestPackets.InventoryGoal(value, completed))];
    }

    // Reentry restores the complete history before notifying the now-created
    // quest UI, using the same immutable Game owner image for every frame.
    internal static byte[][] PrepareInitialization(NativeQuestStore store, CharacterAssetSnapshot state)
    {
        var snapshot = store.ReadMemorySnapshot(state.Profile, state.Inventory, state.Quests);
        return [QuestPackets.Snapshot(snapshot), .. ProgressFrames(snapshot, snapshot.Progress.Select(p => p.MissionId))];
    }

    internal CharacterAssetMutation<GameQuestBusinessResult> Plan(CharacterAssetMutationContext source,
        Character character, GameQuestBusinessSession session, ushort message, PacketReader reader, GameQuestSceneFacts facts)
    {
        if (facts.SourceId == Guid.Empty || facts.PlayerActorId == 0 || facts.CurrentHp == 0
            || facts.Level != source.State.Profile.Level || facts.CapturedUtcMs < 0)
            throw new InvalidDataException("Quest operation requires the current live Map actor and role level.");
        var store = services.Create(new(facts.Fury, 0, 0, 0, 0, 0)).WithEnchantFacts(facts.Enchants);
        return message switch
        {
            QuestTeachingPackets.CompleteRequest => PlanTeaching(source, character, session, QuestTeachingPackets.ReadCompletion(reader), store),
            QuestPackets.OperationMessage => PlanOperation(source, character, session, QuestPackets.ReadOperation(reader), facts, store),
            NpcInteractionPackets.InteractMessage => PlanInteract(source, character, session, NpcInteractionPackets.ReadActor(reader), facts, store),
            NpcInteractionPackets.SelectMessage => PlanSelect(source, character, session, NpcInteractionPackets.ReadSelection(reader), facts, store),
            _ => throw new InvalidDataException("Unknown Game quest/NPC family.")
        };
    }

    private static CharacterAssetMutation<GameQuestBusinessResult> PlanTeaching(CharacterAssetMutationContext source,
        Character character, GameQuestBusinessSession session, ushort teaching, NativeQuestStore store)
    {
        var proposal = store.PlanTeachingMemory(source, character.AccountId, character.Id, teaching);
        return new(proposal.Inventory, proposal.Profile, new(session, PrepareChanges(proposal.Result)))
            { Changed = proposal.Changed, Quests = proposal.Quests };
    }

    private CharacterAssetMutation<GameQuestBusinessResult> PlanInteract(CharacterAssetMutationContext source,
        Character character, GameQuestBusinessSession session, uint actor, GameQuestSceneFacts facts, NativeQuestStore store)
    {
        if (actor == 0)
            return NoChange(source, session with { Menu = null, ShopContext = null, BankContext = null },
                session.Window is null ? [NpcInteractionPackets.CloseDialogue()] : []);
        RequireNpc(facts, actor, null);
        var npc = facts.TalkingTarget!;
        var refreshed = store.PlanRefreshMemory(source, character.AccountId, character.Id);
        var observed = source with { State = source.State with { Quests = refreshed.Quests ?? source.State.Quests } };
        var credit = store.PlanEventMemory(observed, character.AccountId, character.Id,
            new(QuestObjectiveEventKind.NpcTalk, facts.SourceId, npc.BiologyId));
        var after = observed.State with { Quests = credit.Quests ?? observed.State.Quests };
        var next = new GameQuestBusinessSession();
        var transfers = store.GetItemTransfersMemory(after, npc.BiologyId);
        // One eligible task step enters the native rich dialogue immediately.
        // Multiple eligible steps remain an explicit choice; never pick a mission by ID.
        if (transfers.Count == 1)
            return PlanItemTransfer(source with { State = after }, character, next, transfers[0], facts, store,
                refreshed.Result.Changed.Concat(credit.Result.Progress).Select(p => p.MissionId), refreshed.Changed || credit.Changed);
        var frames = ProgressFrames(store.ReadMemorySnapshot(after.Profile, after.Inventory, after.Quests),
            refreshed.Result.Changed.Concat(credit.Result.Progress).Select(p => p.MissionId));
        if (transfers.Count > 1)
        {
            var dialogue = npcCatalog.GetDialogue(npc.BiologyId)
                ?? throw new InvalidDataException($"NPC={npc.BiologyId}: canonical task item dialogue is unavailable.");
            if (transfers.Count + dialogue.Options.Count > 30)
                throw new InvalidDataException($"NPC={npc.BiologyId}: native task item menu capacity exceeded.");
            var options = transfers.Select(t => new NpcDialogueOption(uint.MaxValue, NpcDialogueActionKind.QuestItemTransfer, t.DialogueId)
            { QuestTransfer = t, MenuText = services.Catalog.Get(t.MissionId)!.Name }).Concat(dialogue.Options).ToArray();
            next = next with { Menu = new(actor, dialogue with { Options = options }) { Authority = facts.Npc } };
            frames.Add(NpcInteractionPackets.Dialogue(npc.BiologyId, dialogue.GreetingDialogueId, options));
        }
        else if (TryOffer(after, character, npc, facts.Npc!, store) is { } window)
        {
            next = next with { Window = window };
            frames.Add(QuestPackets.Window(window.State, window.MissionId, window.BiologyId));
        }
        else if (npcCatalog.IsBankNpc(npc.BiologyId))
        {
            after = after with { Inventory = CharacterBankInventory.Ensure(after.Inventory) };
            next = next with { BankContext = facts.Npc };
            frames.Add(BankPackets.State(after.Inventory, inventory.GetDefinition));
            frames.Add(BankPackets.Open(actor));
        }
        else if (npcCatalog.IsTransportNpc(npc.BiologyId))
            frames.Add(TransportPackets.Open(npcCatalog.Transport.UnlockedMapIds, actor));
        else if (npcCatalog.GetDialogue(npc.BiologyId) is { } dialogue)
        {
            next = next with { Menu = new(actor, dialogue) { Authority = facts.Npc } };
            frames.Add(NpcInteractionPackets.Dialogue(npc.BiologyId, dialogue.GreetingDialogueId, dialogue.Options));
        }
        else frames.Add(NpcInteractionPackets.CloseDialogue());
        return new(after.Inventory, after.Profile, new(next, frames.ToArray(), facts.Npc))
        { Changed = refreshed.Changed || credit.Changed || !source.State.Inventory.Containers.SequenceEqual(after.Inventory.Containers), Quests = after.Quests };
    }

    private CharacterAssetMutation<GameQuestBusinessResult> PlanSelect(CharacterAssetMutationContext source,
        Character character, GameQuestBusinessSession session, ushort index, GameQuestSceneFacts facts, NativeQuestStore store)
    {
        var menu = session.Menu;
        var next = session with { Menu = null, ShopContext = null, BankContext = null };
        if (index == ushort.MaxValue || menu is null || index >= menu.Definition.Options.Count)
            return NoChange(source, next, session.Window is null ? [NpcInteractionPackets.CloseDialogue()] : []);
        RequireNpc(facts, menu.ActorId, menu.Definition.BiologyId);
        if (menu.Authority != facts.Npc)
            throw new InvalidDataException("NPC menu incarnation/scene/lease changed before selection.");
        var option = menu.Definition.Options[index];
        if (option.Kind == NpcDialogueActionKind.QuestItemTransfer)
        {
            var transfer = option.QuestTransfer ?? throw new InvalidDataException("Task menu transfer value is missing.");
            return PlanItemTransfer(source, character, next, transfer, facts, store, [], false);
        }
        if (option.Kind == NpcDialogueActionKind.Shop)
        {
            var authority = facts.Npc!;
            var shop = new NpcShopContext(authority.ActorId, authority.BiologyId, authority.Incarnation,
                authority.PlayerLease, authority.Scene, option.StoreId, option.ShopType);
            return NoChange(source, next with { ShopContext = shop },
                [NpcInteractionPackets.CloseDialogue(), NpcInteractionPackets.EnterShop(menu.Definition.BiologyId, option)], authority);
        }
        if (option.Kind != NpcDialogueActionKind.Talk) throw new InvalidDataException("Unqualified NPC option family.");
        return NoChange(source, next, [NpcInteractionPackets.Dialogue(menu.Definition.BiologyId, option.NextDialogueId, [])], facts.Npc);
    }

    private CharacterAssetMutation<GameQuestBusinessResult> PlanItemTransfer(CharacterAssetMutationContext source,
        Character character, GameQuestBusinessSession next, QuestItemTransfer transfer, GameQuestSceneFacts facts,
        NativeQuestStore store, IEnumerable<uint> changedMissions, bool changedBefore)
    {
        var planned = store.PlanItemTransferMemory(source, character.AccountId, character.Id, facts.Npc!.BiologyId, transfer);
        var snapshot = planned.Result.ClientSnapshot ?? throw new InvalidDataException("Task item proposal snapshot is missing.");
        var frames = InventoryStatePublisher.Prepare(source.State.Inventory, planned.Inventory, inventory.GetDefinition).ToList();
        frames.AddRange(ProgressFrames(snapshot, changedMissions.Concat(planned.Result.Progress.Select(p => p.MissionId))));
        frames.Add(NpcInteractionPackets.Dialogue(transfer.NpcId, transfer.DialogueId, []));
        return new(planned.Inventory, planned.Profile, new(next, frames.ToArray(), facts.Npc))
        { Changed = changedBefore || planned.Changed, Quests = planned.Quests, Location = planned.Location };
    }

    private CharacterAssetMutation<GameQuestBusinessResult> PlanOperation(CharacterAssetMutationContext source,
        Character character, GameQuestBusinessSession session, QuestWindowRequest request, GameQuestSceneFacts facts, NativeQuestStore store)
    {
        if (request.Argument != uint.MaxValue) throw new InvalidDataException("Task choice/share arguments are not mapped.");
        if (request.WindowState == 5)
        {
            // Current MissionLogWnd confirm140C99670 calls14038CF20(id,5,-1)
            // directly; abandoning has no NPC or matching task-card window.
            var before = store.ReadMemorySnapshot(source.State.Profile, source.State.Inventory, source.State.Quests);
            var abandoned = store.PlanAbandonMemory(source, character.AccountId, character.Id, request.MissionId);
            var done = checked((ushort)abandoned.Result.Snapshot.Progress.Count(value => value.Status == QuestStatus.Completed));
            var abandonFrames = InventoryStatePublisher.Prepare(source.State.Inventory, abandoned.Inventory, inventory.GetDefinition).ToList();
            abandonFrames.AddRange(before.MonsterGoals.Where(value => value.MissionId == request.MissionId)
                .Select(value => QuestPackets.MonsterGoal(value.MissionId, value.MonsterId, 0, done)));
            abandonFrames.AddRange(before.InventoryGoals.Where(value => value.MissionId == request.MissionId)
                .Select(value => QuestPackets.InventoryGoal(value with { Count = 0 }, done)));
            abandonFrames.Add(QuestPackets.Unaccepted(request.MissionId, done));
            abandonFrames.AddRange(abandoned.Result.ReopenedMissions.Select(id => QuestPackets.Unaccepted(id, done)));
            var abandonSession = session with
            {
                Window = session.Window?.MissionId == request.MissionId ? null : session.Window,
                Menu = session.Menu?.Definition.Options.Any(value => value.QuestTransfer?.MissionId == request.MissionId) == true
                    ? null : session.Menu
            };
            return new(abandoned.Inventory, abandoned.Profile, new(abandonSession, abandonFrames.ToArray()) { RemoveEffects = abandoned.Result.RemoveEffects })
            { Changed = abandoned.Changed, Quests = abandoned.Quests };
        }
        var diagnostics = store.Check(request.MissionId);
        if (diagnostics.Count != 0) throw new InvalidDataException($"mission={request.MissionId}: "
            + string.Join("; ", diagnostics.Select(d => $"{d.Name}: {d.Reason}")));
        if (request.WindowState == 9)
        {
            var previous = source.State.Quests.Progress.GetValueOrDefault(request.MissionId);
            if (previous?.Status == QuestStatus.Completed)
                throw new InvalidDataException($"mission={request.MissionId}; status={previous.Status}; revision={previous.Revision}: task already delivered.");
            if (previous is null)
            {
                var acceptance = store.PreviewAcceptanceMemory(source.State, character.AccountId, character.Id, request.MissionId);
                if (!acceptance.Success)
                    throw new InvalidDataException($"mission={request.MissionId}; status=unaccepted: {acceptance.Rejection}");
            }
            var window = new GameQuestWindow(request.MissionId, previous is null ? (ushort)1 : (ushort)3, 0, 0);
            return NoChange(source, session with { Window = window, Menu = null, ShopContext = null, BankContext = null },
                [QuestPackets.Window(window.State, request.MissionId, 0)]);
        }
        var opened = session.Window;
        if (opened is null || opened.MissionId != request.MissionId || opened.State != request.WindowState
            || request.WindowState is not (1 or 2 or 3))
            throw new InvalidDataException($"No matching Game-opened task window (requested={request.MissionId}:{request.WindowState}, opened={opened?.MissionId}:{opened?.State}).");
        // The active-task information window has a native "done" button too.
        // Acknowledging it closes that exact window; it grants no quest credit.
        if (request.WindowState == 3)
            return NoChange(source, session with { Window = null }, [QuestPackets.Window(4, request.MissionId, opened.BiologyId)]);
        if (opened.ActorId != 0)
        {
            RequireNpc(facts, opened.ActorId, opened.BiologyId);
            if (opened.Authority != facts.Npc) throw new InvalidDataException("Task NPC incarnation changed.");
        }
        if (request.WindowState == 2 && opened.ActorId == 0)
            throw new InvalidDataException("Task turn-in requires a verified nearby NPC.");
        var operation = request.WindowState == 1 ? QuestOperation.Accept : QuestOperation.TurnIn;
        var proposal = store.PlanOperationMemory(source, character.AccountId, character.Id, request.MissionId, operation,
            refreshBeforeTurnIn: true, projectLive: (profile, _) => profile with { CurrentHp = Math.Min(facts.CurrentHp, profile.MaxHp) },
            experienceBonus: facts.ExperienceBonus, sourceIdentity: facts.SourceId, capturedUtcMs: facts.CapturedUtcMs);
        var committed = proposal.Result;
        if (!committed.Commit.Planning.Success) throw new InvalidDataException(committed.Commit.Planning.Rejection ?? "Task proposal refused.");
        if (operation == QuestOperation.Accept)
        {
            var grantedProfile = services.Catalog.GrantAcceptedUtilityAbilities(proposal.Profile, request.MissionId);
            if (grantedProfile != proposal.Profile)
                proposal = proposal with { Profile = grantedProfile, Changed = true };
        }
        var snapshot = committed.ClientSnapshot ?? throw new InvalidDataException("Task proposal snapshot is missing.");
        var frames = new List<byte[]>();
        if (operation == QuestOperation.TurnIn) frames.Add(QuestPackets.Window(4, request.MissionId, opened.BiologyId));
        var sink = new GameBusinessFrameCollector();
        InventoryStatePublisher.PublishAsync(sink, source.State.Inventory, proposal.Inventory, inventory.GetDefinition,
            CancellationToken.None).GetAwaiter().GetResult();
        if (committed.Hotbars is { } bars) sink.SendAsync(HotbarPackets.Initial(bars), CancellationToken.None).GetAwaiter().GetResult();
        if (operation == QuestOperation.TurnIn)
        {
            CurrencyStatePublisher.PublishChangesAsync(sink, source.State.Profile.ExtendedProperties, proposal.Profile.ExtendedProperties,
                CancellationToken.None, refreshKeys: [1]).GetAwaiter().GetResult();
            var abilities = skills?.GetLevelAbilities(committed.Profile!, facts.RegisteredSkills) ?? [];
            var fresh = abilities.Where(a => !facts.RegisteredSkills.TryGetValue(a.SkillId, out var value) || value == 0).ToArray();
            var changed = abilities.Where(a => facts.RegisteredSkills.TryGetValue(a.SkillId, out var value)
                && value != 0 && value != a.RawValue).ToArray();
            PlayerProgressPublisher.PublishAsync(sink, facts.PlayerActorId, checked((uint)character.Id),
                source.State.Profile, committed.Profile!, CancellationToken.None, abilities: fresh, updatedAbilities: changed).GetAwaiter().GetResult();
            PlayerNotificationPublisher.ExperienceAsync(sink, committed.ExperienceRewards, CancellationToken.None).GetAwaiter().GetResult();
        }
        // Native accepted trace creation reads the current main-bag quantity
        // once to show quest-use slots. Publish grants before creating that UI.
        frames.AddRange(sink.Frames);
        frames.AddRange(PrepareRefresh(source.State, snapshot));
        var next = session with { Window = null, Menu = null, ShopContext = null, BankContext = null };
        if (facts.TalkingTarget is { } npc && proposal.Quests is { } quests)
        {
            var after = source.State with { Inventory = proposal.Inventory, Profile = proposal.Profile, Quests = quests };
            if (TryOffer(after, character, npc, facts.Npc!, store) is { } window)
            { next = next with { Window = window }; frames.Add(QuestPackets.Window(window.State, window.MissionId, window.BiologyId)); }
        }
        return new(proposal.Inventory, proposal.Profile, new(next, frames.ToArray(), opened.Authority)
        {
            RemoveEffects = committed.RemoveEffects,
            SceneEvents = (proposal.Quests?.SceneEvents.Values ?? []).Where(e => !source.State.Quests.SceneEvents.ContainsKey(e.Key)).ToArray(),
            SceneTransfers = (proposal.Quests?.SceneTransfers ?? []).Where(t => !source.State.Quests.SceneTransfers.Any(old => old.Identity == t.Identity)).ToArray()
        }) { Changed = proposal.Changed, Quests = proposal.Quests, Location = proposal.Location };
    }

    private GameQuestWindow? TryOffer(CharacterAssetSnapshot source, Character character, SharedSceneActor npc,
        SceneNpcInteractionContext authority, NativeQuestStore store)
    {
        foreach (var definition in services.SupportedAtNpc(npc.BiologyId)
            .OrderBy(d => source.Quests.Progress.GetValueOrDefault(d.Id)?.Status == QuestStatus.Ready ? 0
                : source.Quests.Progress.ContainsKey(d.Id) ? 1 : 2).ThenBy(d => d.Id))
        {
            var progress = source.Quests.Progress.GetValueOrDefault(definition.Id);
            if (progress?.Status == QuestStatus.Completed || progress is null && definition.StartNpcId != npc.BiologyId
                || progress is not null && definition.FinishNpcId != npc.BiologyId) continue;
            if (progress is null && !store.PreviewAcceptanceMemory(source, character.AccountId, character.Id, definition.Id).Success) continue;
            return new(definition.Id, progress is null ? (ushort)1 : progress.Status == QuestStatus.Ready ? (ushort)2 : (ushort)3,
                npc.ActorId, npc.BiologyId, authority);
        }
        return null;
    }

    private static void RequireNpc(GameQuestSceneFacts facts, uint actor, uint? biology)
    {
        if (facts.TalkingTarget is not { } npc || facts.Npc is not { } identity || npc.ActorId != actor
            || identity.ActorId != actor || npc.BiologyId != identity.BiologyId || identity.Incarnation == Guid.Empty
            || biology is { } expected && npc.BiologyId != expected || !npc.IsAlive || npc.IsOffensiveTarget)
            throw new InvalidDataException("Current visible nearby friendly NPC with the original incarnation is required.");
    }
    private static CharacterAssetMutation<GameQuestBusinessResult> NoChange(CharacterAssetMutationContext source,
        GameQuestBusinessSession session, byte[][] frames, SceneNpcInteractionContext? npc = null)
        => new(source.State.Inventory, source.State.Profile, new(session, frames, npc)) { Changed = false };

    private static List<byte[]> ProgressFrames(QuestClientSnapshot snapshot, IEnumerable<uint> changed)
    {
        var done = checked((ushort)snapshot.Progress.Count(p => p.Status == QuestStatus.Completed));
        var frames = new List<byte[]>();
        foreach (var task in snapshot.Progress.Where(p => changed.Contains(p.MissionId)).OrderBy(p => p.MissionId))
        {
            frames.Add(QuestPackets.Progress(task, done));
            if (task.Status is not (QuestStatus.Active or QuestStatus.Ready)) continue;
            frames.AddRange(snapshot.MonsterGoals.Where(g => g.MissionId == task.MissionId)
                .Select(g => QuestPackets.MonsterGoal(task.MissionId, g.MonsterId, g.Count, done)));
            frames.AddRange(snapshot.InventoryGoals.Where(g => g.MissionId == task.MissionId)
                .Select(g => QuestPackets.InventoryGoal(g, done)));
        }
        return frames;
    }
}
