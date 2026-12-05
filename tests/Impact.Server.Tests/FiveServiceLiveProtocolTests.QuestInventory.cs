using System.Buffers.Binary;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Impact.Server.Domain.Quests;
using Impact.Server.Persistence;
using Impact.Server.Protocol;

internal static partial class FiveServiceLiveProtocolTests
{
    internal static async Task QuestInventoryReproduction()
    {
        await using var fixture = await DevelopmentDatabaseTestFixture.CreateAsync("quest-natural-wire");
        var account = fixture.AccountName("quest");
        var password = Convert.ToHexString(RandomNumberGenerator.GetBytes(20));
        using var registered = await http.PostAsJsonAsync("/api/accounts/register", new { account, password });
        Require(registered.IsSuccessStatusCode, "Quest wire fixture registration failed.");
        var accountId = new CharacterStore(fixture.Target).GetOrCreateLocalAccount(LocalAccountStore.LegacyLogin(account));
        fixture.RecordAccount(accountId, account);
        var character = fixture.CreateCharacter(accountId, 0, "quest-wire");
        new CharacterProgressStore(fixture.Target).GetOrCreate(character);
        using (var db = BusinessDatabase.Open(fixture.Target))
        using (var tx = db.BeginTransaction())
        {
            CharacterQuestAssetStore.Save(db, tx, character.Id, CharacterQuestAssetState.Empty,
                CharacterQuestAssetState.Empty with { Progress = new Dictionary<uint, QuestProgress> { [3238] = new(3238, QuestStatus.Active, 1) } });
            tx.Commit();
        }
        var role = new Role(character, account, password);
        try { await role.Connect(); await role.VerifyQuestNaturalWire(); }
        finally { await role.Close(); await WaitReleased(fixture.Target, character); }
    }

    private sealed partial class Role
    {
        internal async Task VerifyQuestNaturalWire()
        {
            var captured = new System.Collections.Concurrent.ConcurrentQueue<string>();
            var nativeSlots = new System.Collections.Concurrent.ConcurrentDictionary<(ushort Kind, ushort Group, ushort Slot), uint>();
            using var goals = zone!.Observe(packet =>
            {
                if (Id(packet) is QuestPackets.ProgressMessage or InventoryPackets.SlotUpdateMessage
                    or InventoryPackets.QuantityUpdateMessage or InventoryPackets.RemoveItemMessage)
                    captured.Enqueue(Convert.ToHexString(packet));
                if (Id(packet) == InventoryPackets.SlotUpdateMessage && packet.Length >= 12)
                    nativeSlots[(BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(2)),
                        BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(4)),
                        BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(6)))] = BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(8));
                return Id(packet) == QuestPackets.ProgressMessage && packet.Length >= 13 && packet[2] == 1;
            }, 128);
            using var notifications = zone.Observe(packet => Id(packet) == InventoryPackets.QuantityUpdateMessage && packet.Length == 13
                && nativeSlots.GetValueOrDefault((BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(2)),
                    BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(10)), BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(4)))) == 30298, 128);
            try
            {
                for (ushort count = 1; count <= 2; count++)
                {
                    using var born = zone.Observe(packet => Id(packet) == GmChatPackets.ReplyMessage
                        && Encoding.UTF8.GetString(packet).Contains("场景目标ID：", StringComparison.Ordinal), 8);
                    using var visible = zone.Observe(packet => Id(packet) == SceneEntityPackets.SpawnMessage, 128);
                    await Gm("gm spawn 40325 1");
                    using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(15));
                    var reply = await born.ReadAsync(deadline.Token);
                    var match = System.Text.RegularExpressions.Regex.Match(Encoding.UTF8.GetString(reply.Payload), "场景目标ID：0x([0-9A-Fa-f]{8})");
                    Require(match.Success, "Quest fixture spawn omitted exact actor identity.");
                    var target = uint.Parse(match.Groups[1].Value, System.Globalization.NumberStyles.HexNumber);
                    while (BinaryPrimitives.ReadUInt32LittleEndian((await visible.ReadAsync(deadline.Token)).Payload.AsSpan(2)) != target) { }
                    await zone.Send(new PacketWriter(TargetSelectionRequests.SelectionMessage).U32(target).Build());
                    await Gm("gm killtarget " + target);
                    while (true)
                    {
                        var packet = await goals.ReadAsync(deadline.Token);
                        if (QuestNaturalInventoryTests.Goal(packet.Payload, 3238, 2, 40325, count)) break;
                    }
                    while (true)
                    {
                        var packet = (await notifications.ReadAsync(deadline.Token)).Payload;
                        if (packet.Length == 13 && BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(6)) == count) break;
                    }
                }
                Console.WriteLine("VERIFIED live five-service blood auto-delivery S13039 and distinct QuestTraceWnd S52719 notifications 1,2; visual UI remains separate.");
            }
            finally
            {
                Directory.CreateDirectory("work/logs/20261016");
                var path = $"work/logs/20261016/quest-natural-wire-native-{DateTime.UtcNow:HHmmssfff}-{Character.Id}.json";
                await File.WriteAllTextAsync(path, JsonSerializer.Serialize(captured));
                Console.WriteLine("Native inventory/quest capture: " + path);
            }
        }
    }
}
