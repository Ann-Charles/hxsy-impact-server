using System.Buffers.Binary;
using System.Net;
using System.Net.Http.Json;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using Impact.Server.Domain;
using Impact.Server.Hosting;
using Impact.Server.Persistence;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Protocol;

internal static partial class LocalGmCommandTests
{
    internal static async Task Run()
    {
        Require(GmChatPackets.Reply("[GM] OK").SequenceEqual(Convert.FromHexString("2F5D0007005B474D5D204F4B000000000000")),
            "Native plain text output fixture changed.");
        Require(new PacketWriter(GmChatPackets.RequestMessage).String("gm hp 21").Build()
            .SequenceEqual(Convert.FromHexString("B9F20800676D206870203231")), "Native text command fixture changed.");
        await using var fixture = await DevelopmentDatabaseTestFixture.CreateAsync("gm-commands");
        var path = fixture.Target;
        var owner = fixture.CreateAccount("gm");
        var first = fixture.CreateCharacter(owner, 0, "GM测试甲");
        var otherAppearance = new byte[32];
        BinaryPrimitives.WriteUInt64LittleEndian(otherAppearance.AsSpan(24), 2UL << 36);
        var other = fixture.CreateCharacter(owner, 1, "GM测试乙", appearance: otherAppearance);
        var progress = new CharacterProgressStore(path);
        var starting = progress.GetOrCreate(first);
        new GmHealthStore(path).Set(owner, first.Id, starting.CurrentHp, starting.MaxHp, 100);
        progress.GetOrCreate(other);
        var inventory = new InventoryStore(path, id => id == 10534 ? new(id, 99, 0, null, null, "Test potion") : null);
        inventory.EnsureInitial(owner, first.Id, "synthetic-gm", [new(0, 30), new(1, 32, InventoryContainerKind.Equipment)], [new(0, 0, 10534, 5)]);
        var use = new ItemUseStore(path, inventory, id => id == 10534 ? new(id, 0, 0, 1, 0, [new(35001, 1, 60, 1000)]) : null);
        use.Use(owner, first.Id, new(0, 0), 10534, 1, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
        using (var db = BusinessDatabase.Open(path))
        using (var transaction = db.BeginTransaction())
        {
            CharacterProfilePersistence.Patch(db, transaction, first.Id,
                new Dictionary<string, object?> { ["FutureGmMarker"] = 42 });
            transaction.Commit();
        }
        path.EnableAssets();
        uint MemoryHp() => path.RuntimeHealth.TryRead(first.Id, out var health) ? health.CurrentHp
            : throw new InvalidOperationException("The GM session lost its online HP owner.");
        var resources = new ClientResourceCatalog("work/runtime/sqlite/impact_client_18_0_1_58.db",
            "21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2",
            "0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388");
        var revive = new PlayerReviveServices(new(path), new(resources));
        var modelActions = new ClientModelActionCatalog(resources);
        await using var wire = await Transport.Open(new(first, progress, inventory, [], itemUse: use, reviveServices: revive,
            gmModelActions: modelActions, combatStore: new(path)));
        await using var second = await Transport.Open(new(other, progress, inventory, [], gmModelActions: modelActions,
            combatStore: new(path)));
        var targets = new List<LocalGmTarget> { wire.Target };
        var grants = new GmItemGrantStore(path, inventory, (_, _, id) =>
        {
            var definition = inventory.GetDefinition(id) ?? throw new InvalidDataException("Unknown synthetic item.");
            return new(definition, characterId => InventoryItemFactory.CreateBase(definition, characterId), false);
        });
        var commands = new LocalGmCommands(() => targets.ToArray(), grants);
        using var cancellation = new CancellationTokenSource(TimeSpan.FromMinutes(3));
        var port = FreePort();
        var host = new LocalAuthenticationHost(new(new(path)), port, commands);
        var running = host.RunAsync(cancellation.Token);
        using var http = new HttpClient { BaseAddress = new Uri($"http://127.0.0.1:{port}"), Timeout = TimeSpan.FromSeconds(5) };
        try
        {
            await WaitReady(http, cancellation.Token);
            await Refused(http, "{\"command\":\"hp\",\"value\":20}", HttpStatusCode.Forbidden, header: false);
            await Refused(http, "{\"command\":\"hp\",\"value\":20}", HttpStatusCode.Forbidden, origin: true);
            await Refused(http, "{\"command\":\"hp\",\"value\":20}", HttpStatusCode.NotFound);
            Require((await wire.Chat("gm effect 90351")).Single().Contains("操作失败")
                && !wire.LastChatPackets.Any(packet => Id(packet) == GmPresentationPackets.EffectMessage),
                "GM preview was allowed before scene initialization.");
            await Present(http, new LocalGmPresentation(first.Id, "effect", 90351), HttpStatusCode.Conflict);
            await wire.Enter();
            var initial = progress.GetOrCreate(first);
            var persistedHp = ReadStoredHp(path, first.Id);
            var hp = await Apply(http, "hp", 20);
            Require(hp.Character.Hp == 20 && MemoryHp() == 20
                && ReadStoredHp(path, first.Id) == persistedHp,
                "GM HP did not update only its online scene/HP owner, or wrote the database prematurely.");
            var changed = await wire.Drain();
            Require(changed.Any(packet => Id(packet) == ActorStatePackets.PropertyDeltaMessage
                && BinaryPrimitives.ReadInt32LittleEndian(packet.AsSpan(8)) == 20 - (int)hp.BeforeHp!.Value),
                "GM HP omitted the actual native HP delta.");
            await Task.Delay(1200, cancellation.Token);
            var recovered = await Apply(http, "status");
            Require(recovered.Character.Hp is > 20 and <= 40 && MemoryHp() == recovered.Character.Hp
                && ReadStoredHp(path, first.Id) == persistedHp,
                "The potion timer overwrote GM HP with its old baseline.");
            await wire.Drain();
            Require((await Apply(http, "heal")).Character.Hp == initial.MaxHp, "GM heal did not cap at max HP.");
            var percent = await Apply(http, "hppct", 20);
            Require(percent.Character.Hp == Math.Max(1u, initial.MaxHp / 5), "GM percent HP was not based on authoritative max HP.");
            var damage = await Apply(http, "damage", 5);
            Require(damage.Character.Hp == percent.Character.Hp - 5, "GM damage did not subtract once.");
            await Refused(http, "{\"command\":\"hp\",\"value\":4294967295}", HttpStatusCode.BadRequest);
            await Refused(http, "{\"command\":\"hp\",\"value\":-1}", HttpStatusCode.BadRequest);
            await Refused(http, "{\"command\":\"hppct\",\"value\":101}", HttpStatusCode.BadRequest);
            await Refused(http, "{\"command\":\"heal\",\"value\":1}", HttpStatusCode.BadRequest);
            await Refused(http, "{\"command\":\"hp\"}", HttpStatusCode.BadRequest);
            await Refused(http, "{\"command\":\"hp\",\"value\":1,\"extra\":1}", HttpStatusCode.BadRequest);
            await Refused(http, $"{{\"command\":\"kill\",\"characterId\":{long.MaxValue}}}", HttpStatusCode.NotFound);
            Require((await Apply(http, "status")).Character.Hp == damage.Character.Hp, "Rejected GM commands changed HP.");
            await second.Enter();
            var otherBaseline = progress.GetOrCreate(other);
            targets.Add(second.Target);
            await VerifyReadIsolation(wire.Target, second.Target);
            await Refused(http, "{\"command\":\"kill\"}", HttpStatusCode.Conflict);
            var online = await http.GetFromJsonAsync<JsonElement>("/api/gm/online", cancellation.Token);
            Require(online.GetProperty("characters").GetArrayLength() == 2, "GM online targets did not come from the current registry.");
            await wire.Drain();
            var killed = await Apply(http, "kill", characterId: first.Id);
            Require(killed.Character.Hp == 0 && MemoryHp() == 0 && ReadStoredHp(path, first.Id) == persistedHp,
                "GM kill did not commit ordinary death.");
            var death = await wire.Drain();
            Require(death.Count(packet => Id(packet) == PlayerDeathPackets.Message) == 1,
                "GM kill did not send exactly one ordinary player death notification.");
            Require((await wire.Chat("gm sound UI252")).Single().Contains("操作失败")
                && !wire.LastChatPackets.Any(packet => Id(packet) == GmPresentationPackets.SoundMessage),
                "GM preview was allowed on a dead character.");
            await Refused(http, $"{{\"command\":\"heal\",\"characterId\":{first.Id}}}", HttpStatusCode.Conflict);
            var restored = await Apply(http, "revive", characterId: first.Id);
            Require(restored.Character.Hp == 1 && MemoryHp() == 1 && ReadStoredHp(path, first.Id) == persistedHp,
                "GM revive did not use the configured ordinary 1HP revival.");
            Require((await wire.Drain()).Any(packet => Id(packet) == PlayerRevivePackets.RevivedMessage),
                "GM revive omitted the native revival notification.");
            await Apply(http, "subclass", value: 2, characterId: first.Id);
            Require(progress.GetOrCreate(first).SecondaryClassMask == 2 && progress.ReadSecondaryClass(first) == 2,
                "GM secondary class did not use the durable common progress producer.");
            var changedClass = (await wire.Drain()).Single(packet => Id(packet) == WeaponClassPackets.ChangedMessage);
            var classReader = new PacketReader(changedClass);
            Require(classReader.U16() == 65017 && classReader.U16() == 0 && classReader.U32() == first.Id &&
                classReader.U16() == 1 && classReader.U32() == 2 && classReader.U16() == 0,
                "GM secondary class violated the current native reader's order/widths.");
            classReader.End();
            await Refused(http, $"{{\"command\":\"subclass\",\"value\":4,\"characterId\":{first.Id}}}", HttpStatusCode.BadRequest);
            Require(progress.ReadSecondaryClass(first) == 2 && (await wire.Drain()).Count == 0,
                "Rejected identical primary/secondary classes mutated or published state.");
            await Apply(http, "subclass", value: 0, characterId: first.Id);
            Require(progress.ReadSecondaryClass(first) == 0 && (await wire.Drain()).Single(packet => Id(packet) == WeaponClassPackets.ChangedMessage)
                .SequenceEqual(WeaponClassPackets.SecondaryChanged(checked((uint)first.Id), 4, 0)),
                "Clearing the secondary class did not send a native zero update.");
            Require(JsonSerializer.Serialize(progress.GetOrCreate(other)) == JsonSerializer.Serialize(otherBaseline), "GM target isolation failed.");
            using (var db = BusinessDatabase.Open(path, readOnly: true))
            {
                using var read = db.CreateCommand();
                read.CommandText = "SELECT profile_json FROM character_profile_snapshots WHERE character_id=@id;";
                read.Parameters.AddWithValue("@id", first.Id);
                using var stored = JsonDocument.Parse((string)read.ExecuteScalar()!);
                Require(stored.RootElement.GetProperty("FutureGmMarker").GetInt32() == 42,
                    "GM HP or revive lost an unknown progress field.");
            }
            var beforeConflict = progress.GetOrCreate(first);
            try { new GmHealthStore(path).Set(owner, first.Id, 999, beforeConflict.MaxHp, 20); throw new Exception("Stale GM write succeeded."); }
            catch (InvalidDataException) { }
            Require(JsonSerializer.Serialize(progress.GetOrCreate(first)) == JsonSerializer.Serialize(beforeConflict), "Stale GM HP validation wrote progress.");
            var help = await wire.Chat("gm help");
            Require(help.Count == 9 && help.All(text => text.StartsWith("[GM]")) && help.Any(text => text.Contains("/gm action"))
                && help.Any(text => text.Contains("/gm god")),
                "Chat help did not return the native in-game command documentation.");
            await wire.Chat("gm hp 80");
            Require(MemoryHp() == 80, "Native stripped-slash GM command did not set HP.");
            await wire.Chat("/gm hppct 20");
            Require(MemoryHp() == 70, "Chat percentage command failed.");
            await wire.Chat("gm heal");
            await wire.Chat("gm damage 50");
            Require(MemoryHp() == 301, "Chat heal/damage did not use authoritative HP.");
            await wire.Chat("gm heal");
            var presentationBaseline = JsonSerializer.Serialize(progress.GetOrCreate(first));
            var inventoryBaseline = JsonSerializer.Serialize(inventory.Get(owner, first.Id));
            var effectReply = await wire.Chat("gm effect 90351 2");
            var effectPacket = wire.LastChatPackets.Single(packet => Id(packet) == GmPresentationPackets.EffectMessage);
            Require(effectReply.Single().Contains("已排入发送队列") && effectPacket.Length == 33
                && BitConverter.ToSingle(effectPacket, 2) == 20 && BitConverter.ToSingle(effectPacket, 6) == 0
                && BinaryPrimitives.ReadUInt32LittleEndian(effectPacket.AsSpan(14)) == 90351
                && BinaryPrimitives.ReadUInt32LittleEndian(effectPacket.AsSpan(18)) != 0
                && effectPacket.AsSpan(22).ToArray().All(value => value == 0),
                "GM attached effect violated the native finite-lifetime/actor reader layout.");
            var ownActorId = BinaryPrimitives.ReadUInt32LittleEndian(effectPacket.AsSpan(18));
            await Present(http, new LocalGmPresentation(first.Id, "effect", 90351), HttpStatusCode.Forbidden, header: false);
            await Present(http, new LocalGmPresentation(first.Id, "effect", 90351), HttpStatusCode.Forbidden, origin: true);
            await Present(http, new LocalGmPresentation(first.Id, "effect", 90351, Seconds: 31), HttpStatusCode.BadRequest);
            await Present(http, new { characterId = first.Id, kind = "effect", effectId = 90351, actorId = ownActorId }, HttpStatusCode.BadRequest);
            await Present(http, new LocalGmPresentation(long.MaxValue, "effect", 90351), HttpStatusCode.NotFound);
            await Present(http, new LocalGmPresentation(first.Id, "effect", 90351, Seconds: 2), HttpStatusCode.OK);
            var webEffect = (await wire.Drain()).Single(packet => Id(packet) == GmPresentationPackets.EffectMessage);
            Require(webEffect.SequenceEqual(effectPacket), "HTTP and chat previews used different native effect paths.");
            var model = modelActions.Get("char/g.kfm").Definition!;
            var action = model.Actions.Where(item => item.ActionId > 0).OrderBy(item => item.ActionId).First();
            var listed = await wire.Chat("gm actions");
            Require(listed[0].Contains("char/g.kfm") && listed.Any(text => text.Contains(action.KfPath)),
                "GM action listing did not consume the issuing character's canonical KFM registry.");
            var actionReply = await wire.Chat($"gm action {action.ActionId} 90351 1");
            var actionPacket = wire.LastChatPackets.Single(packet => Id(packet) == GmPresentationPackets.EffectMessage);
            Require(actionReply.Single().Contains(action.KfPath)
                && BitConverter.ToSingle(actionPacket, 2) == 10 && BitConverter.ToSingle(actionPacket, 6) == action.ActionId
                && BinaryPrimitives.ReadUInt32LittleEndian(actionPacket.AsSpan(18)) == ownActorId
                && !wire.LastChatPackets.Any(packet => Id(packet) == SceneEntityPackets.MoveMessage),
                "GM action must use the stationary native effect/action bridge for the own actor.");
            await Present(http, new LocalGmPresentation(first.Id, "action", 90351, action.ActionId, Seconds: 1, Model: "char/l.kfm"), HttpStatusCode.BadRequest);
            await Present(http, new LocalGmPresentation(first.Id, "action", 90351, action.ActionId, Seconds: 1, Model: "char/g.kfm"), HttpStatusCode.OK);
            Require((await wire.Drain()).Single(packet => Id(packet) == GmPresentationPackets.EffectMessage).SequenceEqual(actionPacket),
                "HTTP action failed own-model/native-layout parity.");
            await Present(http, new LocalGmPresentation(first.Id, "sound", SoundStem: "../UI252"), HttpStatusCode.BadRequest);
            await Present(http, new LocalGmPresentation(first.Id, "sound", SoundStem: "UI252"), HttpStatusCode.OK);
            Require((await wire.Drain()).Count(packet => Id(packet) == GmPresentationPackets.SoundMessage) == 2,
                "HTTP sound omitted previous-token cleanup.");
            await Present(http, new LocalGmPresentation(first.Id, "soundstop"), HttpStatusCode.OK);
            Require((await wire.Drain()).Single(packet => Id(packet) == GmPresentationPackets.SoundMessage)[17] == 1,
                "HTTP stop failed its reserved preview token.");
            await wire.Chat("gm sound UI252.ogg");
            var sounds = wire.LastChatPackets.Where(packet => Id(packet) == GmPresentationPackets.SoundMessage).ToArray();
            Require(sounds.Length == 2 && sounds[0].Length == 22 && sounds[0][17] == 1
                && sounds[1].Length == 27 && Encoding.ASCII.GetString(sounds[1], 4, 5) == "UI252"
                && sounds[1].AsSpan(9, 14).ToArray().All(value => value == 0)
                && BinaryPrimitives.ReadUInt32LittleEndian(sounds[1].AsSpan(23)) == GmPresentationPackets.SoundToken,
                "GM sound did not stop its previous token and send the native stem/nonspatial layout.");
            await wire.Chat("gm soundstop");
            Require(wire.LastChatPackets.Single(packet => Id(packet) == GmPresentationPackets.SoundMessage)[17] == 1,
                "GM sound stop did not address its dedicated client token.");
            foreach (var invalid in new[] { "gm effect 0", "gm effect 90351 31", "gm action 1", "gm action 8388608 90351",
                "gm actions 2147483647", "gm sound ../UI252", "gm sound UI252 extra", "gm soundstop 1" })
            {
                Require((await wire.Chat(invalid)).Single().Contains("操作失败"), "Invalid presentation was accepted: " + invalid);
                Require(!wire.LastChatPackets.Any(packet => Id(packet) is GmPresentationPackets.EffectMessage
                    or GmPresentationPackets.SoundMessage or SceneEntityPackets.MoveMessage), "Rejected preview sent a native presentation.");
            }
            Require(JsonSerializer.Serialize(progress.GetOrCreate(first)) == presentationBaseline
                && JsonSerializer.Serialize(inventory.Get(owner, first.Id)) == inventoryBaseline,
                "GM presentation mutated authoritative attributes, HP or inventory.");
            Require(!(await second.Drain()).Any(packet => Id(packet) is GmPresentationPackets.EffectMessage
                or GmPresentationPackets.SoundMessage or SceneEntityPackets.MoveMessage), "GM preview leaked to another connection.");
            Require((await second.Chat("gm actions")).First().Contains("char/l.kfm"),
                "GM actions ignored the second character's body model.");
            var otherModel = modelActions.Get("char/l.kfm").Definition!;
            var gOnly = model.Actions.First(item => item.ActionId > 0 && otherModel.FindAction(item.ActionId) is null);
            Require((await second.Chat($"gm action {gOnly.ActionId} 90351")).Single().Contains("操作失败")
                && !second.LastChatPackets.Any(packet => Id(packet) == GmPresentationPackets.EffectMessage),
                "GM used a foreign body model's action as a successful fallback.");
            Console.WriteLine("PASS GM finite actor effects, canonical own-model action listing/preview, sound token stop, malformed rejection and TCP/self-state isolation.");
            Require((await wire.Chat("gm hp 1 -CharacterId 2")).Single().Contains("操作失败"), "Chat accepted another character target.");
            Require((await wire.Chat("gm hp")).Single().Contains("操作失败"), "Chat accepted a missing value.");
            Require((await wire.Chat("/gm god on")).Single().Contains("无敌 开启")
                && (await Apply(http, "status", characterId: first.Id)).Character.GodMode,
                "Chat god did not update the issuing scene and HTTP status.");
            var godHp = MemoryHp();
            Require((await wire.Chat("gm damage 999999")).Single().Contains("无敌 开启")
                && MemoryHp() == godHp, "GM damage bypassed immunity or diverged from its memory HP owner.");
            Require((await wire.Chat("gm god 2")).Single().Contains("操作失败")
                && (await wire.Chat("gm god maybe")).Single().Contains("操作失败"), "Invalid god arguments changed the mode.");
            Require((await second.Chat("gm status")).Single().Contains("无敌 关闭"), "God mode leaked to another connection.");
            Require((await Apply(http, "god", 0, first.Id)).Character.GodMode == false
                && (await wire.Chat("gm status")).Single().Contains("无敌 关闭"), "HTTP god off did not share the chat state.");
            Require((await wire.Chat("gm god")).Single().Contains("无敌 开启")
                && (await wire.Chat("gm god")).Single().Contains("无敌 关闭"), "Bare god did not toggle exactly once.");
            await wire.Chat("gm god on");
            await wire.Chat("gm kill");
            Require(MemoryHp() == 0, "Chat kill failed.");
            Require((await wire.Chat("gm heal")).Single().Contains("操作失败"), "Chat heal bypassed ordinary revival.");
            await wire.Chat("gm revive");
            Require(MemoryHp() == 1, "Chat revive did not use the ordinary 1HP path.");
            Require((await wire.Chat("gm status")).Single().Contains("生命 1/351"), "Chat status did not use current scene HP.");
            Require(JsonSerializer.Serialize(progress.GetOrCreate(other)) == JsonSerializer.Serialize(otherBaseline), "Chat GM modified another character.");
            var order = new GmItemGrantRequest(Guid.NewGuid().ToString("D"), first.Id, "C_Item.ini", "10534", 10534, 150, "TCP发放验证");
            var beforeItems = inventory.Get(owner, first.Id).Items.Sum(item => item.Quantity);
            await wire.Drain();
            using (var forbidden = new HttpRequestMessage(HttpMethod.Post, "/api/gm/items/grant") { Content = JsonContent.Create(order) })
                Require((await http.SendAsync(forbidden)).StatusCode == HttpStatusCode.Forbidden, "Item grant omitted local header validation.");
            using (var bad = new HttpRequestMessage(HttpMethod.Post, "/api/gm/items/grant") { Content = JsonContent.Create(order with { Quantity = 0 }) })
            {
                bad.Headers.Add("X-Impact-Local-Gm", "1");
                Require((await http.SendAsync(bad)).StatusCode == HttpStatusCode.BadRequest, "Item grant accepted zero quantity.");
            }
            var delivered = await Grant(http, order);
            Require(!delivered.Replayed && delivered.SyncStatus == "queued" && inventory.Get(owner, first.Id).Items.Sum(item => item.Quantity) == beforeItems + 150,
                "HTTP GM grant did not commit exactly the requested quantity.");
            var grantPackets = await wire.Drain();
            Require(grantPackets.Count(packet => Id(packet) == InventoryPackets.SlotUpdateMessage) == 2,
                "HTTP GM grant did not publish the two authoritative native stack updates.");
            var repeated = await Grant(http, order);
            Require(repeated.Replayed && !(await wire.Drain()).Any(packet => Id(packet) == InventoryPackets.SlotUpdateMessage),
                "HTTP GM retry duplicated items or sent stale receipt inventory.");
            await wire.CloseConnection();
            var failedSyncOrder = order with { RequestId = Guid.NewGuid().ToString("D"), Quantity = 1 };
            var failedSync = await Grant(http, failedSyncOrder);
            Require(failedSync.SyncStatus == "relogin_required" && inventory.Get(owner, first.Id).Items.Sum(item => item.Quantity) == beforeItems + 151,
                "Closed transport lost the committed grant or treated it as a failed transaction.");
            targets.Clear();
            Require((await Grant(http, failedSyncOrder)).Replayed && grants.History().Count(item => item.CharacterId == first.Id) == 2,
                "Offline HTTP retry could not recover the durable receipt.");
            var history = await http.GetFromJsonAsync<JsonElement>("/api/gm/items/grants", cancellation.Token);
            Require(history.GetProperty("items").EnumerateArray().Count(item =>
                item.GetProperty("characterId").GetString() == first.Id.ToString(System.Globalization.CultureInfo.InvariantCulture)) == 2,
                "Successful GM grant history was not exposed for the fixture character.");
            Console.WriteLine("PASS GM item HTTP validation, native TCP stack updates, replay and committed transport failure recovery.");
            Console.WriteLine("PASS native C62137 chat GM commands and S23855 in-game results, validation and self-only targeting.");
            Console.WriteLine("PASS GM HTTP validation, online target isolation, native HP/death/revive TCP and potion timer consistency.");
        }
        finally { cancellation.Cancel(); await running; }
        await second.DisposeAsync();
        await wire.DisposeAsync();
        Require(!path.RuntimeHealth.IsTracked(first.Id) && progress.GetOrCreate(first).CurrentHp == 1,
            "Disconnect did not persist the final online HP or retire its exact owner.");
        await using var reentered = await Transport.Open(new(first, progress, inventory, [], reviveServices: revive, combatStore: new(path)));
        await reentered.Enter();
        Require((await reentered.Chat("gm status")).Single().Contains("无敌 关闭"), "God mode survived a new login.");
    }

    private static uint ReadStoredHp(BusinessDatabaseTarget target, long character)
    {
        using var db = BusinessDatabase.Open(target, readOnly: true);
        using var command = db.CreateCommand();
        command.CommandText = "SELECT current_hp FROM character_vitals WHERE character_id=@character;";
        command.Parameters.AddWithValue("@character", character);
        return checked((uint)Convert.ToInt64(command.ExecuteScalar()));
    }

    private static async Task<LocalGmResult> Apply(HttpClient http, string command, long? value = null, long? characterId = null)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/gm/command")
        { Content = JsonContent.Create(new LocalGmCommand(command, value, characterId)) };
        request.Headers.Add("X-Impact-Local-Gm", "1");
        using var response = await http.SendAsync(request);
        var body = await response.Content.ReadAsStringAsync();
        Require(response.IsSuccessStatusCode, "GM refused: " + body);
        return JsonSerializer.Deserialize<LocalGmResult>(body, new JsonSerializerOptions(JsonSerializerDefaults.Web))!;
    }

