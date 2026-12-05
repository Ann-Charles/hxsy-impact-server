using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using Impact.Server.Domain;
using Impact.Server.Persistence;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Protocol;

internal static partial class FiveServiceLiveProtocolTests
{
    private static bool IsRemainingCastCostInventoryMessage(ushort opcode) => opcode is
        InventoryPackets.EquipmentStateMessage or InventoryPackets.FinalStateMessage
        or InventoryPackets.SlotUpdateMessage or InventoryPackets.QuantityUpdateMessage or InventoryPackets.RemoveItemMessage;

    private sealed record RemainingInventoryBaseline(InventorySnapshot Snapshot,
        DateTimeOffset ReadStartedUtc, long ReadStartedAt, DateTimeOffset ReadEndedUtc, long ReadEndedAt,
        PersistentCombatRoster.OwnerObservation Owner);

    // This replaces, rather than adds to, the existing offline Rebuild read.
    private static RemainingInventoryBaseline ReadRemainingInventoryBaseline(InventoryStore store, Character character,
        PersistentCombatRoster.OwnerObservation owner)
    {
        var utc = DateTimeOffset.UtcNow; var at = Stopwatch.GetTimestamp();
        var snapshot = store.Get(character.AccountId, character.Id);
        return new(snapshot, utc, at, DateTimeOffset.UtcNow, Stopwatch.GetTimestamp(), owner);
    }

    private sealed record RemainingCostWireFrame(int Sequence, long At, DateTimeOffset Utc, ushort Opcode, string Hex);
    private sealed record RemainingCastCostRequest(ushort Skill, uint Material, string RequiredItemRaw,
        long At, DateTimeOffset Utc, long ObservationEndAt, string Hex, string Family, object Source);
    private sealed record RemainingCastCostResult(bool Established, object Evidence);

    private sealed class RemainingCastCostEvidence(Character character, RemainingInventoryBaseline baseline,
        Func<uint, ItemDefinition?> resolve)
    {
        private readonly List<RemainingCastCostRequest> requests = [];
        private readonly List<object> unqualified = [];
        private readonly ConcurrentQueue<RemainingCostWireFrame> inventoryFrames = new();
        private int frameCount, droppedFrames;
        private PersistentCombatRoster.OwnerObservation? admitted;
        internal bool HasCosts => requests.Count != 0 || unqualified.Count != 0;

        internal void SetAdmitted(PersistentCombatRoster.OwnerObservation owner) => admitted = owner;

        internal void Observe(byte[] packet)
        {
            if (!IsRemainingCastCostInventoryMessage(Id(packet))) return;
            var sequence = Interlocked.Increment(ref frameCount);
            if (sequence <= 32768)
                inventoryFrames.Enqueue(new(sequence, Stopwatch.GetTimestamp(), DateTimeOffset.UtcNow, Id(packet), Convert.ToHexString(packet)));
            else Interlocked.Increment(ref droppedFrames);
        }

        internal void Register(PlayerSkillDefinition definition, PartyCastReceipt receipt, string family)
        {
            foreach (var prior in receipt.PriorMisses) Register(definition, prior, family + "/prior-original-request");
            if (definition.Source?.RawFields is not { Count: 87 } fields)
                throw new InvalidDataException("Actual cast cost source lacks the current87-column definition.");
            var rawItem = fields[ClientSpellFieldEvidence.RequiredCastItemIndex];
            if (rawItem is "" or "0") return;
            var source = definition.Source!;
            var provenance = new { source.ClientKey, source.SourceRow, source.SourceTable,
                source.SourceVersion, source.SourceSha256, source.ResourceHash,
                SourceFieldIndex = ClientSpellFieldEvidence.RequiredCastItemIndex, RequiredItemRaw = rawItem };
            if (!uint.TryParse(rawItem, NumberStyles.None, CultureInfo.InvariantCulture, out var material) || material == 0)
            {
                unqualified.Add(new { definition.SkillId, Family = family, Source = provenance,
                    Reason = "actual-required-cast-item-source-unqualified" });
                return;
            }
            byte[] packet;
            try { packet = Convert.FromHexString(receipt.RequestHex); }
            catch (FormatException)
            {
                unqualified.Add(new { definition.SkillId, Material = material, Family = family,
                    Source = provenance, Reason = "actual-cost-request-hex-unavailable" }); return;
            }
            if (receipt.Character != character.Id || packet.Length != 10
                || Id(packet) is not (CombatRequests.TargetedSkillMessage or CombatRequests.CenteredSkillMessage)
                || Id(packet) != receipt.RequestOpcode || BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(2)) != definition.SkillId
                || receipt.RequestSentTimestamp < baseline.ReadEndedAt || receipt.ObservationEndTimestamp < receipt.RequestSentTimestamp)
            {
                unqualified.Add(new { definition.SkillId, Material = material, Family = family,
                    Source = provenance, receipt.RequestHex, receipt.RequestOpcode,
                    Reason = "actual-cost-request-family-or-identity-unqualified" }); return;
            }
            if (requests.Any(value => value.At == receipt.RequestSentTimestamp && value.Hex == receipt.RequestHex)) return;
            requests.Add(new(definition.SkillId, material, rawItem, receipt.RequestSentTimestamp, receipt.RequestSentUtc,
                receipt.ObservationEndTimestamp, receipt.RequestHex, family, provenance));
        }

