using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading.Channels;
using Impact.Server.Domain;
using Impact.Server.Persistence;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Protocol;

internal static partial class FiveServiceLiveProtocolTests
{
    private sealed record MixedPotionDefinition(ItemDefinition Item, ItemUseDefinition Use);
    private sealed record MixedBagSlot(InventoryAddress Address, uint Template, int Quantity, byte[] Frame,
        long InitialInstance = 0, long ReceivedAt = 0);
    private sealed record MixedGround(uint Actor, ScenePoint Position, uint Template, int Quantity);
    private static readonly ConcurrentQueue<object> mixedAssetReceipts = new();

    // Called by the common fixture after combat equipment/location preparation,
    // before any real owner is admitted. This prepares the same original roles.
    private static void PrepareMixedAssetRoles(BusinessDatabaseTarget target, IReadOnlyList<Role> roles,
        ClientResourceCatalog resources, MonsterRewardDefinition? reward = null)
    {
        var items = MixedItemCatalog(resources);
        var uses = new ClientItemUseCatalog(resources, itemCatalog: items);
        var rows = resources.GetAll("C_Item.ini").Concat(resources.GetAll("C_ItemMall.ini")).ToArray();
        // Current source column9 is the confirmed item type. Narrow candidates
        // before asking the public catalog to fully qualify their use family.
        const int itemTypeColumn = 8;
        const int requiredLevelColumn = 13;
        const int rawStackColumn = 27;
        const int classMaskColumn = 68;
        var potionIds = rows.Where(row => row.ClientId.HasValue && row.Fields.Length == 69 && row.Fields[itemTypeColumn] == "57")
            .Where(row => MixedSourceUnsigned(row.Fields[requiredLevelColumn], out var level) && level <= 1
                && MixedSourceUnsigned(row.Fields[classMaskColumn], out var mask) && (mask == 0 || (mask & 4) != 0)
                && MixedSourceUnsigned(row.Fields[rawStackColumn], out var stack) && stack is >= 3 and <= ushort.MaxValue)
            .Select(row => row.ClientId!.Value).Distinct();
        var potion = potionIds.Select(uses.GetByClientId)
            .Where(use => use is { Consumption: ItemUseConsumption.ConsumeOne, RequiredLevel: <= 1 }
                && (use.ClassMask == 0 || (use.ClassMask & 4) != 0)
                && use.RecoveryEffects.Count == 1 && use.RecoveryEffects[0].HpPerTick > 0)
            .OrderBy(use => use!.RecoveryEffects[0].TickIntervalMilliseconds)
            .ThenBy(use => use!.RecoveryEffects[0].TickCount).ThenBy(use => use!.ItemId)
            .Select(use => (Item: items.GetItem(use!.ItemId), Use: use!))
            .Where(value => value.Item is { WireUsesDurability: false, MaxStack: >= 3 })
            .Select(value => new MixedPotionDefinition(value.Item!, value.Use!)).FirstOrDefault()
            ?? throw new InvalidDataException("No current level1/class4 consumable has a qualified fixed HP recovery source.");
        var prohibited = (reward?.NormalDrops ?? []).Concat(reward?.ExtraDrops ?? [])
            .Select(value => value.TemplateId).Append(potion.Item.Id).ToHashSet();
        // Source rows also retain labels/non-runtime records. Qualify the
        // confirmed type/stack domains before invoking the complete catalog;
        // a malformed real candidate still fails instead of being swallowed.
        var fillerIds = rows.Where(row => row.ClientId.HasValue && row.Fields.Length == 69
                && uint.TryParse(row.Fields[itemTypeColumn], NumberStyles.None, CultureInfo.InvariantCulture, out _)
                && ushort.TryParse(row.Fields[rawStackColumn], NumberStyles.None, CultureInfo.InvariantCulture, out var stack) && stack == 1)
            .Select(row => row.ClientId!.Value).Where(id => !prohibited.Contains(id)).Distinct().Order();
        var filler = fillerIds.Select(items.GetItem)
            .FirstOrDefault(value => value is { MaxStack: 1 })
            ?? throw new InvalidDataException("No current non-drop, single-instance item can fill the fixture's ordinary bag.");
        var inventory = new InventoryStore(target, items.GetItem);
        for (var index = 0; index < roles.Count; index++)
        {
            var role = roles[index];
            role.IsMixedLootRole = index == roles.Count - 1;
            role.IsMixedShopRole = index < Math.Min(5, roles.Count - 1);
            role.IsMixedPotionRole = index < Math.Min(10, roles.Count - 1);
            role.MixedPotion = role.IsMixedPotionRole || role.IsMixedLootRole ? potion : null;
            var before = inventory.Get(role.Character.AccountId, role.Character.Id);
            Require(before.Containers.Any(container => container.Kind == InventoryContainerKind.Bag),
                "Mixed assets require the combat fixture's already initialized bag.");
            if (role.MixedPotion is not null)
            {
                using var db = BusinessDatabase.Open(target); using var tx = db.BeginTransaction();
                BusinessDatabase.RequireOwner(db, tx, role.Character.AccountId, role.Character.Id);
                var prepared = inventory.AddItems(db, tx, role.Character.Id, potion.Item.Id, role.IsMixedLootRole ? 1 : 3);
                if (role.IsMixedLootRole)
                {
                    var bags = prepared.Containers.Where(container => container.Kind == InventoryContainerKind.Bag).ToArray();
                    var occupied = prepared.Items.Count(item => bags.Any(container => container.Id == item.ContainerId));
                    var free = bags.Sum(container => (int)container.Capacity) - occupied;
                    if (free > 0) prepared = inventory.AddItems(db, tx, role.Character.Id, filler.Id, free);
                    Require(prepared.Items.Count(item => bags.Any(container => container.Id == item.ContainerId))
                        == bags.Sum(container => (int)container.Capacity), "The loot role's ordinary bag was not actually filled.");
                }
                tx.Commit();
            }
            role.CaptureMixedInitialBag(inventory.Get(role.Character.AccountId, role.Character.Id), items);
            role.mixedRewards = new(new CharacterProgressStore(target).GetOrCreate(role.Character),
                new ClientCharacterGrowthCatalog(resources));
        }
        Console.WriteLine($"Mixed asset preparation: sameRoles={roles.Count}; shops={roles.Count(value => value.IsMixedShopRole)}; "
            + $"potions={roles.Count(value => value.IsMixedPotionRole)}; lootRoles=1; potion={potion.Item.Id}; "
            + $"effect={potion.Use.RecoveryEffects[0].EffectId}; hpPerTick={potion.Use.RecoveryEffects[0].HpPerTick}; filler={filler.Id}.");
    }

