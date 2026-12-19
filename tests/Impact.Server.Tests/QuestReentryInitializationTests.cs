using System.Buffers.Binary;
using Impact.Server.Domain;
using Impact.Server.Domain.Quests;
using Impact.Server.Hosting;
using Impact.Server.Persistence;
using Impact.Server.Persistence.Archive;
using Impact.Server.Protocol;

internal static class QuestReentryInitializationTests
{
    internal static Task Run()
    {
        var definitions = new Dictionary<uint, QuestDefinition>
        {
            [49950] = Mission(49950, "#:PlayerLevel 1 1"),
            [49951] = Mission(49951, "#:PlayerLevel 1 1", "#:If_FMS 49950 done"),
            [49952] = Mission(49952, "#:MonsterKilled 40323 3 0:ItemCollect 1234 2 0 0 0"),
            [49954] = Mission(49954, "#:PlayerLevel 1 1")
        };
        var absent = Path.Combine("work", "tmp", "quest-reentry-repro", "absent.db");
        var store = new NativeQuestStore(absent, id => definitions.GetValueOrDefault(id), new());
        var loaded = new CharacterAssetLoad(new([new(0, 30)], [new(1, 7201, 0, 0, 1234, 1)]),
            CharacterInitialProfile.Create(4) with { QuestDisabledMissions = [49953] }, 7, 3, [])
        {
            Quests = CharacterQuestAssetState.Empty with
            {
                Progress = new Dictionary<uint, QuestProgress>
                {
                    [49950] = new(49950, QuestStatus.Completed, 3),
                    [49952] = new(49952, QuestStatus.Active, 2),
                    [49954] = new(49954, QuestStatus.Ready, 2)
                },
                Objectives = new Dictionary<QuestObjectiveKey, long>
                    { [new(49952, definitions[49952].Scripts[QuestPhase.Objective].Instructions.Single(i => i.Name == "MonsterKilled").Slot)] = 1 }
            }
        };
        // Actual Archive domain transport -> new Game owner -> native ready frames.
        var restored = ArchiveDomainJson.Decode<CharacterAssetLoad>(ArchiveDomainJson.Encode(loaded));
        var state = new CharacterAssetSnapshot(restored.Inventory, restored.Profile, restored.Version, 0, 0)
            { Quests = restored.Quests, OwnerEpoch = restored.OwnerEpoch };
        var frames = GameQuestBusiness.PrepareInitialization(store, state);
        Require(Id(frames[0]) == QuestPackets.SnapshotMessage, "Reentry must restore full history before quest UI deltas.");
        var snapshot = NativeQuestSessionTests.ReadSnapshot(frames[0]);
        Require(snapshot.States[49950] == (ushort)QuestStatus.Completed
            && snapshot.States[49952] == (ushort)QuestStatus.Active
            && snapshot.States[49954] == (ushort)QuestStatus.Ready && snapshot.States[49953] == 5
            && snapshot.Completed == 1, "Reentry lost completed/active/ready history, disabled alternatives or counters.");
        Require(snapshot.Goals[(49952UL << 48) | (1UL << 32) | 40323] == 1
            && snapshot.Goals[(49952UL << 48) | (10UL << 32) | 1234] == 1,
            "Reentry lost partial kill or owned task item progress.");
        Require(frames.Count(frame => Id(frame) == QuestPackets.ProgressMessage && frame[2] == 0) == 3
            && frames.Count(frame => Id(frame) == QuestPackets.ProgressMessage && frame[2] == 1) == 2,
            "Reentry omitted quest UI status/target notifications.");
        Require(!store.PreviewAcceptanceMemory(state, 1, 7201, 49950).Success
            && store.PreviewAcceptanceMemory(state, 1, 7201, 49951).Success,
            "Restored completed prerequisite did not block replay and enable its successor.");
        var ready = LocalServer.CompleteMapReadyFrames([ActorStatePackets.ControlFlags(7201, 0)], store, state,
            id => new ItemDefinition(id, 99, 0, null, false, "Task item"), 7201);
        var migration = Array.FindIndex(ready, frame => Id(frame) == Id(ZonePackets.MigrationDone()));
        Require(Array.FindIndex(ready, frame => Id(frame) == QuestPackets.SnapshotMessage) is var full
            && full > 0 && full < migration
            && Array.FindIndex(ready, frame => Id(frame) == QuestPackets.ProgressMessage) > migration
            && ready.Count(frame => Id(frame) == QuestPackets.SnapshotMessage) == 1,
            "Actual Game ready composition built task views before restoring quest history.");
        var delivered = store.ReadMemorySnapshot(state.Profile with { QuestDisabledMissions = [49953, 49955] }, state.Inventory,
            state.Quests with { Progress = state.Quests.Progress.ToDictionary(pair => pair.Key, pair => pair.Key == 49954
                ? pair.Value with { Status = QuestStatus.Completed, Revision = 3 } : pair.Value) });
        var updates = GameQuestBusiness.PrepareRefresh(state, delivered);
        Require(updates.All(frame => Id(frame) == QuestPackets.ProgressMessage),
            "Live quest update replaced native tracking slots with a reentry snapshot.");
        var statuses = updates.Where(frame => frame[2] == 0).ToDictionary(
            frame => BinaryPrimitives.ReadUInt32LittleEndian(frame.AsSpan(3)),
            frame => BinaryPrimitives.ReadUInt16LittleEndian(frame.AsSpan(11)));
        Require(statuses.Count == 2 && statuses[49954] == (ushort)QuestStatus.Completed && statuses[49955] == 5,
            "Turn-in lost its completion/disabled deltas or replayed unchanged task history.");
        Require(updates.Count(frame => frame[2] == 1) == 2
            && updates.All(frame => BinaryPrimitives.ReadUInt16LittleEndian(frame.AsSpan(15)) == 2),
            "Live target/counter updates were lost while retaining tracking preferences.");
        var empty = GameQuestBusiness.PrepareInitialization(store, state with { Quests = CharacterQuestAssetState.Empty });
        Require(NativeQuestSessionTests.ReadSnapshot(empty[0]).Completed == 0
            && !File.Exists(absent), "Reentry opened business storage or invented completed tasks for a new character.");
        return Task.CompletedTask;
    }

    private static ushort Id(byte[] frame) => BinaryPrimitives.ReadUInt16LittleEndian(frame);
    private static QuestDefinition Mission(uint id, string goals, string conditions = "#:If_CharLevel 1 1")
    {
        var fields = Enumerable.Repeat("", 30).ToArray();
        fields[0] = id.ToString(); fields[2] = "Quest reentry fixture"; fields[11] = conditions;
        fields[14] = "#:"; fields[15] = goals; fields[19] = "#:";
        return QuestDefinition.Parse(fields);
    }
    private static void Require(bool value, string reason)
    { if (!value) throw new InvalidOperationException(reason); }
}
