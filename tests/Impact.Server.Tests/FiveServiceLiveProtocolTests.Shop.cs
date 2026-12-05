using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.Json;
using Impact.Server.Domain;
using Impact.Server.Persistence;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Protocol;
using Npgsql;

internal static partial class FiveServiceLiveProtocolTests
{
    internal static Task ShopQuoteAndInitialBalance()
    {
        var shop = QualifyLiveShop(Resources());
        var one = NpcShopPurchasePricing.Quote(shop.Goods, shop.Item, new(shop.Goods.NativeIndex, 1, 0));
        var two = NpcShopPurchasePricing.Quote(shop.Goods, shop.Item, new(shop.Goods.NativeIndex, 2, 0));
        Require(one.Quantity == 1 && two.Quantity == 2 && two.GoldSpent == one.GoldSpent * 2,
            "The public current-store quote differs from ordinary quantity semantics.");
        var expected = checked(LiveShopStartingGold + 12_345_678UL);
        var frame = ZoneCharacterPackets.ExtendedProperties(CharacterInitialProfile.Create(4) with
            { ExtendedProperties = new Dictionary<ushort, ulong> { [1] = expected, [2] = 9876543210 } });
        Require(ReadLiveShopInitialGold(frame) == expected,
            "The live shop fixture ignored the actual initialized balance or read the wrong native u64/key.");
        return Task.CompletedTask;
    }
    private const ulong LiveShopStartingGold = 1_000_000_000;
    private static readonly ushort[] LiveShopQuantities = [1, 2, 1, 3];
    private static readonly ConcurrentQueue<LiveShopReceipt> shopReceipts = new();
    private static readonly ConcurrentQueue<object> shopCurrencyObservations = new();
    private sealed record LiveShopDefinition(ushort Map, string Scene, uint Biology, ScenePoint Position,
        ushort Store, string ShopType, uint MenuDialogue, NpcShopGoodsDefinition Goods, ItemDefinition Item, ulong UnitPrice);
    private sealed record LiveShopReceipt(string Phase, long Character, int Ordinal, ushort RequestedQuantity,
        int CumulativeQuantity, ulong Balance, InventoryAddress Address, string FixedItemFrameHash, double Milliseconds);

    private static LiveShopDefinition QualifyLiveShop(ClientResourceCatalog resources)
    {
        var path = Path.Combine(Directory.GetCurrentDirectory(), "work/runtime/sqlite/impact_client_18_0_1_58.db");
        var scene = new ClientSceneCatalog(path, PlayerCombatCacheSnapshot.ClientSha256,
            ClientPlayerAttributeCatalog.CurrentPackageIndexSha256).GetMap(2)
            ?? throw new InvalidDataException("The live shop matrix requires the current original starting map.");
        var items = new ClientItemCatalog(new(path, PlayerCombatCacheSnapshot.ClientSha256,
            ClientPlayerAttributeCatalog.CurrentPackageIndexSha256), resources);
        var dialogues = new ClientNpcInteractionCatalog(resources);
        var shops = new ClientNpcShopCatalog(resources, items);
        // Do not let a quest offer replace the ordinary greeting being tested.
        // This filters actual current definitions rather than forcing a shop UI.
        var questNpcs = new ClientQuestCatalog(resources).GetAll()
            .SelectMany(value => new[] { value.StartNpcId, value.FinishNpcId }).ToHashSet();
        var candidates = scene.Biology.Where(value => value.Definition.RawFields.Count > 10
                && value.Definition.RawFields[10] == "3" && !questNpcs.Contains(value.BiologyClientId)
                && ScenePlacementPolicy.Evaluate(value).SpawnEligible && value.SpawnDefinition?.MaximumAmount == 1)
            .OrderBy(value => value.BiologyClientId).ThenBy(value => value.SourceRow);
        foreach (var placement in candidates)
        {
            var dialogue = dialogues.GetDialogue(placement.BiologyClientId);
            if (dialogue is null) continue;
            foreach (var option in dialogue.Options.Where(value => value.Kind == NpcDialogueActionKind.Shop))
            {
                var shop = shops.GetStore(option.StoreId);
                if (shop is not { NativeIndicesResolved: true }) continue;
                foreach (var goods in shop.Goods.Where(value => value.PlainInstance && value.UnsupportedReason is null
                    && value.RawStack >= 16 && value.PriceType == 1).OrderBy(value => value.NativeIndex))
                {
                    var item = items.GetItem(goods.TemplateId);
                    if (item is null || item.WireUsesDurability || item.MaxStack < 16) continue;
                    var price = NpcShopPurchasePricing.Quote(goods, item, new(goods.NativeIndex, 1, 0)).GoldSpent;
                    if (price < 1 || (ulong)price > LiveShopStartingGold / 16) continue;
                    return new(2, scene.SceneKey, placement.BiologyClientId, new(placement.X, placement.Y),
                        shop.StoreId, option.ShopType!, option.MenuDialogueId, goods, item, checked((ulong)price));
                }
            }
        }
        throw new InvalidDataException("No actual current map2 nonquest merchant has a qualified stackable coin1 good for the native burst matrix.");
    }

