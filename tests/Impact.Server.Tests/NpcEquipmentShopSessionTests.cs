using System.Buffers.Binary;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using Impact.Server.Domain;
using Impact.Server.Hosting;
using Impact.Server.Persistence;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Protocol;
using Microsoft.Data.Sqlite;
using Impact.Server.Persistence.Postgres;
using System.Diagnostics;

internal static class NpcEquipmentShopSessionTests
{
    private const string Canonical = "work/runtime/sqlite/impact_client_18_0_1_58.db";
    private const string GameHash = "21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2";
    private const string IndexHash = "0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388";
    private const ulong StartingGold = 1000000000;

    public static async Task Run()
    {
        VerifyCandidateCreation();
        var beforeHash = ReferenceHash();
        var resources = new ClientResourceCatalog(Canonical, GameHash, IndexHash);
        var items = new ClientItemCatalog(new(Canonical, GameHash, IndexHash), resources);
        var shops = new ClientNpcShopCatalog(resources, items);
        var store = shops.GetStore(514)!;
        Require(store is { NativeIndicesResolved: true }, "The current equipment store514 has unresolved native indices.");
        var goods = store.Goods.Single(item => item.NativeIndex == 2);
        Require(goods is
        {
            TemplateId: 110178, RawStack: 0, PriceType: 1, UnsupportedReason: null,
            EquipmentCreationPolicy: not null
        }, "Store514/index2 is still refused or its raw equipment stack was replaced.");
        var actual = items.GetItem(goods.TemplateId)!;
        Require(actual is { MaxStack: 1, WireUsesDurability: true, InitialDurability: 100 },
            "The current equipment template does not retain its single-instance durability semantics.");
        await VerifySessionAndReconnect(resources, items, shops, goods);
        await VerifyFullBagRollback(resources, items, shops);
        VerifyAnotherCanonicalWeaponShop(resources, items, shops);
        await VerifyPotionAndCostumeShop(resources, items, shops);
        await VerifyWhiteEquipmentShops(resources, items, shops);
        await VerifyFishingShops(resources, items, shops);
        Require(beforeHash.AsSpan().SequenceEqual(ReferenceHash()), "The equipment shop test changed the canonical reference database.");
    }

    internal static async Task DeferredPg(BusinessDatabaseTarget target)
    {
        Require(PostgresCharacterAssetSchema.IsInstalled(target), "PG asset schema is not installed.");
        var resources = new ClientResourceCatalog(Canonical, GameHash, IndexHash);
        var items = new ClientItemCatalog(new(Canonical, GameHash, IndexHash), resources);
        var shops = new ClientNpcShopCatalog(resources, items);
        var fixture = new Fixture(resources, items, shops, target: target);
        var assets = target.EnableAssets(new(SaveIntervalMs: 5000, MaximumUnsavedAgeMs: 20000));
        InventorySnapshot? accepted = null;
        var goods = shops.GetStore(514)!.Goods.Single(g => g.NativeIndex == 2);
        await using var external = BusinessDatabaseTarget.Postgres(
            target.Pool!.Options, target.Schema!);
        await using (var wire = await Transport.Open(fixture))
        {
            await wire.Enter(); await wire.OpenEquipmentShop(fixture.NpcActorId);
            Task? saving = null;
            using (var db = BusinessDatabase.Open(external))
            using (var held = db.BeginTransaction())
            {
                held.LockCharacter(fixture.Character.Id);
                try
                {
                    var watch = Stopwatch.StartNew();
                    for (var i = 0; i < 20; i++)
                    {
                        await wire.Request(new PacketWriter(56923).U16(2).U16(9).Byte(0).Build()).WaitAsync(TimeSpan.FromSeconds(2));
                        var packets = await wire.Drain();
                        Require(packets.Select(Id).SequenceEqual(new ushort[] { 17962, 30580, 49136 }),
                            "Deferred purchase lost native item/currency/completion order.");
                        Require(fixture.Inventory.Get(fixture.Character.AccountId, fixture.Character.Id).Items.Count == i + 1,
                            "Continuous purchase did not update the memory bag immediately.");
                    }
                    accepted = fixture.Inventory.Get(fixture.Character.AccountId, fixture.Character.Id);
                    saving = assets.FlushAsync(fixture.Character.Id);
                    await Task.Delay(100);
                    Require(!saving.IsCompleted && new InventoryStore(external, items.GetItem)
                        .Get(fixture.Character.AccountId, fixture.Character.Id).Items.Count == 0,
                        "Native purchases waited for PG or bypassed the held row lock.");
                    var other = fixture.Scene.World.RegisterPlayer(7000, 7000, new(466, 437), 10, 10);
                    await Task.Run(() => Require(fixture.Scene.World.MovePlayer(other, new(466.5f, 437)),
                        "Purchase save monopolized the scene gate.")).WaitAsync(TimeSpan.FromSeconds(1));
                    fixture.Scene.World.DetachPlayer(other);
                    Console.WriteLine($"VERIFIED PG native shop: 20 ordered completions while persistence row locked; memory items=20; elapsed_ms={watch.Elapsed.TotalMilliseconds:F3}.");
                }
                finally { held.Rollback(); }
            }
            await saving!.WaitAsync(TimeSpan.FromSeconds(15));
            var durable = new InventoryStore(external, items.GetItem).Get(fixture.Character.AccountId, fixture.Character.Id);
            Require(durable.Items.SequenceEqual(accepted!.Items)
                && fixture.Gold == StartingGold - 20 * UnitPrice(goods),
                "Deferred batch changed IDs/random qualities or split currency from inventory.");
            Require(assets.TryRead(fixture.Character.AccountId, fixture.Character.Id, out var saved)
                && saved!.LocalSequence == 20 && saved.PersistedSequence == 20,
                "Native purchase batch watermarks differ.");
        }
        Require(assets.ActiveCharacters == 0, "Session disposal leaked its role owner.");
        await using (var reconnect = await Transport.Open(fixture))
        {
            await reconnect.Enter();
            Require(fixture.Inventory.Get(fixture.Character.AccountId, fixture.Character.Id).Items.SequenceEqual(accepted!.Items),
                "Reconnect rerolled or lost deferred purchased instances.");
        }
    }

