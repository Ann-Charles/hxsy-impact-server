using System.Buffers.Binary;
using Impact.Server.Domain;
using Impact.Server.Hosting;
using Impact.Server.Protocol;

internal static class PlayerChatTests
{
    internal static async Task Routing()
    {
        var router = new PlayerChatService(minimumInterval: TimeSpan.Zero);
        var states = Enumerable.Range(1, 4).Select(id => new ChatPresence(id, Guid.NewGuid(), $"玩家{id}",
            id == 3 ? 8 : 4, new("S002", id == 4 ? 9 : 0), new(id == 3 ? 1000 : 0, 0), 100)).ToArray();
        var inbox = states.Select(_ => new List<ChatDelivery>()).ToArray();
        var fail = new HashSet<int>();
        var peers = states.Select((_, index) => new ChatPeer(_ => Task.FromResult<ChatPresence?>(states[index]),
            (delivery, _) => { if (fail.Contains(index)) throw new IOException("synthetic closed recipient"); inbox[index].Add(delivery); return Task.FromResult(true); })).ToArray();
        for (var i = 0; i < peers.Length; i++) router.Register(i + 1, peers[i]);
        async Task Check(byte channel, int[] recipients)
        {
            foreach (var box in inbox) box.Clear();
            Require(await router.SendAsync(1, peers[0], new(channel, "", "测试"), default) is null, "channel rejected");
            Require(inbox.Select((box, i) => (box, i)).Where(x => x.box.Count > 0).Select(x => x.i + 1).SequenceEqual(recipients), $"scope leak channel {channel}");
            foreach (var box in inbox.Where(x => x.Count > 0))
            {
                Require(box.Count == 1, "duplicate echo");
                Require(box[0].Zone == (channel is 0 or 4 or 6), "wrong connection domain");
            }
        }
        await Check(0, [1, 2]); await Check(4, [1, 2, 3]);
        foreach (byte channel in new byte[] { 5, 7, 11, 17 }) await Check(channel, [1, 2, 3, 4]);
        await Check(8, [1, 2, 4]);
        Require(await router.SendAsync(1, peers[0], new(2, "", "no team"), default) is not null, "missing membership broadcast");
        router.SetMembership(1, new(Team: 44, Guild: 55, Battlefield: 66, Camp: 1));
        router.SetMembership(2, new(Team: 44, Guild: 99, Battlefield: 66, Camp: 2));
        router.SetMembership(3, new(Team: 44, Guild: 55, Battlefield: 66, Camp: 1));
        router.SetMembership(4, new(Team: 44, Guild: 55, Battlefield: 66, Camp: 1));
        await Check(2, [1, 2, 3, 4]); await Check(3, [1, 3, 4]); await Check(6, [1, 3]);
        foreach (var box in inbox) box.Clear();
        Require(await router.SendAsync(1, peers[0], new(1, "玩家4", "私聊"), default) is null, "cross scene whisper failed");
        Require(inbox[0].Single().Packet.SequenceEqual(inbox[3].Single().Packet) && inbox[1].Count == 0 && inbox[2].Count == 0, "whisper leak/echo mismatch");
        foreach (var box in inbox) box.Clear();
        Require(await router.SendAsync(1, peers[0], new(1, "玩家1", "自己"), default) is null && inbox[0].Count == 1, "self whisper duplicated");
        router.SetMembership(4, new(Blocked: new HashSet<long> { 1 }));
        Require(await router.SendAsync(1, peers[0], new(1, "玩家4", "blocked"), default) is not null, "blocked whisper accepted");
        Require(await router.SendAsync(1, peers[0], new(1, "offline", "missing"), default) is not null, "offline whisper accepted");
        router.SetMembership(4, new()); fail.Add(3); inbox[0].Clear();
        Require(await router.SendAsync(1, peers[0], new(1, "玩家4", "failed"), default) is not null && inbox[0].Count == 0, "false success echo on failed target");
        await Check(5, [1, 2, 3]); fail.Clear();
        foreach (byte channel in new byte[] { 9, 10, 12, 18, 255 })
            Require(await router.SendAsync(1, peers[0], new(channel, "", "spoof"), default) is not null, "player system injection");
        router.SetMembership(1, new(Muted: true));
        Require(await router.SendAsync(1, peers[0], new(5, "", "muted"), default) is not null, "muted sender accepted");
        router.SetMembership(1, new());
        var replacement = new ChatPeer(peers[0].Observe, peers[0].Deliver);
        router.Register(1, replacement); router.Remove(1, peers[0]);
        Require(await router.SendAsync(1, peers[0], new(5, "", "stale"), default) is not null, "stale source accepted");
        Require(await router.SendAsync(1, replacement, new(5, "", "replacement"), default) is null, "old cleanup removed replacement");
        var limited = new PlayerChatService(minimumInterval: TimeSpan.FromHours(1)); limited.Register(1, replacement);
        Require(await limited.SendAsync(1, replacement, new(5, "", "first"), default) is null
            && await limited.SendAsync(1, replacement, new(5, "", "second"), default) is not null, "rate limit missing");
    }

    internal static Task Codec()
    {
        var request = Request(1, "乙", "你好"); var reader = new PacketReader(request);
        Require(reader.U16() == 52087 && PlayerChatPackets.Parse(52087, reader) == new PlayerChatRequest(1, "乙", "你好"), "native request decode");
        var world = PlayerChatPackets.Public(3, "甲", "消息", false);
        var zone = PlayerChatPackets.Public(3, "甲", "消息", true);
        Require(zone.Length == world.Length + 9, "same ID lost domain layout");
        foreach (var (packet, isZone) in new[] { (world, false), (zone, true) })
        {
            var r = new PacketReader(packet);
            Require(r.U16() == 52641 && r.Byte() == 3 && r.String() == "甲" && r.String() == "消息", "public identity fields");
            if (isZone) Require(r.U32() == 0 && r.Byte() == 0 && r.U32() == 0, "zone extra fields");
            Require(r.U32() == 0 && r.U32() == 0, "plain optional fields"); r.End();
        }
        Require(PlayerChatPackets.Whisper("A", "B", "C").SequenceEqual(Convert.FromHexString("C4180100410100420100430000000000")), "whisper independent byte fixture");
        foreach (var bytes in new[] { request[..^1], request.Concat(new byte[] { 1 }).ToArray(), Request(1, "乙", "\0"),
            new PacketWriter(52087).Byte(0).String("").U16(1).Byte(0xFF).U16(65535).U16(65535).U16(0).Build(),
            new PacketWriter(52087).Byte(0).String("").String("item").U16(65535).U16(65535).U16(1).Raw(new byte[6]).Build() })
        {
            try { var r = new PacketReader(bytes); r.U16(); PlayerChatPackets.Parse(52087, r); throw new Exception("malformed chat accepted"); }
            catch (InvalidDataException) { }
        }
        return Task.CompletedTask;
    }
    internal static byte[] Request(byte channel, string target, string text) => new PacketWriter(52087)
        .Byte(channel).String(target).String(text).U16(65535).U16(65535).U16(0).Build();
    internal static void Require(bool value, string message) { if (!value) throw new InvalidOperationException(message); }
}