    private static async Task<GmItemGrantResult> Grant(HttpClient http, GmItemGrantRequest order)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/gm/items/grant") { Content = JsonContent.Create(order) };
        request.Headers.Add("X-Impact-Local-Gm", "1");
        using var response = await http.SendAsync(request);
        var body = await response.Content.ReadAsStringAsync();
        Require(response.IsSuccessStatusCode, "GM grant refused: " + body);
        return JsonSerializer.Deserialize<GmItemGrantResult>(body, new JsonSerializerOptions(JsonSerializerDefaults.Web))!;
    }

    private static async Task Present(HttpClient http, object payload, HttpStatusCode expected, bool header = true, bool origin = false)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/gm/presentation/preview") { Content = JsonContent.Create(payload) };
        if (header) request.Headers.Add("X-Impact-Local-Gm", "1");
        if (origin) request.Headers.Add("Origin", "http://example.invalid");
        using var response = await http.SendAsync(request);
        var body = await response.Content.ReadAsStringAsync();
        Require(response.StatusCode == expected, $"Preview expected {expected}, got {response.StatusCode}: {body}");
        if (expected == HttpStatusCode.OK) Require(JsonDocument.Parse(body).RootElement.GetProperty("status").GetString() == "queued", "Preview falsely reported playback instead of bounded dispatch.");
    }

    private static async Task Refused(HttpClient http, string json, HttpStatusCode status, bool header = true, bool origin = false)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/gm/command")
        { Content = new StringContent(json, Encoding.UTF8, "application/json") };
        if (header) request.Headers.Add("X-Impact-Local-Gm", "1");
        if (origin) request.Headers.Add("Origin", "http://example.invalid");
        using var response = await http.SendAsync(request);
        Require(response.StatusCode == status, $"GM expected {status}, got {response.StatusCode}: {await response.Content.ReadAsStringAsync()}");
    }

    private static int FreePort()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop(); return port;
    }

    private static async Task WaitReady(HttpClient http, CancellationToken token)
    {
        for (var attempt = 0; attempt < 100; attempt++)
        {
            try { using var response = await http.GetAsync("/health", token); if (response.IsSuccessStatusCode) return; }
            catch (HttpRequestException) { }
            await Task.Delay(20, token);
        }
        throw new Exception("Local GM HTTP host did not start.");
    }

    private static ushort Id(byte[] packet) => BinaryPrimitives.ReadUInt16LittleEndian(packet);
    private static void Require(bool condition, string message) { if (!condition) throw new Exception(message); }

    internal sealed class Transport : IAsyncDisposable
    {
        private readonly TcpClient client;
        private readonly TcpClient accepted;
        private readonly GameConnection connection;
        private readonly Peer peer;
        private readonly ZoneSession session;
        private readonly CancellationTokenSource token = new(TimeSpan.FromMinutes(3));
        private bool disposed;
        private Transport(TcpClient client, TcpClient accepted, GameConnection connection, Peer peer, ZoneSession session)
        { this.client = client; this.accepted = accepted; this.connection = connection; this.peer = peer; this.session = session; }
        internal LocalGmTarget Target => new(session, connection);
        internal IReadOnlyList<byte[]> LastChatPackets { get; private set; } = [];
        internal async Task CloseConnection() => await connection.DisposeAsync();

        internal static async Task<Transport> Open(ZoneSession session)
        {
            var listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            try
            {
                using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
                var accept = listener.AcceptTcpClientAsync(timeout.Token);
                var client = new TcpClient();
                await client.ConnectAsync(IPAddress.Loopback, ((IPEndPoint)listener.LocalEndpoint).Port, timeout.Token);
                var accepted = await accept;
                var connection = new GameConnection(accepted.GetStream());
                var handshake = connection.HandshakeAsync(timeout.Token);
                var peer = await Peer.OpenAsync(client.GetStream(), timeout.Token);
                await handshake;
                return new(client, accepted, connection, peer, session);
            }
            finally { listener.Stop(); }
        }

        internal async Task Enter()
        {
            await session.HandleAsync(43672, new PacketReader([]), connection, token.Token);
            await peer.ReadAsync(token.Token);
            foreach (var message in ZoneInitializationPackets.RequestSequence)
            {
                await session.HandleAsync(message, new PacketReader([]), connection, token.Token);
                await peer.ReadAsync(token.Token);
            }
            await session.HandleAsync(15433, new PacketReader([]), connection, token.Token);
            await Drain();
        }

        internal async Task<IReadOnlyList<byte[]>> Drain()
        {
            await connection.SendAsync(new PacketWriter(ushort.MaxValue).Build(), token.Token);
            var packets = new List<byte[]>();
            while (true)
            {
                var packet = await peer.ReadAsync(token.Token);
                if (Id(packet) == ushort.MaxValue) return packets;
                packets.Add(packet);
            }
        }

        internal async Task<IReadOnlyList<string>> Chat(string text)
        {
            await peer.SendAsync(new PacketWriter(GmChatPackets.RequestMessage).String(text).Build(), token.Token);
            var body = await connection.ReceiveAsync(token.Token) ?? throw new Exception("Chat connection closed.");
            var reader = new PacketReader(body);
            Require(reader.U16() == 62137 && await session.HandleAsync(62137, reader, connection, token.Token),
                "The actual Zone dispatcher did not accept native text commands.");
            LastChatPackets = await Drain();
            var replies = LastChatPackets.Where(packet => Id(packet) == 23855).ToArray();
            Require(replies.Length > 0, "GM chat command returned no in-game result.");
            return replies.Select(packet =>
            {
                var count = BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(3));
                Require(packet.Length == count + 11 && packet[2] == 0 && packet.AsSpan(5 + count).ToArray().All(value => value == 0),
                    "GM result violates the native plain-text reader layout.");
                return new UTF8Encoding(false, true).GetString(packet, 5, count);
            }).ToArray();
        }

        internal async Task Select(uint actorId)
        {
            await peer.SendAsync(new PacketWriter(TargetSelectionRequests.SelectionMessage).U32(actorId).Build(), token.Token);
            var body = await connection.ReceiveAsync(token.Token) ?? throw new Exception("Selection connection closed.");
            var reader = new PacketReader(body);
            Require(reader.U16() == TargetSelectionRequests.SelectionMessage
                && await session.HandleAsync(TargetSelectionRequests.SelectionMessage, reader, connection, token.Token),
                "Native target selection was refused.");
            await Drain();
        }

        public async ValueTask DisposeAsync()
        {
            if (disposed) return;
            disposed = true;
            await session.DisposeAsync();
            await connection.DisposeAsync();
            client.Dispose(); accepted.Dispose(); token.Dispose();
        }
    }
}