    private static async Task VerifyFishingShops(ClientResourceCatalog resources, ClientItemCatalog items,
        ClientNpcShopCatalog shops)
    {
        foreach (var id in new ushort[] { 71, 72 })
        {
            var store = shops.GetStore(id)!;
            Require(store.NativeIndicesResolved && store.Goods.Count == (id == 71 ? 16 : 24)
                && store.Goods.All(g => g.UnsupportedReason is null && g.FixedQualityCode is not null
                    && g.EquipmentCreationPolicy is null && !g.PlainInstance),
                "The canonical fishing shop still refuses fixed-quality items.");
            var f = new Fixture(resources, items, shops, npcId: 10728, storeId: id);
            await using (var transport = await Transport.Open(f))
            {
                await transport.Enter(); await transport.OpenEquipmentShop(f.NpcActorId);
                ulong spent = 0;
                foreach (var goods in store.Goods)
                {
                    await transport.Request(new PacketWriter(56923).U16(goods.NativeIndex).U16(9).Byte(0).Build());
                    var packets = await transport.Drain();
                    var item = f.Inventory.Get(f.Character.AccountId, f.Character.Id).Items.Single(i => i.TemplateId == goods.TemplateId);
                    var quantity = goods.RawStack > 1 ? 9 : 1;
                    spent += UnitPrice(goods) * (ulong)quantity;
                    Require(packets.Select(Id).SequenceEqual(new ushort[] { 17962, 30580, 49136 })
                        && packets[0].AsSpan().SequenceEqual(InventoryPackets.SlotUpdate(new(0, 0, item.Slot), item, items.GetItem))
                        && f.Gold == StartingGold - spent && item.Quantity == quantity && item.BindFlags == 0
                        && item.QualityCode == goods.FixedQualityCode && item.Durability == 0 && item.Field58 == 1
                        && item.AttributeQuality == default(ItemAttributeQuality) && item.QualityCombos == default(ItemQualityCombos),
                        "Fishing purchase changed fixed quality, rolled equipment attributes, or lost quantity/gold/native state.");
                }
                await transport.Request(new PacketWriter(56923).U16(1).U16(999).Byte(0).Build());
                var repeated = await transport.Drain();
                var stacks = f.Inventory.Get(f.Character.AccountId, f.Character.Id).Items.Where(i => i.TemplateId == store.Goods[1].TemplateId).ToArray();
                var added = id == 72 ? 999 : 1;
                spent += UnitPrice(store.Goods[1]) * (ulong)added;
                Require(f.Gold == StartingGold - spent && stacks.Length == 2
                    && (id == 72 ? stacks.Select(i => i.Quantity).SequenceEqual(new[] { 1000, 8 }) : stacks.All(i => i.Quantity == 1))
                    && repeated.Count(p => Id(p) == 17962) == 2 - (id == 71 ? 1 : 0)
                    && Id(repeated[^2]) == 30580 && Id(repeated[^1]) == 49136,
                    "Repeated fishing purchase merged nonstackable rods or failed bait merge/split and total-price accounting.");
                if (id == 72)
                {
                    var before = f.Inventory.Get(f.Character.AccountId, f.Character.Id); var profile = f.RawProfile;
                    await transport.Request(new PacketWriter(56923).U16(1).U16(1001).Byte(0).Build());
                    Require(!(await transport.Drain()).Any(p => Id(p) is 17962 or 30580 or 49136)
                        && f.RawProfile == profile && f.Inventory.Get(f.Character.AccountId, f.Character.Id).Items.SequenceEqual(before.Items),
                        "A bait quantity beyond its raw stack cap committed inventory or gold.");
                }
            }
            var saved = f.Inventory.Get(f.Character.AccountId, f.Character.Id);
            await using var reconnect = await Transport.Open(f);
            Require((await reconnect.Enter()).Any(p => p.AsSpan().SequenceEqual(InventoryPackets.FinalState(saved, items.GetItem)))
                && f.Inventory.Get(f.Character.AccountId, f.Character.Id).Items.SequenceEqual(saved.Items),
                "Fishing reconnect lost quality, split stacks or native initial state.");
        }
        // A partially compatible stack can be modified before the remaining
        // quantity discovers that no empty slot exists. Both changes must roll back.
        var full = new Fixture(resources, items, shops, fullBag: true, npcId: 10728, storeId: 72);
        using (var connection = new SqliteConnection($"Data Source={full.DatabasePath}"))
        {
            connection.Open(); using var seed = connection.CreateCommand();
            seed.CommandText = "UPDATE inventory_items SET template_id=13003,quantity=995,quality_code=4,attribute_quality=0,quality_combo0=0,quality_combo1=0,quality_combo2=0,quality_combo3=0 WHERE container_id=0 AND slot=0;";
            Require(seed.ExecuteNonQuery() == 1, "The isolated partial-stack rollback fixture was not seeded.");
        }
        await using var denied = await Transport.Open(full);
        await denied.Enter(); await denied.OpenEquipmentShop(full.NpcActorId);
        var original = full.Inventory.Get(full.Character.AccountId, full.Character.Id); var raw = full.RawProfile;
        await denied.Request(new PacketWriter(56923).U16(1).U16(10).Byte(0).Build());
        Require(!(await denied.Drain()).Any(p => Id(p) is 17962 or 30580 or 49136)
            && full.RawProfile == raw && full.Inventory.Get(full.Character.AccountId, full.Character.Id).Items.SequenceEqual(original.Items),
            "A failed bait split retained its partial stack increment or deducted gold.");
        var currencyShop = shops.GetStore(73)!;
        Require(currencyShop.Goods.All(g => g.PriceType == 6 && g.UnsupportedReason is not null)
            && currencyShop.Goods.Where(g => g.ItemType is >= 7001 and <= 7006).All(g => g.FixedQualityCode is not null),
            "A shared fishing creation policy silently enabled an unmapped currency branch.");
        var special = new Fixture(resources, items, shops, npcId: 10728, storeId: 73);
        await using var specialTransport = await Transport.Open(special);
        await specialTransport.Enter(); await specialTransport.OpenEquipmentShop(special.NpcActorId);
        var specialBefore = special.Inventory.Get(special.Character.AccountId, special.Character.Id); var specialProfile = special.RawProfile;
        await specialTransport.Request(new PacketWriter(56923).U16(1).U16(1).Byte(0).Build());
        Require(!(await specialTransport.Drain()).Any(p => Id(p) is 17962 or 30580 or 49136)
            && special.RawProfile == specialProfile && special.Inventory.Get(special.Character.AccountId, special.Character.Id).Items.SequenceEqual(specialBefore.Items),
            "An unmapped special-currency fishing purchase deducted gold or produced an item.");
    }

