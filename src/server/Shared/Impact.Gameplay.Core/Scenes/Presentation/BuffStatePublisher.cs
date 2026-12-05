using System.Buffers.Binary;
using Impact.Server.Domain;
using Impact.Server.Protocol;

namespace Impact.Server.Hosting;

// One publisher per observer connection, shared by item/combat/Fury adapters.
// This gate never owns a SQLite/world transaction or calls back into a scene.
public sealed class BuffStatePublisher
{
    private readonly BuffDisplayLifecycle lifecycle = new();
    private readonly SemaphoreSlim gate = new(1, 1);
    private readonly TimeProvider time;
    private readonly long started;
    private readonly Func<byte> nextRevision;
    private int revision;

    public BuffStatePublisher(Func<byte>? nextRevision = null, TimeProvider? timeProvider = null)
    {
        time = timeProvider ?? TimeProvider.System;
        started = time.GetTimestamp();
        this.nextRevision = nextRevision ?? (() => unchecked((byte)Interlocked.Increment(ref revision)));
    }

    public async Task SynchronizeAsync(IGameConnection connection, BuffSourceKind source,
        IReadOnlyList<BuffDisplayState> desired, BuffDisplayTime at,
        Func<CombatEffectEntity, bool> visible, CancellationToken cancellationToken)
    {
        await gate.WaitAsync(cancellationToken);
        try
        {
            var batch = lifecycle.Prepare(source, desired, at, time.GetElapsedTime(started), visible, nextRevision);
            await connection.SendBatchAsync(batch.Packets, cancellationToken);
            batch.Commit();
            Log(batch, source.ToString());
        }
        finally { gate.Release(); }
    }

    public async Task FlushAsync(IGameConnection connection, Func<CombatEffectEntity, bool> visible,
        CancellationToken cancellationToken)
    {
        await gate.WaitAsync(cancellationToken);
        try
        {
            var batch = lifecycle.PrepareRefresh(time.GetElapsedTime(started), visible);
            await connection.SendBatchAsync(batch.Packets, cancellationToken);
            batch.Commit();
            Log(batch, "DeferredRefresh");
        }
        finally { gate.Release(); }
    }

    // Common Map completion owns a fixed plaintext group. Commit the display
    // revision only after that group is admitted to its sole writer; no socket
    // acknowledgement or storage operation runs in this publication turn.
    public void EnqueueItemRecovery(IReadOnlyList<ItemBuffState> fixedEffects, CombatEffectEntity owner,
        BuffDisplayTime at, Action<IReadOnlyList<byte[]>> enqueue)
    {
        ArgumentNullException.ThrowIfNull(fixedEffects);
        // A committed recovery result may wait past a finite icon's deadline.
        // Keep its actual HP/tick result fixed, but render only the icon's
        // remaining lifetime at publication. An elapsed desired icon is its
        // ordinary removal, never a reason to retry the committed operation.
        var desired = fixedEffects.Where(buff => checked(buff.ExpiresUtcMs * TimeSpan.TicksPerMillisecond) > at.UtcTicks)
            .Select(buff => new BuffDisplayState(
                new(BuffSourceKind.ItemRecovery, owner, buff.InstanceId.ToString(System.Globalization.CultureInfo.InvariantCulture)),
                buff.EffectId, owner.ActorId, new(1, 0, 1, ushort.MaxValue, 0), BuffClockDomain.Utc,
                checked(buff.ExpiresUtcMs * TimeSpan.TicksPerMillisecond))).ToArray();
        EnqueueSynchronized(BuffSourceKind.ItemRecovery, desired, at, entity => entity == owner, enqueue);
    }

    public void EnqueueSynchronized(BuffSourceKind source, IReadOnlyList<BuffDisplayState> desired,
        BuffDisplayTime at, Func<CombatEffectEntity, bool> visible, Action<IReadOnlyList<byte[]>> enqueue)
    {
        gate.Wait();
        try
        {
            var batch = lifecycle.Prepare(source, desired, at, time.GetElapsedTime(started), visible, nextRevision);
            enqueue(batch.Packets); batch.Commit(); Log(batch, source.ToString());
        }
        finally { gate.Release(); }
    }

    public async Task ClearAsync()
    {
        await gate.WaitAsync();
        try { lifecycle.Clear(); }
        finally { gate.Release(); }
    }

    private static void Log(BuffDisplayLifecycle.Publication batch, string source)
    {
        foreach (var packet in batch.Packets)
        {
            var message = BinaryPrimitives.ReadUInt16LittleEndian(packet);
            var metadata = message == BuffPackets.AddMessage
                ? $", nativeSource={BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(25))}, "
                    + $"remainingTenths={unchecked((int)BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(10)))}, "
                    + $"stack={BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(15))}, revision={packet[14]}"
                : message == BuffPackets.RemoveMessage
                    ? $", nativeSource={BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(15))}, revision={packet[10]}"
                    : $", revision={packet[10]}";
            Console.WriteLine($"[{DateTimeOffset.Now:O}] buff publication: source={source}, message={message}, actor={BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(2))}, effect={BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(6))}{metadata}");
        }
    }
}
