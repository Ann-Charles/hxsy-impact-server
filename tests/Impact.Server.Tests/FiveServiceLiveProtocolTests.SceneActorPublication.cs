using System.Reflection;
using System.Text.Json;
using Impact.Server.Domain;
using Impact.Server.Hosting;
using Impact.Server.Persistence;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Protocol;

internal static partial class FiveServiceLiveProtocolTests
{
    internal static async Task SceneActorPublicationProposal()
    {
        var evidence = Path.GetFullPath(Environment.GetEnvironmentVariable("HXSY_EXISTING_QUEST_EVIDENCE")
            ?? throw new InvalidDataException("Select a dedicated actor publication evidence directory."));
        Directory.CreateDirectory(evidence);
        Character owner;
        Character peer;
        CharacterInitialProfile ownerProfile;
        CharacterInitialProfile peerProfile;
        await using (var settings = BusinessRuntimeSettings.Load(Directory.GetCurrentDirectory()))
        {
            // Existing persistent identities are only read, then the connection
            // closes before detached publication. No login, owner or PG writes.
            var store = new CharacterStore(settings.Business);
            owner = store.List(5537).Single(value => value.Id == 2969);
            peer = store.List(161).Single(value => value.Id == 2807);
            using var db = BusinessDatabase.Open(settings.Business, readOnly: true);
            using var tx = db.BeginTransaction(deferred: true, readOnly: true);
            ownerProfile = new CharacterAssetReadContext(db, tx, owner.AccountId, owner.Id).Profile;
            peerProfile = new CharacterAssetReadContext(db, tx, peer.AccountId, peer.Id).Profile;
            tx.Commit();
        }
        var resources = Resources();
        var map = new ClientSceneCatalog(resources.DatabasePath, resources.GameSha256, resources.PackageIndexSha256).GetMap(11074)
            ?? throw new InvalidDataException("Canonical actor source map missing.");
        var speech = new ClientQuestSceneEventCatalog(resources).GetForMap(11074, 201).Graph!.Events[201]
            .Branches.SelectMany(value => value.Actions).OfType<SceneGeneratorDialogue>().Single();
        var scene = SceneDefinitionFactory.CreateSharedScene(map);
        var position = map.Biology.Single(value => value.ClientId == speech.PlacementId);
        var lease = scene.World.RegisterPlayer(checked((uint)owner.Id), owner.Id, new(position.X, position.Y),
            ownerProfile.CurrentHp, ownerProfile.MaxHp, ownerProfile.Level);
        var peerLease = scene.World.RegisterPlayer(checked((uint)peer.Id), peer.Id, new(position.X, position.Y),
            peerProfile.CurrentHp, peerProfile.MaxHp, peerProfile.Level);
        await using var view = new ZoneSceneRuntime(scene, lease);
        await using var peerView = new ZoneSceneRuntime(scene, peerLease);
        await using var output = new QuestMotionOutput();
        await using var peerOutput = new QuestMotionOutput();
        var apply = typeof(SharedSceneInstance).GetMethods(BindingFlags.Instance | BindingFlags.NonPublic)
            .Single(method => method.Name == "ApplyGeneratorScriptAction" && method.GetParameters().Length == 2);
        bool Apply(SceneGeneratorDialogue value, ScenePlayerLease? viewer) => (bool)apply.Invoke(scene.World, [value, viewer])!;
        Require(Apply(speech, null), "Canonical actor dialogue was refused.");
        await view.RefreshAsync(output, CancellationToken.None);
        await peerView.RefreshAsync(peerOutput, CancellationToken.None);
        var actor = scene.World.Snapshot().Actors.Single(value => value.PlacementId == speech.PlacementId);
        var expected = SceneScriptPackets.MonsterSay(actor.ActorId, speech.Text);
        var birthIndex = output.Frames.FindIndex(frame => Id(frame) == SceneEntityPackets.SpawnMessage
            && BitConverter.ToUInt32(frame, 2) == actor.ActorId);
        var speechIndex = output.Frames.FindIndex(frame => frame.SequenceEqual(expected));
        Require(birthIndex >= 0 && speechIndex > birthIndex && output.Frames.Count(frame => frame.SequenceEqual(expected)) == 1,
            "Newly visible canonical actor lost its same-refresh line, or spoke before native birth.");
        Require(peerOutput.Frames.Count(frame => frame.SequenceEqual(expected)) == 1,
            "Canonical broadcast line was not delivered to its other current observer.");
        output.Frames.Clear();
        peerOutput.Frames.Clear();
        await view.RefreshAsync(output, CancellationToken.None);
        Require(output.Frames.All(frame => !frame.SequenceEqual(expected)), "Actor line replayed after its journal was consumed.");
        await using var lateView = new ZoneSceneRuntime(scene, lease);
        await using var lateOutput = new QuestMotionOutput();
        await lateView.RefreshAsync(lateOutput, CancellationToken.None);
        Require(lateOutput.Frames.Any(frame => Id(frame) == SceneEntityPackets.SpawnMessage)
            && lateOutput.Frames.All(frame => !frame.SequenceEqual(expected)), "Late view replayed historical dialogue.");
        Require(Apply(speech with { Audience = 13 }, lease), "Exact-viewer actor dialogue was refused.");
        await view.RefreshAsync(output, CancellationToken.None);
        await peerView.RefreshAsync(peerOutput, CancellationToken.None);
        Require(output.Frames.Count(frame => frame.SequenceEqual(expected)) == 1
            && peerOutput.Frames.All(frame => !frame.SequenceEqual(expected)), "Exact actor dialogue leaked to another player lease.");
        await File.WriteAllTextAsync(Path.Combine(evidence, "scene-actor-publication.json"), JsonSerializer.Serialize(new
        {
            owner.Id, PeerId = peer.Id, Actor = actor.ActorId, speech.TextId, BirthIndex = birthIndex, SpeechIndex = speechIndex,
            SameRefresh = true, RepeatedRefreshDoesNotReplay = true, LateViewDoesNotReplay = true, ExactViewerOnly = true,
            Boundary = "Read-only real persistent identities; detached canonical scene and actual native Refresh publication. No live gameplay, ownership or PG mutation."
        }, new JsonSerializerOptions { WriteIndented = true }));
        Console.WriteLine("PASS canonical actor native birth→same-refresh speech, no replay and exact viewer publication.");
    }
}
