using Impact.Server.Domain;
using Impact.Server.Hosting;
using Impact.Server.Persistence;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Protocol;

internal static class StorageMapRepairTests
{
    internal static async Task Run()
    {
        var resources = ClientResourceIdentity.OpenData(Directory.GetCurrentDirectory());
        var items = new ClientItemCatalog(new ClientDataCatalog(resources), resources);
        var inventory = new InventoryStore("work/tmp/unused-bank-repair.db", items.GetItem);
        var before = new InventorySnapshot([new(0, 30)], [new(1, 1, 0, 7, 30298, 2)]);
        var bank = CharacterBankInventory.Ensure(before);
        Require(ReferenceEquals(CharacterBankInventory.Ensure(bank), bank) && bank.Items.SequenceEqual(before.Items),
            "Opening bank created duplicate containers or modified items.");
        var container = bank.Containers.Single(c => c.Kind == InventoryContainerKind.Bank);
        _ = InventoryStore.PlanAssetRelocations(1, before, bank);
        var profile = CharacterInitialProfile.Create(16384);
        var state = new CharacterAssetSnapshot(bank, profile, 1, 0, 0);
        var context = new CharacterAssetMutationContext(state, () => 2, () => throw new InvalidOperationException(), _ => false, _ => false);
        var lease = new ScenePlayerLease(1, Guid.NewGuid());
        var npc = new SceneNpcInteractionContext(lease, new("bank-repair"), 100, 10600, Guid.NewGuid());
        var facts = new GameInventorySceneFacts(100, 100, 100, 0, 1, null, [npc]) { BankContext = npc };
        var business = new GameInventoryBusiness(inventory, null!, null);
        PacketReader Move(ushort source, ushort sourceSlot, ushort target, ushort targetSlot) => new(
            new PacketWriter(InventoryRequests.MoveMessage).U16(source).U16(sourceSlot).U16(0)
                .U16(target).U16(targetSlot).U16(0).Build().AsSpan(2).ToArray());
        try
        {
            business.Plan(InventoryRequests.MoveMessage, Move(0, 7, 4, 39), context, 1, facts with { BankContext = null });
            throw new InvalidOperationException("Bank move without NPC capability was accepted.");
        }
        catch (InventoryOperationException) { }
        var stored = business.Plan(InventoryRequests.MoveMessage, Move(0, 7, 4, 39), context, 1, facts);
        var saved = stored.Mutation.Inventory;
        _ = InventoryStore.PlanAssetRelocations(1, before, saved);
        Require(saved.Items.Single() is { InstanceId: 1, Slot: 39, Quantity: 2 } moved && moved.ContainerId == container.Id
            && stored.Mutation.Result.SceneChange?.NpcAuthority == npc
            && stored.Frames.Any(f => BitConverter.ToUInt16(f) == BankPackets.SlotMessage),
            "Bank deposit lost item identity, quantity, common authority or native bank refresh.");
        var withdrawn = business.Plan(InventoryRequests.MoveMessage, Move(4, 39, 0, 8),
            context with { State = state with { Inventory = saved } }, 1, facts);
        Require(withdrawn.Mutation.Inventory.Items.Single() is { InstanceId: 1, ContainerId: 0, Slot: 8, Quantity: 2 },
            "Bank withdrawal did not preserve the original item instance.");
        PacketReader Quick(ushort source, ushort slot, ushort target) => new(new PacketWriter(InventoryRequests.MoveMessage)
            .U16(source).U16(slot).U16(0).U16(target).U16(ushort.MaxValue).U16(ushort.MaxValue).Build().AsSpan(2).ToArray());
        var quickOut = business.Plan(InventoryRequests.MoveMessage, Quick(4, 39, 0),
            context with { State = state with { Inventory = saved } }, 1, facts);
        Require(quickOut.Mutation.Inventory.Items.Single() is { ContainerId: 0, Slot: 0, Quantity: 2 },
            "Native automatic bank withdrawal was rejected as equipment unequip.");
        var quickIn = business.Plan(InventoryRequests.MoveMessage, Quick(0, 0, 4),
            context with { State = state with { Inventory = quickOut.Mutation.Inventory } }, 1, facts);
        Require(quickIn.Mutation.Inventory.Items.Single().ContainerId == container.Id,
            "Automatic bank deposit did not resolve a real destination.");
        _ = InventoryStore.PlanAssetRelocations(1, before, quickIn.Mutation.Inventory);
        var merging = saved with { Items = saved.Items.Append(before.Items.Single() with { InstanceId = 3, Quantity = 1 }).ToArray() };
        var merged = business.Plan(InventoryRequests.MoveMessage, Quick(0, 7, 4),
            context with { State = state with { Inventory = merging } }, 1, facts);
        Require(merged.Mutation.Inventory.Items.Single() is { InstanceId: 1, Quantity: 3 },
            "Quick deposit did not reuse compatible stack merging.");
        var limit = items.GetItem(30298)!.MaxStack;
        var fullBank = bank with { Items = Enumerable.Range(0, container.Capacity)
            .Select(slot => new InventoryItem(100 + slot, 1, container.Id, (ushort)slot, 30298, limit))
            .Append(before.Items.Single()).ToArray() };
        try
        {
            business.Plan(InventoryRequests.MoveMessage, Quick(0, 7, 4),
                context with { State = state with { Inventory = fullBank } }, 1, facts);
            throw new InvalidOperationException("Full bank quick move unexpectedly succeeded.");
        }
        catch (InventoryOperationException error) when (error.Error == InventoryError.StackFull) { }
        Require(fullBank.Items.Last() == before.Items.Single(), "Rejected quick move altered its source.");
        try
        {
            business.Plan(InventoryRequests.MoveMessage, Move(4, 39, 0, 8), context with { State = state with { Inventory = saved } },
                1, facts with { NpcAuthorities = [npc with { Incarnation = Guid.NewGuid() }] });
            throw new InvalidOperationException("Stale bank NPC was accepted.");
        }
        catch (InventoryOperationException) { }
        var native = BankPackets.State(saved, items.GetItem);
        Require(BitConverter.ToUInt16(native) == 11230 && native[13] == 6 && BitConverter.ToUInt16(native, 14) == 40
            && native[16] == 0 && BitConverter.ToUInt16(native, 17) == 5 && native[23] == 1,
            "Bank capacity/group/MSB occupancy layout differs from the current native reader.");
        Require(new ClientNpcInteractionCatalog(resources).IsBankNpc(10600), "Current bank service family did not resolve.");

        // Actual configured elite definition, deliberately outside actor AOI.
        var elite = new ClientSceneCatalog(resources).GetBiologyDefinition(40231);
        Require(elite.MapIconKeys.SequenceEqual(new[] { "map046" }), "Current native map icon field is not loaded.");
        var world = new SharedSceneInstance(new("marker-repair"),
            [new(1, elite.ClientId, new(1000, 1000), IsOffensiveTarget: true, InitialMaxHp: 100)]);
        var player = world.RegisterPlayer(1, 1, new(0, 0), 100, 100);
        var scene = new ZoneSceneDefinition(world, new(), new Dictionary<uint, ZoneScenePresentation>(), 0, 0, []);
        scene.RegisterDefinition(elite);
        await using var view = new ZoneSceneRuntime(scene, player);
        await using var output = new Output();
        await view.RefreshAsync(output, default);
        var marker = output.Frames.Single(f => BitConverter.ToUInt16(f) == SceneMapMarkerPackets.Message);
        var actor = world.Snapshot().Actors.Single(a => a.Kind == SceneActorKind.Biology);
        Require(BitConverter.ToUInt32(marker, 2) == actor.ActorId && BitConverter.ToUInt16(marker, 6) == elite.ClientId
            && BitConverter.ToSingle(marker, 10) == 1000 && BitConverter.ToSingle(marker, 14) == 1000,
            "Off-screen elite marker is absent or has incorrect native coordinates.");
        Require((await view.CaptureVisibleActorIdsAsync(default)).Count == 0, "Map markers widened actor interest.");
        output.Frames.Clear(); await view.RefreshAsync(output, default);
        Require(output.Frames.All(f => BitConverter.ToUInt16(f) != SceneMapMarkerPackets.Message), "Static map marker was resent unchanged.");
        Require(world.TryDamage(player, actor.ActorId, 100, 2000).Accepted, "Marker death reproduction failed.");
        await view.RefreshAsync(output, default);
        Require(output.Frames.Any(f => BitConverter.ToUInt16(f) == SceneMapMarkerPackets.Message && BitConverter.ToUInt16(f, 8) == 1),
            "Dead elite marker remained on the map.");
        Console.WriteLine("PASS current bank deposit/withdrawal, item conservation, stale NPC rejection, native bitmap and off-screen elite marker lifecycle.");
    }