    private static async Task VerifyWhiteEquipmentShops(ClientResourceCatalog resources, ClientItemCatalog items,
        ClientNpcShopCatalog shops)
    {
        foreach (var (npc, id) in new (uint, ushort)[] { (10211, 3), (10130, 11), (10122, 483) })
        {
            var store = shops.GetStore(id)!;
            Require(store.NativeIndicesResolved && store.Goods.Count > 0 && store.Goods.All(g =>
                g.UnsupportedReason is null && g.EquipmentCreationPolicy is { QualityCode: 0, Category1DrawCount: 2 }),
                $"White shop {id} refused: {string.Join("; ", store.Goods.Where(g => g.UnsupportedReason is not null).Select(g => $"{g.TemplateId}: {g.UnsupportedReason}"))}");
            var f = new Fixture(resources, items, shops, npcId: npc, storeId: id);
            await using (var transport = await Transport.Open(f))
            {
                await transport.Enter(); await transport.OpenEquipmentShop(f.NpcActorId);
                ulong spent = 0;
                foreach (var goods in store.Goods)
                {
                    await transport.Request(new PacketWriter(56923).U16(goods.NativeIndex).U16(9).Byte(0).Build());
                    var packets = await transport.Drain();
                    var item = f.Inventory.Get(f.Character.AccountId, f.Character.Id).Items.Single(i => i.TemplateId == goods.TemplateId);
                    spent += UnitPrice(goods);
                    Require(packets.Select(Id).SequenceEqual(new ushort[] { 17962, 30580, 49136 })
                        && item.Quantity == 1 && item.QualityCode == 0 && item.BindFlags == 0 && f.Gold == StartingGold - spent
                        && item.Durability == items.GetItem(goods.TemplateId)!.InitialDurability
                        && item.Field58 == (goods.RawStack == 0 ? ItemDurability.InitialMaximum(items.GetItem(goods.TemplateId)!) : 1)
                        && packets[0].AsSpan().SequenceEqual(InventoryPackets.SlotUpdate(new(0, 0, item.Slot), item, items.GetItem)),
                        "White equipment quantity, template durability, gold or native instance packet differs.");
                    var q = item.AttributeQuality!.Value;
                    Require(new[] { q.Attack, q.Critical, q.Speed, q.MaxHp, q.Defence, q.Dodge }.All(v => v is >= 100 and <= 110),
                        "White equipment inherited quality4 attribute bounds.");
                    var c = item.QualityCombos!.Value;
                    Require(c.Slot3 == default && new[] { c.Slot0, c.Slot1, c.Slot2 }.All(s =>
                        s.ReferenceId == 0 ? s.Ratio == 0 : s.Ratio == 0
                            ? goods.EquipmentCreationPolicy!.Category0.Any(v => v.ReferenceId == s.ReferenceId)
                            : s.Ratio is >= 100 and < 110 && goods.EquipmentCreationPolicy!.Category1.Any(v => v.ReferenceId == s.ReferenceId)),
                        "White equipment inherited the fourth quality4 combo or an invalid reference/ratio.");
                }
                await transport.Request(new PacketWriter(56923).U16(0).U16(9).Byte(0).Build()); await transport.Drain();
                Require(f.Inventory.Get(f.Character.AccountId, f.Character.Id).Items.Count(i => i.TemplateId == store.Goods[0].TemplateId) == 2,
                    "Repeated white equipment purchase merged independent nonstackable instances.");
            }
            var saved = f.Inventory.Get(f.Character.AccountId, f.Character.Id);
            await using var reconnect = await Transport.Open(f);
            var entry = await reconnect.Enter();
            Require(f.Inventory.Get(f.Character.AccountId, f.Character.Id).Items.SequenceEqual(saved.Items)
                && entry.Any(p => p.AsSpan().SequenceEqual(InventoryPackets.FinalState(saved, items.GetItem))),
                "White equipment reconnect lost persisted quality or initial inventory state.");
        }
        var full = new Fixture(resources, items, shops, fullBag: true, npcId: 10211, storeId: 3);
        await using var denied = await Transport.Open(full);
        await denied.Enter(); await denied.OpenEquipmentShop(full.NpcActorId);
        var before = full.Inventory.Get(full.Character.AccountId, full.Character.Id); var profile = full.RawProfile;
        await denied.Request(new PacketWriter(56923).U16(0).U16(9).Byte(0).Build());
        Require(!(await denied.Drain()).Any(p => Id(p) is 17962 or 30580 or 49136)
            && full.RawProfile == profile && full.Inventory.Get(full.Character.AccountId, full.Character.Id).Items.SequenceEqual(before.Items),
            "Full bag white armor purchase committed a partial inventory or gold deduction.");
    }

