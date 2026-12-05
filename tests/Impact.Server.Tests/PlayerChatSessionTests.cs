using System.Buffers.Binary;
using System.Net;
using System.Net.Sockets;
using Impact.Server.Hosting;
using Impact.Server.Persistence;
using Impact.Server.Protocol;
using static PlayerChatTests;

internal static class PlayerChatSessionTests
{
    private static void Require(bool value, string message) => PlayerChatTests.Require(value, message);
    internal static async Task Run()
    {
        using var directory = new SqliteTestDirectory("chat-tests");
        var store = new CharacterStore(Path.Combine(directory.Path, "chat.db")); store.Initialize();
        var accounts = new LocalAccountStore(store.DatabasePath);
        const string password = "ChatSynthetic17!";
        var firstAccount = accounts.Register("ChatFirstOwner", password).AccountId!.Value;
        var secondAccount = accounts.Register("ChatSecondOwner", password).AccountId!.Value;
        var first = store.Create(firstAccount, 0, "聊天测试甲", 4, new byte[32]);
        var second = store.Create(secondAccount, 0, "聊天测试乙", 8, new byte[32]);
        var authentication = new LocalAuthenticationService(accounts);
        var listeners = Enumerable.Range(0, 4).Select(_ => new TcpListener(IPAddress.Loopback, 0)).ToArray();
        foreach (var listener in listeners) listener.Start();
        var ports = listeners.Select(listener => ((IPEndPoint)listener.LocalEndpoint).Port).ToArray();
        foreach (var listener in listeners) listener.Stop();
        var server = new LocalServer(new(directory.Path, ports[0], ports[1], ports[2], ports[3]), store, authentication: authentication);
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(40));
        var token = timeout.Token;
        var output = Console.Out; var logs = new StringWriter(); Console.SetOut(TextWriter.Synchronized(logs));
        var running = server.RunAsync(token);
        try
        {
            using var aWorld = await World("ChatFirstOwner"); using var bWorld = await World("ChatSecondOwner");
            using var unrelated = await World("ChatFirstOwner");
            using var aZone = await Enter(aWorld, first.Id); using var bZone = await Enter(bWorld, second.Id);
            await aZone.Send(Request(5, "", "世界消息"), token);
            await Expect(aWorld, PlayerChatPackets.Public(5, first.Name, "世界消息", false));
            await Expect(bWorld, PlayerChatPackets.Public(5, first.Name, "世界消息", false));
            Require(!unrelated.Pending, "broadcast reached account's unselected World");
            await Task.Delay(1050, token);
            await aZone.Send(Request(1, second.Name, "甲到乙"), token);
            await Expect(bWorld, PlayerChatPackets.Whisper(first.Name, second.Name, "甲到乙"));
            await Expect(aWorld, PlayerChatPackets.Whisper(first.Name, second.Name, "甲到乙"));
            await bZone.Send(Request(1, first.Name, "乙到甲"), token);
            await Expect(aWorld, PlayerChatPackets.Whisper(second.Name, first.Name, "乙到甲"));
            await Expect(bWorld, PlayerChatPackets.Whisper(second.Name, first.Name, "乙到甲"));
            await Task.Delay(1050, token);
            await aZone.Send(Request(0, "", "附近消息"), token);
            await Expect(aZone, PlayerChatPackets.Public(0, first.Name, "附近消息", true));
            await Expect(bZone, PlayerChatPackets.Public(0, first.Name, "附近消息", true));
            Require(!aWorld.Pending && !bWorld.Pending && !unrelated.Pending, "nearby escaped onto World or duplicate whisper");
            await Task.Delay(1050, token);
            await aZone.Send(Request(4, "", "区域消息"), token);
            await Expect(aZone, PlayerChatPackets.Public(4, first.Name, "区域消息", true));
            await Expect(bZone, PlayerChatPackets.Public(4, first.Name, "区域消息", true));
            await aZone.Send(Request(10, "", "系统伪造"), token);
            var rejected = new PacketReader(await aZone.Until(23855, token)); rejected.U16();
            Require(rejected.Byte() == 10 && rejected.String().Contains("不允许"), "system spoof was not visibly rejected");
            await aZone.Send(Request(0, "", "\0"), token);
            await aZone.Until(23855, token);
            await Task.Delay(1050, token);
            await aZone.Send(Request(1, "不存在", "离线"), token);
            await aZone.Until(23855, token);
            Require(!aWorld.Pending && !bWorld.Pending, "offline whisper produced successful echo");
            await Task.Delay(1050, token);
            await Task.WhenAll(aZone.Send(Request(5, "", "并发甲"), token), bZone.Send(Request(5, "", "并发乙"), token));
            foreach (var world in new[] { aWorld, bWorld })
            {
                var messages = new HashSet<string>();
                for (var i = 0; i < 2; i++)
                {
                    var r = new PacketReader(await world.Until(52641, token)); r.U16(); r.Byte(); r.String(); messages.Add(r.String());
                }
                Require(messages.SetEquals(["并发甲", "并发乙"]), "concurrent sends lost/duplicated or deadlocked");
            }
            bZone.Dispose(); await Task.Delay(1050, token);
            await aZone.Send(Request(1, second.Name, "退出后"), token);
            await aZone.Until(23855, token);
            Require(!aWorld.Pending && !bWorld.Pending && !unrelated.Pending, "stale recipient received chat after Zone disposal");
            directory.Complete();
        }
        catch { output.WriteLine(logs.ToString()); throw; }
        finally
        {
            timeout.Cancel();
            try { await running; } catch (OperationCanceledException) { }
            Console.SetOut(output);
        }

