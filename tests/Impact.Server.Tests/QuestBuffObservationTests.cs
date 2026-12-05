using System.Globalization;
using Impact.Server.Domain;
using Impact.Server.Domain.Quests;
using Impact.Server.Hosting;
using Impact.Server.Persistence;
using Impact.Server.Persistence.ClientData;

internal static class QuestBuffObservationTests
{
    public static Task Run()
    {
        var resources = new ClientResourceCatalog("work/runtime/sqlite/impact_client_18_0_1_58.db",
            PlayerCombatCacheSnapshot.ClientSha256, "0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388");
        using var directory = new SqliteTestDirectory("quest-buff-observer");
        var path = Path.Combine(directory.Path, "business.db");
        var characters = new CharacterStore(path); characters.Initialize();
        var account = characters.GetOrCreateLocalAccount("buff-goal-owner");
        var character = characters.Create(account, 0, "Buff目标观察", 4, new byte[32]);
        new CharacterProgressStore(path).GetOrCreate(character);
        var inventory = new InventoryStore(path, id => id == 1235 ? new(id, 10, 0, null, false, "Fixture") : null);
        inventory.EnsureInitial(account, character.Id, "buff-goals", [new(0, 1)], [new(0, 0, 1235, 10)]);
        var effects = QuestTransactionalEffects.ForInventoryRewards(inventory);
        var missions = Enumerable.Range(1, 4).ToDictionary(n => (uint)n, n => Mission((uint)n, n, 1));
        missions[5] = Mission(5, 3, 0);
        missions[6] = Mission(6, 1, 1, recycle: 1);
        missions[7] = Mission(7, 1, 1, effect: uint.MaxValue);
        missions[8] = Mission(8, 1, 1, reward: "#:RewardGold 1 10:RewardItem 1235 1");
        missions[9] = Mission(9, 1, 1, extraGoal: ":MonsterTreasureGot 40323 100 1235 20");
        var qualifier = new ClientQuestBuffCatalog(resources);
        Require(qualifier.Validate(43713) is null && qualifier.Validate(45134) is null && qualifier.Validate(uint.MaxValue) is not null,
            "Qualified control/movement producers or missing current effect were misqualified.");
        var store = new NativeQuestStore(path, missions.GetValueOrDefault, effects, validateObservedBuff: qualifier.Validate);
        NativeQuestStore Observed(ushort? count, bool complete = true) => store.WithEnchantFacts(new(complete,
            count is { } n ? new Dictionary<uint, ushort> { [43713] = n } : new Dictionary<uint, ushort>()));
        Require(!store.PreviewAcceptance(account, character.Id, 1).Success,
            "Absent authoritative facts admitted a Buff goal.");
        Expect<InvalidDataException>(() => store.Execute(account, character.Id, 1, QuestOperation.Accept));
        Require(store.Get(account, character.Id, 1) is null, "Unknown facts retained a staged acceptance.");
        for (uint id = 1; id <= 4; id++)
        {
            var result = Observed(0).Execute(account, character.Id, id, QuestOperation.Accept);
            Require(result.Progress?.Status == (id is 2 or 4 ? QuestStatus.Ready : QuestStatus.Active),
                "Buff comparator did not match the zero-count baseline.");
        }
        Require(Observed(1).RefreshActive(account, character.Id).Count == 3
            && store.Get(account, character.Id, 1)?.Status == QuestStatus.Ready
            && store.Get(account, character.Id, 3)?.Status == QuestStatus.Ready
            && store.Get(account, character.Id, 4)?.Status == QuestStatus.Active,
            "Added Buff did not update >=, == and != together.");
        Require(Observed(2).RefreshActive(account, character.Id).Count == 3
            && store.Get(account, character.Id, 2)?.Status == QuestStatus.Active,
            "Additional stacks did not invalidate <= and == goals.");
        Require(Observed(null).Execute(account, character.Id, 5, QuestOperation.Accept).Progress?.Status == QuestStatus.Ready,
            "Known absent Buff was not count zero.");
        Require(Observed(2, false).RefreshActive(account, character.Id).Count == 0,
            "Incomplete state guessed a goal transition.");
        Expect<InvalidDataException>(() => Observed(null, false).Execute(account, character.Id, 1, QuestOperation.TurnIn));
        Require(!Observed(null).Execute(account, character.Id, 1, QuestOperation.TurnIn).Planning.Success,
            "Stale Ready received a reward after Buff removal.");
        Require(store.Check(6).Count == 0 && store.Check(7).Any(g => g.Reason.Contains("Buff effect", StringComparison.Ordinal)),
            "Qualified recycle was rejected or a missing producer silently became a no-op.");
        Observed(1).Execute(account, character.Id, 6, QuestOperation.Accept);
        Expect<InvalidDataException>(() => Observed(1).Execute(account, character.Id, 6, QuestOperation.TurnIn));
        Require(store.Get(account, character.Id, 6)?.Status == QuestStatus.Ready,
            "Standalone storage delivered a recyclable Buff without a scene commit scope.");
        Observed(1).Execute(account, character.Id, 8, QuestOperation.Accept);
        var before = new CharacterCurrencyStore(path).GetBalance(account, character.Id, 1);
        Expect<InventoryOperationException>(() => Observed(1).Execute(account, character.Id, 8, QuestOperation.TurnIn));
        Require(store.Get(account, character.Id, 8)?.Status == QuestStatus.Ready
            && new CharacterCurrencyStore(path).GetBalance(account, character.Id, 1) == before,
            "A later full-bag award leaked gold or completed a Buff goal.");
        Observed(null).Execute(account, character.Id, 9, QuestOperation.Accept);
        var death = new SceneBiologyDeathRecord(new(1, 0xC0000001, 1), Guid.NewGuid(),
            new(0xC0000001, SceneActorKind.Biology, 1, 40323, new(0, 0), 1, 0, 10, true),
            TimeSpan.Zero, SceneBiologyDeathPhase.Unscheduled);
        Require(Observed(null, false).RecordOwnedDeath(account, character.Id, 1, death,
            new SceneInstanceKey("buff-fixture"), 1000, () => 0)!.Ground.Count == 1,
            "Unrelated unknown Buff facts stopped a qualified quest ground producer.");

        // The exact live commit path advances expiry before capturing its facts.
        var clock = new Clock();
        var scene = ZoneSceneRuntime.CreateSharedScene(new SceneMapData(2, "Buff fixture", "S002", [], [], []), clock, new());
        var lease = scene.World.RegisterPlayer(1, character.Id, new(0, 0), 351, 351);
        var owner = new CombatEffectEntity(lease.ActorId, lease.Token);
        var programs = new ClientCombatEffectProgramCatalog(new(resources), new(resources));
        var runtime = new CandidateCombatEffectRuntime(programs.Get, (_, _, _) => null, _ => 0, (_, _, _) => null,
            (_, _, _, _) => new(true, true, "qualified fixture control producer"));
        runtime.RegisterOwner(owner, SceneKnownEnchantState.KnownEmpty, CandidateEffectControlSnapshot.KnownEmpty);
        Require(scene.World.TryCommitCombatEffectState(runtime.PrepareBatch([new(43713, owner, owner, 1, 1, 10)], TimeSpan.Zero)),
            "Qualified live Buff failed to commit.");
        var frozen = scene.World.CaptureCommittedPlayerEnchants(lease);
        Require(frozen.Stacks[43713] == 1, "Committed live Buff was absent from observation.");
        Observed(1).RefreshActive(account, character.Id);
        clock.Advance(TimeSpan.FromSeconds(1));
        Require(scene.World.TryCommitPlayerHealth(lease, actor =>
        {
            var current = scene.World.CaptureCommittedPlayerEnchants(lease);
            var result = store.WithEnchantFacts(current).Execute(account, character.Id, 1, QuestOperation.TurnIn);
            Require(current.IsComplete && current.Stacks.Count == 0 && !result.Planning.Success,
                "Expiry was not settled before the gated reward snapshot.");
            return new ScenePersistedHealth<bool>(true, actor.CurrentHp, actor.MaxHp);
        }, out _) && frozen.Stacks[43713] == 1, "Snapshot mutated or read-only capture reentered health persistence.");
        Require(store.WithEnchantFacts(scene.World.CaptureCommittedPlayerEnchants(lease)).RefreshActive(account, character.Id)
            .Any(p => p.MissionId == 1 && p.Status == QuestStatus.Active), "Expired Buff did not reverse Ready.");
        scene.World.RegisterPlayer(1, character.Id, new(0, 0), 351, 351);
        Expect<InvalidDataException>(() => scene.World.CaptureCommittedPlayerEnchants(lease));

        var currentItems = new ClientItemCatalog(new ClientDataCatalog(resources.DatabasePath,
            resources.GameSha256, resources.PackageIndexSha256), resources);
        var currentStore = NativeQuestStore.CreateCurrent(path, resources, inventory,
            new(resources, currentItems.GetItem, new(resources)));
        var actual = new ClientQuestCatalog(resources).GetAll().Where(d => d.Scripts[QuestPhase.Objective]
            .Instructions.Any(i => i.Name == "CheckBuff")).ToArray();
        var gaps = actual.SelectMany(d => currentStore.Check(d.Id).Where(g => g.Name == "CheckBuff")).ToArray();
        Require(actual.Length == 650 && gaps.All(g => g.Reason != "Unverified/unsupported macro."),
            "Canonical Buff family was not scanned with explicit parameter/producer/recycle diagnostics.");
        Console.WriteLine($"VERIFIED CheckBuff: {actual.Length} canonical missions, {gaps.Length} explicit gaps; observer tests do not imply recycle or producer coverage.");
        directory.Complete();
        return Task.CompletedTask;
    }

    private static QuestDefinition Mission(uint id, int comparison, ushort count, int recycle = 0,
        uint effect = 43713, string reward = "#:", string extraGoal = "")
    {
        var fields = Enumerable.Repeat("", 30).ToArray(); fields[0] = id.ToString(CultureInfo.InvariantCulture);
        fields[2] = "Buff fixture"; fields[11] = "#:If_CharLevel 1 1"; fields[14] = "#:";
        fields[15] = $"#:CheckBuff {comparison} {effect} {count} 20207 0 0 0 {recycle}" + extraGoal; fields[19] = reward;
        return QuestDefinition.Parse(fields);
    }
    private sealed class Clock : TimeProvider
    {
        private long ticks;
        public override long TimestampFrequency => TimeSpan.TicksPerSecond;
        public override long GetTimestamp() => ticks;
        public void Advance(TimeSpan value) => ticks += value.Ticks;
    }
    private static void Require(bool value, string reason) { if (!value) throw new InvalidOperationException(reason); }
    private static void Expect<T>(Action action) where T : Exception
    { try { action(); } catch (T) { return; } throw new InvalidOperationException("Expected " + typeof(T).Name); }
}