    private static async Task VerifyPotionAndCostumeShop(ClientResourceCatalog resources, ClientItemCatalog items,
        ClientNpcShopCatalog shops)
    {
        var store = shops.GetStore(1)!;
        Require(store is { NativeIndicesResolved: true } && store.Goods.Count == 8
            && store.Goods.All(goods => goods.UnsupportedReason is null)
            && store.Goods.Select(goods => goods.TemplateId).SequenceEqual(new uint[]
                { 10534, 10535, 55036, 55038, 55130, 55133, 55142, 55145 }),
            "The real potion/costume shop still refuses its goods or changed native indices.");
        var f = new Fixture(resources, items, shops, npcId: 10209, storeId: 1);
        await using (var transport = await Transport.Open(f))
        {
            await transport.Enter(); await transport.OpenEquipmentShop(f.NpcActorId);
            ulong spent = 0;
            foreach (var goods in store.Goods)
            {
                await transport.Request(new PacketWriter(56923).U16(goods.NativeIndex).U16(9).Byte(0).Build());
                var packets = await transport.Drain();
                Require(packets.Select(Id).SequenceEqual(new ushort[] { 17962, 30580, 49136 }),
                    "Potion/costume purchase omitted authoritative slot, gold or shop completion.");
                var instance = f.Inventory.Get(f.Character.AccountId, f.Character.Id).Items.Single(i => i.TemplateId == goods.TemplateId);
                var quantity = goods.RawStack > 1 ? 9 : 1;
                spent += UnitPrice(goods) * (ulong)quantity;
                Require(instance.Quantity == quantity && instance.BindFlags == 0 && f.Gold == StartingGold - spent,
                    "Potion quantity, costume single-unit price or transactional balance differs.");
                Require(packets[0].AsSpan().SequenceEqual(InventoryPackets.SlotUpdate(new(0, 0, instance.Slot), instance, items.GetItem)),
                    "Purchased item packet differs from its persisted instance.");
                if (goods.CostumeQualityCode is not null)
                    Require(instance is { Durability: 30, Field58: 30, QualityCode: 2 }
                        && instance.AttributeQuality == default(ItemAttributeQuality) && instance.QualityCombos == default(ItemQualityCombos),
                        "Costume lost its template durability/quality or received weapon random attributes.");
            }
            await transport.Request(new PacketWriter(56923).U16(0).U16(3).Byte(0).Build()); await transport.Drain();
            Require(f.Inventory.Get(f.Character.AccountId, f.Character.Id).Items.Single(i => i.TemplateId == 10534).Quantity == 12,
                "Repeated potion purchase did not merge the compatible stack.");
        }
        var saved = f.Inventory.Get(f.Character.AccountId, f.Character.Id);
        await using (var transport = await Transport.Open(f))
        {
            var entry = await transport.Enter();
            Require(f.Inventory.Get(f.Character.AccountId, f.Character.Id).Items.SequenceEqual(saved.Items)
                && entry.Any(packet => packet.AsSpan().SequenceEqual(InventoryPackets.FinalState(saved, items.GetItem))),
                "Potion/costume reconnect changed persisted instances or omitted their native initial state.");
        }
        var full = new Fixture(resources, items, shops, fullBag: true, npcId: 10209, storeId: 1);
        await using var denied = await Transport.Open(full);
        await denied.Enter(); await denied.OpenEquipmentShop(full.NpcActorId);
        var before = full.Inventory.Get(full.Character.AccountId, full.Character.Id); var gold = full.Gold;
        foreach (var index in new ushort[] { 0, 2 })
        {
            await denied.Request(new PacketWriter(56923).U16(index).U16(1).Byte(0).Build());
            Require(!(await denied.Drain()).Any(packet => Id(packet) is 17962 or 30580 or 49136)
                && full.Gold == gold && full.Inventory.Get(full.Character.AccountId, full.Character.Id).Items.SequenceEqual(before.Items),
                "Full bag potion/costume purchase deducted gold, changed inventory or announced success.");
        }
    }

    internal static void VerifyOtherShopOnly()
    {
        var resources = new ClientResourceCatalog(Canonical, GameHash, IndexHash);
        var items = new ClientItemCatalog(new(Canonical, GameHash, IndexHash), resources);
        VerifyAnotherCanonicalWeaponShop(resources, items, new(resources, items));
    }

