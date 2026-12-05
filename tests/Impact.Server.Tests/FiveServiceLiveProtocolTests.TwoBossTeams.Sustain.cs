using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Diagnostics;
using Impact.Server.Domain;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Protocol;

internal static partial class FiveServiceLiveProtocolTests
{
    private sealed record BossPotionDefinition(uint CooldownGroup, int CooldownMilliseconds, long RecoveryDurationMilliseconds,
        long? FixedRecoveryCapacity, string Family, object QualifiedSource);
    private sealed record BossPotionStock(InventoryAddress Address, uint Template, int Quantity, BossPotionDefinition Use);

    private sealed class BossSustainContext(ClientResourceCatalog catalog, Role owner, ushort level,
        ClientItemCatalog items, InventorySnapshot inventory, ConcurrentQueue<BossNativeFrame> wire) : IDisposable
    {
        private readonly ClientItemUseCatalog uses = new(catalog, itemCatalog: items);
        private readonly CurrentSkillEffectCatalog effectPrograms = new(catalog);
        private readonly ConcurrentDictionary<InventoryAddress, BossPotionStock> stock = new();
        private readonly Dictionary<uint, long> cooldowns = new();
        private readonly SemaphoreSlim input = new(1, 1);
        private IDisposable? inventoryObservation;
        private bool unresolved;
        private BossPotionStock[] initial = [];
        internal ClientResourceCatalog Catalog => catalog;
        internal ushort Level => level;
        internal ConcurrentQueue<BossNativeFrame> Wire => wire;
        internal uint StarballMask { get; } = new ClientSkillCatalog(catalog).Classes.Single(value => value.Name == "星天球").ClassMask;
        internal RemainingResourceProbe? Resources { get; private set; }
        internal ConcurrentQueue<object> NativeInputs { get; } = new();
        internal ConcurrentQueue<object> Potions { get; } = new();
        internal object? DurablePotionInventory { get; private set; }
        internal bool? DurablePotionQuantitiesMatched { get; private set; }

        internal void Start(Native native)
        {
            Require(Resources is null && inventoryObservation is null, "Boss support state cannot cross an original zone lease.");
            foreach (var value in inventory.Items)
            {
                var container = inventory.Containers.Single(entry => entry.Id == value.ContainerId);
                if (container.Kind != InventoryContainerKind.Bag || value.Quantity <= 0
                    || value.ExpiresUtcSeconds != 0 && value.ExpiresUtcSeconds <= DateTimeOffset.UtcNow.ToUnixTimeSeconds()) continue;
                if (Use(value.TemplateId) is { } use)
                {
                    var address = new InventoryAddress(0, container.GroupId, value.Slot);
                    stock[address] = new(address, value.TemplateId, value.Quantity, use);
                }
            }
            initial = stock.Values.OrderBy(value => value.Address.Group).ThenBy(value => value.Address.Slot).ToArray();
            Resources = owner.ObserveRemainingResources(native);
            inventoryObservation = native.Observe(packet =>
            {
                owner.ObserveStarballResource(packet);
                if (Id(packet) != InventoryPackets.SlotUpdateMessage || packet.Length < 12) return false;
                var address = new InventoryAddress(BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(2)),
                    BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(4)), BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(6)));
                if (address.Kind != 0) return false;
                var template = BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(8));
                if (template != 0 && packet.Length >= 14 && Use(template) is { } use)
                    stock[address] = new(address, template, BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(12)), use);
                else stock.TryRemove(address, out _);
                return false;
            }, 1);
        }

        private BossPotionDefinition? Use(uint template)
        {
            var use = uses.GetByClientId(template);
            if (use is not null && use.RequiredLevel <= level && (use.ClassMask == 0 || (use.ClassMask & owner.Character.ClassId) != 0)
                && use.Consumption == ItemUseConsumption.ConsumeOne && use.RecoveryEffects.Count > 0
                && use.RecoveryEffects.All(effect => effect.HpPerTick > 0 && effect.TickCount > 0 && effect.TickIntervalMilliseconds > 0))
                return new(use.CooldownGroup, use.CooldownMilliseconds,
                    use.RecoveryEffects.Max(effect => checked((long)effect.TickIntervalMilliseconds * effect.TickCount)),
                    use.RecoveryEffects.Sum(effect => (long)effect.HpPerTick * effect.TickCount), "current-fixed-HP", use);
            var self = uses.LookupSelfEventItem(template).Definition;
            if (self is null || self.CastTenths != 0 || self.Spell is not null || self.RequiresSceneEvents
                || self.Consumption != ItemUseConsumption.ConsumeOne || self.EffectDurationTenths <= 0
                || self.RequiredLevel > level || self.MaximumLevel != 0 && self.MaximumLevel < level
                || self.ClassMask != 0 && (self.ClassMask & owner.Character.ClassId) == 0) return null;
            var seen = new HashSet<uint>();
            var positive = false;
            bool Visit(uint effect)
            {
                if (!seen.Add(effect)) return true; // Complete production qualification already rejects graph cycles; shared DAG nodes are not gaps.
                if (seen.Count > 128 || effectPrograms.Programs.Get(effect).Program is not { Gaps.Count: 0 } program) return false;
                positive |= program.Definition.Kind == 1 && program.PeriodicHealth.Any(health => health.UsesTargetMaxHp
                    && health.MinimumRate > 0 && health.MaximumRate >= health.MinimumRate && health.MaximumRate <= 100);
                return program.Once.OfType<CandidateEffectChildCommand>().SelectMany(child => child.ChildIds).All(Visit);
            }
            if (!self.EffectIds.All(Visit) || !positive) return null;
            return new(self.CooldownKey, self.CooldownMilliseconds, checked(self.EffectDurationTenths * 100L), null,
                "current-qualified-percent-HP-self-Buff", self);
        }

        internal object Snapshot() => new { owner.Character.Id, Level = level, InitialQualifiedOwnedPotions = initial,
            NativeCurrentStock = stock.Values.ToArray(), NativeInputs = NativeInputs.ToArray(), Potions = Potions.ToArray(),
            UnresolvedPotionRequest = unresolved, DurablePotionInventory,
            ResourceProbeTailDroppedFrames = Resources?.DroppedFrames,
            Boundary = "Only this original owner's actual retained bag, complete current fixed-HP or finite percent-HP self-Buff Catalog, native slot updates and current resource observer. No refill, new item, optimistic consumption or HP mutation. Cast-time/item-spell and scene-event consumables are not sent by this ordinary zero-cast self-item scheduler." };

        internal void ReadFinalInventory(InventorySnapshot actual, bool confirmed)
        {
            var templates = initial.Select(value => value.Template).ToHashSet();
            var final = actual.Items.Select(value => (Item: value, Container: actual.Containers.Single(container => container.Id == value.ContainerId)))
                .Where(value => value.Container.Kind == InventoryContainerKind.Bag
                    && templates.Contains(value.Item.TemplateId))
                .Select(value => new { Address = new InventoryAddress(0, value.Container.GroupId, value.Item.Slot),
                    value.Item.TemplateId, value.Item.Quantity }).ToArray();
            DurablePotionQuantitiesMatched = confirmed && templates.All(template => final.Where(value => value.TemplateId == template).Sum(value => value.Quantity)
                == stock.Values.Where(value => value.Template == template).Sum(value => value.Quantity));
            DurablePotionInventory = new { ActualConfirmed = confirmed, Final = final,
                NativeFinal = stock.Values.Where(value => templates.Contains(value.Template)).ToArray(),
                NativeAndRetainedPotionQuantitiesMatched = DurablePotionQuantitiesMatched,
                Boundary = "Read only after the exact current owner epoch's actual Confirmed release. Exact request-slot consumption and final original-template bag quantities are separate from healing-source attribution. A freed slot may legitimately receive another Boss reward; unrelated slot contents are not treated as potion corruption." };
        }

        internal async Task<bool> Drink(ConcurrentQueue<BossNativeFrame> wire, string phase, int remainingMs,
            Func<bool>? sourceStillCurrent, CancellationToken cancellation = default)
        {
            if (unresolved || remainingMs < 1750 || !await input.WaitAsync(0, cancellation)) return false;
            try
            {
                var health = owner.CaptureBossHealth();
                if (health.Hp <= 0 || health.Maximum <= 0 || health.Hp * 100d / health.Maximum >= 75
                    || sourceStillCurrent?.Invoke() == false) return false;
                var now = Stopwatch.GetTimestamp();
                var potion = stock.Values.Where(value => value.Quantity > 0 && now >= cooldowns.GetValueOrDefault(value.Use.CooldownGroup))
                    .OrderByDescending(value => value.Use.FixedRecoveryCapacity.HasValue)
                    .ThenByDescending(value => value.Use.FixedRecoveryCapacity)
                    .ThenBy(value => value.Template).ThenBy(value => value.Address.Slot).FirstOrDefault();
                if (potion is null) return false;
                var request = new PacketWriter(ItemUseRequests.NormalMessage).U16(potion.Address.Kind).U16(potion.Address.Group)
                    .U16(potion.Address.Slot).U32(0).U32(potion.Template).String("").U16(0).U16(0).U16(0).Build();
                var started = Stopwatch.GetTimestamp();
                var duration = potion.Use.RecoveryDurationMilliseconds;
                cooldowns[potion.Use.CooldownGroup] = started + checked((long)Math.Ceiling(
                    (Math.Max(duration, potion.Use.CooldownMilliseconds) + 500) * Stopwatch.Frequency / 1000d));
                var expected = potion.Quantity - 1;
                var consumed = false; string? error = null;
                unresolved = true;
                using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
                limit.CancelAfter(TimeSpan.FromMilliseconds(Math.Min(5000, remainingMs)));
                try
                {
                    Require(sourceStillCurrent?.Invoke() != false, "Original encounter ended before the real self-item input.");
                    await owner.PartyWire.Send(request);
                    while (true)
                    {
                        limit.Token.ThrowIfCancellationRequested();
                        var view = stock.GetValueOrDefault(potion.Address);
                        consumed = expected == 0 ? view is null : view?.Template == potion.Template && view.Quantity == expected;
                        var own = wire.Where(frame => frame.Observer == owner.Character.Id && frame.At >= started).ToArray();
                        if (own.Any(frame => frame.Opcode == RequestFailurePackets.FailureMessage
                            && Convert.FromHexString(frame.Hex) is { Length: 10 } failure
                            && BinaryPrimitives.ReadUInt32LittleEndian(failure.AsSpan(2)) == ItemUseRequests.NormalMessage)) break;
                        if (consumed && ObserveBossRecipientRecovery(own, [checked((uint)owner.Character.Id)], started, Stopwatch.GetTimestamp()).Length > 0) break;
                        await Task.Delay(15, limit.Token);
                    }
                }
                catch (Exception failure) when (failure is OperationCanceledException or InvalidOperationException or TimeoutException)
                { error = failure.ToString(); }
                var ended = Stopwatch.GetTimestamp();
                var frames = wire.Where(frame => frame.Observer == owner.Character.Id && frame.At >= started && frame.At <= ended).ToArray();
                var hp = ObserveBossRecipientRecovery(frames, [checked((uint)owner.Character.Id)], started, ended);
                var presentation = ObserveBossRecipientRecoveryPresentations(frames, [checked((uint)owner.Character.Id)], started, ended);
                unresolved = !consumed;
                Potions.Enqueue(new { Phase = phase, SentAt = started, EndedAt = ended, RequestHex = Convert.ToHexString(request),
                    Source = potion.Address, potion.Template, BeforeQuantity = potion.Quantity, ExpectedQuantity = expected,
                    ActualNativeConsumption = consumed, BeforeHealth = health, AfterHealth = owner.CaptureBossHealth(),
                    PositiveOwnHpFrames = hp, RecoveryPresentation = presentation, Frames = frames, Error = error,
                    Status = consumed ? hp.Length > 0 ? "native-consumption-and-positive-own-hp-window" : "native-consumption-no-positive-hp-observed"
                        : "unresolved-or-rejected-real-item-input",
                    Boundary = "No optimistic inventory decrement. The actual one-item slot transition is retained separately from current qualified recovery graph/own positive HP. Anonymous or overlapping HOT is not assigned an exact potion healing total, profession contribution or Boss mechanism credit." });
                return true;
            }
            finally { input.Release(); }
        }

        public void Dispose() { inventoryObservation?.Dispose(); Resources?.Dispose(); input.Dispose(); }
    }

    private static async Task<bool> TryBossPotion(IReadOnlyList<Role> roles, ConcurrentQueue<BossNativeFrame> wire,
        string phase, int remainingMs, IReadOnlySet<long>? protectedOwners, Func<bool>? stillCurrent,
        CancellationToken cancellation = default)
    {
        foreach (var role in roles.Where(role => role.bossSustain is not null && protectedOwners?.Contains(role.Character.Id) != true)
            .OrderBy(role => role.CaptureBossHealth() is { Maximum: > 0 } health ? (double)health.Hp / health.Maximum : 1))
            if (await role.bossSustain!.Drink(wire, phase, remainingMs, stillCurrent, cancellation)) return true;
        return false;
    }
}
