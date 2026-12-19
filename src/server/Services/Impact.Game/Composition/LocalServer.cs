using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using Impact.Server.Domain;
using Impact.Server.Persistence;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Protocol;
using Impact.Service.Contracts;

namespace Impact.Server.Hosting;

public sealed record ServerOptions(string Workspace, int LoginPort = 6546, int WorldPort = 6547, int ZonePort = 6548,
    int AuthenticationPort = 6545, bool ExternalListenersEnabled = true, string PublicAddress = "127.0.0.1");

public sealed partial class LocalServer(ServerOptions options, CharacterStore store, InventoryStore? inventoryStore = null,
    Func<uint, IReadOnlyList<StarterInventoryEntry>>? initialInventory = null, SceneMapData? sceneMap = null,
    ItemMallStore? itemMallStore = null, ItemUseStore? itemUseStore = null, RmiCatalog? rmiCatalog = null,
    ClientSkillCatalog? skillCatalog = null, LocalAuthenticationService? authentication = null,
    EidolonStore? eidolonStore = null, ClientEidolonCatalog? eidolonCatalog = null,
    StrengtheningStore? strengtheningStore = null, ClientNpcInteractionCatalog? npcInteractionCatalog = null,
    NpcShopPurchaseStore? npcShopPurchases = null,
    ClientPlayerOrdinaryCombatCatalog? playerCombatCatalog = null,
    ClientMainWeaponCatalog? mainWeaponCatalog = null, PlayerWeaponResourceStore? weaponResources = null,
    PlayerTargetSkillServices? targetSkills = null, SceneActivityPolicy? sceneActivities = null,
    TimeProvider? sceneTimeProvider = null, QuestSessionServices? questServices = null,
    PlayerReviveServices? reviveServices = null, MonsterRewardServices? monsterRewards = null,
    GmItemGrantStore? gmItemGrants = null, LocalSceneRegistry? sceneRegistry = null,
    ClientModelActionCatalog? gmModelActions = null, GmGameplayServices? gmGameplay = null,
    AdventureRoadServices? adventureRoad = null, CharacterStatPointStore? statPoints = null,
    WeaponExpertServices? weaponExpert = null,
    ServerRuntimeConfiguration? configuration = null, TreasureIndexExchangeStore? treasureIndexExchanges = null, CostumeServices? costumes = null,
    CharacterAppearanceStore? characterAppearance = null, ClientResourceCatalog? clientResources = null)
{
    public EidolonStore? Eidolons { get; } = eidolonStore;
    internal EidolonBaseAttributes ReadEidolonBaseAttributes(EidolonState owned)
    {
        var growth = (eidolonCatalog ?? throw new InvalidDataException("Game canonical Eidolon growth catalog is unavailable."))
            .GetGrowth(owned.PartnerClientId, owned.Level, owned.Star);
        return new(growth.Attack.Value, growth.Critical.Value, growth.Speed.Value,
            growth.MaxHp.Value, growth.Defence.Value, growth.Evasion.Value);
    }
    private readonly Lazy<LocalAuthenticationService> legacyAuthentication = new(
        () => authentication ?? new(new LocalAccountStore(store.DatabasePath)), LazyThreadSafetyMode.ExecutionAndPublication);
    public LocalAuthenticationService Authentication => options.ExternalListenersEnabled ? legacyAuthentication.Value
        : throw new InvalidOperationException("Game authentication is owned by the remote Login service.");
    private readonly InventoryStore inventory = inventoryStore ?? new InventoryStore(store.DatabasePath, _ => null);
    private readonly CharacterProgressStore progress = new(store.DatabasePath);
    private readonly CharacterLocationStore locations = new(store.DatabasePath);
    private readonly HotbarStore hotbars = new(store.DatabasePath);
    private readonly CharacterCombatStore combat = new(store.DatabasePath);
    private readonly LocalSceneRegistry? legacyScenes = options.ExternalListenersEnabled
        ? sceneRegistry ?? LocalSceneRegistry.Fixed(sceneMap, sceneTimeProvider, sceneActivities) : null;
    private LocalSceneRegistry scenes => legacyScenes
        ?? throw new InvalidOperationException("Realtime scenes are owned by Map; modern Game cannot create or use a local world.");
    private readonly ItemMallStore mall = itemMallStore ?? new(store.DatabasePath,
        inventoryStore ?? new InventoryStore(store.DatabasePath, _ => null), ItemMallCatalog.Empty);
    private readonly ConcurrentDictionary<string, Ticket> tickets = new();
    private readonly ConcurrentDictionary<long, Task> clients = new();
    private readonly ConcurrentDictionary<long, (ZoneSession Session, IGameConnection Connection)> activeZones = new();
    private readonly DeathRewardDispatcher? deathRewards = !options.ExternalListenersEnabled || monsterRewards is null && questServices is null ? null
        : new(store.DatabasePath, inventoryStore ?? new InventoryStore(store.DatabasePath, _ => null),
            monsterRewards?.Store, questServices?.ReadStore, catalog: monsterRewards?.Catalog);
    private long connectionId;
    private readonly TaskCompletionSource started = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly ConcurrentDictionary<long, string> unresolvedConnections = new();
    public Task Started => started.Task;
    public int UnresolvedConnectionCount => unresolvedConnections.Count;
    public int PendingFinalHealth => combat.PendingHealthPlayers;
    public void CompleteFinalHealth() => combat.FlushPendingHealth(configuration?.Current.Runtime.HealthCheckpointBatchSize ?? 256);
    public bool ConnectionFinalized(long id) => !unresolvedConnections.ContainsKey(id);
    public Func<byte[], IGameConnection, CancellationToken, Task<long>>? RemoteWorldTicketConsumer { get; set; }
    internal Func<GameWorldConnectionState, uint, CancellationToken, Task<ItemMallClaimResult>>? ModernMallClaim { get; set; }
    internal Func<GameWorldConnectionState, byte[], CancellationToken, Task>? ModernGuildInput { get; set; }

    private GameCharacterLifecycle? characterLifecycle;
    private GameCharacterLifecycle CharacterLifecycle => LazyInitializer.EnsureInitialized(ref characterLifecycle,
        () => new GameCharacterLifecycle(store, inventory, mall, checked((ushort)options.ZonePort),
            characterId => activeZones.TryGetValue(characterId, out var online) ? new(online.Session, online.Connection) : null,
            (id, message, payload, token) => ArchiveUnknownAsync(id, Endpoint.World, message, payload, token),
            (characterId, id, zone, connection) => ReleaseZone(characterId, id, zone, connection), Log,
            (world, delivery, token) => ModernMallClaim?.Invoke(world, delivery, token)
                ?? Task.FromResult(new ItemMallClaimResult(99, delivery)),
            IPAddress.Parse(options.PublicAddress),
            (world, payload, token) => ModernGuildInput?.Invoke(world,payload,token) ?? Task.CompletedTask));

    private enum Endpoint { Login, World, Zone }
    private sealed record Ticket(long AccountId, long? CharacterId, Endpoint Target, DateTimeOffset Expires,
        long? WorldConnectionId = null);

    public async Task RunAsync(CancellationToken cancellationToken)
    {
        if (options.ExternalListenersEnabled) scenes.BindTeamMemberships(Chat.Teams);
        store.Initialize();
        if (options.ExternalListenersEnabled) Authentication.Accounts.Initialize();
        if (store.DatabasePath.IsPostgres || store.DatabasePath.IsArchive)
        {
            if (store.DatabasePath.IsPostgres
                && !Impact.Server.Persistence.Postgres.PostgresCharacterAssetSchema.IsInstalled(store.DatabasePath))
                throw new InvalidDataException("PG character asset module guards require the explicit server:character-assets:upgrade before starting the server.");
            store.DatabasePath.EnableAssets();
            Log("character assets ready: logical partitions, ordered memory purchases and deferred PG batches enabled");
        }
        if (options.ExternalListenersEnabled)
        {
            var sceneDefinition = scenes.Get(scenes.DefaultMapClientId).Definition;
            Log($"scene runtime ready: placements={sceneDefinition.PlacementCount}, actors={sceneDefinition.World.Snapshot().Actors.Count}, generators={sceneDefinition.World.CandidateGeneratorPlacementCount}, deferred={sceneDefinition.DeferredPlacementCount}, patrol enabled={sceneDefinition.PatrolPlacementCount}, skipped={sceneDefinition.SkippedPlacementCount}");
            foreach (var decision in sceneDefinition.SpawnDispositionCounts.OrderBy(pair => pair.Key))
                Log($"scene birth decision: {decision.Key}={decision.Value}");
            Log($"scene activities: managed={sceneDefinition.World.ActivityManagedPlacementCount}, inactive={sceneDefinition.World.InactiveActivityPlacementCount}");
        }
        try
        {
            if (deathRewards is not null) await deathRewards.RecoverAsync();
            started.TrySetResult();
            if (!options.ExternalListenersEnabled)
            {
                await RunHealthCheckpointsAsync(cancellationToken);
                return;
            }
            await Task.WhenAll(ListenAsync(options.LoginPort, Endpoint.Login, cancellationToken),
                ListenAsync(options.WorldPort, Endpoint.World, cancellationToken),
                ListenAsync(options.ZonePort, Endpoint.Zone, cancellationToken),
                new LocalAuthenticationHost(Authentication, options.AuthenticationPort,
                    new LocalGmCommands(() => activeZones.Values.Select(zone => new LocalGmTarget(zone.Session, zone.Connection)).ToArray(), gmItemGrants,
                        id => activeZones.TryGetValue(id, out var zone) ? new LocalGmTarget(zone.Session, zone.Connection) : null), configuration)
                    .RunAsync(cancellationToken),
                RunSceneCombatAsync(cancellationToken), RunHealthCheckpointsAsync(cancellationToken));
        }
        finally
        {
            if (deathRewards is not null) await deathRewards.DisposeAsync();
            // Listener shutdown has joined client disposal; save any retained final HP snapshots.
            combat.RetireAllRuntimeHealth();
            try { combat.FlushPendingHealth(configuration?.Current.Runtime.HealthCheckpointBatchSize ?? 256); }
            catch (Exception error) when (Impact.Server.Persistence.StorageFailure.IsDatabase(error) || error is InvalidDataException)
            { Log($"shutdown HP checkpoint failed: dirty={combat.PendingHealthPlayers}, reason={error.Message}"); }
        }
    }

    private async Task RunHealthCheckpointsAsync(CancellationToken cancellationToken)
    {
        // Retry only retired final snapshots; legacy interval configuration
        // controls retries and cannot enable online HP SQL.
        static TimeSpan Period(int interval) => TimeSpan.FromMilliseconds(interval == 0 ? 5000 : interval);
        using var timer = new PeriodicTimer(Period(configuration?.Current.Runtime.HealthCheckpointMilliseconds ?? 0));
        var nextFailureLog = DateTimeOffset.MinValue;
        try
        {
            while (await timer.WaitForNextTickAsync(cancellationToken))
            {
                var policy = configuration?.Current.Runtime ?? new ServerRuntimePolicy();
                timer.Period = Period(policy.HealthCheckpointMilliseconds);
                try
                {
                    combat.SchedulePendingHealth(policy.HealthCheckpointBatchSize, retiredOnly: true);
                    if (combat.HealthCheckpointFaults.Count != 0 && DateTimeOffset.UtcNow >= nextFailureLog)
                    {
                        Log($"HP checkpoint qualification gaps retained: {string.Join(';', combat.HealthCheckpointFaults.Select(v => $"character={v.Key}:{v.Value}"))}");
                        nextFailureLog = DateTimeOffset.UtcNow.AddSeconds(10);
                    }
                }
                catch (Exception error) when (Impact.Server.Persistence.StorageFailure.IsDatabase(error) || error is InvalidDataException)
                {
                    if (DateTimeOffset.UtcNow < nextFailureLog) continue;
                    Log($"HP checkpoint retained: dirty={combat.PendingHealthPlayers}, reason={error.Message}");
                    nextFailureLog = DateTimeOffset.UtcNow.AddSeconds(10);
                }
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { }
        finally { await combat.StopHealthCheckpointsAsync(); }
    }

    private async Task RunSceneCombatAsync(CancellationToken cancellationToken)
    {
        var initial = scenes.Get(scenes.DefaultMapClientId).Definition;
        Log($"scene ordinary combat candidate: eligible={initial.World.CandidateAutomaticCombatPlacementCount}, tick={initial.Policy.AutomaticCombatTickMilliseconds}ms");
        var retryLogs = new ConcurrentDictionary<ZoneSceneDefinition, DateTimeOffset>(ReferenceEqualityComparer.Instance);
        await using var ticks = new SceneTickScheduler<ZoneSceneDefinition>(
            scene => scene.World.NextKeepingSkillTickInterval(scene.RuntimePolicy.AutomaticCombatTickMilliseconds),
            scene => DispatchSceneCombat(scene, retryLogs),
            (scene, error) => Log($"scene combat worker stopped: scene={scene.World.Key}, reason={error}"), cancellationToken);
        void Discover()
        {
            foreach (var loaded in scenes.Loaded) ticks.EnsureStarted(loaded.Definition);
        }
        Discover();
        using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(initial.RuntimePolicy.AutomaticCombatTickMilliseconds));
        try
        {
            while (await timer.WaitForNextTickAsync(cancellationToken))
            {
                timer.Period = TimeSpan.FromMilliseconds(initial.RuntimePolicy.AutomaticCombatTickMilliseconds);
                Discover(); // Metadata only: never dispatch or await another scene's tick here.
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { }
        // Dispose cancels every timer and joins in-progress scene callbacks
        // before RunAsync disposes reward/storage services.
    }

    private void DispatchSceneCombat(ZoneSceneDefinition scene,
        ConcurrentDictionary<ZoneSceneDefinition, DateTimeOffset> retryLogs)
    {
        var nextRetryLog = retryLogs.GetValueOrDefault(scene);
        try
        {
            var fury = scene.World.DispatchPlayerFury();
            foreach (var fault in fury.Faults)
            {
                if (fault.Retryable && DateTimeOffset.UtcNow < nextRetryLog) continue;
                Log($"scene Fury persistence: scene={scene.World.Key}, actor={fault.OwnLease.ActorId}, reason={fault.Reason}, retry={fault.Retryable}");
                if (fault.Retryable) nextRetryLog = DateTimeOffset.UtcNow.AddSeconds(10);
            }
            var monsterSkills = scene.World.DispatchMonsterSkills();
            var result = scene.World.DispatchOrdinaryCombat();
            // The existing phase order remains serial within this scene.
            scene.World.DispatchPlayerOrdinaryCombat();
            scene.World.DispatchPlayerTargetSkills();
            scene.World.DispatchOwnedSummonSkills();
            foreach (var fault in result.Faults.Concat(monsterSkills.Faults))
            {
                if (fault.Retryable && DateTimeOffset.UtcNow < nextRetryLog) continue;
                Log($"scene combat persistence: scene={scene.World.Key}, actor={fault.AttackerId}, target={fault.TargetId}, reason={fault.Reason}, retry={fault.Retryable}");
                if (fault.Retryable) nextRetryLog = DateTimeOffset.UtcNow.AddSeconds(10);
            }
        }
        catch (Exception error) when (Impact.Server.Persistence.StorageFailure.IsBusy(error))
        {
            if (DateTimeOffset.UtcNow >= nextRetryLog)
            {
                Log($"scene combat qualification busy: scene={scene.World.Key}, storage {error.Message}; retrying next tick");
                nextRetryLog = DateTimeOffset.UtcNow.AddSeconds(10);
            }
        }
        finally { retryLogs[scene] = nextRetryLog; }
    }

    private async Task ListenAsync(int port, Endpoint endpoint, CancellationToken cancellationToken)
    {
        var listener = new TcpListener(IPAddress.Loopback, port);
        listener.Start();
        Log($"{endpoint.ToString().ToLowerInvariant()} listening on 127.0.0.1:{port}");
        try
        {
            while (!cancellationToken.IsCancellationRequested)
            {
                var client = await listener.AcceptTcpClientAsync(cancellationToken);
                var id = Interlocked.Increment(ref connectionId);
                if (clients.Count >= 512)
                {
                    client.Dispose();
                    continue;
                }
                var task = HandleAsync(id, client, endpoint, cancellationToken);
                clients[id] = task;
                _ = task.ContinueWith(_ => { clients.TryRemove(id, out var ignored); },
                    CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { }
        finally
        {
            listener.Stop();
            await Task.WhenAll(clients.Values);
        }
    }

    private async Task HandleAsync(long id, TcpClient client, Endpoint endpoint, CancellationToken cancellationToken)
    {
        using (client)
        {
            client.NoDelay = true;
            await HandleConnectionAsync(id, new GameConnection(client.GetStream()), endpoint, true, cancellationToken);
        }
    }

    public async Task HandleGatewayConnectionAsync(long id, IGameConnection connection,
        Impact.Service.Contracts.ClientEndpoint endpoint, CancellationToken cancellationToken)
    {
        if (options.ExternalListenersEnabled || endpoint != Impact.Service.Contracts.ClientEndpoint.World)
            throw new InvalidOperationException("The authenticated Game connection adapter owns only World; Zone realtime belongs to Map.");
        var target = endpoint switch
        {
            Impact.Service.Contracts.ClientEndpoint.World => Endpoint.World,
            _ => throw new InvalidDataException("Unsupported Gateway endpoint.")
        };
        await HandleConnectionAsync(id, connection, target, false, cancellationToken);
    }

    private async Task HandleConnectionAsync(long id, IGameConnection connection, Endpoint endpoint,
        bool externalTransport, CancellationToken cancellationToken)
    {
        await using (connection)
        {
            long? leasedCharacter = null;
            long? originatingWorld = null;
            ZoneSession? zone = null;
            var zoneDetached = false;
            GameWorldConnectionState? world = null;
            var gameplay = new ConnectionGameplayDispatch(error =>
            {
                Log($"connection {id}: admitted gameplay failed: {error.GetType().Name}: {error.Message}");
                connection.Abort(error);
            });
            try
            {
                using var handshakeTimeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                handshakeTimeout.CancelAfter(TimeSpan.FromSeconds(20));
                if (externalTransport) await connection.HandshakeAsync(handshakeTimeout.Token);
                connection.EnableReceiveQueue();
                Log($"connection {id}: {endpoint.ToString().ToLowerInvariant()} transport ready; external={externalTransport}");
                if (endpoint == Endpoint.Login)
                {
                    // .58 MCP 0x14108FF10 -> bridge 0x14040D770 starts SDK authentication.
                    // Message 3 has one DWORD; 0x14108E8A0 defaults it to float 7.1.
                    await connection.SendAsync(new PacketWriter(3).U32(0x40E33333).Build(), cancellationToken);
                    Log($"connection {id}: S->C login ready message=3");
                }
                long? account = null;
                while (!cancellationToken.IsCancellationRequested)
                {
                    using var readTimeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                    // Local authenticated gameplay may be idle while its UI is being inspected.
                    // This timeout policy does not claim to implement the official periodic protocol.
                    readTimeout.CancelAfter(TimeSpan.FromMinutes(endpoint == Endpoint.Zone && account is not null ? 15 : 3));
                    var receiving = connection.ReceiveAsync(readTimeout.Token);
                    if (endpoint == Endpoint.Zone && zone is not null && !zoneDetached)
                    {
                        // A scene timer may request migration without another client
                        // frame. Keep the one pending RC4 read; never cancel/restart it.
                        await Task.WhenAny(receiving, zone.AutomaticTransferRequested);
                        if (zone.AutomaticTransferRequested.IsCompleted)
                        {
                            await gameplay.DrainAsync(cancellationToken);
                            var exitingCharacter = leasedCharacter!.Value;
                            await CharacterLifecycle.ReturnToSelectionAsync(originatingWorld!.Value, account!.Value,
                                exitingCharacter, id, zone, connection, cancellationToken);
                            leasedCharacter = null; zoneDetached = true;
                        }
                    }
                    var payload = await receiving;
                    if (payload is null)
                    {
                        Log($"connection {id}: peer closed");
                        break;
                    }
                    var reader = new PacketReader(payload);
                    var message = reader.U16();
                    var channel = endpoint switch
                    {
                        Endpoint.Login => RmiChannel.Login,
                        Endpoint.World => RmiChannel.World,
                        _ => RmiChannel.Zone
                    };
                    var annotation = rmiCatalog?.Find(channel, message, RmiDirection.C2S);
                    var label = annotation is null ? "" : $" name={annotation.AnalysisName}";
                    Log($"connection {id}: C->S message={message}{label} bytes={payload.Length}");
                    if (endpoint == Endpoint.Login)
                    {
                        switch (message)
                        {
                            case 8 when account is null:
                                var fields = new string[6];
                                for (var n = 0; n < fields.Length; n++) fields[n] = reader.String();
                                reader.End();
                                if (!Authentication.TryConsume(fields[0], fields[1], out var authenticatedAccount))
                                    throw new InvalidDataException("Local launcher authentication is required or has expired.");
                                account = authenticatedAccount;
                                await connection.SendAsync(WorldList((ushort)options.WorldPort), cancellationToken);
                                break;
                            case 2 when account is not null:
                                var worldId = reader.U16();
                                reader.String(); reader.String(); reader.End();
                                if (worldId != 1) throw new InvalidDataException("Unknown local world.");
                                var ticket = IssueTicket(account.Value, Endpoint.World);
                                await connection.SendAsync(new PacketWriter(6).Raw(ticket).Build(), cancellationToken);
                                break;
                            default:
                                // Reject legacy password-free/duplicate login paths. Never archive credentials.
                                throw new InvalidDataException("Unsupported or repeated local login request.");
                        }
                    }
                    else if (endpoint == Endpoint.World)
                    {
                        if (message == 17100 && account is null)
                        {
                            var token = reader.Raw(22);
                            for (var n = 0; n < 5; n++) reader.String();
                            reader.End();
                            account = RemoteWorldTicketConsumer is null
                                ? ConsumeTicket(token, Endpoint.World).AccountId
                                : await RemoteWorldTicketConsumer(token, connection, cancellationToken);
                            world = await CharacterLifecycle.AuthenticateAsync(id, account.Value, connection, cancellationToken);
                            Log($"connection {id}: world ticket accepted, account={account}");
                        }
                        else if (world is not null)
                        {
                            await CharacterLifecycle.HandleAsync(world, message, reader, payload, cancellationToken);
                        }
                        else
                        {
                            await ArchiveUnknownAsync(id, endpoint, message, payload, cancellationToken);
                        }
                    }
                    else
                    {
                        if (zoneDetached)
                        {
                            // Explicit local transport policy: writing a World list on a
                            // different TCP stream is not an acknowledgement from Zone.
                            // This detached transport has no scene lease or business entry;
                            // consume late frames until peer EOF or the existing timeout.
                            Log($"connection {id}: detached Zone frame ignored: message={message}");
                            continue;
                        }
                        if (message == ZonePackets.LoginMessage && account is null)
                        {
                            var started = Stopwatch.GetTimestamp();
                            var token = reader.Raw(22); reader.End();
                            using var entry = await CharacterLifecycle.AuthorizeZoneAsync(token, id, connection.Generation, cancellationToken);
                            var owner = entry.Owner;
                            var selected = entry.Character;
                            var worldId = owner.Id;
                            {
                                leasedCharacter = selected.Id;
                                originatingWorld = worldId;
                                account = owner.AccountId;
                                if (deathRewards is not null) await deathRewards.RecoverAsync(selected.Id);
                                var starter = StarterInventory.ForCharacter(checked((uint)selected.ClassId), selected.Appearance,
                                    inventory.GetDefinition, initialInventory?.Invoke(checked((uint)selected.ClassId)) ?? Array.Empty<StarterInventoryEntry>());
                                var metadataComplete = Stopwatch.GetTimestamp();
                                var selectedScene = scenes.Select(locations.Get(selected.AccountId, selected.Id));
                                zone = new ZoneSession(selected, progress, inventory, starter.Select(item =>
                                    new InitialInventoryItem(item.ContainerId, item.Slot, item.TemplateId, item.Quantity,
                                        item.BindFlags, item.Field58)).ToArray(), selectedScene.Map, itemUseStore, skillCatalog, eidolonCatalog,
                                    strengtheningStore, selectedScene.Definition, npcInteractionCatalog: npcInteractionCatalog,
                                    npcShopPurchases: npcShopPurchases, playerCombatCatalog: playerCombatCatalog,
                                    mainWeaponCatalog: mainWeaponCatalog, weaponResources: weaponResources,
                                    targetSkills: targetSkills,
                                    combatStore: combat, locationStore: locations, hotbarStore: hotbars, questServices: questServices,
                                    reviveServices: reviveServices, monsterRewards: monsterRewards,
                                    landingPoint: selectedScene.LandingPoint, sceneRegistry: scenes, gmModelActions: gmModelActions,
                                    gmGameplay: gmGameplay, adventureRoad: adventureRoad, statPoints: statPoints, weaponExpert: weaponExpert, costumes: costumes,
                                    deathRewardDispatcher: deathRewards, treasureIndexExchanges: treasureIndexExchanges,
                                    characterAppearance: characterAppearance);
                                var sessionComplete = Stopwatch.GetTimestamp();
                                activeZones[selected.Id] = (zone, connection);
                                zone.BindCommandConnection(id);
                                RegisterChat(selected.Id, zone, connection, owner);
                                // A peer close can be observed while its World operation gate
                                // waits for this authentication to finish. Do not publish ready
                                // for a socket whose owner is already closing.
                                if (owner.Closed)
                                    throw new InvalidDataException("The originating World connection is closing.");
                                await connection.SendAsync(ZonePackets.AuthenticationReady(), cancellationToken);
                                Log(FormattableString.Invariant($"connection {id}: zone auth timing: metadata_ms={Stopwatch.GetElapsedTime(started, metadataComplete).TotalMilliseconds:F3}, session_ms={Stopwatch.GetElapsedTime(metadataComplete, sessionComplete).TotalMilliseconds:F3}, send_ms={Stopwatch.GetElapsedTime(sessionComplete).TotalMilliseconds:F3}, total_ms={Stopwatch.GetElapsedTime(started).TotalMilliseconds:F3}"));
                                Log($"connection {id}: local zone ticket accepted, account={account}, character={selected.Id}; awaiting initialization request");
                            }
                        }
                        else if (zone is not null && message is PlayerChatPackets.TextRequest or PlayerChatPackets.PositionRequest)
                        {
                            if (zone.CanPipelineGameplay(message))
                            {
                                var retainedCharacter = leasedCharacter!.Value;
                                var retainedZone = zone;
                                var retainedReader = reader.Fork();
                                if (!gameplay.TrySubmit(checked(payload.Length + 4096L), () =>
                                        HandlePlayerChatAsync(retainedCharacter, retainedZone, retainedReader, message, connection, cancellationToken)))
                                    break;
                            }
                            else await HandlePlayerChatAsync(leasedCharacter!.Value, zone, reader, message, connection, cancellationToken);
                        }
                        else if (zone is not null && ZoneSession.HandlesMessage(message))
                        {
                            if (zone.CanPipelineGameplay(message))
                            {
                                var retainedZone = zone;
                                var retainedReader = reader.Fork();
                                if (!gameplay.TrySubmit(checked(payload.Length + 4096L), async () =>
                                    {
                                        var handled = await retainedZone.HandleAsync(message, retainedReader, connection, cancellationToken);
                                        if (!handled) await ArchiveUnknownAsync(id, endpoint, message, payload, cancellationToken);
                                        else Log($"connection {id}: zone message handled");
                                    })) break;
                                continue;
                            }
                            // Initialization and retirement are whole-owner
                            // barriers. Keep their actual transport/lifecycle
                            // order while ordinary inputs only await admission.
                            await gameplay.DrainAsync(cancellationToken);
                            if (!await zone.HandleAsync(message, reader, connection, cancellationToken))
                            {
                                await ArchiveUnknownAsync(id, endpoint, message, payload, cancellationToken);
                                continue;
                            }
                            Log($"connection {id}: zone message handled");
                            if (zone.SessionExitRequested)
                            {
                                // HandleAsync has released the Zone operation gate. Serialize
                                // cleanup and selection return with this exact World's requests.
                                var exitingCharacter = leasedCharacter!.Value;
                                var returned = await CharacterLifecycle.ReturnToSelectionAsync(originatingWorld!.Value,
                                    account!.Value, exitingCharacter, id, zone, connection, cancellationToken);
                                leasedCharacter = null;
                                zoneDetached = true;
                                if (!returned)
                                {
                                    Log($"connection {id}: no originating World refresh; closing detached Zone transport");
                                    break;
                                }
                                Log($"connection {id}: Zone detached; awaiting client transport close");
                            }
                        }
                        else
                        {
                            await ArchiveUnknownAsync(id, endpoint, message, payload, cancellationToken);
                        }
                    }
                }
            }
            catch (GameCharacterInitializationRetirementException error)
            {
                unresolvedConnections.TryAdd(id, "Partial character initialization retirement remains unresolved.");
                Log($"connection {id}: exact initialization ownership retained: {error.GetType().Name}");
            }
            catch (Exception error) when (Impact.Server.Persistence.StorageFailure.IsDatabase(error) || error is IOException or InvalidDataException or SocketException or CryptographicException or OperationCanceledException or ItemUseOperationException)
            {
                Log($"connection {id}: {error.GetType().Name}: {error.Message}");
            }
            catch (Exception error)
            {
                // Per-connection tasks are retired by the listener. Observe unexpected
                // faults here before cleanup so they cannot silently close gameplay.
                Log($"connection {id}: unexpected {error.GetType().Name}: {error.Message}\n{error.StackTrace}");
            }
            finally
            {
                var gameplayDrained = false;
                try { await gameplay.DrainAsync(close: true); gameplayDrained = true; }
                catch (Exception error)
                {
                    unresolvedConnections.TryAdd(id, "Accepted gameplay retirement remains unresolved.");
                    Log($"connection {id}: gameplay drain unresolved; role/scene ownership retained: {error.GetType().Name}: {error.Message}");
                }
                if (world is not null)
                {
                    await CharacterLifecycle.CloseAsync(world);
                }
                var zoneFinalized = zone is null && !unresolvedConnections.ContainsKey(id);
                if (gameplayDrained && zone is not null)
                {
                    try { await zone.DisposeAsync(); zoneFinalized = true; }
                    catch (Exception error)
                    {
                        unresolvedConnections.TryAdd(id, "Character final save/retirement remains unresolved.");
                        Log($"connection {id}: final character retirement unresolved; ownership retained: {error.GetType().Name}: {error.Message}");
                    }
                }
                if (gameplayDrained && zoneFinalized && leasedCharacter is { } characterId)
                    ReleaseZone(characterId, id, zone, connection);
            }
        }
    }

    private void ReleaseZone(long characterId, long id, ZoneSession? zone, IGameConnection connection)
    {
        RemoveChat(characterId, zone);
        if (zone is not null)
            ((ICollection<KeyValuePair<long, (ZoneSession Session, IGameConnection Connection)>>)activeZones)
                .Remove(new(characterId, (zone, connection)));
        CharacterLifecycle.ReleaseZoneLease(characterId, id, connection.Generation);
    }

    private byte[] IssueTicket(long accountId, Endpoint target, long? characterId = null, long? worldConnectionId = null)
    {
        foreach (var expired in tickets.Where(pair => pair.Value.Expires < DateTimeOffset.UtcNow))
            tickets.TryRemove(expired.Key, out _);
        var token = LocalEndpointTicketCodec.Create(IPAddress.Parse(options.PublicAddress),
            checked((ushort)(target == Endpoint.World ? options.WorldPort : options.ZonePort)));
        tickets[Convert.ToHexString(token)] = new Ticket(accountId, characterId, target,
            DateTimeOffset.UtcNow.AddMinutes(2), worldConnectionId);
        return token;
    }

    private Ticket ConsumeTicket(byte[] token, Endpoint target)
    {
        var key = Convert.ToHexString(token);
        if (!tickets.TryGetValue(key, out var ticket) || ticket.Target != target || ticket.Expires < DateTimeOffset.UtcNow
            || !tickets.TryRemove(key, out ticket))
            throw new InvalidDataException("Expired, unknown or wrong-endpoint local ticket.");
        return ticket;
    }

    // .58 0x14108F4C0: one world record and last-world ID + one flag byte.
    // .58 0x140453410: record +88 is load, +90 status (1), +92 entry gate (nonzero).
    public static byte[] WorldList(ushort port = 6547) => new PacketWriter(5).U16(1)
        .U16(1).String("Local Impact").U32(0).String("127.0.0.1").U16(port).U32(0)
        .U16(0).U16(1).U16(1).U16(1).U16(1).U16(0).U16(0)
        .U16(1).Byte(0).Build();

    private async Task ArchiveUnknownAsync(long id, Endpoint endpoint, ushort message, byte[] payload, CancellationToken cancellationToken)
    {
        var directory = Path.Combine(options.Workspace, "work", "captures", DateTime.Now.ToString("yyyyMMdd"), "local-server", id.ToString());
        Directory.CreateDirectory(directory);
        var filename = $"{DateTime.UtcNow.Ticks}-{endpoint.ToString().ToLowerInvariant()}-{message}.bin";
        await File.WriteAllBytesAsync(Path.Combine(directory, filename), payload, cancellationToken);
        Log($"connection {id}: unknown message archived under work/captures/");
    }

    private static void Log(string message) => Console.WriteLine($"[{DateTimeOffset.Now:O}] {message}");
}