    private static void VerifyCandidateCreation()
    {
        var policy = new NpcShopEquipmentCreationPolicy(4, 110, 120,
            [new(101, 10, 1), new(102, 20, 2)],
            [new(201, 10, 2), new(202, 30, 3), new(203, 40, 4), new(204, 50, 1)], 110, 120);
        var draws = new Queue<(int Bound, int Value)>(new[]
        {
            (11, 0), (11, 1), (11, 2), (11, 3), (11, 4), (11, 10),
            (3, 0), // category0 unique key10, ratio0; its second candidate remains unused.
            (10, 0), // category1 duplicate key10 is consumed without reducing its draw count.
            (10, 2), // key30.
            (10, 9), // key50.
            (10, 9), // original total10 remains; only cumulative key9 remains, so retry.
            (10, 8), // key40.
            (10, 9), (10, 5), (10, 0) // completed DESC output ratios: key50=119, key40=115, key30=110.
        });
        int Next(int bound)
        {
            Require(draws.TryDequeue(out var draw) && draw.Bound == bound,
                "Equipment creation recomputed cumulative weights/total, rerolled a duplicate ratio, or changed independent attribute draws.");
            return draw.Value;
        }
        var prototype = new InventoryItem(0, 1, 0, 0, 110178, 1, 100, Field58: 100);
        var created = CandidateNpcEquipmentCreation.Create(prototype, policy, Next);
        Require(draws.Count == 0 && created.AttributeQuality == new ItemAttributeQuality(110, 111, 112, 113, 114, 120)
            && created.QualityCode == 4 && created.QualityCombos == new ItemQualityCombos(
                new(204, 119), new(203, 115), new(202, 110), new(101, 0)),
            "Weighted draws, global unique keys, category ratios or descending-key output differ.");
        var emptyDraws = 0;
        var empty = CandidateNpcEquipmentCreation.Create(prototype, policy with { Category0 = [], Category1 = [] }, bound =>
        { Require(bound == 11, "Empty pools attempted a combo roll."); return emptyDraws++; });
        Require(emptyDraws == 6 && empty.QualityCombos == default(ItemQualityCombos)
            && empty.AttributeQuality == new ItemAttributeQuality(110, 111, 112, 113, 114, 115),
            "Empty canonical pools failed or did not retain four legal zero combo slots.");
        var whiteDraws = new Queue<int>([0, 1, 2, 3, 4, 10, 0, 0, 0, 9, 0]);
        var white = CandidateNpcEquipmentCreation.Create(prototype,
            new(0, 100, 110, [new(101, 1, 1)], [new(201, 2, 1), new(202, 3, 1)], 100, 110)
            { Category1DrawCount = 2 }, _ => whiteDraws.Dequeue());
        Require(whiteDraws.Count == 0 && white.AttributeQuality == new ItemAttributeQuality(100, 101, 102, 103, 104, 110)
            && white.QualityCombos == new ItemQualityCombos(new(202, 109), new(201, 100), new(101, 0), default),
            "Quality0 did not use its distinct draw counts and exclusive combo ratio bounds.");
    }

    private static async Task VerifySessionAndReconnect(ClientResourceCatalog resources, ClientItemCatalog items,
        ClientNpcShopCatalog shops, NpcShopGoodsDefinition goods)
    {
        var f = new Fixture(resources, items, shops);
        InventoryItem purchased;
        await using (var transport = await Transport.Open(f))
        {
            await transport.Enter(); await transport.OpenEquipmentShop(f.NpcActorId);
            await transport.Request(new PacketWriter(56923).U16(2).U16(9).Byte(0).Build());
            var packets = await transport.Drain();
            Require(packets.Select(Id).SequenceEqual(new ushort[] { 17962, 30580, 49136 }),
                "A legitimate equipment purchase did not publish native slot/gold/completion in order.");
            var after = f.Inventory.Get(f.Character.AccountId, f.Character.Id);
            purchased = after.Items.Single();
            ValidateEquipment(purchased, goods);
            Require(purchased is { Quantity: 1, Durability: 100, Field58: 100, BindFlags: 0 }
                && f.Gold == StartingGold - UnitPrice(goods) && f.FutureField == 73,
                "NUMBER9 created multiple rawstack0 equipment instances or purchase lost durable gold/profile fields.");
            var expected = InventoryPackets.SlotUpdate(new(0, 0, purchased.Slot), purchased, items.GetItem);
            Require(packets[0].AsSpan().SequenceEqual(expected), "The purchased instance quality differs from its authoritative native slot update.");
            VerifyNativeItem(packets[0], purchased);
            var gold = new PacketReader(packets[1]);
            Require(gold.U16() == 30580 && gold.U16() == 1 && (gold.U32() | ((ulong)gold.U32() << 32)) == f.Gold,
                "The shop gold result changed its absolute u16/u64 format."); gold.End();
            var complete = new PacketReader(packets[2]); Require(complete.U16() == 49136, "Equipment completion used another RMI."); complete.End();
        }
        var reloadedInventory = new InventoryStore(f.DatabasePath, items.GetItem);
        Require(reloadedInventory.Get(f.Character.AccountId, f.Character.Id).Items.Single() == purchased,
            "A new SQLite inventory reader changed the instance identity, qualities or combos.");
        await using var reconnected = await Transport.Open(f);
        var initialization = await reconnected.Enter();
        var same = reloadedInventory.Get(f.Character.AccountId, f.Character.Id).Items.Single();
        Require(same == purchased && initialization.Any(packet => packet.AsSpan().SequenceEqual(
            InventoryPackets.FinalState(reloadedInventory.Get(f.Character.AccountId, f.Character.Id), items.GetItem))),
            "Reconnect rerolled equipment quality or omitted it from the native initial bag state.");
    }

    private static async Task VerifyFullBagRollback(ClientResourceCatalog resources, ClientItemCatalog items, ClientNpcShopCatalog shops)
    {
        var f = new Fixture(resources, items, shops, fullBag: true);
        await using var transport = await Transport.Open(f);
        await transport.Enter(); await transport.OpenEquipmentShop(f.NpcActorId);
        var before = f.Inventory.Get(f.Character.AccountId, f.Character.Id);
        var profile = f.RawProfile;
        await transport.Request(new PacketWriter(56923).U16(2).U16(9).Byte(0).Build());
        var packets = await transport.Drain();
        Require(packets.Count == 1 && Id(packets[0]) == RequestFailurePackets.FailureMessage
            && packets[0].AsSpan().SequenceEqual(RequestFailurePackets.Failure(56923))
            && f.Inventory.Get(f.Character.AccountId, f.Character.Id).Items.SequenceEqual(before.Items)
            && f.RawProfile == profile && f.Gold == StartingGold,
            "A full equipment bag committed gold/partial inventory or produced a success notification.");
    }

