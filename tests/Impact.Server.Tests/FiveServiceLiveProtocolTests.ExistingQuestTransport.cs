using System.Text.Json;
using Impact.Map.Runtime;
using Impact.Server.Domain;
using Impact.Server.Domain.Quests;
using Impact.Server.Hosting;
using Impact.Server.Persistence;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Protocol;

internal static partial class FiveServiceLiveProtocolTests
{
    private static async Task ExistingQuestNpcTransportProposal(BusinessDatabaseTarget target, Character character)
    {
        // Read the retained user's real state. No login, lease replacement,
        // quest preparation, grant, relocation or persistent write occurs.
        CharacterInitialProfile profile;
        CharacterQuestAssetState quests;
        var savedRoots = new List<object>();
        var retainedRoots = new List<(uint MissionId, uint EventId)>();
        var savedGraphs = new List<object>();
        using (var db = BusinessDatabase.Open(target, readOnly: true))
        using (var tx = db.BeginTransaction(deferred: true, readOnly: true))
        {
            profile = new CharacterAssetReadContext(db, tx, character.AccountId, character.Id).Profile;
            quests = CharacterQuestAssetStore.Load(db, tx, character.AccountId, character.Id);
            using (var command = db.CreateCommand())
            {
                command.Transaction = tx;
                command.CommandText = "SELECT mission_id,event_id,completed FROM character_quest_scene_events WHERE character_id=@character ORDER BY mission_id,phase,slot;";
                command.Parameters.AddWithValue("@character", character.Id);
                using var rows = command.ExecuteReader();
                while (rows.Read())
                {
                    savedRoots.Add(new { MissionId = rows.GetInt64(0), EventId = rows.GetInt64(1), Completed = rows.GetBoolean(2) });
                    retainedRoots.Add((checked((uint)rows.GetInt64(0)), checked((uint)rows.GetInt64(1))));
                }
            }
            using (var command = db.CreateCommand())
            {
                command.Transaction = tx;
                command.CommandText = "SELECT mission_id,root_event_id,step_sequence,completed,termination FROM character_scene_event_progress WHERE character_id=@character AND origin_kind=1 ORDER BY mission_id;";
                command.Parameters.AddWithValue("@character", character.Id);
                using var rows = command.ExecuteReader();
                while (rows.Read()) savedGraphs.Add(new { MissionId = rows.GetInt64(0), EventId = rows.GetInt64(1), Step = rows.GetInt64(2), Completed = rows.GetBoolean(3), Termination = rows.GetInt32(4) });
            }
            tx.Commit();
        }
        var location = new CharacterLocationStore(target).Get(character.AccountId, character.Id)
            ?? throw new InvalidDataException("Existing role has no saved map checkpoint.");
        var resources = Resources(); var catalog = new ClientQuestCatalog(resources);
        var results = new List<object>();
        foreach (var progress in quests.Progress.Values.Where(p => p.Status is QuestStatus.Active or QuestStatus.Ready))
        {
            var definition = catalog.Get(progress.MissionId)!;
            if (definition.FinishNpcId is 0 or > ushort.MaxValue) continue;
            var encoded = new PacketWriter(QuestTransportPackets.RequestMessage).U16((ushort)definition.Id)
                .U16(0).U16((ushort)definition.FinishNpcId).U16(0).U16(0).U32(0).U32(0).Build();
            var reader = new PacketReader(encoded); Require(reader.U16() == QuestTransportPackets.RequestMessage, "Wrong native travel wire.");
            var request = QuestTransportPackets.Read(reader);
            var point = catalog.NpcTransport.Qualify(definition, progress, request, profile.Level, location.MapClientId, location.Position);
            Require(MapGameBusinessMessages.Contains(encoded), "Native NPC travel is missing from the modern shared business route.");
            var npcRows = resources.GetSceneSection(location.SceneKey, "biology")
                .Where(r => r.Fields.Length >= 7 && r.Fields[1] == definition.FinishNpcId.ToString()).ToArray();
            Require(npcRows.Length != 0, "Destination has no canonical NPC placement.");
            var threshold = checked((ushort)new ClientParameterCatalog(resources).GetNumericValue(1201));
            Reject(() => catalog.NpcTransport.Qualify(definition, progress, request, threshold, location.MapClientId, location.Position));
            Reject(() => catalog.NpcTransport.Qualify(definition, null, request, profile.Level, location.MapClientId, location.Position));
            Reject(() => catalog.NpcTransport.Qualify(definition, progress, request with { Option1 = 1 }, profile.Level, location.MapClientId, location.Position));
            Reject(() => QuestTransportPackets.Read(new PacketReader(encoded.AsSpan(2, encoded.Length - 3).ToArray())));
            results.Add(new { MissionId = definition.Id, progress.Status, NpcId = definition.FinishNpcId, point.X, point.Y, FreeBelowLevel = threshold });
        }
        Require(results.Count > 0, "Existing role has no current task NPC transport proposal; no task or role state was fabricated.");
        var evidence = Path.GetFullPath(Environment.GetEnvironmentVariable("HXSY_EXISTING_QUEST_EVIDENCE")
            ?? throw new InvalidDataException("Select a dedicated proposal evidence directory."));
        Directory.CreateDirectory(evidence);
        var unlockMission = checked((uint)new ClientParameterCatalog(resources).GetNumericValue(1204));
        var eventCatalog = new ClientQuestSceneEventCatalog(resources);
        var roots = quests.SceneEvents.Values.Select(root => new
        {
            Root = root,
            Progress = quests.SceneEventProgress.Where(p => p.Origin.QuestKey == root.Key).ToArray(),
            Graph = eventCatalog.Get(root.StartNpc, root.EventId)
        }).ToArray();
        // Offline replay of the retained role's canonical relocation actions.
        // This exercises Map's production reservation/installation and stale
        // native-input fence without acquiring its live owner or writing PG.
        var scene = SceneDefinitionFactory.CreateSharedScene(new ClientSceneCatalog(resources.DatabasePath,
            resources.GameSha256, resources.PackageIndexSha256).GetMap(location.MapClientId));
        var world = scene.World;
        var lease = world.RegisterPlayer(checked((uint)character.Id), character.Id, location.Position,
            profile.CurrentHp, profile.MaxHp, profile.Level);
        await using var view = new ZoneSceneRuntime(scene, lease);
        await using var output = new QuestMotionOutput();
        var relocations = new List<object>();
        foreach (var transport in retainedRoots.Select(root => eventCatalog.Get(catalog.Get(root.MissionId)!.StartNpcId, root.EventId))
            .Where(root => root.Graph?.MapId == location.MapClientId)
            .SelectMany(root => root.Graph!.Events.Values).SelectMany(program => program.Branches)
            .SelectMany(branch => branch.Actions).OfType<ScenePlayerTransport>()
            .Where(action => action.MapId == location.MapClientId).Distinct())
        {
            var before = world.Snapshot().Actors.Single(actor => actor.ActorId == lease.ActorId);
            var epoch = MovementPackets.NextPositionEpoch(before.MovementEpoch);
            var reset = MovementPackets.PositionReset(transport.Position.X, transport.Position.Y, epoch);
            var reader = new PacketReader(reset);
            Require(reader.U16() == MovementPackets.PositionResetMessage
                && BitConverter.UInt32BitsToSingle(reader.U32()) == transport.Position.X
                && BitConverter.UInt32BitsToSingle(reader.U32()) == transport.Position.Y
                && reader.U32() == epoch, "Own position reset differs from current native XY/epoch layout.");
            reader.End();
            var change = new MapGameSceneChange { Position = transport.Position, PositionEpoch = epoch };
            Require(MapAssetProjection.HasSceneMutations(new() { PositionEpoch = epoch }), "Epoch-only input bypassed Map classification.");
            var reservation = world.TryReserveMapAction(Guid.NewGuid(), lease, [])
                ?? throw new InvalidDataException("Retained-role simulation could not reserve its original actor.");
            reservation.Inspect(() => { world.ValidateMapBusinessChange(lease, change); return true; });
            reservation.Install(() => { world.InstallMapBusinessChange(lease, change); return true; });
            reservation.ConfirmCompletion();
            // Native140421F40 consumes S44113 tail1 before its mode switch.
            // Reproduce the old reset->zero Stop->permanent stale-input loop,
            // then consume the actual fixed shared encoders/publication path.
            var legacyEpoch = NativeMotionEpoch(SceneEntityPackets.Stop(lease.ActorId,
                transport.Position.X, transport.Position.Y));
            Require(legacyEpoch == 0 && !world.ObservePlayerMovement(lease, transport.Position,
                transport.Position, legacyEpoch)!.Accepted, "Original native Stop clobber was not reproduced.");
            Require(NativeMotionEpoch(SceneEntityPackets.Stop(lease.ActorId,
                transport.Position.X, transport.Position.Y, epoch)) == epoch, "Teleport Stop reset the native marker.");
            Require(NativeMotionEpoch(SceneEntityPackets.ForcedMove(lease.ActorId,
                transport.Position.X, transport.Position.Y, 106, 100, movementEpoch: epoch)) == epoch,
                "Common forced-action presentation reset the native marker.");
            output.Frames.Clear();
            await view.RefreshAsync(output, CancellationToken.None);
            var ownStops = output.Frames.Where(frame => frame.Length >= 14
                && new PacketReader(frame).U16() == SceneEntityPackets.MoveMessage
                && BitConverter.ToUInt32(frame, 2) == lease.ActorId).ToArray();
            Require(ownStops.Length > 0 && ownStops.All(frame => NativeMotionEpoch(frame) == epoch),
                "Scheduled own-player Stop reset the native marker.");
            output.Frames.Clear();
            var rejected = await view.ObserveMovementAsync(output, new(before.Position.X, before.Position.Y,
                transport.Position.X, transport.Position.Y, [], 0, 7, before.MovementEpoch), CancellationToken.None);
            Require(rejected is { Accepted: false } && output.Frames.Count == 2
                && NativeMotionEpoch(output.Frames[1]) == epoch,
                "Native stale-input resynchronization erased its own reset marker.");
            var resumed = await view.ObserveMovementAsync(output, new(transport.Position.X, transport.Position.Y,
                transport.Position.X, transport.Position.Y, [], 0, 7, NativeMotionEpoch(output.Frames[1])), CancellationToken.None);
            Require(resumed is { Accepted: true }, "Native reset/Stop/input chain still strands normal movement.");
            var stale = world.ObservePlayerMovement(lease, before.Position, before.Position, before.MovementEpoch)!;
            Require(!stale.Accepted && stale.Player.Position == transport.Position && stale.Player.MovementEpoch == epoch,
                "A pre-relocation native movement overwrote the committed landing.");
            var current = world.ObservePlayerMovement(lease, transport.Position, transport.Position, epoch)!;
            Require(current.Accepted && current.Player.Position == transport.Position, "Post-reset native movement remained blocked.");
            var replay = world.TryReserveMapAction(Guid.NewGuid(), lease, [])!;
            replay.Inspect(() => { Reject(() => world.ValidateMapBusinessChange(lease, change));
                Reject(() => world.ValidateMapBusinessChange(lease, new() { Position = transport.Position })); return true; });
            replay.AbortBeforeCommit();
            relocations.Add(new { transport.MapId, transport.AreaId, transport.Position, transport.SourceMode,
                Epoch = epoch, ResetHex = Convert.ToHexString(reset), StaleMovementRejected = true, CurrentMovementAccepted = true });
        }
        Require(relocations.Count > 0, "Retained role has no canonical same-map event to replay; no task was fabricated.");
        await File.WriteAllTextAsync(Path.Combine(evidence, "npc-transport-proposal.json"), JsonSerializer.Serialize(new
        { CharacterId = character.Id, profile.Level, location.MapClientId, location.Position, Results = results,
            UnlockMission = unlockMission, UnlockProgress = quests.Progress.GetValueOrDefault(unlockMission),
            Roots = roots, SavedRoots = savedRoots, SavedGraphs = savedGraphs, RelocationSimulation = relocations,
            PureProposal = true, PersistentWrites = false }));
        Console.WriteLine($"PASS existing role {character.Id}: {results.Count} native NPC transport proposals; {relocations.Count} canonical event relocations with own reset codec, Map commit and stale/current epoch fence; offline simulation, no login or writes.");

        static void Reject(Action run)
        {
            try { run(); }
            catch (Exception error) when (error is InvalidDataException or EndOfStreamException) { return; }
            throw new InvalidDataException("Invalid transport input unexpectedly qualified.");
        }

        uint NativeMotionEpoch(byte[] frame)
        {
            var native = new PacketReader(frame);
            Require(native.U16() == SceneEntityPackets.MoveMessage && native.U32() == lease.ActorId,
                "Native own-motion reducer received another actor or message.");
            native.U16(); native.U16(); Require(native.U16() >= 100, "Expected own forced-action/Stop branch.");
            var heading = native.U16(); if ((heading & 1) != 0) { native.U16(); native.U16(); }
            var value = native.U32(); native.Raw(16); native.End(); return value;
        }
    }

