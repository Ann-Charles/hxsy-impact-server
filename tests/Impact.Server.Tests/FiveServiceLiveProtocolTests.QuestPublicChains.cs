using System.Text.Json;
using Impact.Game;
using Impact.Server.Domain;
using Impact.Server.Domain.Quests;
using Impact.Server.Persistence;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Protocol;

internal static partial class FiveServiceLiveProtocolTests
{
    private static object QuestPublicChainReplay(BusinessDatabaseTarget target, Character character,
        CharacterAssetSnapshot retained, ClientResourceCatalog resources, ClientQuestCatalog catalog,
        ClientItemCatalog items)
    {
        CharacterAssetMutationContext Context(CharacterAssetSnapshot state) => new(state,
            () => throw new InvalidDataException("Detached public-chain replay must not allocate persistent items."),
            () => throw new InvalidDataException("Detached public-chain replay must not allocate ground."), _ => false, _ => false);
        QuestDefinition Project(QuestDefinition source, Func<QuestInstruction, bool> match) => source with
        {
            FeatureRewards = [], CompletionItemCleanup = new("", [], null),
            Scripts = Enum.GetValues<QuestPhase>().ToDictionary(p => p,
                p => new QuestScript("", p == QuestPhase.Objective
                    ? source.Scripts[p].Instructions.Where(match).ToArray() : [], null))
        };
        CharacterAssetSnapshot Active(QuestDefinition definition) => retained with
        {
            Quests = CharacterQuestAssetState.Empty with
            { Progress = new Dictionary<uint, QuestProgress> { [definition.Id] = new(definition.Id, QuestStatus.Active, 1) } }
        };
        var definitions = catalog.GetAll();
        var talks = definitions.Where(d => d.Scripts[QuestPhase.Objective].Instructions
                .Any(i => i.Name == "NPCTalk" && i.Arguments.Count == 2))
            .Select(d => Project(d, i => i.Name == "NPCTalk" && i.Arguments.Count == 2)).ToDictionary(d => d.Id);
        var talkStore = new NativeQuestStore(target, talks.GetValueOrDefault, new QuestTransactionalEffects(),
            validateItemTransfer: catalog.ValidateItemTransfer);
        var talkSelections = 0;
        foreach (var definition in talks.Values)
        {
            Require(talkStore.Check(definition.Id).Count == 0, $"NPC/dialogue source family is blocked: {definition.Id}.");
            var state = Active(definition);
            foreach (var instruction in definition.Scripts[QuestPhase.Objective].Instructions)
            {
                var before = state;
                var selection = QuestItemTransfers.From(definition, instruction, state.Quests.Progress[definition.Id].Revision);
                Require(selection is { Kind: QuestItemTransferKind.Talk, ItemId: 0, Quantity: 0 }, "Talk acquired inventory semantics.");
                Reject(() => talkStore.PlanItemTransferMemory(Context(state), character.AccountId, character.Id, selection.NpcId + 1, selection));
                var mutation = talkStore.PlanItemTransferMemory(Context(state), character.AccountId, character.Id, selection.NpcId, selection);
                state = state with { Quests = mutation.Quests!, Profile = mutation.Profile, Inventory = mutation.Inventory };
                Require(ReferenceEquals(state.Inventory, before.Inventory) && state.Profile == before.Profile,
                    "Talk changed inventory/profile while crediting its original dialogue slot.");
                Reject(() => talkStore.PlanItemTransferMemory(Context(state), character.AccountId, character.Id, selection.NpcId, selection));
                var snapshot = NativeQuestSessionTests.ReadSnapshot(QuestPackets.Snapshot(mutation.Result.ClientSnapshot!));
                Require(snapshot.Goals.GetValueOrDefault(((ulong)definition.Id << 48) | (5UL << 32) | selection.NpcId) == 1,
                    "Explicit talk missed current native family5/NPC PMS publication.");
                talkSelections++;
            }
            Require(state.Quests.Progress[definition.Id].Status == QuestStatus.Ready, "Talk family final objective did not become Ready.");
        }

        var travels = definitions.Where(d => d.Scripts[QuestPhase.Objective].Instructions.Any(i => i.Name == "AreaTravel"))
            .Select(d => Project(d, i => i.Name == "AreaTravel")).ToDictionary(d => d.Id);
        var travelStore = new NativeQuestStore(target, travels.GetValueOrDefault, new QuestTransactionalEffects(),
            validateAreaTravel: catalog.Travel.Validate);
        var travelGoals = 0; var executableTravelGoals = 0; var travelGaps = new List<object>();
        var sceneEvents = new ClientQuestSceneEventCatalog(resources);
        foreach (var definition in travels.Values)
        {
            var diagnostics = travelStore.Check(definition.Id);
            if (diagnostics.Count != 0) { travelGaps.Add(new { definition.Id, diagnostics }); continue; }
            var state = Active(definition);
            foreach (var instruction in definition.Scripts[QuestPhase.Objective].Instructions)
            {
                var raw = QuestNativeRules.U(instruction.Arguments[0]); var map = raw / 100; var eventId = raw % 100;
                var gateway = sceneEvents.Gateways.Get(map).Gateways.First(g => g.EventId == eventId);
                Require(gateway.Contains(gateway.Center) && !gateway.Contains(gateway.Center with { X = gateway.Center.X + gateway.Radius + 1 }),
                    "Travel gateway spatial admission accepted an outside position.");
                // The component source is a real accepted position. Actual Map
                // gateway-production to Game is separately covered by wire replay.
                var eventGraph = sceneEvents.GetForMap(map, eventId);
                if (eventGraph.Graph is not null) executableTravelGoals++;
                else travelGaps.Add(new { definition.Id, map, eventId, eventGraph.Diagnostic,
                    Boundary = "AreaTravel credit is independent; canonical presentation graph remains unresolved and is not fabricated." });
                var result = travelStore.PlanTravelMemory(Context(state), character.AccountId, character.Id, map, eventId);
                state = state with { Quests = result.Quests! };
                Require(result.Changed && !travelStore.PlanTravelMemory(Context(state), character.AccountId, character.Id, map, eventId).Changed,
                    "Travel credit was absent or duplicated a completed objective slot.");
                var snapshot = NativeQuestSessionTests.ReadSnapshot(QuestPackets.Snapshot(result.Result.ClientSnapshot!));
                Require(snapshot.Goals.GetValueOrDefault(((ulong)definition.Id << 48) | (7UL << 32) | ClientQuestTravelCatalog.PmsTarget(raw)) == 1,
                    "Travel PMS used raw resource/geometry key instead of the current normalized family7 target.");
                travelGoals++;
            }
            Require(state.Quests.Progress[definition.Id].Status == QuestStatus.Ready, "Travel final objective did not become Ready.");
        }
        Require(travelGoals >= 3 && talks.Count >= 2, "Current requested public objective families were not exercised.");
        var rewardCatalog = new ClientQuestRewardItemCatalog(resources, items.GetItem);
        var mallRewards = definitions.SelectMany(d => d.Scripts[QuestPhase.RewardAction].Instructions
                .Where(i => i.Name == "RewardItem").Select(i => QuestNativeRules.U(i.Arguments[0])))
            .Distinct().Where(id => resources.GetByClientId("C_ItemMall.ini", id).Count != 0).ToArray();
        var mallQualified = new List<uint>(); var mallGaps = new List<object>();
        foreach (var id in mallRewards)
        {
            if (rewardCatalog.Validate(id) is { } error) { mallGaps.Add(new { id, error }); continue; }
            var item = rewardCatalog.Create(id);
            Require(item.TemplateId == id && item.Quantity == 1 && item.CharacterId == 0,
                "Mall reward prototype lost its canonical identity or preassigned an owner.");
            mallQualified.Add(id);
        }
        Require(mallQualified.Contains(40983), "The holy-city expansion bag is still blocked by its canonical mall source.");
        var temporary = TemporaryQuestSkillReplay(character, retained, resources);
        return new { Boundary = "Read-only real role; detached production component replay. No live gameplay or PG write.",
            TalkMissions = talks.Count, TalkSelections = talkSelections, TravelMissions = travels.Count, TravelGoals = travelGoals,
            ExecutableTravelGoals = executableTravelGoals, TravelGaps = travelGaps,
            MallRewards = mallRewards, MallQualified = mallQualified, MallGaps = mallGaps, Temporary = temporary };

        static void Reject(Action action)
        { try { action(); } catch (InvalidDataException) { return; } throw new InvalidDataException("Unqualified/replayed NPC talk was accepted."); }
    }