    private static bool MixedSourceUnsigned(string raw, out uint value)
    {
        if (string.IsNullOrWhiteSpace(raw)) { value = 0; return true; }
        return uint.TryParse(raw, NumberStyles.None, CultureInfo.InvariantCulture, out value);
    }

    private static ClientItemCatalog MixedItemCatalog(ClientResourceCatalog resources) => new(new(
        Path.Combine(Directory.GetCurrentDirectory(), "work/runtime/sqlite/impact_client_18_0_1_58.db"),
        PlayerCombatCacheSnapshot.ClientSha256, ClientPlayerAttributeCatalog.CurrentPackageIndexSha256), resources);

    // Invoke after real owner release and after StopMixedProgressObservation.
    // Every bag slot and coin/XP prefix is compared, including untouched filler.
    private static void VerifyMixedAssetsSaved(BusinessDatabaseTarget target, Role role, ClientResourceCatalog resources)
    {
        var items = MixedItemCatalog(resources);
        var inventory = new InventoryStore(target, items.GetItem).Get(role.Character.AccountId, role.Character.Id);
        var containers = inventory.Containers.Where(value => value.Kind == InventoryContainerKind.Bag)
            .ToDictionary(value => value.Id);
        var actual = inventory.Items.Where(value => containers.ContainsKey(value.ContainerId)).ToDictionary(value =>
            new InventoryAddress((ushort)InventoryContainerKind.Bag, containers[value.ContainerId].GroupId, value.Slot));
        var expectedProgress = role.mixedRewards!.Progress;
        lock (role.mixedAssetGate)
        {
            Require(actual.Count == role.mixedBag.Count,
                $"Mixed final bag slot count mismatch: character={role.Character.Id}; expected={role.mixedBag.Count}; actual={actual.Count}.");
            foreach (var pair in role.mixedBag)
            {
                Require(actual.TryGetValue(pair.Key, out var saved) && saved.InstanceId > 0
                    && saved.TemplateId == pair.Value.Template && saved.Quantity == pair.Value.Quantity
                    && (pair.Value.InitialInstance == 0 || pair.Value.InitialInstance == saved.InstanceId)
                    && InventoryPackets.SlotUpdate(pair.Key, saved, items.GetItem).AsSpan().SequenceEqual(pair.Value.Frame),
                    $"Mixed final fixed bag state mismatch: character={role.Character.Id}; address={pair.Key}; "
                        + $"expectedTemplate={pair.Value.Template}; expectedQuantity={pair.Value.Quantity}; actual={saved}.");
            }
            var gold = new CharacterCurrencyStore(target).GetBalance(role.Character.AccountId, role.Character.Id, 1);
            var savedProgress = new CharacterProgressStore(target).GetOrCreate(role.Character);
            var xp = savedProgress.Experience;
            // Ordinary monster rewards in this matrix contain XP/items only.
            // Never turn an unexpected native balance into the expected value:
            // the independently qualified quote ledger owns currency conservation.
            var expectedGold = checked(role.LiveShopInitialGold - role.MixedGoldSpent);
            Require(gold == expectedGold && role.LiveShopGold == expectedGold && xp == role.Experience
                && xp == expectedProgress.Experience && savedProgress.Level == expectedProgress.Level,
                $"Mixed final acknowledged currency/progress mismatch: character={role.Character.Id}; "
                    + $"initialGold={role.LiveShopInitialGold}; verifiedSpent={role.MixedGoldSpent}; goldExpected={expectedGold}; "
                    + $"goldNative={role.LiveShopGold}; goldActual={gold}; xpExpected={expectedProgress.Experience}; xpNative={role.Experience}; xpActual={xp}; "
                    + $"levelExpected={expectedProgress.Level}; levelActual={savedProgress.Level}.");
            Require(!role.IsMixedShopRole || role.MixedPurchases == 2,
                $"Mixed role did not finish exactly two one-purchase windows: character={role.Character.Id}; actual={role.MixedPurchases}.");
            Require(!role.IsMixedPotionRole || role.MixedPotionsConsumed == 2,
                $"Mixed role did not consume exactly one potion per mixed window: character={role.Character.Id}; actual={role.MixedPotionsConsumed}.");
            Require(!role.IsMixedLootRole || (role.MixedPotionsConsumed == 1 && role.MixedPickups == 1 && role.MixedDuplicatePickupRejected),
                $"Mixed loot role lacks its actual consume/pickup/duplicate-refusal chain: character={role.Character.Id}.");
        }
        mixedAssetReceipts.Enqueue(new { Kind = "final-save", Character = role.Character.Id,
            InitialGold = role.LiveShopInitialGold, VerifiedGoldSpent = role.MixedGoldSpent,
            Gold = role.LiveShopGold, role.Experience, role.MixedPurchases, role.MixedPotionsConsumed,
            ExpectedExperience = expectedProgress.Experience, ExpectedLevel = expectedProgress.Level,
            role.MixedPickups, role.MixedDuplicatePickupRejected, Slots = actual.Count });
    }