    private static void Require(bool value, string message) { if (!value) throw new InvalidOperationException(message); }
    private sealed class Output : IGameConnection
    {
        internal List<byte[]> Frames { get; } = [];
        public bool IsClosed { get; private set; }
        public Guid Generation { get; } = Guid.NewGuid();
        public ConnectionOutputSnapshot? OutputSnapshot => null;
        public ConnectionInputSnapshot? InputSnapshot => null;
        public Task HandshakeAsync(CancellationToken cancellationToken) => Task.CompletedTask;
        public void EnableReceiveQueue(ConnectionInputOptions? inputOptions = null) { }
        public Task<byte[]?> ReceiveAsync(CancellationToken cancellationToken) => Task.FromResult<byte[]?>(null);
        public Task SendAsync(ReadOnlyMemory<byte> payload, CancellationToken cancellationToken)
        { Frames.Add(payload.ToArray()); return Task.CompletedTask; }
        public async Task SendBatchAsync(IReadOnlyList<byte[]> frames, CancellationToken cancellationToken)
        { foreach (var frame in frames) await SendAsync(frame, cancellationToken); }
        public Task FlushAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
        public async Task<bool> TrySendAsync(ReadOnlyMemory<byte> payload, Func<bool> eligible, CancellationToken cancellationToken)
        { if (!eligible()) return false; await SendAsync(payload, cancellationToken); return true; }
        public void Abort(Exception? reason = null) => IsClosed = true;
        public ValueTask DisposeAsync() { IsClosed = true; return ValueTask.CompletedTask; }
    }
}