    private static void VerifyAnotherCanonicalWeaponShop(ClientResourceCatalog resources, ClientItemCatalog items, ClientNpcShopCatalog shops)
    {
        // Scan the current raw store and item namespaces. A second store is not
        // selected by a production/store-specific allowlist or fake stack value.
        var weapons = resources.GetAll("C_Item.ini").Concat(resources.GetAll("C_ItemMall.ini"))
            .Where(row => row.ClientId is not null && row.Fields.Length == 69
                && Number(row.Fields[8]) is >= 7 and <= 27 && Number(row.Fields[17]) == 4 && Number(row.Fields[27]) == 0)
            .Select(row => row.ClientId!.Value).ToHashSet();
        var candidateStores = resources.GetAll("C_Store.ini").Where(row => row.ClientId is > 0 and <= ushort.MaxValue
            && row.ClientId != 514 && row.Fields.Length == 123 && Enumerable.Range(0, 40)
                .Any(slot => weapons.Contains(Number(row.Fields[3 + slot * 3]))))
            .OrderBy(row => row.ClientId).Select(row => checked((ushort)row.ClientId!.Value)).ToArray();
        (NpcShopDefinition Store, NpcShopGoodsDefinition Goods)? second = null;
        var unresolved = 0;
        var examinedGoods = 0;
        var rejectionCounts = new Dictionary<string, int>();
        foreach (var id in candidateStores)
        {
            if (shops.GetStore(id) is not { NativeIndicesResolved: true } store) { unresolved++; continue; }
            foreach (var candidate in store.Goods.Where(item => weapons.Contains(item.TemplateId)))
            {
                examinedGoods++;
                if (candidate.UnsupportedReason is { } reason) rejectionCounts[reason] = rejectionCounts.GetValueOrDefault(reason) + 1;
            }
            var goods = store.Goods.FirstOrDefault(item => weapons.Contains(item.TemplateId) && item.RawStack == 0
                && item.UnsupportedReason is null && item.EquipmentCreationPolicy is not null);
            if (goods is not null) { second = (store, goods); break; }
        }
        Console.WriteLine($"Equipment shop canonical scan: quality4 weapons={weapons.Count}, non514 candidate stores={candidateStores.Length}, examinedGoods={examinedGoods}, unresolvedStores={unresolved}, successfulMatch={(second is null ? 0 : 1)}");
        foreach (var (reason, count) in rejectionCounts) Console.WriteLine($"Equipment shop canonical rejection: count={count}, reason={reason}");
        var actualSecond = second is not null;
        if (second is null)
        {
            // Prove the common store-ID path with current goods/policy even if
            // the snapshot has no second eligible canonical store. This does
            // not claim that a second actual NPC/shop was adapted.
            var canonical = shops.GetStore(514)!;
            second = (canonical with { StoreId = 60000 }, canonical.Goods.Single(item => item.NativeIndex == 2));
        }
        var found = second.Value;
        var f = new Fixture(resources, items, shops);
        var context = new NpcShopContext(0x80001000, 10210, Guid.NewGuid(), new(1, Guid.NewGuid()),
            new("S002"), found.Store.StoreId, "equipment_shop");
        var purchaseStore = actualSecond ? f.Purchases : new NpcShopPurchaseStore(f.DatabasePath, f.Inventory,
            id => id == found.Store.StoreId ? found.Store : null);
        var receipt = purchaseStore.Purchase(f.Character.AccountId, f.Character.Id, context, new(found.Goods.NativeIndex, 9, 0));
        Require(receipt.Quantity == 1 && receipt.GoldSpent == checked((long)UnitPrice(found.Goods))
            && receipt.After.Items.Count == 1 && receipt.After.Items[0].TemplateId == found.Goods.TemplateId,
            "The alternate store ID used a store514-specific path or multiplied nonstackable NUMBER9.");
        ValidateEquipment(receipt.After.Items[0], found.Goods);
        Console.WriteLine($"Equipment shop {(actualSecond ? "canonical second" : "synthetic alternate-ID with canonical goods")} store={found.Store.StoreId}, template={found.Goods.TemplateId}, nativeIndex={found.Goods.NativeIndex} PASS");
    }

    private static void ValidateEquipment(InventoryItem item, NpcShopGoodsDefinition goods)
    {
        var policy = goods.EquipmentCreationPolicy!;
        Require(item.Quantity == 1 && item.Field58 == 100 && item.QualityCode == 4 && item.AttributeQuality is not null
            && item.QualityCombos is not null && policy is { AttributeMin: 110, AttributeMax: 120, ComboRatioMin: 110, ComboRatioMaxExclusive: 120 },
            "Current equipment creation did not preserve its explicit quality4/attribute/combo policy.");
        var q = item.AttributeQuality!.Value;
        Require(new[] { q.Attack, q.Critical, q.Speed, q.MaxHp, q.Defence, q.Dodge }.All(value => value is >= 110 and <= 120),
            "An equipment attribute quality escaped its inclusive 110..120 range.");
        var c = item.QualityCombos!.Value;
        var slots = new[] { c.Slot0, c.Slot1, c.Slot2, c.Slot3 };
        var keys = new HashSet<ushort>(); var category0 = 0; var category1 = 0;
        foreach (var slot in slots)
        {
            if (slot.ReferenceId == 0) { Require(slot.Ratio == 0, "An empty combo slot had a nonzero ratio."); continue; }
            var candidates = slot.Ratio == 0 ? policy.Category0 : policy.Category1;
            var source = candidates.SingleOrDefault(candidate => candidate.ReferenceId == slot.ReferenceId);
            Require(source is not null && keys.Add(source.UniqueKey), "A combo was absent from its canonical category or duplicated its unique key.");
            if (slot.Ratio == 0) category0++; else { category1++; Require(slot.Ratio is >= 110 and < 120, "A category1 combo used an invalid ratio."); }
        }
        Require(category0 <= 1 && category1 <= 3 && category0 + category1 <= 4,
            "Equipment creation exceeded its category draw counts.");
        if (policy.Category0.Count == 0 && policy.Category1.Count == 0)
            Require(slots.All(slot => slot == default), "Empty canonical pools were not retained as four legal zero slots.");
    }