        private object MaterialView(InventorySnapshot snapshot, uint material)
        {
            var containers = snapshot.Containers.ToDictionary(value => value.Id);
            var items = snapshot.Items.Where(value => value.TemplateId == material).OrderBy(value => value.ContainerId)
                .ThenBy(value => value.Slot).Select(item => new { item.InstanceId, item.CharacterId, item.TemplateId,
                    item.ContainerId, Kind = containers[item.ContainerId].Kind, Group = containers[item.ContainerId].GroupId,
                    item.Slot, item.Quantity, EligibleForCurrentCast = item.ContainerId == 0 }).ToArray();
            return new { Material = material, EligibleInternalContainers = new ushort[] { 0 },
                Containers = snapshot.Containers.Where(container => container.Id == 0
                    || items.Any(item => item.ContainerId == container.Id)).ToArray(), Items = items,
                EligibleQuantity = items.Where(item => item.EligibleForCurrentCast).Sum(item => (long)item.Quantity),
                AllContainerQuantity = items.Sum(item => (long)item.Quantity) };
        }

        internal object BeforeEvidence() => new { character.Id, character.AccountId,
            baseline.ReadStartedUtc, baseline.ReadStartedAt, baseline.ReadEndedUtc, baseline.ReadEndedAt,
            OfflineOwner = baseline.Owner, AdmittedOwner = admitted, ActualRequests = requests.ToArray(),
            UnqualifiedSourcesOrRequests = unqualified.ToArray(),
            Materials = requests.Select(value => value.Material).Distinct().Order().Select(material => MaterialView(baseline.Snapshot, material)).ToArray(),
            ExpectedInitialFinalStateHex = Convert.ToHexString(InventoryPackets.FinalState(baseline.Snapshot, resolve)),
            Boundary = "The exact pre-login InventoryStore.Get already used by Rebuild, not a new PG read. Only related material instances/containers are projected as rows; expected initial wire bytes use the complete unchanged public inventory serializer. Expected bytes are never sent or treated as observed bytes. Current cast eligibility is internal container0, not every Bag/group." };

