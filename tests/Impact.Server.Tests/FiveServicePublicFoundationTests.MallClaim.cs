using System.Reflection;
using Impact.Server.Domain;
using Impact.Server.Hosting;
using Impact.Server.Protocol;

internal static partial class FiveServicePublicFoundationTests
{
    internal static async Task ModernMallClaimIngress()
    {
        var output = new MallClaimOutput();
        var applied = 0;
        var zoneGeneration = Guid.NewGuid();
        GameCharacterLifecycle? lifecycle = null;
        lifecycle = new(null!, null!, null!, 6548, _ => null,
            (_, _, _, _) => Task.CompletedTask, (_, _, _, _) => { }, _ => { },
            (world, delivery, _) =>
            {
                // No local ZoneSession exists. The modern bridge owns the actual eligibility check.
                var authorized = lifecycle!.OwnsZoneRoute(world, 700, zoneGeneration);
                if (authorized) applied++;
                return Task.FromResult(new ItemMallClaimResult((ushort)(authorized ? 0 : 99), delivery));
            });
        var world = new GameWorldConnectionState(101, 7, new CharacterSession(7, null!), output); world.Select(191);
        var flags = BindingFlags.Instance | BindingFlags.NonPublic;
        object Field(string name) => typeof(GameCharacterLifecycle).GetField(name, flags)!.GetValue(lifecycle)!;
        void Add(object dictionary, object key, object value)
            => Require((bool)dictionary.GetType().GetMethod("TryAdd")!.Invoke(dictionary, [key, value])!, "Mall ingress fixture registration failed.");
        Add(Field("worlds"), world.Id, world);
        var leaseType = typeof(GameCharacterLifecycle).GetNestedType("ZoneLease", BindingFlags.NonPublic)!;
        Add(Field("zoneLeases"), 191L, Activator.CreateInstance(leaseType,
            [700L, zoneGeneration, world.Id, world.Generation, world.SelectionVersion])!);
        Require(lifecycle.OwnsZoneRoute(world, 700, zoneGeneration)
            && !lifecycle.OwnsZoneRoute(world, 701, zoneGeneration)
            && !lifecycle.OwnsZoneRoute(world, 700, Guid.NewGuid()), "Mall source ignored exact Zone identity.");
        var impostor = new GameWorldConnectionState(world.Id, world.AccountId, world.Characters, output); impostor.Select(191);
        Require(!lifecycle.OwnsZoneRoute(impostor, 700, zoneGeneration), "A different World object reused the original selection lease.");
        await Claim(45, 0);
        Require(applied == 1, "Modern mall callback was bypassed because no local ZoneSession existed.");
        world.Select(191); // Same role, different selection generation must still be refused.
        await Claim(46, 99);
        Require(applied == 1, "A stale World selection mutated a role's delivery.");

        async Task Claim(uint delivery, ushort expected)
        {
            var packet = new PacketWriter(ItemMallRequests.ClaimMessage).U32(delivery).Build();
            await lifecycle.HandleAsync(world, ItemMallRequests.ClaimMessage, new PacketReader(packet.AsSpan(2).ToArray()), packet, CancellationToken.None);
            var response = new PacketReader(output.Packets.Last());
            Require(response.U16() == ItemMallPackets.ClaimResultMessage && response.U16() == expected && response.U32() == delivery,
                "Modern mall claim lost the native World result or original delivery identity.");
            response.End();
        }
    }

    private sealed class MallClaimOutput : IGameConnection
    {
        internal List<byte[]> Packets { get; } = [];
        public bool IsClosed => false;
        public Guid Generation { get; } = Guid.NewGuid();
        public ConnectionOutputSnapshot? OutputSnapshot => null;
        public ConnectionInputSnapshot? InputSnapshot => null;
        public Task HandshakeAsync(CancellationToken cancellationToken) => Task.CompletedTask;
        public void EnableReceiveQueue(ConnectionInputOptions? inputOptions = null) { }
        public Task<byte[]?> ReceiveAsync(CancellationToken cancellationToken) => Task.FromResult<byte[]?>(null);
        public Task SendAsync(byte[] payload, CancellationToken cancellationToken) { Packets.Add(payload.ToArray()); return Task.CompletedTask; }
        public Task SendAsync(ReadOnlyMemory<byte> payload, CancellationToken cancellationToken) { Packets.Add(payload.ToArray()); return Task.CompletedTask; }
        public Task SendBatchAsync(IReadOnlyList<byte[]> payloads, CancellationToken cancellationToken)
        { Packets.AddRange(payloads.Select(payload => payload.ToArray())); return Task.CompletedTask; }
        public Task<bool> TrySendAsync(ReadOnlyMemory<byte> payload, Func<bool> eligible, CancellationToken cancellationToken)
        { if (!eligible()) return Task.FromResult(false); Packets.Add(payload.ToArray()); return Task.FromResult(true); }
        public Task FlushAsync(CancellationToken cancellationToken) => Task.CompletedTask;
        public Task<bool> WaitForActivityAsync(TimeSpan delay, CancellationToken cancellationToken) => Task.FromResult(false);
        public void Abort(Exception? reason = null) { }
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
