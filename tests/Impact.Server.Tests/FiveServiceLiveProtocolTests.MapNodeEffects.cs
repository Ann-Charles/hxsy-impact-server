using System.Security.Cryptography;
using System.Text.Json;
using Impact.Map.Runtime;
using Impact.Persistence.Contracts;
using Impact.Server.Domain;
using Impact.Server.Hosting;
using Impact.Server.Persistence;
using Impact.Server.Persistence.ClientData;
using Impact.Service.Contracts;
using Impact.World.Operations;

internal static partial class FiveServiceLiveProtocolTests
{
    // Read the real retained offline checkpoint once. No login, new persistent
    // identity, business mutation, reward, HP repair or fabricated receipt.
    internal static async Task MapNodeEffectsProposal()
    {
        var evidence = Path.GetFullPath(Environment.GetEnvironmentVariable("HXSY_EXISTING_QUEST_EVIDENCE")
            ?? throw new InvalidDataException("Select the map-node effect evidence directory."));
        Directory.CreateDirectory(evidence);
        Character character;
        CharacterInitialProfile profile;
        InventorySnapshot inventory;
        CharacterLocation location;
        await using (var settings = BusinessRuntimeSettings.Load(Directory.GetCurrentDirectory()))
        {
            character = new CharacterStore(settings.Business).List(5537).Single(value => value.Id == 2969);
            Require(HasConfirmedArchiveRelease(settings.Business, character), "Node replay requires the actual Confirmed offline checkpoint.");
            using var db = BusinessDatabase.Open(settings.Business, readOnly: true);
            using var tx = db.BeginTransaction(deferred: true, readOnly: true);
            var context = new CharacterAssetReadContext(db, tx, character.AccountId, character.Id);
            profile = context.Profile; inventory = context.Inventory;
            using var command = db.CreateCommand(); command.Transaction = tx;
            command.CommandText = "SELECT map_client_id,scene_key,instance_id,position_x,position_y,updated_utc_ms FROM character_locations WHERE character_id=@id";
            command.Parameters.AddWithValue("@id", character.Id);
            using (var reader = command.ExecuteReader())
            {
                Require(reader.Read(), "Retained character has no location checkpoint.");
                location = new(checked((ushort)reader.GetInt32(0)), reader.GetString(1), reader.GetInt64(2),
                    new((float)reader.GetDouble(3), (float)reader.GetDouble(4)), reader.GetInt64(5));
            }
            tx.Commit();
            Require(HasConfirmedArchiveRelease(settings.Business, character), "A new owner appeared during the detached checkpoint read.");
        }
        Require(profile.CurrentHp == 0 && location.MapClientId == 11074 && location.SceneKey == "S11074",
            "The real dead-admission checkpoint changed; no HP or map was manufactured.");
        var resources = Resources();
        var data = new ClientDataCatalog(resources.DatabasePath, resources.GameSha256, resources.PackageIndexSha256);
        var effects = new CurrentSkillEffectCatalog(resources);
        var catalog = new ClientMapPlayerEffectCatalog(resources);
        var classes = new List<object>();
        foreach (var mapId in new uint[] { 609, 11074, 711, 128, 1121 })
        {
            var source = catalog.Get(mapId);
            Require(source.Diagnostic is null && source.EffectIds.Count != 0,
                $"Current canonical map{mapId} original43 vector unavailable.");
            try
            {
                var qualified = ClientMapPlayerEffectCatalog.Qualify(source, effects.Programs.Get);
                classes.Add(new { Map = mapId, Source = source, Qualified = true, PotentialEffects = qualified.EffectFlags });
            }
            catch (InvalidDataException error)
            {
                Require(mapId is not (609 or 11074), "Actual map source did not qualify: " + error.Message);
                classes.Add(new { Map = mapId, Source = source, Qualified = false, Diagnostic = error.Message });
            }
        }
        var current = catalog.Get(location.MapClientId);
        Require(current.NeighborRaw == "1" && current.EffectIds.SequenceEqual(new uint[] { 113181 }),
            "Actual current Node original42/43 changed.");
        var closure = ClientMapPlayerEffectCatalog.Qualify(current, effects.Programs.Get);
        Require(closure.EffectFlags.Select(value => value.EffectId).SequenceEqual(new uint[] { 113181, 113182, 113183 }),
            "Node preparation did not inspect the complete health-floor / end-child chain.");
        Reject(() => ClientMapPlayerEffectCatalog.Qualify(current with { Diagnostic = "invalid vector token" }, effects.Programs.Get));
        Reject(() => ClientMapPlayerEffectCatalog.Qualify(current with { SourceSha256 = new('0', 64) }, effects.Programs.Get));
        Reject(() => ClientMapPlayerEffectCatalog.Qualify(current, _ => new(null, "actual root missing")));
        Reject(() => ClientMapPlayerEffectCatalog.Qualify(current, id => id == 113182
            ? effects.Programs.Get(id) with { Program = effects.Programs.Get(id).Program! with { Gaps = ["unimplemented-child-consumer"] } }
            : effects.Programs.Get(id)));
        Reject(() => ClientMapPlayerEffectCatalog.Qualify(current, id => id == 113183
            ? new(null, "actual end child missing") : effects.Programs.Get(id)));
        var items = new ClientItemCatalog(data, resources);
        var rebuilt = new ClientStrengtheningAttributeCatalog(resources, items.GetItem, new(resources)).Rebuild(profile, inventory).Profile;
        Require(rebuilt.CurrentHp == 0, "Permanent attribute rebuild revived the retained dead checkpoint.");
        await File.WriteAllTextAsync(Path.Combine(evidence, "map-node-player-effects-preparation.json"), JsonSerializer.Serialize(new
        { CharacterId = character.Id, profile.CurrentHp, Location = location, Classes = classes, Closure = closure,
            PersistentWrites = false, Login = false }, new JsonSerializerOptions { WriteIndented = true }));
        var lifecycle = await MapRuntimeProductionRetirementTests.NodePlayerEffects(resources, data,
            character, rebuilt, inventory, location);
        await File.WriteAllTextAsync(Path.Combine(evidence, "map-node-player-effects.json"), JsonSerializer.Serialize(new
        {
            CharacterId = character.Id, profile.CurrentHp, Location = location, Classes = classes,
            Closure = closure, Lifecycle = lifecycle, PersistentWrites = false, Login = false,
            Boundary = "Real detached checkpoint, canonical definitions and in-process common Map participants; no native client acceptance. Raw flags remain opaque; no claimed invulnerability or failure movie."
        }, new JsonSerializerOptions { WriteIndented = true }));
        Console.WriteLine("PASS map Node original43: canonical classes/complete current descendants, actual HP0 seed, original Prepare Abort, fixed Apply/Finalize, repeated ready and true retirement without persistent map Buffs. No login/PG writes.");

        static void Reject(Action action)
        {
            try { action(); }
            catch (InvalidDataException) { return; }
            throw new InvalidDataException("Unknown, missing or unsupported entry source was silently accepted.");
        }
    }
}

