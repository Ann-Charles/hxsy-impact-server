using System.Globalization;
using Impact.Server.Domain;
using Impact.Server.Domain.Quests;
using Impact.Server.Hosting;
using Impact.Server.Persistence;
using Impact.Server.Persistence.ClientData;

internal static class QuestBuffRecyclingTests
{
    public static Task Run()
    {
        var resources = new ClientResourceCatalog("work/runtime/sqlite/impact_client_18_0_1_58.db",
            PlayerCombatCacheSnapshot.ClientSha256, "0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388");
        using var directory = new SqliteTestDirectory("quest-buff-recycling");
        var path = Path.Combine(directory.Path, "business.db");
        var characters = new CharacterStore(path); characters.Initialize();
        var account = characters.GetOrCreateLocalAccount("buff-recycle-owner");
        var character = characters.Create(account, 0, "Buff原子回收", 4, new byte[32]);
        new CharacterProgressStore(path).GetOrCreate(character);
        var other = characters.Create(account, 1, "Buff回收隔离", 4, new byte[32]);
        new CharacterProgressStore(path).GetOrCreate(other);
        var inventory = new InventoryStore(path, id => id == 1235 ? new(id, 10, 0, null, false, "Fixture") : null);
        inventory.EnsureInitial(account, character.Id, "buff-recycling", [new(0, 1)], [new(0, 0, 1235, 10)]);
        inventory.EnsureInitial(account, other.Id, "buff-recycling-other", [new(0, 1)], []);
        var qualifier = new ClientQuestBuffCatalog(resources);
        var definitions = new Dictionary<uint, QuestDefinition>
        {
            [1] = Mission(1, "#:CheckBuff 1 43713 1 0 0 0 0 1:CheckBuff 1 43713 1 0 0 0 0 1", "#:RewardGold 1 7"),
            [2] = Mission(2, "#:CheckBuff 1 43713 1 0 0 0 0 1", "#:RewardGold 1 11:RewardItem 1235 1"),
            [3] = Mission(3, "#:CheckBuff 2 43713 0 0 0 0 0 1", "#:RewardGold 1 13"),
            [4] = Mission(4, "#:CheckBuff 1 130321 1 0 0 0 0 1", "#:RewardGold 1 17"),
            [5] = Mission(5, "#:CheckBuff 1 43713 1 0 0 0 0 1:CheckBuff 1 130321 1 0 0 0 0 1", "#:RewardGold 1 19")
        };
        var store = new NativeQuestStore(path, definitions.GetValueOrDefault,
            QuestTransactionalEffects.ForInventoryRewards(inventory), validateObservedBuff: qualifier.Validate);
        var clock = new Clock();
        var scene = ZoneSceneRuntime.CreateSharedScene(new SceneMapData(2, "Buff recycle fixture", "S002", [], [], []), clock, new());
        var lease = scene.World.RegisterPlayer(1, character.Id, new(0, 0), 351, 351);
        var owner = new CombatEffectEntity(lease.ActorId, lease.Token);
        var programs = new ClientCombatEffectProgramCatalog(new(resources), new(resources));
        var runtime = new CandidateCombatEffectRuntime(programs.Get, (_, _, _) => null, _ => 0, (_, _, _, _) => new(true, true, "fixture control"),
            (_, _, _) => new(ushort.MaxValue, CandidateEffectAttributePolicy.LatestActiveApplication, true, true, "fixture attribute override"));
        runtime.RegisterOwner(owner, SceneKnownEnchantState.KnownEmpty, CandidateEffectControlSnapshot.KnownEmpty);
        var currency = new CharacterCurrencyStore(path);
        NativeQuestStore Observed() => store.WithEnchantFacts(scene.World.CaptureCommittedPlayerEnchants(lease));
        void Grant(uint effect) => Require(scene.World.TryCommitCombatEffectState(
            runtime.PrepareBatch([new(effect, owner, owner, 1, 1, 100)], scene.World.Snapshot().Elapsed)), "Buff fixture grant failed.");
        void Accept(uint mission) => Require(Observed().Execute(account, character.Id, mission, QuestOperation.Accept).Planning.Success,
            "Qualified Buff recycling goal did not accept.");
        NativeQuestCommit Deliver(uint mission, IReadOnlyList<uint>? selected = null)
        {
            NativeQuestCommit? result = null;
            Require(scene.World.TryCommitPlayerHealth(lease, actor =>
            {
                var authority = scene.World.CaptureCommittedPlayerBuffRemoval(lease);
                result = store.WithEnchantFacts(scene.World.CaptureCommittedPlayerEnchants(lease), authority)
                    .ExecuteWithReceipt(account, character.Id, mission, QuestOperation.TurnIn);
                if (!result.Commit.Planning.Success) throw new InvalidDataException("Rejected Buff delivery must abort the prepared scene mutation.");
                return new ScenePersistedHealth<bool>(true, actor.CurrentHp, actor.MaxHp);
            }, out _, selected ?? store.BuffsToRecycle(mission)), "Buff recycling health commit failed.");
            return result!;
        }
        Grant(43713); Accept(1); Accept(2);
        Require(store.Check(1).Count == 0 && scene.World.TryReadCombatControls(owner, out var control)
            && control!.Counts[CandidateEffectControl.NoMagic] == 1, "Current control Buff baseline is missing.");
        Expect<InventoryOperationException>(() => Deliver(2));
        Require(currency.GetBalance(account, character.Id, 1) == 0 && store.Get(account, character.Id, 2)?.Status == QuestStatus.Ready
            && runtime.Snapshot(owner).Single().Definition.EffectId == 43713
            && scene.World.CaptureCommittedPlayerEnchants(lease).Stacks[43713] == 1,
            "Failed later award committed gold, quest status or effect removal.");
        Expect<InvalidDataException>(() => Deliver(1, [130321]));
        Require(currency.GetBalance(account, character.Id, 1) == 0 && runtime.Snapshot(owner).Count == 1,
            "Mismatched effect selection granted a reward or removed a different Buff.");
        var present = new SceneKnownEnchantState(true, new Dictionary<uint, ushort> { [43713] = 1 });
        store.WithEnchantFacts(present).Execute(account, other.Id, 1, QuestOperation.Accept);
        Expect<InvalidDataException>(() => scene.World.TryCommitPlayerHealth(lease, actor =>
        {
            store.WithEnchantFacts(present, scene.World.CaptureCommittedPlayerBuffRemoval(lease))
                .Execute(account, other.Id, 1, QuestOperation.TurnIn);
            return new ScenePersistedHealth<bool>(true, actor.CurrentHp, actor.MaxHp);
        }, out _, [43713]));
        Require(currency.GetBalance(account, other.Id, 1) == 0 && runtime.Snapshot(owner).Count == 1,
            "Scene authority recycled one player's Buff for another character's reward.");
        Expect<InvalidDataException>(() => scene.World.TryCommitPlayerHealth(lease, actor =>
        {
            store.WithEnchantFacts(present, scene.World.CaptureCommittedPlayerBuffRemoval(lease))
                .ExecuteWithReceipt(account, character.Id, 1, QuestOperation.TurnIn,
                    _ => throw new InvalidDataException("Fixture profile validation failure before SQLite commit."));
            return new ScenePersistedHealth<bool>(true, actor.CurrentHp, actor.MaxHp);
        }, out _, [43713]));
        Require(currency.GetBalance(account, character.Id, 1) == 0 && runtime.Snapshot(owner).Count == 1,
            "Pre-commit profile validation leaked a reward or effect removal.");
        SceneBuffRemovalCommit? retained = null;
        Require(scene.World.TryCommitPlayerHealth(lease, actor =>
        {
            retained = scene.World.CaptureCommittedPlayerBuffRemoval(lease);
            var result = store.WithEnchantFacts(scene.World.CaptureCommittedPlayerEnchants(lease), retained)
                .ExecuteWithReceipt(account, character.Id, 1, QuestOperation.TurnIn);
            Require(result.Commit.Planning.Success, "Duplicate goal slots could not recycle their shared effect once.");
            return new ScenePersistedHealth<bool>(true, actor.CurrentHp, actor.MaxHp);
        }, out _, store.BuffsToRecycle(1)), "Atomic recyclable Buff delivery failed.");
        Require(currency.GetBalance(account, character.Id, 1) == 7 && runtime.Snapshot(owner).Count == 0
            && scene.World.TryReadCombatControls(owner, out control) && control!.Counts.GetValueOrDefault(CandidateEffectControl.NoMagic) == 0
            && scene.World.CaptureCommittedPlayerEnchants(lease).Stacks.Count == 0,
            "Successful delivery retained an effect, count, or control contribution.");
        var staleFacts = new SceneKnownEnchantState(true, new Dictionary<uint, ushort> { [43713] = 1 });
        Expect<InvalidDataException>(() => store.WithEnchantFacts(staleFacts, retained).Execute(account, character.Id, 2, QuestOperation.TurnIn));
        Require(currency.GetBalance(account, character.Id, 1) == 7, "Retained callback authority could be replayed.");
        Accept(3); Deliver(3);
        Require(currency.GetBalance(account, character.Id, 1) == 20, "Known absent Buff could not satisfy <=0 and recycle as an empty mutation.");
        Grant(130321); Accept(4);
        Require(scene.World.TryReadCombatAttributeOverride(owner, out var beforeOverride) && beforeOverride is { Qualified: true, NativeOverride: 0 },
            "Attribute override fixture was not published.");
        Deliver(4);
        Require(runtime.Snapshot(owner).Count == 0 && currency.GetBalance(account, character.Id, 1) == 37
            && scene.World.TryReadCombatAttributeOverride(owner, out var afterOverride) && afterOverride!.NativeOverride == ushort.MaxValue,
            "Buff recycling retained a common attribute override contribution.");
        Grant(43713); Grant(130321); Accept(5); Deliver(5);
        Require(runtime.Snapshot(owner).Count == 0 && currency.GetBalance(account, character.Id, 1) == 56
            && scene.World.TryReadCombatControls(owner, out control) && control!.Counts.GetValueOrDefault(CandidateEffectControl.NoMagic) == 0,
            "A multi-effect objective recycled only part of its control/attribute batch.");
        Grant(43713);
        Observed().RefreshActive(account, character.Id);
        clock.Advance(TimeSpan.FromSeconds(10));
        Expect<InvalidDataException>(() => Deliver(2));
        Require(currency.GetBalance(account, character.Id, 1) == 56 && runtime.Snapshot(owner).Count == 0,
            "Expired Buff was rewarded from stale Ready state.");
        Expect<InvalidDataException>(() => scene.World.CaptureCommittedPlayerBuffRemoval(lease));
        Console.WriteLine("VERIFIED recyclable Buff goals: rollback, duplicate slots, exact scope, scope expiry, known absence, controls, attribute override and expiry before delivery.");
        directory.Complete();
        return Task.CompletedTask;
    }
    private static QuestDefinition Mission(uint id, string goals, string rewards)
    {
        var fields = Enumerable.Repeat("", 30).ToArray(); fields[0] = id.ToString(CultureInfo.InvariantCulture);
        fields[2] = "Buff recycle fixture"; fields[11] = "#:If_CharLevel 1 1"; fields[14] = "#:";
        fields[15] = goals; fields[19] = rewards; return QuestDefinition.Parse(fields);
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