    private static void VerifyNativeItem(byte[] packet, InventoryItem item)
    {
        var reader = new PacketReader(packet);
        Require(reader.U16() == 17962 && reader.U16() == 0 && reader.U16() == 0 && reader.U16() == item.Slot
            && reader.U32() == item.TemplateId && reader.U16() == 100 && reader.U16() == 100
            && reader.String() == "" && reader.Byte() == 0, "Native equipment slot/item fixed fields differ.");
        Require(Enumerable.Range(0, 7).Select(_ => reader.Byte()).SequenceEqual(new byte[] { 1, 0, 252, 79, 0, 0, 0 })
            && reader.U32() == uint.MaxValue, "Equipment quality optional bits18..27 or default instance field differ.");
        var combos = item.QualityCombos!.Value;
        foreach (var slot in new[] { combos.Slot0, combos.Slot1, combos.Slot2, combos.Slot3 })
            Require(reader.U32() == slot.ReferenceId && reader.Byte() == slot.Ratio, "Native four fixed combo pairs differ from persisted values.");
        Require(reader.U16() == 4 && reader.U32() == (uint)item.AttributeQuality!.Value.Packed
            && reader.U32() == (uint)(item.AttributeQuality.Value.Packed >> 32) && reader.U16() == 1,
            "Native quality/percentage widths or field130 default differ."); reader.End();
    }

    private sealed class Fixture
    {
        public string DatabasePath { get; } = Path.Combine("work", "tmp", "tests", "equipment-shop-" + Guid.NewGuid().ToString("N"), "business.db");
        public BusinessDatabaseTarget Target { get; }
        public Character Character { get; }
        public CharacterProgressStore Progress { get; }
        public InventoryStore Inventory { get; }
        public ClientNpcInteractionCatalog Dialogues { get; }
        public NpcShopPurchaseStore Purchases { get; }
        public ZoneSceneDefinition Scene { get; }
        public uint NpcActorId { get; }
        public uint NpcId { get; }
        public ushort StoreId { get; }
        public ushort MenuIndex { get; }
        public string ShopType { get; }
        public ulong Gold => checked((ulong)Scalar($"SELECT balance FROM character_currency_balances WHERE character_id={Character.Id} AND ledger_kind=0 AND currency_key=1;"));
        public long FutureField => Scalar(Target.IsPostgres
            ? $"SELECT (profile_json->>'FutureEquipmentShopField')::bigint FROM character_progress WHERE character_id={Character.Id};"
            : $"SELECT json_extract(profile_json,'$.FutureEquipmentShopField') FROM character_progress WHERE character_id={Character.Id};");
        public string RawProfile => Read($"SELECT profile_json FROM character_progress WHERE character_id={Character.Id};");
        public Fixture(ClientResourceCatalog resources, ClientItemCatalog items, ClientNpcShopCatalog shops, bool fullBag = false,
            uint npcId = 10210, ushort storeId = 514, BusinessDatabaseTarget? target = null)
        {
            Target = target ?? (BusinessDatabaseTarget)DatabasePath;
            NpcId = npcId; StoreId = storeId;
            var characters = new CharacterStore(Target); characters.Initialize();
            var account = characters.GetOrCreateLocalAccount(DevelopmentDatabaseTestFixture.QualifyAccount("equipment-shop-session-test"));
            Character = characters.Create(account, 0, DevelopmentDatabaseTestFixture.Qualify("装备商店测试"), 4, new byte[32]);
            Progress = new(Target); Progress.GetOrCreate(Character);
            using (var connection = BusinessDatabase.Open(Target))
            using (var transaction = connection.BeginTransaction())
            {
                using var command = connection.CreateCommand(); command.Transaction = transaction;
                command.CommandText = connection.IsPostgres
                    ? "UPDATE character_progress SET profile_json=jsonb_set(profile_json,'{FutureEquipmentShopField}','73') WHERE character_id=@id;"
                    : "UPDATE character_progress SET profile_json=json_set(profile_json,'$.FutureEquipmentShopField',73) WHERE character_id=@id;";
                command.Parameters.AddWithValue("@id", Character.Id);
                command.ExecuteNonQuery(); transaction.Commit();
            }
            new CharacterCurrencyStore(Target).SetBalance(account, Character.Id, 1, StartingGold);
            Inventory = new(Target, items.GetItem);
            Inventory.EnsureInitial(account, Character.Id, "Impact58ObservedClass4-v1",
                [new(0, 30), new(1, 32, InventoryContainerKind.Equipment)],
                fullBag ? Enumerable.Range(0, 30).Select(slot => new InitialInventoryItem(0, (ushort)slot, 30702, 1, Field58: 1)).ToArray() : []);
            Dialogues = new(resources); Purchases = new(Target, Inventory, shops.GetStore);
            var options = Dialogues.GetDialogue(npcId)!.Options;
            ShopType = options.Single(o => o.StoreId == storeId).ShopType!;
            MenuIndex = checked((ushort)options.ToList().FindIndex(o => o.StoreId == storeId && o.ShopType == ShopType));
            Require(options[MenuIndex] is { } option && option.StoreId == storeId && option.ShopType == ShopType,
                "The real current NPC dialogue did not select its canonical shop.");
            var fields = resources.GetByClientId("C_Biology.ini", npcId).Single().Fields;
            var biology = new SceneBiologyDefinition(npcId, "Current merchant", null, "1", fields, TemplateMaxHp: 10, TemplateLevel: 1);
            var map = new SceneMapData(2, "Isolated equipment shop", "S002",
                [SceneTestData.Placement(11, biology, 466.198f, 437.207f)], [], []);
            Scene = ZoneSceneRuntime.CreateSharedScene(map, policy: new(TickMilliseconds: 10000));
            NpcActorId = Scene.World.Snapshot().Actors.Single(actor => actor.Kind == SceneActorKind.Biology).ActorId;
        }
        private string Read(string sql)
        {
            using var connection = BusinessDatabase.Open(Target, readOnly: true);
            using var command = connection.CreateCommand(); command.CommandText = sql; return Convert.ToString(command.ExecuteScalar(), CultureInfo.InvariantCulture)!;
        }
        private long Scalar(string sql) => long.Parse(Read(sql), CultureInfo.InvariantCulture);
    }