internal static partial class MapRuntimeProductionRetirementTests
{
    // Reuse the real Map composition/common participant runner. Only authority
    // instances and connection ports are detached in-memory component values.
    internal static async Task<object> NodePlayerEffects(ClientResourceCatalog resources, ClientDataCatalog data,
        Character character, CharacterInitialProfile profile, InventorySnapshot inventory, CharacterLocation location)
    {
        var maps = new ClientSceneCatalog(resources.DatabasePath, resources.GameSha256, resources.PackageIndexSha256);
        var clock = new Clock();
        var worlds = new LocalSceneRegistry(location.MapClientId, maps.GetMap, _ => location.Position, clock: clock);
        var catalogs = new MapGameplayCatalogs(resources, data);
        var scene = worlds.Get(location.MapClientId, location.InstanceId);
        var world = scene.Definition.World;
        var game = Identity(ServiceKind.Game); var map = Identity(ServiceKind.Map); var gateway = Identity(ServiceKind.Gateway);
        var runtime = new MapRuntime(map, game, worlds, resources.GameSha256, resources.PackageIndexSha256, new NoAssetCosts(),
            message => Console.WriteLine("Node component: " + message));
        try
        {
        runtime.ConfigureGameplay(catalogs);
        var participant = new MapCommonParticipantAdapter(map, runtime);
        var common = new CommonFixture(game, map, participant, runtime);
        var projection = MapAssetProjection.CreateView(profile, inventory, 0, new Dictionary<ushort, ushort>());
        var actorId = checked((uint)character.Id);
        MapActorSeed Seed(long epoch) => new(new(new(character.AccountId, character.Id), game, epoch, "node-player-effects-" + character.Id),
            new(gateway, character.Id, Guid.NewGuid(), ClientEndpoint.Zone), location.MapClientId, location.InstanceId,
            actorId, 0, projection.Profile, CharacterAppearance.Read(character.Appearance), projection.EquipmentView,
            projection.AttributeSources, projection.EquipmentEvents, projection.RegisteredSkills!, location.Position,
            profile.CurrentHp, resources.GameSha256, resources.PackageIndexSha256)
            { SceneEventProductionAllowance = projection.SceneEventProductionAllowance };
        static MapAssetView Final(MapActorSeed seed) => new(seed.Profile, seed.EquipmentView, seed.AttributeSources, seed.EquipmentEvents, 1)
        {
            RegisteredSkills = seed.RegisteredSkills, SceneEventProductionAllowance = seed.SceneEventProductionAllowance,
            SceneChange = new() { Capabilities = new() { SceneEvents = seed.SceneEvents } }
        };
        static ScenePlayerLease Lease(MapActorAdmission admission) => new(admission.Actor.ActorId, admission.Actor.LeaseToken);
        void State(MapActorAdmission admission, bool effect, bool held)
        {
            var lease = Lease(admission);
            Require(world.TryReadPlayerState(lease, out var actor, out _) && actor.CurrentHp == 0 && !actor.IsAlive,
                "Dead entry source altered HP, revived, or lost its actual incarnation.");
            Require(world.TryReadCombatEnchantState(new(lease.ActorId, lease.Token), out var known)
                && known!.Stacks.ContainsKey(113181) == effect && world.IsMapActionReserved(lease) == held,
                "Map source installed before Commit, lost its reservation, or missed its compiled effect.");
        }
        // Exercise the original negative common decision, not a manual actor
        // deletion after a successful Commit.
        var abortedSeed = Seed(1);
        var abortedRoot = Guid.NewGuid();
        var aborted = runtime.PrepareActor(abortedRoot, abortedSeed);
        var characterParticipant = CommonParticipantIdentity.ForCharacter(aborted.Owner);
        var sceneParticipant = CommonParticipantIdentity.ForActor(aborted.Actor);
        var body = ArchiveJson.Canonicalize(ArchiveJson.ToElement(aborted));
        var hash = Convert.ToHexString(SHA256.HashData(body)).ToLowerInvariant();
        var plan = new CommonOperationPlan(new(abortedRoot, Guid.NewGuid(), aborted.Owner, aborted.Actor,
            new("map-runtime-capacity", 1, 1, hash, body.LongLength), CommonConsistency.OrdinaryMemory, null),
            [characterParticipant, sceneParticipant]);
        var coordinator = new CommonOperationCoordinator(game);
        var local = new CommonParticipantJournal(game);
        coordinator.Admit(plan, 1, body.LongLength);
        coordinator.RecordPrepared(game, local.Prepare(plan, characterParticipant, 1, Guid.NewGuid(), 0, hash, body.LongLength));
        coordinator.RecordPrepared(map, participant.Prepare(game, new(plan, 1, MapCommonKind.Admission,
            Admission: aborted, ProposedAssets: Final(abortedSeed))));
        State(aborted, effect: false, held: true);
        Require(runtime.ActiveActorCount == 0, "Prepared entry actor was publicly active.");
        var abort = coordinator.Decide(plan.Identity, Guid.NewGuid(), CommonDecisionKind.Abort);
        local.ObserveDecision(game, abort, characterParticipant);
        coordinator.RecordAborted(game, local.RecordAborted(plan.Identity, characterParticipant));
        var negative = participant.Decide(game, new(abort, sceneParticipant) { OwnerSubmitSequence = 1 });
        coordinator.RecordAborted(map, negative.Aborted!);
        Require(!world.TryReadPlayerState(Lease(aborted), out _, out _) && runtime.CurrentAdmissions.Count == 0,
            "Negative common completion leaked its initializing player, runtime or reservation.");
        var seed = Seed(2); var root = Guid.NewGuid(); var admission = runtime.PrepareActor(root, seed);
        await common.Complete(admission, root, 1, MapCommonKind.Admission, Final(seed), null,
            afterPrepare: () => State(admission, effect: false, held: true),
            afterApply: () =>
            {
                // Exact committed effect metadata is installed, while actor
                // publication still owns the retained before-image and hold.
                State(admission, effect: true, held: true);
                Require(runtime.ActiveActorCount == 0 && world.IsMapActionReserved(Lease(admission)),
                    "Applied source escaped the jointly confirmed publication boundary.");
                try { runtime.AbortPreparedActor(admission); }
                catch (InvalidDataException) { return; }
                throw new InvalidDataException("An installed admission became Abort and deleted its actor.");
            });
        State(admission, effect: true, held: false);
        var lease = Lease(admission);
        Require(runtime.ActiveActorCount == 1, "Completed HP0 entry did not reach its actual publication gate.");
        world.MarkMapPlayerReady(lease);
        var first = world.CaptureCommittedPlayerEnchants(lease);
        world.MarkMapPlayerReady(lease); world.MarkMapPlayerReady(lease);
        var repeated = world.CaptureCommittedPlayerEnchants(lease);
        Require(first.Stacks[113181] == 1 && repeated.Stacks[113181] == 1,
            "Repeated ready stacked or re-granted the same Node effect source.");
        State(admission, effect: true, held: false);
        var captured = await runtime.RetireActorAsync(admission.Actor, 0, 0, CancellationToken.None);
        Require(captured.CurrentHp == 0 && captured.Detached && captured.Enchants.Stacks[113181] == 1
            && captured.PersistentSceneBuffs.All(buff => buff.EffectId is not (113181 or 113182 or 113183))
            && !world.TryReadPlayerState(lease, out _, out _),
            "True retirement saved a map source, revived the actor, or retained its formal incarnation.");
        await common.Complete(admission, Guid.NewGuid(), 2, MapCommonKind.Retirement, null, captured);
        runtime.ConfirmRetirement(admission.Actor);
        Require(runtime.ActiveActorCount == 0 && runtime.CurrentAdmissions.Count == 0 && runtime.SceneFaults.Count == 0,
            "Joint source retirement left a live actor or scene failure.");
        return new { AbortBeforeCommit = true, CommitCannotAbort = true, CurrentHp = captured.CurrentHp,
            RepeatedReadyStack = repeated.Stacks[113181], PersistentMapEffects = 0, Detached = captured.Detached };
        }
        catch (Exception error)
        {
            Console.Error.WriteLine("Node original failure: " + error);
            Console.Error.WriteLine("Node actual scene faults: " + string.Join(" | ", runtime.SceneFaults));
            throw;
        }
        finally
        {
            // Do not delete or fabricate retirement of an unresolved original
            // source. Preserve both the primary failure and normal-stop refusal.
            try { await runtime.DisposeAsync(); }
            catch (Exception error) { Console.Error.WriteLine("Node normal-stop refusal retained: " + error); }
        }
    }
}