        internal RemainingCastCostResult Complete(InventorySnapshot actualAfter,
            PersistentCombatRoster.OwnerObservation released, PersistentCombatRoster.OwnerObservation afterReadOwner,
            DateTimeOffset afterReadStartedUtc, long afterReadStartedAt, DateTimeOffset afterReadEndedUtc, long afterReadEndedAt)
        {
            var wire = inventoryFrames.OrderBy(value => value.Sequence).ToArray();
            var expectedInitial = Convert.ToHexString(InventoryPackets.FinalState(baseline.Snapshot, resolve));
            var firstRequest = requests.Count == 0 ? long.MaxValue : requests.Min(value => value.At);
            var initial = wire.Where(value => value.Opcode == InventoryPackets.FinalStateMessage && value.At < firstRequest).ToArray();
            var initialMatched = initial.Any(value => value.Hex == expectedInitial);
            var expected = baseline.Snapshot;
            var steps = new List<object>(); var nativeMatched = true; string? planningError = null;
            foreach (var request in requests.OrderBy(value => value.At))
            {
                try
                {
                    // The public pure planner describes the expected one-unit
                    // debit. It performs no persistence and proves no success.
                    var plans = InventoryConsumptionStore.PlanByTemplate(expected.Items, character.Id,
                        request.Material, 1, new HashSet<ushort> { 0 }).ToDictionary(value => value.Before.InstanceId);
                    var expectedAfter = new InventorySnapshot(expected.Containers, expected.Items
                        .Where(item => !plans.TryGetValue(item.InstanceId, out var plan) || plan.Remaining != 0)
                        .Select(item => plans.TryGetValue(item.InstanceId, out var plan) ? item with { Quantity = plan.Remaining } : item).ToArray());
                    var expectedPackets = InventoryPackets.Updates(expected, expectedAfter, resolve);
                    var previousSequence = 0;
                    var updateProof = expectedPackets.Select(packet =>
                    {
                        var hex = Convert.ToHexString(packet);
                        var match = wire.FirstOrDefault(frame => frame.Sequence > previousSequence && frame.At >= request.At
                            && frame.At <= request.ObservationEndAt && frame.Opcode == Id(packet) && frame.Hex == hex);
                        if (match is not null) previousSequence = match.Sequence;
                        return new { Opcode = Id(packet), ExpectedHex = hex, Matched = match is not null, Actual = match };
                    }).ToArray();
                    var matched = updateProof.Length != 0 && updateProof.All(value => value.Matched);
                    nativeMatched &= matched;
                    steps.Add(new { Request = request, ExpectedRequestedUnits = 1, PlannedInstances = plans.Values.ToArray(),
                        ExpectedBeforeMaterial = MaterialView(expected, request.Material),
                        ExpectedAfterMaterial = MaterialView(expectedAfter, request.Material),
                        ExpectedNativeUpdates = updateProof, NativeUpdatesMatched = matched,
                        Boundary = "Expected debit and expectedAfter are pure public-planner projections. Exact actual wire and final persisted quantities are separate evidence; summary Accepted is not consulted." });
                    expected = expectedAfter;
                }
                catch (Exception error) when (error is InventoryOperationException or InvalidDataException or ArgumentException or OverflowException)
                { planningError = error.ToString(); nativeMatched = false; break; }
            }
            var materials = requests.Select(value => value.Material).Distinct().Order().ToArray();
            var deltas = materials.Select(material => new { Material = material,
                BeforeEligible = baseline.Snapshot.Items.Where(item => item.TemplateId == material && item.ContainerId == 0).Sum(item => (long)item.Quantity),
                AfterEligible = actualAfter.Items.Where(item => item.TemplateId == material && item.ContainerId == 0).Sum(item => (long)item.Quantity),
                ActualDelta = actualAfter.Items.Where(item => item.TemplateId == material && item.ContainerId == 0).Sum(item => (long)item.Quantity)
                    - baseline.Snapshot.Items.Where(item => item.TemplateId == material && item.ContainerId == 0).Sum(item => (long)item.Quantity),
                AllContainerDelta = actualAfter.Items.Where(item => item.TemplateId == material).Sum(item => (long)item.Quantity)
                    - baseline.Snapshot.Items.Where(item => item.TemplateId == material).Sum(item => (long)item.Quantity),
                ExpectedRequestedUnits = requests.Count(request => request.Material == material) }).ToArray();
            static object[] Addresses(InventorySnapshot snapshot, uint material)
            {
                var containers = snapshot.Containers.ToDictionary(container => container.Id);
                return snapshot.Items.Where(item => item.TemplateId == material).OrderBy(item => item.InstanceId)
                    .Select(item => (object)new { item.InstanceId, item.CharacterId, item.TemplateId, item.ContainerId,
                        Kind = containers[item.ContainerId].Kind, Group = containers[item.ContainerId].GroupId,
                        item.Slot, item.Quantity }).ToArray();
            }
            var persistedMatched = planningError is null && materials.All(material =>
                System.Text.Json.JsonSerializer.Serialize(Addresses(actualAfter, material))
                    == System.Text.Json.JsonSerializer.Serialize(Addresses(expected, material)));
            var ownerMatched = admitted is not null && admitted.OwnerPresent
                && admitted.OwnerEpoch == baseline.Owner.OwnerEpoch + 1 && !baseline.Owner.OwnerPresent
                && !released.OwnerPresent && released.LeaseUntilUtcMs == 0 && released.OwnerEpoch == admitted.OwnerEpoch
                && afterReadOwner == released && released.AssetVersion >= admitted.AssetVersion;
            var established = requests.Count > 0 && unqualified.Count == 0 && planningError is null && ownerMatched
                && initialMatched && nativeMatched && persistedMatched && Volatile.Read(ref droppedFrames) == 0;
            return new(established, new { character.Id, character.AccountId, ActualRequests = requests.ToArray(),
                Before = BeforeEvidence(), After = new { ReadStartedUtc = afterReadStartedUtc, ReadStartedAt = afterReadStartedAt,
                    ReadEndedUtc = afterReadEndedUtc, ReadEndedAt = afterReadEndedAt, OwnerAtConfirmedRelease = released,
                    OwnerAfterInventoryRead = afterReadOwner, Materials = materials.Select(material => MaterialView(actualAfter, material)).ToArray() },
                ConfirmedReleaseWasAwaited = true, OwnerEpochAndVersionMatched = ownerMatched,
                InitialFinalStateMatched = initialMatched, ActualInitialFinalStateFrames = initial,
                ExpectedCostSteps = steps, MaterialDeltas = deltas,
                NativeCostUpdatesMatched = nativeMatched, PersistedMaterialInstancesAndQuantitiesMatched = persistedMatched,
                DroppedInventoryFrames = Volatile.Read(ref droppedFrames), ActualInventoryFrames = wire,
                UnqualifiedSourcesOrRequests = unqualified.ToArray(), PlanningError = planningError, CostEvidenceEstablished = established,
                Status = established ? "actual-native-and-confirmed-persisted-cost-matched" : "cost-evidence-unmatched-or-unproven",
                Boundary = "Actual native input/source, exact public inventory notifications and the same normally Confirmed epoch's persisted inventory are independent checks. No summary Accepted-based debit inference, item grant, refund, fixture, owner clearing or previous-run backfill." });
        }
    }
}