    private sealed class Transport(TcpClient client, TcpClient accepted, GameConnection connection, Peer peer, ZoneSession session,
        Fixture fixture) : IAsyncDisposable
    {
        private readonly CancellationTokenSource timeout = new(TimeSpan.FromSeconds(40));
        public static async Task<Transport> Open(Fixture f)
        {
            var listener = new TcpListener(IPAddress.Loopback, 0); listener.Start();
            try
            {
                using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(40));
                var accept = listener.AcceptTcpClientAsync(timeout.Token); var client = new TcpClient();
                await client.ConnectAsync(IPAddress.Loopback, ((IPEndPoint)listener.LocalEndpoint).Port, timeout.Token);
                var accepted = await accept; var connection = new GameConnection(accepted.GetStream());
                var handshake = connection.HandshakeAsync(timeout.Token); var peer = await Peer.OpenAsync(client.GetStream(), timeout.Token); await handshake;
                return new(client, accepted, connection, peer, new(f.Character, f.Progress, f.Inventory, [],
                    sharedSceneDefinition: f.Scene, npcInteractionCatalog: f.Dialogues, npcShopPurchases: f.Purchases), f);
            }
            finally { listener.Stop(); }
        }
        public async Task Request(byte[] packet)
        {
            await peer.SendAsync(packet, timeout.Token);
            var received = await connection.ReceiveAsync(timeout.Token) ?? throw new IOException("The equipment shop fixture request stream closed.");
            var reader = new PacketReader(received); var id = reader.U16();
            Require(await session.HandleAsync(id, reader, connection, timeout.Token), "The native equipment shop request was not handled by ZoneSession.");
        }
        public async Task<IReadOnlyList<byte[]>> Enter()
        {
            var packets = new List<byte[]>();
            await Request(new PacketWriter(43672).Build()); packets.Add(await peer.ReadAsync(timeout.Token));
            foreach (var id in ZoneInitializationPackets.RequestSequence) { await Request(new PacketWriter(id).Build()); packets.Add(await peer.ReadAsync(timeout.Token)); }
            await Request(new PacketWriter(15433).Build()); packets.AddRange(await Drain()); return packets;
        }
        public async Task OpenEquipmentShop(uint npc)
        {
            await Request(new PacketWriter(27827).U32(npc).Build());
            Require((await Drain()).Any(packet => Id(packet) == 19722), "The real NPC greeting was not published.");
            await Request(new PacketWriter(58997).U16(fixture.MenuIndex).Build());
            var opened = (await Drain()).Single(packet => Id(packet) == 65429);
            var reader = new PacketReader(opened);
            Require(reader.U16() == 65429 && reader.U32() == fixture.NpcId && reader.U16() == fixture.StoreId && reader.U16() == 0
                && reader.String() == fixture.ShopType, "The server-held dialogue did not open its native shop."); reader.End();
        }
        public async Task<IReadOnlyList<byte[]>> Drain()
        {
            await connection.SendAsync(new PacketWriter(ushort.MaxValue).Build(), timeout.Token);
            var packets = new List<byte[]>();
            while (true) { var packet = await peer.ReadAsync(timeout.Token); if (Id(packet) == ushort.MaxValue) return packets; packets.Add(packet); }
        }
        public async ValueTask DisposeAsync()
        {
            await timeout.CancelAsync(); await session.DisposeAsync(); await connection.DisposeAsync(); accepted.Dispose(); client.Dispose(); timeout.Dispose();
        }
    }

    // Malformed current source rows are catalog issues, not numeric weapon
    // candidates. Do not treat their nonnumeric stack fields as raw equipment0.
    private static uint Number(string raw) => string.IsNullOrWhiteSpace(raw) ? 0
        : uint.TryParse(raw, NumberStyles.None, CultureInfo.InvariantCulture, out var value) ? value : uint.MaxValue;
    private static ulong UnitPrice(NpcShopGoodsDefinition goods) => checked((ulong)MathF.Floor(goods.BasePrice + .5f));
    private static ushort Id(byte[] packet) => BinaryPrimitives.ReadUInt16LittleEndian(packet);
    private static byte[] ReferenceHash()
    {
        using var stream = new FileStream(Canonical, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        return SHA256.HashData(stream);
    }
    private static void Require(bool condition, string reason) { if (!condition) throw new InvalidOperationException(reason); }
}
