using System.Reflection;
using Impact.Game;
using Impact.Persistence.Contracts;
using Impact.Server.Hosting;
using Impact.Server.Protocol;
using Impact.Service.Contracts;

internal static partial class FiveServicePublicFoundationTests
{
    internal static async Task EarlyEntryRejection()
    {
        var game = Identity(ServiceKind.Game); var gateway = Identity(ServiceKind.Gateway);
        var connection = new GatewayConnectionIdentity(gateway, 6, Guid.NewGuid(), ClientEndpoint.Zone);
        var request = new GameZoneEntryRequest(connection, 1, [1, 2, 3]); var root = Guid.NewGuid();
        var negatives = new GameZoneEntryRejections(game, 2);
        var receipt = negatives.Record(request, root, GameZoneAuthorizationFailure.AlreadyConnected);
        var resolution = new GameZoneEntryResolution(connection, null, true, 0) { EarlyRejection = receipt };
        resolution.Validate(game, connection, root);
        var restored = ArchiveJson.DeserializeValue<GameZoneEntryResolution>(ArchiveJson.ToElement(resolution));
        restored.Validate(game, connection, root);
        Require(restored.Admission is null && restored.RejectedOwnerRelease is null
            && restored.EarlyRejection == receipt && restored.UnresolvedOperations == 0,
            "An early refusal fabricated actor/Archive writer evidence or lost its certain terminal decision.");
        Require(negatives.Replay(request, root) == receipt && negatives.Observe(new(connection, root)) == receipt
            && negatives.Record(request, root, GameZoneAuthorizationFailure.AlreadyConnected) == receipt,
            "Original early-entry replay reauthorized the ticket or changed its fixed negative outcome.");
        Expect<InvalidDataException>(() => negatives.Replay(request with { Plaintext = [1, 2, 4] }, root));
        Expect<InvalidDataException>(() => negatives.Replay(request, Guid.NewGuid()));
        Expect<InvalidDataException>(() => negatives.Observe(new(connection, Guid.NewGuid())));
        Expect<InvalidDataException>(() => negatives.Record(request, root, GameZoneAuthorizationFailure.TicketUnavailable));
        Expect<ServiceContractException>(() => resolution.Validate(Identity(ServiceKind.Game), connection, root));
        Expect<ServiceContractException>(() => resolution.Validate(game, connection with { ConnectionGeneration = Guid.NewGuid() }, root));
        Expect<ServiceContractException>(() => (resolution with { UnresolvedOperations = 1 }).Validate(game, connection, root));
        Expect<ServiceContractException>(() => (resolution with { RejectedBeforeExecution = false }).Validate(game, connection, root));
        Expect<ServiceContractException>(() => (resolution with { RejectedOwnerRelease = new(null!, null!) }).Validate(game, connection, root));
        Expect<ServiceContractException>(() => new GameZoneEntryResolution(connection, null, true, 0).Validate(game, connection, root));
        Expect<ServiceContractException>(() => (receipt with { Reason = (GameZoneAuthorizationFailure)0 }).Validate(game, connection, root));

        // Real public authorization boundary, with no store/PG/Map authority.
        // The first denial must occur before any null storage dependency is used.
        var lifecycle = new GameCharacterLifecycle(null!, null!, null!, 6548, _ => null,
            (_, _, _, _) => Task.CompletedTask, (_, _, _, _) => { }, _ => { });
        await Refused([], 0, Guid.NewGuid(), GameZoneAuthorizationFailure.InvalidConnection);
        await Refused(new byte[22], 6, connection.ConnectionGeneration, GameZoneAuthorizationFailure.TicketUnavailable);

        var output = new EntryTestOutput();
        var world = new GameWorldConnectionState(101, 7, new CharacterSession(7, null!), output); world.Select(191);
        var flags = BindingFlags.Instance | BindingFlags.NonPublic;
        var lifecycleType = typeof(GameCharacterLifecycle);
        object Field(string name) => lifecycleType.GetField(name, flags)!.GetValue(lifecycle)!;
        void Add(object dictionary, object key, object value)
            => Require((bool)dictionary.GetType().GetMethod("TryAdd")!.Invoke(dictionary, [key, value])!, "Authorization fixture insertion failed.");
        Add(Field("worlds"), world.Id, world);
        var leaseType = lifecycleType.GetNestedType("ZoneLease", BindingFlags.NonPublic)!;
        var originalLease = Activator.CreateInstance(leaseType,
            [700L, Guid.NewGuid(), world.Id, world.Generation, world.SelectionVersion])!;
        Add(Field("zoneLeases"), 191L, originalLease);
        var token = Enumerable.Repeat((byte)7, 22).ToArray();
        var ticketType = lifecycleType.GetNestedType("ZoneTicket", BindingFlags.NonPublic)!;
        Add(Field("zoneTickets"), Convert.ToHexString(token), Activator.CreateInstance(ticketType,
            [7L, 191L, world.Id, world.Generation, world.SelectionVersion, DateTimeOffset.UtcNow.AddMinutes(1)])!);
        await Refused(token, 6, connection.ConnectionGeneration, GameZoneAuthorizationFailure.AlreadyConnected);
        var existing = Field("zoneLeases").GetType().GetProperty("Item")!.GetValue(Field("zoneLeases"), [191L]);
        Require(ReferenceEquals(existing, originalLease) && world.Gate.Wait(0),
            "A new rejected Zone cleared the existing lease or retained the World selection gate.");
        world.Gate.Release();
        await Refused(token, 6, connection.ConnectionGeneration, GameZoneAuthorizationFailure.TicketUnavailable);
        Require(ReferenceEquals(Field("zoneLeases").GetType().GetProperty("Item")!.GetValue(Field("zoneLeases"), [191L]), originalLease),
            "Replaying a consumed rejected ticket replaced the original active Zone lease.");

        async Task Refused(byte[] inputToken, long id, Guid generation, GameZoneAuthorizationFailure expected)
        {
            try { using var admitted = await lifecycle.AuthorizeZoneAsync(inputToken, id, generation, CancellationToken.None); }
            catch (GameZoneAuthorizationRejectedException error)
            { Require(error.Reason == expected, "Authorization changed its explicit early refusal category."); return; }
            throw new InvalidOperationException("An invalid authorization unexpectedly granted a role selection.");
        }
    }

    private sealed class EntryTestOutput : IGameConnection
    {
        public bool IsClosed => false;
        public Guid Generation { get; } = Guid.NewGuid();
        public ConnectionOutputSnapshot? OutputSnapshot => null;
        public ConnectionInputSnapshot? InputSnapshot => null;
        public Task HandshakeAsync(CancellationToken cancellationToken) => Task.CompletedTask;
        public void EnableReceiveQueue(ConnectionInputOptions? inputOptions = null) { }
        public Task<byte[]?> ReceiveAsync(CancellationToken cancellationToken) => Task.FromResult<byte[]?>(null);
        public Task SendAsync(ReadOnlyMemory<byte> payload, CancellationToken cancellationToken) => throw new InvalidOperationException("Refused entry cannot publish.");
        public Task SendBatchAsync(IReadOnlyList<byte[]> frames, CancellationToken cancellationToken) => throw new InvalidOperationException("Refused entry cannot publish.");
        public Task FlushAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task<bool> TrySendAsync(ReadOnlyMemory<byte> payload, Func<bool> eligible, CancellationToken cancellationToken) => Task.FromResult(false);
        public void Abort(Exception? reason = null) { }
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