    // Offline plaintext sink only; no account, owner, fixture or socket created.
    private sealed class QuestMotionOutput : IGameConnection
    {
        internal List<byte[]> Frames { get; } = [];
        public bool IsClosed => false;
        public Guid Generation { get; } = Guid.NewGuid();
        public ConnectionOutputSnapshot? OutputSnapshot => null;
        public ConnectionInputSnapshot? InputSnapshot => null;
        public Task HandshakeAsync(CancellationToken token) => Task.CompletedTask;
        public void EnableReceiveQueue(ConnectionInputOptions? options = null) => throw new NotSupportedException();
        public Task<byte[]?> ReceiveAsync(CancellationToken token) => throw new NotSupportedException();
        public Task SendAsync(ReadOnlyMemory<byte> frame, CancellationToken token) { Frames.Add(frame.ToArray()); return Task.CompletedTask; }
        public Task SendBatchAsync(IReadOnlyList<byte[]> frames, CancellationToken token) { Frames.AddRange(frames.Select(frame => frame.ToArray())); return Task.CompletedTask; }
        public Task FlushAsync(CancellationToken token = default) => Task.CompletedTask;
        public Task<bool> TrySendAsync(ReadOnlyMemory<byte> frame, Func<bool> eligible, CancellationToken token)
        { var accepted = eligible(); if (accepted) Frames.Add(frame.ToArray()); return Task.FromResult(accepted); }
        public void Abort(Exception? reason = null) { }
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
