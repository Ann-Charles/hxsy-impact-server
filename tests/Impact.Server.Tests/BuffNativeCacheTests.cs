using System.Buffers.Binary;
using Impact.Server.Domain;
using Impact.Server.Protocol;

internal static class BuffNativeCacheTests
{
    public static Task Run()
    {
        foreach (var multi in new[] { false, true }) Verify(multi);
        return Task.CompletedTask;
    }
    private static void Verify(bool multi)
    {
        var owner = new CombatEffectEntity(0xC00001B0, Guid.NewGuid());
        var lifecycle = new BuffDisplayLifecycle();
        var client = new NativeBiologyCache(multi);
        byte revision = 0;
        BuffDisplayState View(string origin, uint source, ushort stack) => new(new(BuffSourceKind.Combat, owner, origin),
            52404, source, new(stack, 0, 85, 10, 0), BuffClockDomain.Scene, TimeSpan.FromSeconds(20).Ticks, multi)
            { Periodic = true };
        var a = View("a", 11, 1); var b = View("b", 12, 1);
        void Sync(BuffDisplayState[] states, int second)
        {
            var batch = lifecycle.Prepare(BuffSourceKind.Combat, states,
                new(0, TimeSpan.FromSeconds(second)), TimeSpan.FromSeconds(second), _ => true, () => ++revision);
            foreach (var packet in batch.Packets) client.Receive(packet);
            batch.Commit();
            Require(client.Cached.Count == states.Length && client.Live.Count == states.Length,
                "Native biology cache retained duplicate/removed sources after publication.");
            foreach (var state in states)
                Require(client.Cached.Single(c => c.Source == state.SourceKey).Stack == state.Presentation.StackCount
                    && client.Live[state.SourceKey].Stack == state.Presentation.StackCount,
                    "Multisource live state ignored refreshed stack metadata.");
            Require(client.SecondaryPresent == (states.Length != 0), "Effect-wide secondary index was not restored for survivors.");
        }
        Sync(multi ? [a, b] : [a], 0);
        // Stack and real duration renewal must replace the exact native slot.
        a = a with { Presentation = a.Presentation with { StackCount = 2 }, Generation = 1 };
        Sync(multi ? [a, b] : [a], 1);
        a = a with { Generation = 2, DeadlineTicks = TimeSpan.FromSeconds(22).Ticks };
        Sync(multi ? [a, b] : [a], 2);
        if (multi) Sync([b], 3); // Removing one source must not append its unchanged survivor again.
        Sync([], 22);
        var delayed = lifecycle.PrepareRefresh(TimeSpan.FromMilliseconds(22250), _ => true);
        foreach (var packet in delayed.Packets) client.Receive(packet); delayed.Commit();
        Require(client.Cached.Count == 0 && client.Live.Count == 0,
            "New character/AOI restoration can resurrect expired cached enchant records.");
    }

    // Independent model of Impact .58: 14107BFC0 appends 28-byte records;
    // 14107C0C0 erases the first effect/source match. 1404CC4F0 ignores a
    // repeated multisource key; 1404CCAC0 removes the effect-wide secondary index.
    private sealed class NativeBiologyCache(bool multi)
    {
        internal readonly List<(uint Source, ushort Stack)> Cached = [];
        internal readonly Dictionary<uint, (uint Source, ushort Stack)> Live = new();
        internal bool SecondaryPresent;
        internal void Receive(byte[] packet)
        {
            var message = BinaryPrimitives.ReadUInt16LittleEndian(packet);
            if (message == 17501)
            {
                var source = BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(25));
                var stack = BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(15));
                Cached.Add((source, stack));
                if (multi && Live.ContainsKey(source)) return;
                if (!multi) Live.Clear();
                Live[source] = (source, stack); SecondaryPresent = true;
            }
            else if (message == 28356)
            {
                var source = BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(15));
                var index = Cached.FindIndex(item => item.Source == source);
                if (index >= 0) Cached.RemoveAt(index);
                if (multi) Live.Remove(source); else Live.Clear();
                SecondaryPresent = false;
            }
        }
    }
    private static void Require(bool value, string reason) { if (!value) throw new InvalidOperationException(reason); }
}
