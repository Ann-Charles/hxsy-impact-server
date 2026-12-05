using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.Json;
using Impact.Server.Domain;
using Impact.Server.Persistence;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Protocol;

internal static partial class FiveServiceLiveProtocolTests
{
    private sealed record RemainingSupplyFrame(long At, DateTimeOffset Utc, ushort Opcode, string Hex);
    private sealed record RemainingSupplySlot(ushort Group, ushort Slot, uint Template, int Quantity, long At);
    private sealed record RemainingSupplyBag(long Instance, ushort Container, ushort Group, ushort Slot, uint Template, int Quantity);
    private sealed record RemainingSupplyBasis(long Character, long Account, uint Item, int Target, int Before);
    private static readonly JsonSerializerOptions RemainingSupplyJson = new(JsonSerializerDefaults.Web) { WriteIndented = true };

    // Explicit retained-account supply setup only. It sends no combat, item-use,
    // god/HP, target, character creation or direct inventory mutation command.
    internal static async Task PrepareRemainingBossSupplies()
    {
        Require(uint.TryParse(Environment.GetEnvironmentVariable("HXSY_REMAINING_SUPPLY_ITEM"), NumberStyles.None,
            CultureInfo.InvariantCulture, out var template) && template > 0, "HXSY_REMAINING_SUPPLY_ITEM is required.");
        var amountText = Environment.GetEnvironmentVariable("HXSY_REMAINING_SUPPLY_TARGET") ?? "200";
        Require(int.TryParse(amountText, NumberStyles.None, CultureInfo.InvariantCulture, out var target) && target is >= 1 and <= 65535,
            "Supply target must be 1..65535 actual bag items.");
        var workspace = Directory.GetCurrentDirectory();
        var resources = Resources();
        var items = new ClientItemCatalog(new(resources.DatabasePath, resources.GameSha256, resources.PackageIndexSha256), resources);
        var item = items.GetItem(template) ?? throw new InvalidDataException("Supply item is absent from current Catalog.");
        var lookup = new ClientItemUseCatalog(resources, itemCatalog: items).Lookup(template);
        var use = lookup.Definition ?? throw new InvalidDataException("Supply complete ItemUse qualification failed: " + lookup.UnsupportedReason);
        Require(use.Consumption == ItemUseConsumption.ConsumeOne && use.RecoveryEffects.Count > 0
            && use.RecoveryEffects.All(e => e.HpPerTick > 0 && e.TickCount > 0 && e.TickIntervalMilliseconds > 0)
            && item.MaxStack is > 0 and <= 65535, "Supply requires a complete current consumable fixed-HP family.");
        // Match ClientItemCatalog.ResolveGrantSource's effective shared-ID source;
        // ItemDefinition.SourceName is the display name, not the resource table.
        var grantSource = items.MallItems.Any(i => i.Id == template) ? "C_ItemMall.ini" : "C_Item.ini";
        var source = resources.GetByClientId(grantSource, template).Single();
        _ = new ClientGmItemGrantCatalog(items, resources).Resolve(grantSource, source.ClientKey, template);
        var evidence = Path.GetFullPath(Environment.GetEnvironmentVariable("HXSY_REMAINING_SUPPLY_EVIDENCE")
            ?? "work/logs/20261019/cde-boss-supplies-183/native-preparation");
        Require(evidence.StartsWith(Path.GetFullPath(Path.Combine(workspace, "work")) + Path.DirectorySeparatorChar,
            StringComparison.OrdinalIgnoreCase), "Supply evidence must stay under workspace work/.");
        Directory.CreateDirectory(evidence);
        var address = new Uri(Environment.GetEnvironmentVariable("HXSY_REMAINING_SUPPLY_GM_URL") ?? "http://127.0.0.1:6580");
        Require(address.IsLoopback && address.Scheme is "http" or "https", "Supply uses the existing local GM HTTP endpoint.");
        using var gm = new HttpClient(new HttpClientHandler { UseProxy = false }) { BaseAddress = address, Timeout = TimeSpan.FromSeconds(25) };
        Require(File.Exists(Path.Combine(workspace, "work", "runtime", RemainingProfessionJournalName + ".local.json")),
            "Supply preparation requires the existing complete retained identity journal.");
        await using var roster = new PersistentCombatRoster(workspace, 1, GetRemainingProfessionSelections(resources),
            RemainingProfessionJournalName, readExistingOnly: true);
        var members = roster.LoadExisting();
        Require(members.Count == 11 && members.Select(m => m.Character.Id).Distinct().Count() == 11
            && members.Select(m => m.Character.AccountId).Distinct().Count() == 11, "Supply setup requires all eleven original identities.");
        var configuration = JsonSerializer.Serialize(new { Item = template, Target = target, Source = grantSource,
            source.ClientKey, resources.GameSha256, resources.PackageIndexSha256, Use = use,
            Members = members.Select(m => new { m.Character.Id, m.Character.AccountId, m.Character.ClassId }).ToArray() }, RemainingSupplyJson);
        var configurationPath = Path.Combine(evidence, "configuration.json");
        if (File.Exists(configurationPath)) Require(await File.ReadAllTextAsync(configurationPath) == configuration,
            "Existing supply scope changed; preserve it and select a separate explicit evidence directory.");
        else await WriteRemainingSupplyNew(configurationPath, configuration);
        var completed = new List<object>();
        foreach (var member in members)
        {
            var character = member.Character;
            await WaitReleased(roster.Target, character);
            var beforeOwner = roster.ReadOwner(character);
            Require(!beforeOwner.OwnerPresent, "Supply must not replace a current owner.");
            var directory = Path.Combine(evidence, character.Id.ToString(CultureInfo.InvariantCulture));
            var attempt = Path.Combine(directory, DateTimeOffset.UtcNow.ToString("yyyyMMdd-HHmmssfffffff") + "-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(attempt);
            var role = new Role(character, member.Account, member.Password);
            var frames = new ConcurrentQueue<RemainingSupplyFrame>();
            var slots = new ConcurrentDictionary<(ushort Group, ushort Slot), RemainingSupplySlot>();
            var decodeErrors = new ConcurrentQueue<string>();
            var taps = new List<NativePacketObservation>();
            var frameOverflow = 0;
            role.onZoneOpened = native => taps.Add(native.Observe(packet =>
            {
                var opcode = Id(packet);
                if (opcode is InventoryPackets.SlotUpdateMessage or InventoryPackets.QuantityUpdateMessage
                    or InventoryPackets.RemoveItemMessage or InventoryPackets.EquipmentStateMessage or InventoryPackets.FinalStateMessage
                    || opcode == RequestFailurePackets.FailureMessage)
                {
                    if (frames.Count < 4096) frames.Enqueue(new(Stopwatch.GetTimestamp(), DateTimeOffset.UtcNow, opcode, Convert.ToHexString(packet)));
                    else Interlocked.Increment(ref frameOverflow);
                }
                try
                {
                    ObserveRemainingSupplyInventory(packet, slots);
                }
                catch (Exception error) when (error is not OutOfMemoryException) { decodeErrors.Enqueue(error.ToString()); }
                return false; // Side-effect capture only; no bounded unread channel or consumed protocol frame.
            }, 1));
            PersistentCombatRoster.OwnerObservation? admitted = null;
            Exception? primary = null;
            Exception? cleanup = null;
            object? outcome = null;
            var postStarted = false;
            var receiptConfirmed = false;
            int? expectedClosedQuantity = null;
            try
            {
                await role.Connect(initializeGm: false);
                admitted = roster.ReadOwner(character);
                Require(admitted.OwnerPresent && admitted.OwnerEpoch == beforeOwner.OwnerEpoch + 1,
                    "Supply admission did not acquire the exact next original owner epoch.");
                await Save("admission.json", new { Before = beforeOwner, After = admitted });
                var before = await GetDetail("before.json");
                var stock = ReadRemainingSupplyBag(before, character, use);
                var beforeQuantity = stock.Sum(i => i.Quantity);
                var requestPath = Path.Combine(directory, "request.json");
                var basisPath = Path.Combine(directory, "request-basis.json");
                GmItemGrantRequest? order = null;
                RemainingSupplyBasis? basis = null;
                string? body = null;
                // Resolve an existing order before interpreting current stock:
                // an unknown prior response may already have committed it.
                if (File.Exists(requestPath))
                {
                    Require(File.Exists(basisPath), "Saved supply request has no original quantity basis; preserve and stop.");
                    body = await File.ReadAllTextAsync(requestPath);
                    order = JsonSerializer.Deserialize<GmItemGrantRequest>(body, RemainingSupplyJson)
                        ?? throw new InvalidDataException("Saved supply order is empty.");
                    basis = JsonSerializer.Deserialize<RemainingSupplyBasis>(await File.ReadAllTextAsync(basisPath), RemainingSupplyJson);
                }
                else if (beforeQuantity < target)
                {
                    basis = new(character.Id, character.AccountId, template, target, beforeQuantity);
                    if (File.Exists(basisPath)) Require(JsonSerializer.Deserialize<RemainingSupplyBasis>(await File.ReadAllTextAsync(basisPath), RemainingSupplyJson) == basis,
                        "Unsent supply basis changed; no new request was made.");
                    else await WriteRemainingSupplyNew(basisPath, JsonSerializer.Serialize(basis, RemainingSupplyJson));
                    order = new(Guid.NewGuid().ToString("D"), character.Id, grantSource, source.ClientKey, template,
                        target - beforeQuantity, "Retained remaining-profession Boss bag supplies; exact target shortfall");
                    body = JsonSerializer.Serialize(order, RemainingSupplyJson);
                    await WriteRemainingSupplyNew(requestPath, body); // Durable exact body/ID before any POST.
                }
                GmItemGrantResult? receipt = null;
                var sentAt = Stopwatch.GetTimestamp();
                if (order is not null)
                {
                    Require(basis is not null && basis.Character == character.Id && basis.Account == character.AccountId
                        && basis.Item == template && basis.Target == target && basis.Before >= 0
                        && order.CharacterId == character.Id && order.Source == grantSource && order.ClientKey == source.ClientKey
                        && order.ItemClientId == template && order.Quantity > 0 && order.Quantity == target - basis.Before
                        && Guid.TryParseExact(order.RequestId, "D", out var requestId) && requestId != Guid.Empty,
                        "Saved supply request differs from its original identity/source/shortfall; preserve and stop.");
                    GmItemGrantStore.Validate(order);
                    using var request = new HttpRequestMessage(HttpMethod.Post, "/api/gm/items/grant")
                        { Content = new StringContent(body!, Encoding.UTF8, "application/json") };
                    request.Headers.Add("X-GM-Action", "local");
                    postStarted = true;
                    using var response = await gm.SendAsync(request);
                    var text = await response.Content.ReadAsStringAsync();
                    await Save("http-response.json", new { Status = (int)response.StatusCode, Body = text, order.RequestId });
                    Require(response.IsSuccessStatusCode, "Supply order was rejected or remains unconfirmed; retry only the saved original order.");
                    receipt = JsonSerializer.Deserialize<GmItemGrantResult>(text, RemainingSupplyJson);
                    Require(receipt is not null && receipt.RequestId == order.RequestId && receipt.CharacterId == character.Id
                        && receipt.Source == order.Source && receipt.ClientKey == order.ClientKey && receipt.ItemClientId == template
                        && receipt.Quantity == order.Quantity && DateTimeOffset.TryParse(receipt.CommittedUtc, out _),
                        "Supply success response does not prove the exact saved order.");
                    receiptConfirmed = true;
                }
                var after = await GetDetail("after.json");
                var afterStock = ReadRemainingSupplyBag(after, character, use);
                var afterQuantity = afterStock.Sum(i => i.Quantity);
                Require(afterQuantity >= target && (order is null || afterQuantity == basis!.Before + order.Quantity),
                    "Supply actual bag quantity does not close against its saved shortfall; no second order will be created.");
                expectedClosedQuantity = afterQuantity;
                var changed = afterStock.Where(i => !stock.Any(old => old.Instance == i.Instance && old.Quantity == i.Quantity)).ToArray();
                var fresh = order is not null && receipt is { Replayed: false };
                bool NativeMatches() => afterStock.All(i => slots.TryGetValue((i.Group, i.Slot), out var slot)
                    && slot.Template == template && slot.Quantity == i.Quantity)
                    && (!fresh || changed.All(i => slots.TryGetValue((i.Group, i.Slot), out var slot) && slot.At >= sentAt));
                if (order is not null && receipt is { Replayed: false })
                    Require(changed.Length > 0, "A fresh committed grant changed no observed bag instance.");
                var watch = Stopwatch.GetTimestamp();
                while (!NativeMatches() && Stopwatch.GetElapsedTime(watch) < TimeSpan.FromSeconds(10)) await Task.Delay(50);
                Require(NativeMatches() && decodeErrors.IsEmpty,
                    "Supply was not observed in exact native bag slots; preserve receipt, do not regrant.");
                Require(frameOverflow == 0, "Supply incoming evidence exceeded its explicit budget.");
                outcome = new { Character = character.Id, Before = beforeQuantity, After = afterQuantity, Target = target,
                    Request = order, Receipt = receipt, ChangedSlots = changed, NativeSlots = slots.Values.ToArray(),
                    NativeIncrementalRequired = fresh, NativeAllStockMatched = true,
                    Boundary = "All actual stock must match incoming native slots; replay/skip may use initialization, fresh changes require publication after POST. No potion was used." };
                await Save("result.json", outcome);
            }
            catch (Exception error) when (error is not OutOfMemoryException)
            {
                primary = error;
                await Save("failure.json", new { Error = error.ToString(), PostStarted = postStarted,
                    ReceiptConfirmed = receiptConfirmed, PreserveOriginalRequest = true, Retained = true });
            }
            finally
            {
                try { await role.Close(); } catch (Exception e) when (e is not OutOfMemoryException) { cleanup = e; }
                foreach (var tap in taps) tap.Dispose();
                try
                {
                    await WaitReleased(roster.Target, character);
                    var owner = roster.ReadOwner(character);
                    var confirmed = HasConfirmedArchiveRelease(roster.Target, character) && !owner.OwnerPresent
                        && (admitted is null || owner.OwnerEpoch == admitted.OwnerEpoch);
                    await Save("release.json", new { Before = beforeOwner, Admitted = admitted, Owner = owner, Confirmed = confirmed,
                        Retained = true, NativeAdmissionSucceeded = admitted is not null, PrimaryFailure = primary?.ToString() });
                    Require(confirmed, "Supply exact owner release did not reach real Archive Confirmed.");
                    var durable = await GetDetail("closed-after.json");
                    var durableCount = ReadRemainingSupplyBag(durable, character, use).Sum(i => i.Quantity);
                    await Save("durable-count.json", new { Character = character.Id, Item = template, Quantity = durableCount, Target = target,
                        ExpectedFromOnlineAfter = expectedClosedQuantity });
                    if (primary is null) Require(durableCount >= target && durableCount == expectedClosedQuantity,
                        "Confirmed release quantity differs from the exact online bag result.");
                }
                catch (Exception e) when (e is not OutOfMemoryException) { cleanup ??= e; }
                await Save("incoming-inventory-frames.json", new { Frames = frames.ToArray(), Dropped = frameOverflow, DecodeErrors = decodeErrors.ToArray(),
                    Boundary = "Server incoming inventory/failure frames only; no login tokens or outgoing credentials captured." });
                if (cleanup is not null) await Save("cleanup-failure.json", new { Error = cleanup.ToString(), Retained = true });
            }
            if (primary is not null || cleanup is not null)
                throw new InvalidDataException("Supply setup stopped; original request/receipt/owner evidence retained: " + character.Id, primary ?? cleanup);
            completed.Add(new { Character = character.Id, Attempt = attempt, Result = outcome, Retained = true });
            await WriteRemainingSupplyNew(Path.Combine(evidence, "progress-" + character.Id + "-" + DateTimeOffset.UtcNow.ToString("HHmmssfffffff") + ".json"),
                JsonSerializer.Serialize(new { Complete = completed.Count == members.Count, Members = completed, CombatTested = false }, RemainingSupplyJson));
            Console.WriteLine("SUPPLY retained character=" + character.Id + "; item=" + template + "; target=" + target + "; Confirmed=true");

            Task Save(string name, object value) => WriteRemainingSupplyNew(Path.Combine(attempt, name), JsonSerializer.Serialize(value, RemainingSupplyJson));
            async Task<JsonElement> GetDetail(string name)
            {
                using var response = await gm.GetAsync("/api/gm/characters/" + character.Id);
                var text = await response.Content.ReadAsStringAsync();
                await Save(name, new { Status = (int)response.StatusCode, Body = text });
                Require(response.IsSuccessStatusCode, "Public GM character/inventory read failed.");
                using var document = JsonDocument.Parse(text);
                return document.RootElement.Clone();
            }
        }
        await WriteRemainingSupplyNew(Path.Combine(evidence, "complete-" + DateTimeOffset.UtcNow.ToString("yyyyMMdd-HHmmssfffffff") + ".json"),
            JsonSerializer.Serialize(new { Complete = true, Item = template, Target = target, Members = completed,
                Retained = true, CombatTested = false }, RemainingSupplyJson));
    }

    private static RemainingSupplyBag[] ReadRemainingSupplyBag(JsonElement detail, Character character, ItemUseDefinition use)
    {
        var identity = detail.GetProperty("character");
        Require(long.Parse(identity.GetProperty("characterId").GetString()!, CultureInfo.InvariantCulture) == character.Id
            && long.Parse(identity.GetProperty("accountId").GetString()!, CultureInfo.InvariantCulture) == character.AccountId,
            "Public GM supply identity differs from the original retained character.");
        var profile = detail.GetProperty("profile");
        var level = profile.GetProperty("level").GetInt32();
        var mask = profile.GetProperty("classMask").GetUInt32();
        Require(mask == character.ClassId && level >= use.RequiredLevel && (use.ClassMask == 0 || (use.ClassMask & mask) != 0),
            "Actual current supply level/class requirements are not satisfied.");
        var bags = detail.GetProperty("containers").EnumerateArray().Where(c => c.GetProperty("kind").GetInt32() == 0)
            .ToDictionary(c => c.GetProperty("id").GetUInt16(), c => c.GetProperty("groupId").GetUInt16());
        var result = detail.GetProperty("items").EnumerateArray()
            .Where(i => i.GetProperty("templateId").GetUInt32() == use.ItemId && bags.ContainsKey(i.GetProperty("containerId").GetUInt16()))
            .Select(i => new RemainingSupplyBag(long.Parse(i.GetProperty("instanceId").GetString()!, CultureInfo.InvariantCulture),
                i.GetProperty("containerId").GetUInt16(), bags[i.GetProperty("containerId").GetUInt16()],
                i.GetProperty("slot").GetUInt16(), use.ItemId, i.GetProperty("quantity").GetInt32())).ToArray();
        Require(result.All(i => i.Instance > 0 && i.Quantity > 0) && result.Select(i => i.Instance).Distinct().Count() == result.Length,
            "Public GM bag stock has invalid or duplicate actual supply instances.");
        return result;
    }

    private static void ObserveRemainingSupplyInventory(byte[] packet,
        ConcurrentDictionary<(ushort Group, ushort Slot), RemainingSupplySlot> slots)
    {
        var opcode = Id(packet);
        var at = Stopwatch.GetTimestamp();
        if (opcode == InventoryPackets.FinalStateMessage)
        {
            var reader = new PacketReader(packet); reader.U16(); var count = reader.Byte();
            slots.Clear();
            for (var n = 0; n < count; n++)
            {
                var capacity = reader.U16(); var group = reader.U16(); var bitmap = reader.Raw(reader.U16());
                Require(bitmap.Length == (capacity + 7) / 8, "Supply native bag bitmap is not complete.");
                for (ushort slot = 0; slot < capacity; slot++)
                {
                    if ((bitmap[slot / 8] & (0x80 >> (slot % 8))) == 0) continue;
                    var template = reader.U32();
                    Require(template != 0, "Supply native occupied bag slot has an empty item.");
                    var quantity = reader.U16(); reader.U16(); reader.String(); reader.Byte();
                    var mask = reader.Raw(7);
                    // Current DataItem layout, shared with the existing native journey observer.
                    int[] sizes = [4,0,0,0,0,4,4,4,1,4,1,4,4,1,4,1,4,0,4,1,4,1,4,1,4,1,2,8,0,0,2,4];
                    for (var bit = 0; bit < 56; bit++) if ((mask[bit / 8] & (1 << (bit % 8))) != 0)
                    {
                        Require(bit < sizes.Length && sizes[bit] > 0, "Supply native item optional field is unknown: " + bit);
                        reader.Raw(sizes[bit]);
                    }
                    Require(slots.TryAdd((group, slot), new(group, slot, template, quantity, at)), "Duplicate supply native bag address.");
                }
            }
            // Auxiliary installed bags follow; only the ordinary Bag domain above is relevant here.
        }
        else if (opcode == InventoryPackets.SlotUpdateMessage && packet.Length >= 12
            && BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(2)) == 0)
        {
            var group = BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(4));
            var slot = BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(6));
            var template = BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(8));
            if (template == 0) slots.TryRemove((group, slot), out _);
            else
            {
                Require(packet.Length >= 14, "Supply native item update is truncated.");
                slots[(group, slot)] = new(group, slot, template, BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(12)), at);
            }
        }
        else if (opcode == InventoryPackets.QuantityUpdateMessage && packet.Length >= 13
            && BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(2)) == 0)
        {
            var key = (BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(10)), BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(4)));
            if (slots.TryGetValue(key, out var current)) slots[key] = current with { Quantity = BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(6)), At = at };
        }
        else if (opcode == InventoryPackets.RemoveItemMessage && packet.Length >= 9
            && BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(2)) == 0)
            slots.TryRemove((BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(6)), BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(4))), out _);
    }

    private static async Task WriteRemainingSupplyNew(string path, string text)
    {
        await using var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.Read);
        await using var writer = new StreamWriter(stream, new UTF8Encoding(false));
        await writer.WriteAsync(text);
        await writer.FlushAsync();
        stream.Flush(flushToDisk: true);
    }
}