    private static Task WriteMixedAssetEvidence(string prefix) => File.WriteAllTextAsync(
        Path.Combine(Evidence, "live-mixed-assets-" + prefix + "-receipts.json"),
        JsonSerializer.Serialize(mixedAssetReceipts.ToArray(), new JsonSerializerOptions { WriteIndented = true }));

    private sealed partial class Role
    {
        internal bool IsMixedShopRole { get; set; }
        internal bool IsMixedPotionRole { get; set; }
        internal bool IsMixedLootRole { get; set; }
        internal int MixedPurchases { get; private set; }
        internal ulong MixedGoldSpent { get; private set; }
        internal int MixedPotionsConsumed { get; private set; }
        internal int MixedPickups { get; private set; }
        internal bool MixedDuplicatePickupRejected { get; private set; }
        internal MixedPotionDefinition? MixedPotion;
        private ClientItemCatalog? mixedItems;
        internal readonly object mixedAssetGate = new();
        internal readonly Dictionary<InventoryAddress, MixedBagSlot> mixedBag = new();
        private readonly Dictionary<InventoryAddress, long> mixedSlotTimes = new();
        private long mixedGoldAt, mixedExperienceAt, nextMixedPotionAt;
        private NativePacketObservation? mixedProgressObservation, mixedGroundObservation;
        private Task? mixedProgressWork;
        internal MixedRewardLedger? mixedRewards;

        internal void CaptureMixedInitialBag(InventorySnapshot snapshot, ClientItemCatalog items)
        {
            mixedItems = items;
            var containers = snapshot.Containers.Where(value => value.Kind == InventoryContainerKind.Bag)
                .ToDictionary(value => value.Id);
            foreach (var item in snapshot.Items.Where(value => containers.ContainsKey(value.ContainerId)))
            {
                var address = new InventoryAddress((ushort)InventoryContainerKind.Bag, containers[item.ContainerId].GroupId, item.Slot);
                mixedBag.Add(address, new(address, item.TemplateId, item.Quantity,
                    InventoryPackets.SlotUpdate(address, item, items.GetItem), item.InstanceId));
            }
        }