    private static void PrepareLiveShopRole(BusinessDatabaseTarget target, Character character, LiveShopDefinition shop)
    {
        _ = shop;
        new CharacterProgressStore(target).GetOrCreate(character);
        new CharacterCurrencyStore(target).SetBalance(character.AccountId, character.Id, 1, LiveShopStartingGold);
    }

    private static async Task MeasureLiveShopBursts(DevelopmentDatabaseTestFixture fixture, IReadOnlyList<Role> roles,
        LiveShopDefinition shop)
    {
        Console.WriteLine($"Native shop setup: samePlayers={roles.Count}; map={shop.Map}; biology={shop.Biology}; store={shop.Store}; "
            + $"nativeIndex={shop.Goods.NativeIndex}; template={shop.Goods.TemplateId}; unitPrice={shop.UnitPrice}; quantities=1,2,1,3; every role sends its entire burst before awaiting completions.");
        await Parallel.ForEachAsync(roles, new ParallelOptions { MaxDegreeOfParallelism = 8 }, async (role, _) =>
        {
            role.DisconnectZone(); await role.WaitSelection(); await WaitReleased(fixture.Target, role.Character);
            VerifyLiveShopInitialGrant(fixture.Target, role);
            var location = new CharacterLocation(shop.Map, shop.Scene, 0, shop.Position, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
            Require(new CharacterLocationStore(fixture.Target).Save(role.Character.AccountId, role.Character.Id, location),
                "The released fixture role could not prepare its original current merchant location.");
            await role.EnterZone(); await role.OpenLiveShop(shop);
        });
        await MeasureLiveShopPhase(roles, shop, "shop-burst-baseline");
        var a = roles[0];
        await using var locked = new NpgsqlConnection(fixture.Options.Build(fixture.Schema).ConnectionString);
        await locked.OpenAsync(); await using var tx = await locked.BeginTransactionAsync();
        await using var command = new NpgsqlCommand("SELECT character_id FROM character_asset_state WHERE character_id=@id FOR UPDATE", locked, tx);
        command.Parameters.AddWithValue("@id", a.Character.Id);
        Require(await command.ExecuteScalarAsync() is not null, "Native shop A has no acquired asset row.");
        var goldBefore = new CharacterCurrencyStore(fixture.Target).GetBalance(a.Character.AccountId, a.Character.Id, 1);
        var inventory = new InventoryStore(fixture.Target, id => id == shop.Item.Id ? shop.Item : null);
        var quantityBefore = inventory.Get(a.Character.AccountId, a.Character.Id).Items
            .Where(value => value.TemplateId == shop.Goods.TemplateId).Sum(value => value.Quantity);
        await MeasureLiveShopPhase(roles, shop, "shop-burst-A-save-row-locked");
        Require(new CharacterCurrencyStore(fixture.Target).GetBalance(a.Character.AccountId, a.Character.Id, 1) == goldBefore
            && inventory.Get(a.Character.AccountId, a.Character.Id).Items.Where(value => value.TemplateId == shop.Goods.TemplateId)
                .Sum(value => value.Quantity) == quantityBefore,
            "The native shop burst bypassed A's deliberately blocked asynchronous asset transaction.");
        await tx.RollbackAsync();
        Console.WriteLine($"Native shop verified: players={roles.Count}; independentSamePayloadInputs=2 per phase; orderedCompletions={roles.Count * 8}; "
            + "A acknowledged purchases before its blocked save; exact final inventory/currency check follows real owner release.");
    }

    private static void VerifyLiveShopInitialGrant(BusinessDatabaseTarget target, Role role)
    {
        using var db = BusinessDatabase.Open(target, readOnly: true); using var command = db.CreateCommand();
        command.CommandText = "SELECT initial_gold FROM character_strengthening_initialization WHERE character_id=@id";
        command.Parameters.AddWithValue("@id", role.Character.Id);
        var grant = command.ExecuteScalar();
        Require(grant is not null && Convert.ToInt64(grant) >= 0, "Native role has no actual one-time initialization grant receipt.");
        var expected = checked(LiveShopStartingGold + Convert.ToUInt64(grant));
        Require(role.LiveShopInitialized && role.LiveShopInitialGold == expected && role.LiveShopGold == expected,
            $"Native initial currency mismatch: character={role.Character.Id}; fixtureCredit={LiveShopStartingGold}; "
                + $"actualInitialGrant={grant}; expected={expected}; observedInitial={role.LiveShopInitialGold}; observedCurrent={role.LiveShopGold}.");
    }

    private static async Task MeasureLiveShopPhase(IReadOnlyList<Role> roles, LiveShopDefinition shop, string phase)
    {
        var started = Stopwatch.GetTimestamp();
        Console.WriteLine($"Native phase begin: phase={phase}; utc={DateTimeOffset.UtcNow:O}; players={roles.Count}; rounds={LiveShopQuantities.Length}.");
        try { await Task.WhenAll(roles.Select(role => role.BuyLiveShopBurst(shop, phase, roles.Count))); }
        finally { Console.WriteLine($"Native phase end: phase={phase}; utc={DateTimeOffset.UtcNow:O}; elapsedMs={Stopwatch.GetElapsedTime(started).TotalMilliseconds:F1}."); }
    }

    private static void VerifyLiveShopSaved(BusinessDatabaseTarget target, Role role, LiveShopDefinition shop)
    {
        Require(role.LiveShopQuantity == 14 && role.LiveShopOrdinal == 8,
            "The exact native shop order prefix did not complete: " + role.Character.Id);
        Require(new CharacterCurrencyStore(target).GetBalance(role.Character.AccountId, role.Character.Id, 1) == role.LiveShopGold,
            "Final asynchronous shop save lost or duplicated the exact acknowledged currency prefix: " + role.Character.Id);
        var items = new InventoryStore(target, id => id == shop.Item.Id ? shop.Item : null)
            .Get(role.Character.AccountId, role.Character.Id).Items.Where(value => value.TemplateId == shop.Goods.TemplateId).ToArray();
        Require(items.Length == 1 && items[0].InstanceId > 0 && items[0].Quantity == role.LiveShopQuantity,
            "Final shop item instance/quantity differs from the exact acknowledged native order prefix: " + role.Character.Id);
        Require(role.LiveShopLastAddress is { } address && role.LiveShopLastFrame is { } original
            && InventoryPackets.SlotUpdate(address, items[0], id => id == shop.Item.Id ? shop.Item : null).AsSpan().SequenceEqual(original),
            "Final shop instance fields differ from the last fixed native inventory result: " + role.Character.Id);
    }

    private static Task WriteLiveShopEvidence(string prefix) => Task.WhenAll(File.WriteAllTextAsync(
            Path.Combine(Evidence, "live-shop-" + prefix + "-receipts.json"), JsonSerializer.Serialize(shopReceipts.ToArray(),
                new JsonSerializerOptions { WriteIndented = true })),
        File.WriteAllTextAsync(Path.Combine(Evidence, "live-shop-" + prefix + "-currency-observations.json"),
            JsonSerializer.Serialize(shopCurrencyObservations.ToArray(), new JsonSerializerOptions { WriteIndented = true })));

    private static ulong ReadLiveShopInitialGold(byte[] packet)
    {
        var reader = new PacketReader(packet); Require(reader.U16() == 57005, "Native initial currency response has a different packet type.");
        var count = reader.U16(); ulong? balance = null;
        for (var index = 0; index < count; index++)
        {
            var key = reader.U16(); var value = reader.U32() | ((ulong)reader.U32() << 32);
            if (key == 1) { Require(balance is null, "Native initialization repeated its gold key."); balance = value; }
        }
        reader.End(); Require(balance is not null, "Native initialization did not provide its real current gold balance.");
        return balance!.Value;
    }

    private sealed partial class Role
    {
        internal bool LiveShopInitialized { get; private set; }
        internal ulong LiveShopInitialGold { get; private set; }
        internal ulong LiveShopGold { get; private set; }
        internal int LiveShopQuantity { get; private set; }
        internal int LiveShopOrdinal { get; private set; }
        internal InventoryAddress? LiveShopLastAddress { get; private set; }
        internal byte[]? LiveShopLastFrame { get; private set; }
        private void ObserveLiveShopInitialization(byte[] packet)
        {
            var observed = ReadLiveShopInitialGold(packet);
            if (!LiveShopInitialized)
            { LiveShopInitialized = true; LiveShopInitialGold = observed; LiveShopGold = observed; }
            else Require(observed == LiveShopGold, $"Native reentry currency changed its acknowledged prefix: character={Character.Id}; "
                + $"expected={LiveShopGold}; actual={observed}; purchases={LiveShopOrdinal}.");
        }
        internal async Task OpenLiveShop(LiveShopDefinition shop)
        {
            Require(map == shop.Map && Math.Abs(x - shop.Position.X) < 1 && Math.Abs(y - shop.Position.Y) < 1,
                "Native shop role did not enter the actual prepared merchant position.");
            var actor = await zone!.WaitLiveShopActor(shop.Biology, shop.Position);
            await zone.Send(new PacketWriter(NpcInteractionPackets.InteractMessage).U32(actor).Build());
            var dialogue = await zone.Read(packet => Id(packet) == NpcInteractionPackets.DialogueMessage);
            var reader = new PacketReader(dialogue); reader.U16(); reader.U32();
            var count = reader.U16(); var selected = -1;
            for (var index = 0; index < count; index++)
            {
                var token = reader.U32(); reader.String(); reader.U16();
                if (token == shop.MenuDialogue) { Require(selected < 0, "The actual shop menu token is ambiguous."); selected = index; }
            }
            Require(reader.Byte() == 0 && reader.U32() == shop.Biology && selected >= 0,
                "The actual native NPC greeting did not expose its canonical shop option."); reader.End();
            await zone.Send(new PacketWriter(NpcInteractionPackets.SelectMessage).U16(checked((ushort)selected)).Build());
            var opened = new PacketReader(await zone.Read(packet => Id(packet) == NpcInteractionPackets.EnterShopMessage));
            Require(opened.U16() == NpcInteractionPackets.EnterShopMessage && opened.U32() == shop.Biology
                && opened.U16() == shop.Store && opened.U16() == 0 && opened.String() == shop.ShopType,
                "The native NPC menu opened a different canonical store."); opened.End();
        }
        internal async Task BuyLiveShopBurst(LiveShopDefinition shop, string phase, int players)
        {
            var sent = new long[LiveShopQuantities.Length];
            // Every frame is a distinct real Gateway input. The repeated
            // quantity1 plaintext is intentionally a second legal purchase.
            for (var index = 0; index < LiveShopQuantities.Length; index++)
            {
                sent[index] = Stopwatch.GetTimestamp();
                await zone!.Send(new PacketWriter(NpcInteractionPackets.BuyMessage).U16(shop.Goods.NativeIndex)
                    .U16(LiveShopQuantities[index]).Byte(0).Build());
            }
            for (var index = 0; index < LiveShopQuantities.Length; index++)
            {
                var quote = NpcShopPurchasePricing.Quote(shop.Goods, shop.Item,
                    new(shop.Goods.NativeIndex, LiveShopQuantities[index], 0));
                var quantity = checked(LiveShopQuantity + quote.Quantity);
                var balance = checked(LiveShopGold - (ulong)quote.GoldSpent);
                var stage = 0; byte[]? itemFrame = null; InventoryAddress? address = null;
                while (true)
                {
                    var packet = await zone!.Read(value => Id(value) is InventoryPackets.SlotUpdateMessage
                        or StrengtheningPackets.GoldMessage or NpcInteractionPackets.BuyCompleteMessage);
                    if (Id(packet) == InventoryPackets.SlotUpdateMessage)
                    {
                        Require(stage == 0 && itemFrame is null, $"Native shop inventory order mismatch: character={Character.Id}; phase={phase}; "
                            + $"ordinal={LiveShopOrdinal + 1}; stage={stage}; packet={Convert.ToHexString(packet)}.");
                        var slot = new PacketReader(packet); slot.U16(); address = new(slot.U16(), slot.U16(), slot.U16());
                        var actualTemplate = slot.U32(); var actualQuantity = slot.U16();
                        Require(address.Value.Kind == (ushort)InventoryContainerKind.Bag && actualTemplate == shop.Goods.TemplateId
                            && actualQuantity == quantity, $"Native shop stack prefix mismatch: character={Character.Id}; phase={phase}; "
                            + $"ordinal={LiveShopOrdinal + 1}; expectedTemplate={shop.Goods.TemplateId}; actualTemplate={actualTemplate}; "
                            + $"expectedQuantity={quantity}; actualQuantity={actualQuantity}; address={address}; packet={Convert.ToHexString(packet)}.");
                        if (LiveShopLastAddress is { } prior) Require(prior == address, "Qualified stackable purchases unexpectedly changed their actual bag address.");
                        itemFrame = packet; stage = 1;
                    }
                    else if (Id(packet) == StrengtheningPackets.GoldMessage)
                    {
                        Require(packet.Length == 12, $"Native shop currency layout mismatch: character={Character.Id}; phase={phase}; "
                            + $"ordinal={LiveShopOrdinal + 1}; stage={stage}; expectedBytes=12; actualBytes={packet.Length}; packet={Convert.ToHexString(packet)}.");
                        var gold = new PacketReader(packet); var id = gold.U16(); var key = gold.U16();
                        var actualBalance = gold.U32() | ((ulong)gold.U32() << 32); gold.End();
                        shopCurrencyObservations.Enqueue(new { Phase = phase, Character = Character.Id, Ordinal = LiveShopOrdinal + 1,
                            Stage = stage, RequestedQuantity = LiveShopQuantities[index], QuoteQuantity = quote.Quantity,
                            QuoteSpent = quote.GoldSpent, Before = LiveShopGold, Expected = balance, Actual = actualBalance, Key = key,
                            Packet = Convert.ToHexString(packet) });
                        Require(stage == 1 && id == StrengtheningPackets.GoldMessage && key == 1 && actualBalance == balance,
                            $"Native shop currency prefix mismatch: character={Character.Id}; phase={phase}; ordinal={LiveShopOrdinal + 1}; "
                            + $"stage={stage}; key={key}; requestedQuantity={LiveShopQuantities[index]}; quoteQuantity={quote.Quantity}; "
                            + $"quoteSpent={quote.GoldSpent}; before={LiveShopGold}; expected={balance}; actual={actualBalance}; packet={Convert.ToHexString(packet)}.");
                        stage = 2;
                    }
                    else
                    {
                        Require(stage == 2 && packet.Length == 2 && itemFrame is not null && address is not null,
                            "Native buy completion preceded its exact inventory and currency result.");
                        var completedAddress = address ?? throw new InvalidDataException("Native shop completion lost its actual slot.");
                        var completedFrame = itemFrame ?? throw new InvalidDataException("Native shop completion lost its fixed item frame.");
                        LiveShopQuantity = quantity; LiveShopGold = balance; LiveShopOrdinal++;
                        LiveShopLastAddress = completedAddress; LiveShopLastFrame = completedFrame;
                        var elapsed = Stopwatch.GetElapsedTime(sent[index]).TotalMilliseconds;
                        samples.Enqueue(new(players, phase, Character.Id, "asset-shop-burst", elapsed));
                        shopReceipts.Enqueue(new(phase, Character.Id, LiveShopOrdinal, LiveShopQuantities[index], quantity,
                            balance, completedAddress, Convert.ToHexString(SHA256.HashData(completedFrame)).ToLowerInvariant(), elapsed));
                        break;
                    }
                }
            }
        }
    }

    private sealed partial class Native
    {
        private readonly ConcurrentDictionary<uint, (uint Biology, ScenePoint Position)> shopActors = new();
        private static bool IsLiveShopPacket(ushort id) => id is NpcInteractionPackets.DialogueMessage
            or NpcInteractionPackets.EnterShopMessage or NpcInteractionPackets.BuyCompleteMessage
            or InventoryPackets.SlotUpdateMessage or StrengtheningPackets.GoldMessage;
        private void ObserveLiveShopActor(byte[] packet)
        {
            if (Id(packet) == SceneEntityPackets.SpawnMessage && packet.Length >= 17)
                shopActors[BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(2))] =
                    (BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(6)), new(BitConverter.ToSingle(packet, 9), BitConverter.ToSingle(packet, 13)));
            else if (Id(packet) == SceneEntityPackets.RemoveMessage && packet.Length == 6)
                shopActors.TryRemove(BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(2)), out _);
        }
        internal async Task<uint> WaitLiveShopActor(uint biology, ScenePoint position)
        {
            var started = Stopwatch.GetTimestamp();
            while (Stopwatch.GetElapsedTime(started) < TimeSpan.FromSeconds(10))
            {
                var found = shopActors.Where(value => value.Value.Biology == biology
                    && Math.Abs(value.Value.Position.X - position.X) < 10 && Math.Abs(value.Value.Position.Y - position.Y) < 10).ToArray();
                Require(found.Length <= 1, "Actual merchant actor is ambiguous at its canonical placement.");
                if (found.Length == 1) return found[0].Key;
                await Task.Delay(50);
            }
            throw new TimeoutException("The real native AOI did not publish the qualified current merchant actor.");
        }
    }
}
