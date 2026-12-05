using System.Buffers.Binary;
using Impact.Server.Domain;
using Impact.Server.Hosting;
using Impact.Server.Persistence;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Protocol;

internal static class AdventureRoadSkillLevelTests
{
    internal static async Task Run()
    {
        var resources = new ClientResourceCatalog(ClientResourceIdentity.DatabasePath(Directory.GetCurrentDirectory()),
            ClientPlayerAttributeCatalog.CurrentGameSha256, ClientPlayerAttributeCatalog.CurrentPackageIndexSha256);
        var items = new ClientItemCatalog(new(resources.DatabasePath, resources.GameSha256, resources.PackageIndexSha256), resources);
        var main = new ClientMainWeaponCatalog(resources, new ClientMainWeaponStrengtheningAdapter(resources, items.GetItem));
        var attributes = new ClientStrengtheningAttributeCatalog(resources, items.GetItem, main);
        var skills = new ClientSkillCatalog(resources);
        var inventory = new InventorySnapshot([new(0, 30), new(1, 32, InventoryContainerKind.Equipment)], []);
        var growth = new CharacterExperienceStore(new(resources), attributes);
        var profile = growth.PreviewSetLevel(CharacterInitialProfile.Create(131072), inventory, 13).Durable;
        var factory = profile.AttributeBuildPlan!.CreateFactory(901);
        var frame = factory.ReadSnapshot(DateTimeOffset.UtcNow);
        Require(frame.Skills.Level(131072) == 3 && frame.Core!.CriticalDamagePercent == 158,
            "Current whip center did not reach the shared attribute snapshot.");
        IReadOnlyDictionary<ushort, ushort> registered = skills.GetLevelAbilities(profile)
            .ToDictionary(a => a.SkillId, a => (ushort)a.RawValue);
        var original = registered.ToDictionary();
        IReadOnlyDictionary<ushort, ushort> Values(PlayerBattleAttributeSnapshot snapshot)
            => PlayerSkillLevelPackets.Values(snapshot, registered, id => skills.GetByClientId(id)?.ClassMask ?? 0);
        var desired = Values(frame);
        foreach (var pair in registered.Where(pair => skills.GetByClientId(pair.Key)?.ClassMask == 131072 && pair.Value != 0))
            Require(desired[pair.Key] == 16, "L13 plus the center's three levels must display16.");
        Require(registered.SequenceEqual(original), "Presentation overwrote authoritative base skill levels.");
        Require(PlayerSkillLevelPackets.Changes(desired, desired).Count == 0,
            "Unchanged effective levels created recurring notifications.");

        var scene = ZoneSceneRuntime.CreateSharedScene(null);
        var lease = scene.World.RegisterPlayer(901, 901, new(0, 0), profile.CurrentHp, profile.MaxHp,
            profile.Level, attributeProfile: profile);
        await using var view = new ZoneSceneRuntime(scene, lease, skillLevels: Values);
        var output = new MemoryOutput();
        await view.RefreshAsync(output, CancellationToken.None);
        Require(output.Frames.Where(packet => BinaryPrimitives.ReadUInt16LittleEndian(packet)
            == PlayerSkillRegistrationPackets.ValuesMessage).Any(packet => Read(packet).GetValueOrDefault((ushort)52551) == 16),
            "Initial Map observer refresh did not publish the compiled skill level.");
        output.Frames.Clear();
        await view.RefreshAsync(output, CancellationToken.None);
        Require(!output.Frames.Any(packet => BinaryPrimitives.ReadUInt16LittleEndian(packet)
            == PlayerSkillRegistrationPackets.ValuesMessage), "An idle observer resent skill levels.");
        byte[][] group = [];
        void Enqueue(IReadOnlyList<byte[]> frames) => group = frames.Select(packet => packet.ToArray()).ToArray();
        var baseFrame = PlayerSkillRegistrationPackets.UpdateRegisteredStates(registered.ToArray());
        await view.EnqueueCommittedResultAsync(profile, [baseFrame], Enqueue, attributes: frame);
        Require(Read(group[^1]).GetValueOrDefault((ushort)52551) == 16,
            "Committed native group ended with a base level instead of the compiled level.");
        await view.EnqueueCommittedResultAsync(profile, [baseFrame], Enqueue, attributes: frame);
        Require(group.Length == 2 && Read(group[^1])[(ushort)52551] == 16,
            "An unchanged frame failed to restore values overwritten by a base registration.");
        var unrelated = new PacketWriter(50000).Build();
        await view.EnqueueCommittedResultAsync(profile, [unrelated], Enqueue, attributes: frame);
        Require(group.Length == 1 && group[0].AsSpan().SequenceEqual(unrelated),
            "An unrelated common operation resent unchanged skill levels.");

        var changed = registered.ToDictionary();
        changed[52558] = 0; changed[52981] = 13; registered = changed;
        await view.EnqueueCommittedResultAsync(profile,
            [PlayerSkillRegistrationPackets.Replace(52558, 52981, 13)], Enqueue, attributes: frame);
        Require(Read(group[^1]).GetValueOrDefault((ushort)52981) == 16 && !Read(group[^1]).ContainsKey(52558),
            "A specialization variant lost its class bonus or resurrected the retired base key.");

        var up = growth.PreviewSetLevel(profile, inventory, 14).Durable;
        registered = skills.GetLevelAbilities(up).ToDictionary(a => a.SkillId, a => (ushort)a.RawValue);
        var upFrame = up.AttributeBuildPlan!.CreateFactory(901).ReadSnapshot(DateTimeOffset.UtcNow);
        await view.EnqueueCommittedResultAsync(up,
            [PlayerSkillRegistrationPackets.UpdateRegisteredStates(registered.ToArray())], Enqueue, attributes: upFrame);
        Require(Read(group[^1])[(ushort)52551] == 17 && registered[(ushort)52551] == 14,
            "Growth did not preserve separate base14 and effective17.");

        var without = attributes.Rebuild(up with { AdventureRoadNodes = [] }, inventory).Profile;
        var clear = without.AttributeBuildPlan!.CreateFactory(901).ReadSnapshot(DateTimeOffset.UtcNow);
        var refused = false;
        try { await view.EnqueueCommittedResultAsync(without, [], _ => throw new IOException("local refusal"), attributes: clear); }
        catch (IOException) { refused = true; }
        Require(refused, "Local refusal fixture was not exercised.");
        await view.EnqueueCommittedResultAsync(without, [], Enqueue, attributes: clear);
        Require(Read(group[^1])[(ushort)52551] == 14, "Withdrawal did not clear the old bonus after a refused publication.");
        await view.EnqueueCommittedResultAsync(without, [], Enqueue, attributes: clear);
        Require(group.Length == 0, "Withdrawal sent repeated unchanged base levels.");
    }

    private static Dictionary<ushort, ushort> Read(byte[] packet)
    {
        Require(BinaryPrimitives.ReadUInt16LittleEndian(packet) == PlayerSkillRegistrationPackets.ValuesMessage,
            "Expected the current native effective-level value vector.");
        var count = BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(2));
        Require(packet.Length == 4 + count * 4, "Native interleaved WORD vector length differs.");
        var result = new Dictionary<ushort, ushort>();
        for (int index = 0; index < count; index++)
            result.Add(BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(4 + index * 4)),
                BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(6 + index * 4)));
        return result;
    }

    private static void Require(bool value, string message)
    { if (!value) throw new InvalidOperationException(message); }

    private sealed class MemoryOutput : IGameConnection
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