        internal void StartMixedProgressObservation()
        {
            Require(mixedProgressObservation is null && mixedItems is not null, "Mixed progress observation must start once after offline preparation.");
            mixedProgressObservation = zone!.Observe(packet => Id(packet) is InventoryPackets.SlotUpdateMessage
                or StrengtheningPackets.GoldMessage or CharacterExperiencePackets.ExperienceMessage
                or GroundTreasurePackets.SpawnMessage, 4096);
            mixedProgressWork = DrainMixedProgress(mixedProgressObservation);
        }
        private async Task DrainMixedProgress(NativePacketObservation observation)
        {
            try { while (true) ObserveMixedProgress(await observation.ReadAsync(CancellationToken.None)); }
            catch (ChannelClosedException error) when (error.InnerException is null) { }
        }
        internal async Task StopMixedProgressObservation()
        {
            mixedProgressObservation?.Dispose();
            if (mixedProgressWork is not null) await mixedProgressWork.WaitAsync(TimeSpan.FromSeconds(10));
            mixedProgressObservation = null; mixedProgressWork = null;
            mixedGroundObservation?.Dispose(); mixedGroundObservation = null;
        }
        private void ObserveMixedProgress(NativeObservedPacket observed)
        {
            var packet = observed.Payload;
            lock (mixedAssetGate)
            {
                if (Id(packet) == GroundTreasurePackets.SpawnMessage)
                {
                    Require(packet.Length == 38, "Mixed reward ground publication has an unknown native layout.");
                    if (BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(33)) == Character.Id)
                        mixedRewards!.ObserveGround(BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(2)),
                            BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(22)),
                            BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(24)));
                }
                else if (Id(packet) == StrengtheningPackets.GoldMessage)
                {
                    Require(packet.Length == 12, "Mixed gold update has an unknown current layout.");
                    if (BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(2)) != 1 || observed.ReceivedAt < mixedGoldAt) return;
                    LiveShopGold = BinaryPrimitives.ReadUInt64LittleEndian(packet.AsSpan(4)); mixedGoldAt = observed.ReceivedAt;
                }
                else if (Id(packet) == CharacterExperiencePackets.ExperienceMessage)
                {
                    if (packet.Length != 16 || BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(2)) != Character.Id
                        || BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(6)) != CharacterExperiencePackets.ExperienceProperty
                        || observed.ReceivedAt < mixedExperienceAt) return;
                    Experience = BinaryPrimitives.ReadUInt64LittleEndian(packet.AsSpan(8)); mixedExperienceAt = observed.ReceivedAt;
                    mixedRewards!.NativeProgressChanged();
                }
                else
                {
                    var slot = ReadMixedSlot(packet);
                    if (slot.Address.Kind != (ushort)InventoryContainerKind.Bag
                        || observed.ReceivedAt < mixedSlotTimes.GetValueOrDefault(slot.Address)) return;
                    mixedSlotTimes[slot.Address] = observed.ReceivedAt;
                    var previous = mixedBag.GetValueOrDefault(slot.Address);
                    if (slot.Template != 0)
                        mixedRewards!.ObserveBag(slot.Template, Math.Max(0,
                            slot.Quantity - (previous?.Template == slot.Template ? previous.Quantity : 0)));
                    if (slot.Template == 0) mixedBag.Remove(slot.Address);
                    else
                    {
                        var initial = mixedBag.GetValueOrDefault(slot.Address);
                        mixedBag[slot.Address] = slot with { ReceivedAt = observed.ReceivedAt,
                            InitialInstance = initial is not null && initial.Template == slot.Template ? initial.InitialInstance : 0 };
                    }
                }
            }
        }
        private MixedBagSlot ReadMixedSlot(byte[] packet)
        {
            Require(packet.Length >= 12 && Id(packet) == InventoryPackets.SlotUpdateMessage, "Mixed slot update is truncated.");
            var reader = new PacketReader(packet); reader.U16();
            var address = new InventoryAddress(reader.U16(), reader.U16(), reader.U16());
            var template = reader.U32();
            if (template == 0) { reader.End(); return new(address, 0, 0, packet); }
            var definition = mixedItems!.GetItem(template) ?? throw new InvalidDataException("Unknown current native bag template: " + template);
            var raw = reader.U16();
            return new(address, template, definition.WireUsesDurability ? 1 : raw, packet);
        }
        private int MixedQuantity(uint template)
        { lock (mixedAssetGate) return mixedBag.Values.Where(value => value.Template == template).Sum(value => value.Quantity); }

        internal async Task PrepareMixedAssets(LiveShopDefinition shop)
        {
            if (IsMixedLootRole) StartMixedGroundObservation();
            if (IsMixedShopRole)
            {
                Require(map == shop.Map, "Mixed merchant belongs to a different actual map.");
                await MoveMixedTo(shop.Position, CancellationToken.None);
                await OpenLiveShop(shop);
            }
            if (IsMixedPotionRole || IsMixedLootRole) await PrepareMixedPotionDamage();
        }
        internal async Task PrepareMixedShopContext(LiveShopDefinition shop)
        {
            Require(IsMixedShopRole, "Only a merchant participant prepares a shop context.");
            // Combat may legitimately knock a shopper outside NPC range. Use
            // real movement/menus before the next measured window; never relax
            // NPC authority, suppress control or retry an economic result.
            await MoveMixedTo(shop.Position, CancellationToken.None, "mixed-shop-reapproach");
            await OpenLiveShop(shop);
        }
        internal async Task PrepareMixedPotionDamage()
        {
            var remaining = nextMixedPotionAt - Stopwatch.GetTimestamp();
            if (remaining > 0) await Task.Delay(TimeSpan.FromSeconds(remaining / (double)Stopwatch.Frequency));
            await Gm("gm hp 17");
        }

        // The first await is the physical native send. The caller can start
        // this task and immediately cast/move without waiting for its receipt.
        internal async Task BuyMixedOnce(LiveShopDefinition shop, int players, string phase, CancellationToken cancellation = default)
        {
            Require(IsMixedShopRole && mixedProgressObservation is not null, "Role is not a prepared mixed shop participant.");
            var quote = NpcShopPurchasePricing.Quote(shop.Goods, shop.Item, new(shop.Goods.NativeIndex, 1, 0));
            var beforeQuantity = MixedQuantity(shop.Item.Id); ulong beforeGold;
            lock (mixedAssetGate)
            {
                beforeGold = checked(LiveShopInitialGold - MixedGoldSpent);
                Require(LiveShopGold == beforeGold,
                    $"Mixed shop currency changed outside its verified quote prefix: character={Character.Id}; "
                        + $"initial={LiveShopInitialGold}; verifiedSpent={MixedGoldSpent}; expected={beforeGold}; native={LiveShopGold}.");
            }
            var expectedGold = checked(beforeGold - (ulong)quote.GoldSpent);
            using var observed = zone!.Observe(packet => Id(packet) is InventoryPackets.SlotUpdateMessage
                or StrengtheningPackets.GoldMessage or NpcInteractionPackets.BuyCompleteMessage or RequestFailurePackets.FailureMessage);
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellation); timeout.CancelAfter(TimeSpan.FromSeconds(45));
            var sent = Stopwatch.GetTimestamp();
            await zone.Send(new PacketWriter(NpcInteractionPackets.BuyMessage).U16(shop.Goods.NativeIndex).U16(1).Byte(0).Build());
            var stage = 0; MixedBagSlot? resultSlot = null; long completedAt = 0;
            while (stage < 3)
            {
                var next = await observed.ReadAsync(timeout.Token); var packet = next.Payload;
                if (Id(packet) == RequestFailurePackets.FailureMessage)
                { FailMixedRequest(packet, NpcInteractionPackets.BuyMessage, "shop"); continue; }
                if (Id(packet) == InventoryPackets.SlotUpdateMessage)
                {
                    var slot = ReadMixedSlot(packet);
                    if (slot.Address.Kind != 0 || slot.Template != shop.Item.Id) continue;
                    // The independent observer may already have installed this
                    // same frame, so validate the template total against the
                    // fixed before image as well as the expected accepted slot.
                    Require(stage == 0 && slot.Quantity > 0 && slot.Quantity <= beforeQuantity + quote.Quantity,
                        $"Mixed shop slot/order mismatch: character={Character.Id}; stage={stage}; before={beforeQuantity}; actual={slot.Quantity}; packet={Convert.ToHexString(packet)}.");
                    resultSlot = slot; ObserveMixedProgress(next); stage = 1;
                    Require(MixedQuantity(shop.Item.Id) == beforeQuantity + quote.Quantity,
                        $"Mixed shop exact quantity mismatch: character={Character.Id}; expected={beforeQuantity + quote.Quantity}; actual={MixedQuantity(shop.Item.Id)}.");
                }
                else if (Id(packet) == StrengtheningPackets.GoldMessage)
                {
                    if (packet.Length != 12 || BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(2)) != 1) continue;
                    var actual = BinaryPrimitives.ReadUInt64LittleEndian(packet.AsSpan(4));
                    Require(stage == 1 && actual == expectedGold,
                        $"Mixed shop gold/order mismatch: character={Character.Id}; stage={stage}; before={beforeGold}; quote={quote.GoldSpent}; expected={expectedGold}; actual={actual}.");
                    ObserveMixedProgress(next); stage = 2;
                }
                else
                {
                    Require(stage == 2 && packet.Length == 2 && resultSlot is not null, "Mixed shop ACK preceded its fixed item/currency group.");
                    completedAt = next.ReceivedAt; stage = 3;
                }
            }
            lock (mixedAssetGate)
            {
                MixedGoldSpent = checked(MixedGoldSpent + (ulong)quote.GoldSpent);
                MixedPurchases++;
                mixedRewards!.ObservePurchase(shop.Item.Id, quote.Quantity);
            }
            var elapsed = Stopwatch.GetElapsedTime(sent, completedAt).TotalMilliseconds;
            samples.Enqueue(new(players, phase, Character.Id, "asset-shop-single", elapsed));
            mixedAssetReceipts.Enqueue(new { Kind = "purchase", Character = Character.Id, Phase = phase, Ordinal = MixedPurchases,
                Template = shop.Item.Id, Quantity = quote.Quantity, Spent = quote.GoldSpent, BeforeGold = beforeGold,
                Balance = expectedGold, TotalQuantity = beforeQuantity + quote.Quantity, Milliseconds = elapsed });
        }

        internal async Task DrinkMixedPotion(int players, string phase, CancellationToken cancellation = default)
        {
            var potion = MixedPotion ?? throw new InvalidDataException("Role has no current qualified mixed potion.");
            MixedBagSlot source;
            lock (mixedAssetGate) source = mixedBag.Values.Single(value => value.Template == potion.Item.Id);
            var expected = source.Quantity - 1;
            using var observed = zone!.Observe(packet => Id(packet) is InventoryPackets.SlotUpdateMessage
                or ActorStatePackets.PropertyDeltaMessage or HealingPackets.RecoveryPresentationMessage or RequestFailurePackets.FailureMessage);
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellation); timeout.CancelAfter(TimeSpan.FromSeconds(45));
            var sent = Stopwatch.GetTimestamp();
            var fullRecoveryDuration = potion.Use.RecoveryEffects.Max(effect =>
                checked((long)effect.TickIntervalMilliseconds * effect.TickCount));
            nextMixedPotionAt = sent + checked((long)((Math.Max(potion.Use.CooldownMilliseconds, fullRecoveryDuration)
                + 50) / 1000d * Stopwatch.Frequency));
            await zone.Send(new PacketWriter(ItemUseRequests.NormalMessage).U16(source.Address.Kind).U16(source.Address.Group)
                .U16(source.Address.Slot).U32(0).U32(potion.Item.Id).String("").U16(0).U16(0).U16(0).Build());
            var consumed = false; uint restored = 0, presented = 0; long completedAt = 0;
            var relatedFrames = new List<string>();
            while (!consumed || restored == 0 || presented == 0)
            {
                NativeObservedPacket next;
                try { next = await observed.ReadAsync(timeout.Token); }
                catch (OperationCanceledException error) when (timeout.IsCancellationRequested && !cancellation.IsCancellationRequested)
                {
                    mixedAssetReceipts.Enqueue(new { Kind = "potion-timeout", Character = Character.Id, Phase = phase,
                        Template = potion.Item.Id, Source = source.Address, Before = source.Quantity, ExpectedRemaining = expected,
                        ConsumptionObserved = consumed, ActualHpRestored = restored, Presentation = presented,
                        ElapsedMilliseconds = Stopwatch.GetElapsedTime(sent).TotalMilliseconds, Frames = relatedFrames.ToArray() });
                    throw new TimeoutException($"Mixed potion observation timed out: character={Character.Id}; phase={phase}; "
                        + $"template={potion.Item.Id}; consumed={consumed}; expectedRemaining={expected}; "
                        + $"actualHpRestored={restored}; presentation={presented}; relatedFrames={string.Join('|', relatedFrames)}.", error);
                }
                var packet = next.Payload;
                var id = Id(packet);
                var related = id == InventoryPackets.SlotUpdateMessage && packet.Length >= 12
                        && new InventoryAddress(BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(2)),
                            BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(4)), BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(6))) == source.Address
                    || id == ActorStatePackets.PropertyDeltaMessage && packet.Length == 12
                        && BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(2)) == Character.Id
                        && BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(6)) == ActorStatePackets.CurrentHpProperty
                    || id == HealingPackets.RecoveryPresentationMessage && packet.Length >= 10
                        && BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(6)) == Character.Id;
                if (related && relatedFrames.Count < 64)
                    relatedFrames.Add($"ms={Stopwatch.GetElapsedTime(sent, next.ReceivedAt).TotalMilliseconds:F1},consumed={consumed},frame={Convert.ToHexString(packet.AsSpan(0, Math.Min(packet.Length, 96)))}");
                if (Id(packet) == RequestFailurePackets.FailureMessage)
                { FailMixedRequest(packet, ItemUseRequests.NormalMessage, "potion"); continue; }
                if (Id(packet) == InventoryPackets.SlotUpdateMessage)
                {
                    var slot = ReadMixedSlot(packet); if (slot.Address != source.Address) continue;
                    Require(!consumed && slot.Template == (expected == 0 ? 0 : potion.Item.Id) && slot.Quantity == expected,
                        $"Mixed potion exact consumption mismatch: character={Character.Id}; source={source.Address}; before={source.Quantity}; expected={expected}; actualTemplate={slot.Template}; actualQuantity={slot.Quantity}.");
                    ObserveMixedProgress(next); consumed = true;
                    // The committed group may synchronize HP before its fixed
                    // slot frame. Preparation waits the previous bottle's full
                    // duration; collect all actual post-send recovery frames.
                }
                else if (Id(packet) == ActorStatePackets.PropertyDeltaMessage)
                {
                    if (packet.Length != 12 || BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(2)) != Character.Id
                        || BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(6)) != ActorStatePackets.CurrentHpProperty) continue;
                    var amount = BinaryPrimitives.ReadInt32LittleEndian(packet.AsSpan(8));
                    if (amount > 0) restored = checked(restored + (uint)amount);
                }
                else if (packet.Length == 20 && BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(2)) == 0
                    && BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(6)) == Character.Id
                    && BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(14)) == HealingPackets.RecoveryPresentationFlags
                    && BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(16)) == HealingPackets.DirectResultAnimation)
                    presented = checked(presented + BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(10)));
                completedAt = next.ReceivedAt;
            }
            Require(restored == presented && restored > 0 && restored <= (ulong)potion.Use.RecoveryEffects[0].HpPerTick * (uint)potion.Use.RecoveryEffects[0].TickCount,
                $"Mixed potion HP/presentation mismatch: character={Character.Id}; actualHpDelta={restored}; presentation={presented}; perTick={potion.Use.RecoveryEffects[0].HpPerTick}.");
            MixedPotionsConsumed++;
            var elapsed = Stopwatch.GetElapsedTime(sent, completedAt).TotalMilliseconds;
            samples.Enqueue(new(players, phase, Character.Id, "asset-potion-first-recovery", elapsed));
            mixedAssetReceipts.Enqueue(new { Kind = "potion", Character = Character.Id, Phase = phase,
                Template = potion.Item.Id, Before = source.Quantity, Remaining = expected, ActualHpRestored = restored,
                Presentation = presented, Milliseconds = elapsed, Frames = relatedFrames.ToArray() });
        }

        internal void StartMixedGroundObservation()
        {
            Require(IsMixedLootRole, "Only the prepared full-bag role may open its ground observation.");
            if (mixedGroundObservation is not null) return;
            mixedGroundObservation = zone!.Observe(packet => Id(packet) == GroundTreasurePackets.SpawnMessage, 256);
        }
        internal async Task PickUpMixedGround(int players, string phase, CancellationToken cancellation = default)
        {
            Require(IsMixedLootRole && mixedGroundObservation is not null, "Real ground observation must start before the actual kill.");
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellation); timeout.CancelAfter(TimeSpan.FromSeconds(45));
            MixedGround? treasure = null;
            while (treasure is null)
            {
                var observed = await mixedGroundObservation!.ReadAsync(timeout.Token); var packet = observed.Payload;
                Require(packet.Length == 38, "Current native ground spawn has an unknown layout.");
                if (BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(33)) != Character.Id) continue;
                var template = BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(22));
                var quantity = BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(24));
                Require(template > 0 && quantity > 0 && mixedItems!.GetItem(template) is { } definition
                    && quantity <= definition.MaxStack, "Actual ground has no canonical one-slot item/quantity.");
                treasure = new(BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(2)),
                    new(BitConverter.UInt32BitsToSingle(BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(6))),
                        BitConverter.UInt32BitsToSingle(BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(10)))), template, quantity);
            }
            await MoveMixedTo(treasure.Position, timeout.Token, phase + "-pickup-move");
            var before = MixedQuantity(treasure.Template);
            using var receipts = zone!.Observe(packet => Id(packet) is InventoryPackets.SlotUpdateMessage
                or GroundTreasurePackets.PickUpOkMessage or GroundTreasurePackets.RemoveMessage or RequestFailurePackets.FailureMessage);
            var sent = Stopwatch.GetTimestamp();
            await zone.Send(new PacketWriter(GroundTreasurePackets.PickUpMessage).U32(treasure.Actor).Build());
            MixedBagSlot? received = null; var picked = false; var removed = false; long completedAt = 0;
            while (received is null || !picked || !removed)
            {
                var observed = await receipts.ReadAsync(timeout.Token); var packet = observed.Payload;
                if (Id(packet) == RequestFailurePackets.FailureMessage)
                { FailMixedRequest(packet, GroundTreasurePackets.PickUpMessage, "pickup"); continue; }
                if (Id(packet) == InventoryPackets.SlotUpdateMessage)
                {
                    var slot = ReadMixedSlot(packet); if (slot.Address.Kind != 0 || slot.Template != treasure.Template) continue;
                    Require(received is null, "A single real ground claim emitted two item mutation frames.");
                    received = slot; ObserveMixedProgress(observed);
                    Require(MixedQuantity(treasure.Template) == before + treasure.Quantity,
                        $"Actual pickup quantity mismatch: character={Character.Id}; ground={treasure.Actor}; before={before}; drop={treasure.Quantity}; actual={MixedQuantity(treasure.Template)}.");
                }
                else if (Id(packet) == GroundTreasurePackets.PickUpOkMessage)
                {
                    Require(packet.Length == 20 && BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(2)) == Character.Id
                        && BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(6)) == treasure.Template && received is not null
                        && BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(16)) == received.Address.Group
                        && BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(18)) == received.Address.Slot,
                        "Actual pickup toast differs from its fixed inventory item/address.");
                    picked = true;
                }
                else if (packet.Length == 6 && BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(2)) == treasure.Actor) removed = true;
                completedAt = observed.ReceivedAt;
            }
            MixedPickups++;
            mixedRewards!.ObservePickup(treasure.Template, treasure.Quantity);
            var elapsed = Stopwatch.GetElapsedTime(sent, completedAt).TotalMilliseconds;
            samples.Enqueue(new(players, phase, Character.Id, "asset-ground-pickup", elapsed));
            // A second native input has a different source identity. It must
            // reject the now-removed ground and leave the exact item unchanged.
            using var duplicate = zone.Observe(packet => Id(packet) is InventoryPackets.SlotUpdateMessage or RequestFailurePackets.FailureMessage);
            await zone.Send(new PacketWriter(GroundTreasurePackets.PickUpMessage).U32(treasure.Actor).Build());
            while (true)
            {
                var observed = await duplicate.ReadAsync(timeout.Token); var packet = observed.Payload;
                if (Id(packet) == InventoryPackets.SlotUpdateMessage)
                    throw new InvalidDataException("Removed ground replay unexpectedly emitted another inventory mutation: " + Character.Id);
                if (packet.Length != 10 || BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(2)) != GroundTreasurePackets.PickUpMessage) continue;
                zone.AcknowledgeExpectedFailure(packet);
                MixedDuplicatePickupRejected = true; break;
            }
            Require(MixedQuantity(treasure.Template) == before + treasure.Quantity, "Rejected ground replay changed its accepted native quantity.");
            mixedAssetReceipts.Enqueue(new { Kind = "pickup", Character = Character.Id, Phase = phase, Ground = treasure.Actor,
                treasure.Template, treasure.Quantity, TotalQuantity = before + treasure.Quantity, MixedDuplicatePickupRejected,
                FixedFrameSha256 = Convert.ToHexString(SHA256.HashData(received!.Frame)).ToLowerInvariant(), Milliseconds = elapsed });
        }

        private Task MoveMixedTo(ScenePoint position, CancellationToken cancellation, string phase = "mixed-setup-move")
            => MoveCombatPoint(position, phase, 0, requireArrival: true, cancellation: cancellation);
        private static void FailMixedRequest(byte[] packet, uint request, string operation)
        {
            if (packet.Length == 10 && BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(2)) == request)
                throw new InvalidDataException($"Mixed native {operation} was rejected: packet={Convert.ToHexString(packet)}.");
        }
    }
}
