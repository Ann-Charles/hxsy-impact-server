using System.Collections.Concurrent;
using System.Net;
using Impact.Server.Domain;
using Impact.Server.Persistence;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Protocol;
using Impact.Service.Contracts;

namespace Impact.Server.Hosting;

public sealed class GameZoneAuthorizationRejectedException(GameZoneAuthorizationFailure reason) : Exception(
    $"Zone authorization refused before character admission: {reason}.")
{
    public GameZoneAuthorizationFailure Reason { get; } = reason;
}

// This is an in-process Game business boundary. Dependencies are the unique
// existing stores and Zone projection; no callback or live object crosses IPC.
public sealed class GameCharacterLifecycle(CharacterStore store, InventoryStore inventory,
    ItemMallStore mall, ushort zonePort, Func<long, GameOnlineCharacter?> getOnline,
    Func<long, ushort, byte[], CancellationToken, Task> archiveUnknown,
    Action<long, long, ZoneSession, IGameConnection> retireProjection, Action<string> log,
    Func<GameWorldConnectionState, uint, CancellationToken, Task<ItemMallClaimResult>>? claimModernMall = null,
    IPAddress? zoneAddress = null,
    Func<GameWorldConnectionState, byte[], CancellationToken, Task>? guildInput = null)
{
    private readonly ConcurrentDictionary<long, GameWorldConnectionState> worlds = new();
    private readonly ConcurrentDictionary<string, ZoneTicket> zoneTickets = new();
    private readonly ConcurrentDictionary<long, ZoneLease> zoneLeases = new();
    private readonly ConcurrentDictionary<(long, Guid), TakeoverIntent> takeovers = new();
    private sealed record TakeoverIntent(long CharacterId, ZoneLease Lease, DateTimeOffset Expires, Guid Root);

    private sealed record ZoneTicket(long AccountId, long CharacterId, long WorldConnectionId,
        Guid WorldGeneration, long SelectionVersion, DateTimeOffset Expires);
    private sealed record ZoneLease(long ConnectionId, Guid Generation, long WorldConnectionId,
        Guid WorldGeneration, long SelectionVersion, GatewayConnectionIdentity? Route)
    {
        internal TaskCompletionSource Released { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal int TakeoverRequested;
    }

    public async Task<GameWorldConnectionState> AuthenticateAsync(long id, long accountId,
        IGameConnection connection, CancellationToken cancellationToken)
    {
        if (id <= 0 || accountId <= 0 || connection.Generation == Guid.Empty || connection.IsClosed)
            throw new InvalidDataException("A live authenticated World connection is required.");
        var state = new GameWorldConnectionState(id, accountId,
            new CharacterSession(accountId, store, inventory), connection);
        if (!worlds.TryAdd(id, state)) throw new InvalidDataException("Duplicate World connection identity.");
        try
        {
            await state.Gate.WaitAsync(cancellationToken);
            try
            {
                await connection.SendAsync(ServerClockPackets.Synchronize(DateTimeOffset.UtcNow), cancellationToken);
                await state.Characters.SendListAsync(connection, cancellationToken);
            }
            finally { state.Gate.Release(); }
            return state;
        }
        catch
        {
            await CloseAsync(state);
            throw;
        }
    }

    public async Task CloseAsync(GameWorldConnectionState state)
    {
        state.Closed = true;
        takeovers.TryRemove((state.Id, state.Generation), out _);
        await state.Gate.WaitAsync();
        try
        {
            ((ICollection<KeyValuePair<long, GameWorldConnectionState>>)worlds).Remove(new(state.Id, state));
            foreach (var pending in zoneTickets.Where(pair => pair.Value.WorldConnectionId == state.Id
                         && pair.Value.WorldGeneration == state.Generation))
                ((ICollection<KeyValuePair<string, ZoneTicket>>)zoneTickets).Remove(pending);
        }
        finally { state.Gate.Release(); }
    }

    public async Task<GameZoneEntryReservation> AuthorizeZoneAsync(byte[] token, long zoneConnectionId,
        Guid zoneGeneration, CancellationToken cancellationToken, GatewayConnectionIdentity? route = null)
    {
        if (zoneConnectionId <= 0 || zoneGeneration == Guid.Empty)
            throw new GameZoneAuthorizationRejectedException(GameZoneAuthorizationFailure.InvalidConnection);
        if (route is not null && (route.Endpoint != ClientEndpoint.Zone || route.ConnectionId != zoneConnectionId
            || route.ConnectionGeneration != zoneGeneration))
            throw new GameZoneAuthorizationRejectedException(GameZoneAuthorizationFailure.InvalidConnection);
        var key = Convert.ToHexString(token);
        if (!zoneTickets.TryRemove(key, out var ticket) || ticket.Expires < DateTimeOffset.UtcNow
            || !worlds.TryGetValue(ticket.WorldConnectionId, out var owner))
            throw new GameZoneAuthorizationRejectedException(GameZoneAuthorizationFailure.TicketUnavailable);
        await owner.Gate.WaitAsync(cancellationToken);
        try
        {
            if (owner.Closed || owner.Connection.IsClosed || owner.AccountId != ticket.AccountId
                || owner.Generation != ticket.WorldGeneration || owner.SelectionVersion != ticket.SelectionVersion
                || owner.SelectedCharacter != ticket.CharacterId
                || !worlds.TryGetValue(owner.Id, out var current) || !ReferenceEquals(owner, current))
                throw new GameZoneAuthorizationRejectedException(GameZoneAuthorizationFailure.SelectionChanged);
            // Reject the already-owned generation before loading the role.
            // The final TryAdd below still closes concurrent authorization.
            if (zoneLeases.ContainsKey(ticket.CharacterId))
                throw new GameZoneAuthorizationRejectedException(GameZoneAuthorizationFailure.AlreadyConnected);
            var selected = store.List(ticket.AccountId).SingleOrDefault(character => character.Id == ticket.CharacterId)
                ?? throw new GameZoneAuthorizationRejectedException(GameZoneAuthorizationFailure.CharacterUnavailable);
            if (!zoneLeases.TryAdd(selected.Id, new(zoneConnectionId, zoneGeneration, owner.Id,
                    owner.Generation, owner.SelectionVersion, route)))
                throw new GameZoneAuthorizationRejectedException(GameZoneAuthorizationFailure.AlreadyConnected);
            return new GameZoneEntryReservation(owner, selected);
        }
        catch { owner.Gate.Release(); throw; }
    }

    public void ReleaseZoneLease(long characterId, long connectionId, Guid generation)
    {
        if (zoneLeases.TryGetValue(characterId, out var lease)
            && lease.ConnectionId == connectionId && lease.Generation == generation)
            if (((ICollection<KeyValuePair<long, ZoneLease>>)zoneLeases).Remove(new(characterId, lease)))
                lease.Released.TrySetResult();
    }

    // The original authorization reservation still holds this World's gate.
    // The caller has proved no actor was created (including a Map refusal), or
    // joint Abort plus actual Archive Release. It never guesses writer cleanup.
    internal async Task ReturnFailedEntryAsync(GameZoneEntryReservation selection, long zoneId,
        Guid zoneGeneration, ushort? mapClientId)
    {
        var world = selection.Owner; var character = selection.Character;
        selection.RequireActive();
        if (!zoneLeases.TryGetValue(character.Id, out var lease) || lease.ConnectionId != zoneId
            || lease.Generation != zoneGeneration || lease.WorldConnectionId != world.Id
            || lease.WorldGeneration != world.Generation || lease.SelectionVersion != selection.SelectionVersion)
            throw new InvalidDataException("Failed entry lost its original selection/Zone generation.");
        ReleaseZoneLease(character.Id, zoneId, zoneGeneration);
        if (world.Closed || world.Connection.IsClosed || world.SelectedCharacter != character.Id
            || world.SelectionVersion != selection.SelectionVersion) return;
        world.ClearSelection(); world.GlobalCapabilitiesSent = false;
        try
        {
            // Existing native zero +42 selection branch; no failed actor ID or
            // new protocol is synthesized. Map ID is empty when not resolved.
            await world.Connection.SendAsync(SessionExitPackets.WorldSelectionTransition(1, mapClientId ?? 0), CancellationToken.None);
            await world.Characters.SendListAsync(world.Connection, CancellationToken.None);
            await world.Connection.FlushAsync(CancellationToken.None);
        }
        catch (Exception error)
        {
            // This block is presentation-only, after exact writer cleanup and
            // selection clearing. A failed list read/codec/send cannot revive
            // the released entry or turn its terminal result into RPC Unknown.
            log($"Failed-entry World presentation stopped: character={character.Id}; type={error.GetType().Name}.");
            world.Connection.Abort(new IOException("Failed entry returned safely; its World presentation transport retired.", error));
        }
    }

    // The remote Map finalizer calls this only after exact capture, committed
    // final save and both authority fences. It reuses the original World writer.
    internal async Task ReturnRemoteSelectionAsync(long characterId, long zoneId, Guid zoneGeneration,
        ushort mapClientId, CancellationToken cancellationToken, bool automaticMapTransition = false)
    {
        if (!zoneLeases.TryGetValue(characterId, out var lease) || lease.ConnectionId != zoneId
            || lease.Generation != zoneGeneration)
            throw new InvalidDataException("Remote retirement lost its original Zone selection lease.");
        if (!worlds.TryGetValue(lease.WorldConnectionId, out var world))
        {
            ReleaseZoneLease(characterId, zoneId, zoneGeneration);
            return;
        }
        await world.Gate.WaitAsync(cancellationToken);
        try
        {
            if (world.Closed || world.Connection.IsClosed || world.Generation != lease.WorldGeneration
                || world.SelectionVersion != lease.SelectionVersion || world.SelectedCharacter != characterId) return;
            // The caller has completed actual Map and Archive writer fences.
            // Release while this exact World selection is serialized, before
            // its transition can cause a prompt fresh native ticket request.
            ReleaseZoneLease(characterId, zoneId, zoneGeneration);
            world.ClearSelection(); world.GlobalCapabilitiesSent = false;
            await world.Connection.SendAsync(automaticMapTransition
                ? SessionExitPackets.WorldMapTransition(1, checked((uint)characterId), mapClientId)
                : SessionExitPackets.WorldSelectionTransition(1, mapClientId), cancellationToken);
            await world.Characters.SendListAsync(world.Connection, cancellationToken);
            if (Volatile.Read(ref lease.TakeoverRequested) != 0)
            {
                // Present only after committed final save and both authority
                // fences, after the old client has returned to character selection.
                await world.Connection.SendAsync(new PacketWriter(35754).U16(60002).Build(), cancellationToken);
                log($"connection {world.Id}: character={characterId}; notified old client of confirmed login takeover");
            }
        }
        finally { world.Gate.Release(); }
        await world.Connection.FlushAsync(cancellationToken);
    }

    private byte[] IssueZoneTicket(GameWorldConnectionState state, long characterId)
    {
        // A fresh selection invalidates this exact World's previous redirect.
        // Retain at most one outstanding ticket per World generation.
        foreach (var pending in zoneTickets.Where(pair => pair.Value.Expires < DateTimeOffset.UtcNow
                     || pair.Value.WorldConnectionId == state.Id && pair.Value.WorldGeneration == state.Generation))
            ((ICollection<KeyValuePair<string, ZoneTicket>>)zoneTickets).Remove(pending);
        var token = LocalEndpointTicketCodec.Create(zoneAddress ?? IPAddress.Loopback, zonePort);
        if (!zoneTickets.TryAdd(Convert.ToHexString(token), new(state.AccountId, characterId, state.Id,
                state.Generation, state.SelectionVersion, DateTimeOffset.UtcNow.AddMinutes(2))))
            throw new InvalidDataException("A duplicate Zone ticket was generated.");
        return token;
    }

    public async Task HandleAsync(GameWorldConnectionState state, ushort message, PacketReader reader,
        byte[] payload, CancellationToken cancellationToken)
    {
        while (true)
        {
            await state.Gate.WaitAsync(cancellationToken);
            if (state.SelectionReturn is null) break;
            var returning = state.SelectionReturn.Task;
            state.Gate.Release();
            await returning.WaitAsync(cancellationToken);
        }
        try
        {
            if (state.Closed || state.Connection.IsClosed || state.Connection.Generation != state.Generation
                || !worlds.TryGetValue(state.Id, out var current) || !ReferenceEquals(state, current))
                throw new InvalidDataException("The exact World connection has closed or retired.");
            var id = state.Id;
            if (message == 5749)
            {
                // .58 MCP 0x1404518B0: u32 ID, string and one byte.
                var selectedId = reader.U32();
                reader.String(); reader.Byte(); reader.End();
                if (state.SelectedCharacter is { } activeCharacter && zoneLeases.ContainsKey(activeCharacter))
                    throw new InvalidDataException("An active Zone generation must retire before character selection changes.");
                var selected = store.List(state.AccountId).SingleOrDefault(character => character.Id == selectedId)
                    ?? throw new InvalidDataException("Selected character does not belong to the local account.");
                if (await HandleOnlineSelectionAsync(state, selected.Id, cancellationToken)) return;
                state.Select(selected.Id);
                state.GlobalCapabilitiesSent = false;
                var ticket = IssueZoneTicket(state, selected.Id);
                await state.Connection.SendAsync(ZonePackets.Redirect(ticket), cancellationToken);
                log($"connection {id}: selected character={selected.Id}; S->C zone redirect=56472 port={zonePort}");
            }
            else if (state.Characters is not null && await state.Characters.HandleAsync(message, reader, state.Connection, cancellationToken))
            {
                log($"connection {id}: character message handled");
            }
            else if (message == 47547 && state.Characters is not null)
            {
                reader.End(); // Empty registered message; keepalive/reply semantics are unconfirmed.
            }
            else if (message == ItemMallRequests.ReceivableListMessage && state.Characters is not null)
            {
                var query = ItemMallRequests.ParseReceivableList(reader);
                var pending = mall.Pending(state.AccountId, query);
                await state.Connection.SendAsync(ItemMallPackets.ReceivableList(pending), cancellationToken);
                log($"connection {id}: S->C item-mall receivable list=33356 entries={pending.Count} budget={query.Field} cached={query.TailCursor.Length != 0 || query.HeadCursor.Length != 0}");
            }
            else if (message == ItemMallRequests.BalanceMessage && state.SelectedCharacter is not null)
            {
                ItemMallRequests.ParseBalance(reader);
                await state.Connection.SendAsync(ItemMallPackets.Balance(mall.GetBalance(state.AccountId)), cancellationToken);
                log($"connection {id}: S->C local item-mall balance=48600");
            }
            else if (message == ItemMallRequests.CatalogMessage && state.SelectedCharacter is not null)
            {
                var query = ItemMallRequests.ParseCatalog(reader);
                var accountCatalog = mall.GetAccountCatalog(state.AccountId);
                var currentCatalog = accountCatalog.Catalog;
                // A cached catalog is also queried by category shortcuts. Replacing it
                // emits the native catalog-complete event, which resets that selection.
                if (query.CurrentVersion != currentCatalog.Version)
                    foreach (var packet in ItemMallPackets.CatalogChunks(currentCatalog))
                        await state.Connection.SendAsync(packet, cancellationToken);
                // S362 creates/replaces rows and clears their counters; apply account usage afterward.
                foreach (var packet in ItemMallPackets.QuotaUsageChunks(accountCatalog.QuotaUsage))
                    await state.Connection.SendAsync(packet, cancellationToken);
                log($"connection {id}: S->C local item-mall catalog=362 version={currentCatalog.Version} cached={query.CurrentVersion} entries={currentCatalog.Products.Count}; " +
                    $"quota_usage=19611 rows={accountCatalog.QuotaUsage.Count}");
            }
            else if (message == ItemMallRequests.PurchaseMessage && state.SelectedCharacter is not null)
            {
                var request = ItemMallRequests.ParsePurchase(reader);
                var result = getOnline(state.SelectedCharacter.Value) is { } online
                    ? await online.Session.PurchaseMallAsync(mall, state.AccountId, request, cancellationToken)
                    : mall.Purchase(state.AccountId, state.SelectedCharacter.Value, request);
                // Counts were captured in the committed purchase transaction; never retry the purchase on send failure.
                foreach (var packet in ItemMallPackets.QuotaUsageChunks(result.QuotaUsage))
                    await state.Connection.SendAsync(packet, cancellationToken);
                await state.Connection.SendAsync(ItemMallPackets.PurchaseResult(result), cancellationToken);
                log($"connection {id}: item-mall purchase status={result.Status}; response=59851; " +
                    $"category={request.Category}, position={request.Position}, quantity={request.Quantity}, " +
                    $"version={request.Version}, reason={result.RejectionReason ?? "committed"}, quota_rows={result.QuotaUsage.Count}");
            }
            else if (message == ItemMallRequests.ClaimMessage && state.SelectedCharacter is not null)
            {
                var deliveryId = ItemMallRequests.ParseClaim(reader);
                var result = getOnline(state.SelectedCharacter.Value) is { } active
                    ? await active.Session.ClaimMallAsync(mall, state.AccountId, deliveryId, active.Connection, cancellationToken)
                    : claimModernMall is not null
                        ? await claimModernMall(state, deliveryId, cancellationToken)
                        : new ItemMallClaimResult(99, deliveryId);
                await state.Connection.SendAsync(ItemMallPackets.ClaimResult(result), cancellationToken);
                log($"connection {id}: item-mall claim status={result.Status}; response=46355");
            }
            else if (message == GuildPackets.UpdateMessage && state.SelectedCharacter is not null && guildInput is not null)
            {
                await guildInput(state,payload,cancellationToken);
            }
            else if (message == GlobalPropertyPackets.PropertiesRequest && state.SelectedCharacter is not null)
            {
                reader.End();
                // .58 emits C22971 on World after S8383 creates the player and UI.
                // Send the complete local map once per selection, retaining Dress capability 133.
                if (!state.GlobalCapabilitiesSent)
                {
                    await state.Connection.SendAsync(GlobalPropertyPackets.InitialCapabilities(), cancellationToken);
                    state.GlobalCapabilitiesSent = true;
                    log($"connection {id}: S->C post-initialization capabilities=63789");
                }
            }
            else if (message == 14285 && state.SelectedCharacter is not null)
            {
                reader.End(); // Separate empty World follow-up; reply semantics remain unconfirmed.
            }
            else if (message == 35305)
            {
                log($"connection {id}: world client data reported; payload omitted");
            }
            else
            {
                await archiveUnknown(id, message, payload, cancellationToken);
            }
        }
        finally { state.Gate.Release(); }
    }

    // Called with only the NEW World's selection gate held. Retirement uses
    // Gateway's actual accepted input prefix and existing Map/Archive fences.
    private async Task<bool> HandleOnlineSelectionAsync(GameWorldConnectionState state, long character,
        CancellationToken cancellationToken)
    {
        var key = (state.Id, state.Generation);
        if (!zoneLeases.TryGetValue(character, out var lease))
        { takeovers.TryRemove(key, out _); return false; }
        if (!takeovers.TryGetValue(key, out var intent) || intent.CharacterId != character
            || !ReferenceEquals(intent.Lease, lease) || intent.Expires < DateTimeOffset.UtcNow)
        {
            takeovers[key] = new(character, lease, DateTimeOffset.UtcNow.AddMinutes(2), Guid.NewGuid());
            await SelectionNoticeAsync(state, 60000, cancellationToken);
            log($"connection {state.Id}: online character={character}; warned for exact Zone generation={lease.Generation:N}");
            return true;
        }
        // A same-World request must never wait for retirement under that World's
        // gate. Never authorize a different account from a numeric character ID.
        var oldWorld = worlds.GetValueOrDefault(lease.WorldConnectionId);
        if (lease.WorldConnectionId == state.Id || lease.Route is null
            || oldWorld is not null && oldWorld.AccountId != state.AccountId)
        { await SelectionNoticeAsync(state, 60001, cancellationToken); return true; }
        var route = oldWorld?.Connection as Impact.Game.GameGatewayConnection;
        if (route?.Identity.Gateway != lease.Route.Gateway)
            route = state.Connection as Impact.Game.GameGatewayConnection;
        if (route?.Identity.Gateway != lease.Route.Gateway)
        { await SelectionNoticeAsync(state, 60001, cancellationToken); return true; }
        try
        {
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            deadline.CancelAfter(TimeSpan.FromSeconds(15));
            // Bound to the exact old lease, never to a later character session.
            Interlocked.Exchange(ref lease.TakeoverRequested, 1);
            await route.RetireZoneAsync(lease.Route, intent.Root, deadline.Token);
            await lease.Released.Task.WaitAsync(deadline.Token);
        }
        catch (Exception error) when (error is IOException or OperationCanceledException or InvalidDataException)
        {
            log($"connection {state.Id}: takeover character={character}; original retirement pending; type={error.GetType().Name}");
            if (!cancellationToken.IsCancellationRequested)
                await SelectionNoticeAsync(state, 60001, cancellationToken);
            return true;
        }
        // Another contender may have obtained a new lease after this exact
        // retirement. Re-arm a warning; never evict an unconfirmed generation.
        if (zoneLeases.ContainsKey(character))
        {
            takeovers.TryRemove(key, out _);
            return await HandleOnlineSelectionAsync(state, character, cancellationToken);
        }
        takeovers.TryRemove(key, out _);
        log($"connection {state.Id}: takeover character={character}; original Zone saved and released");
        return false;
    }

    private static async Task SelectionNoticeAsync(GameWorldConnectionState state, ushort code, CancellationToken token)
    {
        // .63 35754 is u16,14119AEB0 ->14041B630 clears the native busy
        // flag before invoking the selection callback. Local SDK handles only
        // reserved local codes60000/60001/60002; no redirect/ticket is issued here.
        await state.Characters.SendListAsync(state.Connection, token);
        await state.Connection.SendAsync(new PacketWriter(35754).U16(code).Build(), token);
        await state.Connection.FlushAsync(token);
    }

    // Called under this World's operation gate. A character ID alone cannot
    // authorize publication to a Map route owned by a different World selection.
    internal bool OwnsZoneRoute(GameWorldConnectionState world, long zoneId, Guid zoneGeneration)
        => !world.Closed && !world.Connection.IsClosed && world.SelectedCharacter is { } character
            && worlds.TryGetValue(world.Id, out var registered) && ReferenceEquals(registered, world)
            && zoneLeases.TryGetValue(character, out var lease) && lease.ConnectionId == zoneId && lease.Generation == zoneGeneration
            && lease.WorldConnectionId == world.Id && lease.WorldGeneration == world.Generation && lease.SelectionVersion == world.SelectionVersion;

    public async Task<bool> ReturnToSelectionAsync(long worldId, long accountId, long characterId,
        long zoneId, ZoneSession zone, IGameConnection zoneConnection, CancellationToken cancellationToken)
    {
        if (!zoneLeases.TryGetValue(characterId, out var lease)
            || lease.ConnectionId != zoneId || lease.Generation != zoneConnection.Generation
            || lease.WorldConnectionId != worldId)
            throw new InvalidDataException("The old Zone generation has no current character retirement lease.");
        if (!worlds.TryGetValue(worldId, out var world))
        {
            await zone.DisposeAsync();
            retireProjection(characterId, zoneId, zone, zoneConnection);
            log($"character={characterId}: originating World connection={worldId} is gone; selection not published");
            return false;
        }
        var returning = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        await world.Gate.WaitAsync(cancellationToken);
        try
        {
            if (world.AccountId != accountId || world.Generation != lease.WorldGeneration
                || world.SelectionVersion != lease.SelectionVersion || world.SelectedCharacter != characterId)
                throw new InvalidDataException("The exact World selection no longer owns this Zone generation.");
            if (world.SelectionReturn is not null)
                throw new InvalidDataException("World selection already has an ordered Zone return.");
            world.SelectionReturn = returning;
        }
        finally { world.Gate.Release(); }
        try
        {
            // Reserve this exact World's selection while all disposal and wire
            // draining happens outside its gate. Conflicting World requests wait
            // on the reservation outside the gate and then revalidate selection.
            await zone.DisposeAsync();
            retireProjection(characterId, zoneId, zone, zoneConnection);
            try { await zoneConnection.FlushAsync(cancellationToken); }
            catch (IOException) when (zoneConnection.IsClosed)
            {
                log($"character={characterId}: old Zone transport is closed; unsent presentation is rebuilt on reentry");
            }
            await world.Gate.WaitAsync(cancellationToken);
            try
            {
                if (world.Closed || world.AccountId != accountId || world.SelectedCharacter != characterId
                    || world.Generation != lease.WorldGeneration || world.SelectionVersion != lease.SelectionVersion
                    || !worlds.TryGetValue(worldId, out var current) || !ReferenceEquals(world, current))
                {
                    log($"character={characterId}: originating World selection no longer matches; selection not published");
                    return false;
                }
                world.ClearSelection();
                world.GlobalCapabilitiesSent = false;
                // S23181 owns the old scene transition. Its +42 branch selects menu
                // return or automatic migration; S60647 then completes the fresh list.
                var mapId = zone.ReturnMapClientId;
                await world.Connection.SendAsync(zone.AutomaticMapTransition
                    ? SessionExitPackets.WorldMapTransition(1, checked((uint)characterId), mapId)
                    : SessionExitPackets.WorldSelectionTransition(1, mapId), cancellationToken);
                await world.Characters.SendListAsync(world.Connection, cancellationToken);
                log($"connection {worldId}: character={characterId} exited Zone; transition=23181 map={mapId}, fresh selection list=60647 queued");
            }
            finally { world.Gate.Release(); }
            await world.Connection.FlushAsync(cancellationToken);
            log($"connection {worldId}: character={characterId} selection return wire prefix complete");
            return true;
        }
        finally
        {
            await world.Gate.WaitAsync();
            try { if (ReferenceEquals(world.SelectionReturn, returning)) world.SelectionReturn = null; }
            finally { world.Gate.Release(); returning.TrySetResult(); }
        }
    }

}

public sealed record GameOnlineCharacter(ZoneSession Session, IGameConnection Connection);

// The exact World transport owns the FIFO selection and complete list prefix.
public sealed class GameWorldConnectionState(long id, long accountId, CharacterSession characters,
    IGameConnection connection)
{
    public long Id { get; } = id;
    public long AccountId { get; } = accountId;
    public Guid Generation { get; } = connection.Generation;
    public CharacterSession Characters { get; } = characters;
    public IGameConnection Connection { get; } = connection;
    internal SemaphoreSlim Gate { get; } = new(1, 1);
    private long selectedCharacter;
    public long? SelectedCharacter
    {
        get { var selected = Volatile.Read(ref selectedCharacter); return selected == 0 ? null : selected; }
    }
    public long SelectionVersion { get; private set; }
    internal bool GlobalCapabilitiesSent { get; set; }
    internal TaskCompletionSource? SelectionReturn;
    internal volatile bool Closed;

    internal void Select(long characterId)
    {
        if (characterId <= 0) throw new InvalidDataException("A real character identity is required.");
        SelectionVersion = checked(SelectionVersion + 1);
        Volatile.Write(ref selectedCharacter, characterId);
    }

    internal void ClearSelection()
    {
        SelectionVersion = checked(SelectionVersion + 1);
        Volatile.Write(ref selectedCharacter, 0);
    }
}

public sealed class GameZoneEntryReservation(GameWorldConnectionState owner, Character character) : IDisposable
{
    public GameWorldConnectionState Owner { get; } = owner;
    public Character Character { get; } = character;
    public long SelectionVersion { get; } = owner.SelectionVersion;
    private int disposed;
    internal void RequireActive()
    {
        if (Volatile.Read(ref disposed) != 0) throw new InvalidOperationException("Entry reservation is already retired.");
    }
    public void Dispose()
    {
        if (Interlocked.Exchange(ref disposed, 1) == 0) Owner.Gate.Release();
    }
}