        async Task<Transport> World(string name)
        {
            var ticket = authentication.AuthenticateAndIssue(name, password).Token!;
            using var login = await Transport.Open(ports[0], token);
            await login.Until(3, token);
            await login.Send(new PacketWriter(8).String(name).String(ticket).String("").String("").String("0").String("18.0.1.58").Build(), token);
            await login.Until(5, token);
            await login.Send(new PacketWriter(2).U16(1).String("").String("").Build(), token);
            var redirect = new PacketReader(await login.Until(6, token)); redirect.U16();
            var world = await Transport.Open(ports[1], token);
            var request = new PacketWriter(17100).Raw(redirect.Raw(22));
            for (var i = 0; i < 5; i++) request.String("");
            await world.Send(request.Build(), token);
            await world.Read(token); await world.Read(token);
            return world;
        }
        async Task<Transport> Enter(Transport world, long id)
        {
            await world.Send(new PacketWriter(5749).U32((uint)id).String("").Byte(0).Build(), token);
            var redirect = new PacketReader(await world.Until(56472, token)); redirect.U16();
            var zone = await Transport.Open(ports[2], token);
            await zone.Send(new PacketWriter(56142).Raw(redirect.Raw(22)).Build(), token); await zone.Until(12767, token);
            await zone.Send(new PacketWriter(43672).Build(), token); await zone.Until(28745, token);
            foreach (var request in ZoneInitializationPackets.RequestSequence)
            {
                await zone.Send(new PacketWriter(request).Build(), token);
                await zone.Until(ZoneInitializationPackets.ResponseMessage(request), token);
            }
            await zone.Send(new PacketWriter(15433).Build(), token); await zone.Until(55735, token);
            return zone;
        }
        async Task Expect(Transport transport, byte[] expected)
        {
            var actual = await transport.Until(BinaryPrimitives.ReadUInt16LittleEndian(expected), token);
            Require(actual.SequenceEqual(expected), "native chat body/connection mismatch");
        }
    }
    private sealed class Transport(TcpClient client, Peer peer) : IDisposable
    {
        internal bool Pending => client.Available != 0;
        internal static async Task<Transport> Open(int port, CancellationToken token)
        {
            var client = new TcpClient(); await client.ConnectAsync(IPAddress.Loopback, port, token);
            return new(client, await Peer.OpenAsync(client.GetStream(), token));
        }
        internal Task Send(byte[] packet, CancellationToken token) => peer.SendAsync(packet, token);
        internal Task<byte[]> Read(CancellationToken token) => peer.ReadAsync(token);
        internal async Task<byte[]> Until(ushort id, CancellationToken token)
        {
            while (true) { var packet = await Read(token); if (BinaryPrimitives.ReadUInt16LittleEndian(packet) == id) return packet; }
        }
        public void Dispose() => client.Dispose();
    }
}