    private static object TemporaryQuestSkillReplay(Character character, CharacterAssetSnapshot retained, ClientResourceCatalog resources)
    {
        var effects = new CurrentSkillEffectCatalog(resources); var catalog = new ClientTemporarySkillCatalog(resources);
        var definitions = resources.GetAll("C_Enchant.ini").Where(row => new[] { 9, 16, 23, 30 }.Any(index => row.Fields[index] == "2301"))
            .Select(row => effects.Programs.GetDefinition(row.ClientId!.Value).Definition)
            .Where(d => d?.Macros.Any(m => m.Kind == 2301) == true).ToArray();
        var qualified = definitions.Select(d => effects.Programs.Get(d!.EffectId)).Where(p => p.Program is { Gaps.Count: 0 }).Select(p => p.Program!).ToArray();
        Require(qualified.Any(p => p.Definition.EffectId == 113223), "The current farewell teaching effect is not compiled.");
        foreach (var program in qualified)
        {
            var projected = catalog.Project(new(true, new Dictionary<uint, ushort> { [program.Definition.EffectId] = 2 }));
            Require(projected.Keys.Order().SequenceEqual(program.GrantedSkills.Order()) && projected.Values.All(v => v == 1),
                "Temporary source stack count incorrectly scaled the learned skill value.");
        }
        var grant = qualified.Single(p => p.Definition.EffectId == 113223);
        var clock = new QuestPrefaceClock();
        var world = new SharedSceneInstance(new("S002"), [], clock); world.UseScheduledSnapshots();
        var lease = world.RegisterPlayer(checked((uint)character.Id), character.Id,
            new(10, 10), retained.Profile.CurrentHp, retained.Profile.MaxHp, retained.Profile.Level, initializingMapActor: true);
        world.MarkMapPlayerReady(lease);
        var owner = new CombatEffectEntity(lease.ActorId, lease.Token);
        var runtime = new CandidateCombatEffectRuntime(id => effects.Programs.Get(id), (_, _, _) => null, _ => 0);
        Require(world.TryPrepareSpellParticipants(lease, runtime, out _), "Temporary source owner registration failed.");
        // No Buff binding is supplied: skill lifecycle must still publish its
        // dirty source because the committed effect graph owns the grant.
        var application = runtime.PrepareBatch([new(grant.Definition.EffectId, owner, owner, 1, 1, 10)], TimeSpan.Zero);
        Require(world.TryCommitCombatEffectState(application) && world.HasMapSkillSourceChanges(lease)
            && world.ReadMapTemporarySkills(lease).Keys.Order().SequenceEqual(grant.GrantedSkills.Order()),
            "A committed grant without native Buff presentation lost skill ownership/publication.");
        var aborted = world.TryReserveMapAction(Guid.NewGuid(), lease, [])!;
        aborted.Inspect(() => { world.CaptureMapSkillSourceChanges(lease, aborted); return true; }); aborted.AbortBeforeCommit();
        Require(world.HasMapSkillSourceChanges(lease), "Aborted common publication consumed the skill dirty source.");
        var first = world.TryReserveMapAction(Guid.NewGuid(), lease, [])!;
        first.Inspect(() => { world.CaptureMapSkillSourceChanges(lease, first); return true; });
        Require(first.Install(() => world.TryCommitCombatEffectState(runtime.PrepareRemoval(owner, [grant.Definition.EffectId]))),
            "Temporary source removal failed inside its retained common cut.");
        first.ConfirmCompletion();
        Require(world.HasMapSkillSourceChanges(lease) && world.ReadMapTemporarySkills(lease).Count == 0,
            "An older common completion cleared a newer removal source or retained its skill.");
        var last = world.TryReserveMapAction(Guid.NewGuid(), lease, [])!;
        last.Inspect(() => { world.CaptureMapSkillSourceChanges(lease, last); return true; }); last.Install(() => true); last.ConfirmCompletion();
        Require(!world.HasMapSkillSourceChanges(lease), "Exactly completed current skill publication retained its dirty source.");
        Require(world.TryCommitCombatEffectState(runtime.PrepareBatch([new(grant.Definition.EffectId, owner, owner, 1, 1, 10)], TimeSpan.Zero)),
            "Finite temporary grant failed.");
        clock.Advance(TimeSpan.FromSeconds(2)); world.AdvanceScheduledFrame();
        Require(world.ReadMapTemporarySkills(lease).Count == 0 && world.HasMapSkillSourceChanges(lease),
            "Natural effect expiry retained its granted skills or omitted publication.");
        world.UnregisterPlayer(lease);
        Require(!world.HasMapSkillSourceChanges(lease), "Retired actor retained a skill publication source.");
        var skill = grant.GrantedSkills.First();
        var permanent = new Dictionary<ushort, ushort> { [skill] = 5 };
        var temporary = new Dictionary<ushort, ushort> { [skill] = 1 };
        var bars = retained.Quests.Hotbars;
        Require(GameMapBridge.PrepareTemporarySkillPublication(temporary, permanent, new Dictionary<ushort, ushort>(), bars).Count == 0,
            "Temporary withdrawal removed a permanent learned source.");
        var disabled = new Dictionary<ushort, ushort> { [skill] = 0 };
        var restore = GameMapBridge.PrepareTemporarySkillPublication(new Dictionary<ushort, ushort>(), disabled, temporary, bars);
        Require(restore.Any(f => BitConverter.ToUInt16(f) == PlayerSkillRegistrationPackets.ValuesMessage),
            "A zero permanent registration masked a positive temporary source.");
        var withdraw = GameMapBridge.PrepareTemporarySkillPublication(temporary, disabled, new Dictionary<ushort, ushort>(), bars);
        Require(withdraw.Any(f => BitConverter.ToUInt16(f) == PlayerSkillRegistrationPackets.LearnedSetMessage),
            "Final temporary withdrawal retained a disabled learned registration.");
        var resync = GameMapBridge.PrepareTemporarySkillPublication(temporary, new Dictionary<ushort, ushort>(), temporary, bars, true);
        var learned = resync.Single(f => BitConverter.ToUInt16(f) == PlayerSkillRegistrationPackets.LearnedSetMessage);
        Require(learned.AsSpan(learned.Length - (HotbarPackets.Initial(bars).Length - 2)).SequenceEqual(HotbarPackets.Initial(bars).AsSpan(2)),
            "Temporary skill reconciliation overwrote the role's actual hotbars.");
        return new { Definitions = definitions.Length, CompleteGraphs = qualified.Length, TestedEffect = grant.Definition.EffectId,
            Skills = grant.GrantedSkills, NaturalExpiry = true, DirtySettlement = true, PermanentOverlap = true, Hotbars = true };
    }
}
