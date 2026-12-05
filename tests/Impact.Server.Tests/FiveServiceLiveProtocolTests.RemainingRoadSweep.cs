using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Text.Json;
using Impact.Server.Domain;
using Impact.Server.Persistence;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Protocol;

internal static partial class FiveServiceLiveProtocolTests
{
    private sealed record RemainingRoadConfiguration(int Index, uint[] Selection, uint[] NewlyCovered);
    private sealed record RemainingRoadPlan(uint ClassMask, string Profession, long Character, ushort Level,
        int Budget, string Provenance, uint[] Universe, RemainingRoadConfiguration[] Configurations);
    private sealed record RemainingRoadNativeFrame(string Phase, long Sequence, long At, DateTimeOffset Utc,
        ushort Opcode, string Hex);

    // Native learning/save coverage, deliberately separate from combat-effect acceptance.
    // This entry only loads the eleven existing real identities and never prepares a fixture.
    internal static async Task RemainingRoadSweep()
    {
        var resources = Resources();
        var skills = new ClientSkillCatalog(resources);
        var selections = GetRemainingProfessionSelections(resources);
        var roads = new ClientAdventureRoadCatalog(resources, new(resources));
        var effects = new ClientAdventureRoadEffectCatalog(resources);
        var items = new ClientItemCatalog(new(resources.DatabasePath, resources.GameSha256, resources.PackageIndexSha256), resources);
        var strengthening = new ClientStrengtheningAttributeCatalog(resources, items.GetItem, new(resources));
        var evidence = Path.GetFullPath(Environment.GetEnvironmentVariable("HXSY_REMAINING_ROAD_EVIDENCE")
            ?? Path.Combine("work", "logs", DateTimeOffset.Now.ToString("yyyyMMdd"),
                "remaining-road-sweep-" + DateTimeOffset.UtcNow.ToString("HHmmss")));
        Directory.CreateDirectory(evidence);
        var first = Bound("HXSY_REMAINING_ROAD_CONFIG_START", 1, 1, 81);
        var count = Bound("HXSY_REMAINING_ROAD_CONFIG_COUNT", 81, 1, 81);
        var observationMs = Bound("HXSY_REMAINING_ROAD_OBSERVE_MS", 750, 250, 5000);
        var planOnly = Environment.GetEnvironmentVariable("HXSY_REMAINING_ROAD_PLAN_ONLY") == "1";
        var requested = Environment.GetEnvironmentVariable("HXSY_REMAINING_ROAD_PROFESSION")
            ?.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        await using var roster = new PersistentCombatRoster(Directory.GetCurrentDirectory(), 1, selections,
            RemainingProfessionJournalName, readExistingOnly: true);
        var members = roster.LoadExisting();
        var progress = new CharacterProgressStore(roster.Target);
        var inventory = new InventoryStore(roster.Target, items.GetItem);
        var currency = new CharacterCurrencyStore(roster.Target);
        var allPlans = members.Select(member => PlanRemainingRoadSweep(roads.Get(checked((uint)member.Character.ClassId)),
            progress.GetOrCreate(member.Character).Level, member.Character.Id,
            skills.Classes.Single(current => current.ClassMask == member.Character.ClassId).Name)).ToArray();
        Require(allPlans.Length == 11 && allPlans.Sum(plan => plan.Universe.Length) == 630,
            "The current eleven-profession Road universe differs from the declared630 positions; preserve the new source gap.");
        var selectedMasks = requested is null ? selections.Select(value => value.Mask).ToHashSet()
            : requested.Select(name => selections.Single(value => value.Key == name
                || skills.Classes.Single(current => current.ClassMask == value.Mask).Name == name).Mask).ToHashSet();
        Require(selectedMasks.Count > 0, "Road sweep needs at least one exact retained profession.");
        var work = allPlans.Where(plan => selectedMasks.Contains(plan.ClassMask))
            .Select(plan => (Plan: plan, Configurations: plan.Configurations.Where(configuration => configuration.Index >= first
                && configuration.Index < checked(first + count)).ToArray())).ToArray();
        Require(work.All(value => value.Configurations.Length > 0), "The requested Road configuration interval is empty for a selected profession.");
        var rows = new List<object>();
        var passed = new Dictionary<uint, HashSet<uint>>();
        var passedConfigurations = new HashSet<(uint ClassMask, int Index)>();
        var requestedUniverse = work.ToDictionary(value => value.Plan.ClassMask,
            value => value.Configurations.SelectMany(configuration => configuration.Selection).ToHashSet());
        await Write("plan.json", new
        {
            Persistent = true, Retained = true, PlanOnly = planOnly, Journal = roster.Path,
            resources.GameSha256, resources.PackageIndexSha256,
            Sources = new[] { "C_AdventureRoad.ini", "C_Level.ini", "C_Parameter.ini", "C_Spell.ini", "C_Enchant.ini" }.Select(resources.GetSourceInfo),
            FullUniversePositions = allPlans.Sum(plan => plan.Universe.Length), Plans = allPlans,
            SelectedClassMasks = selectedMasks.Order(), ConfigurationStart = first, ConfigurationCount = count,
            RequestedConfigurations = work.Select(value => new { value.Plan.ClassMask, Indices = value.Configurations.Select(configuration => configuration.Index) }),
            Boundary = "All630 is a class/position union across legal configurations, never one simultaneous over-budget selection. "
                + "Current retained level and Catalog budget/topology govern each configuration. Planning is not native learning or an effect test."
        });
        if (planOnly)
        {
            await Summary(completed: false);
            Console.WriteLine("REMAINING ROAD legal plan only; no native admission or mutation: " + evidence);
            return;
        }
        try
        {
            foreach (var item in work)
            {
                var member = members.Single(value => value.Character.Id == item.Plan.Character);
                foreach (var configuration in item.Configurations)
                {
                    var prefix = "class-" + item.Plan.ClassMask + "-config-" + configuration.Index.ToString("D2");
                    await Ready();
                    await WaitReleased(roster.Target, member.Character);
                    var ownerBefore = roster.ReadOwner(member.Character);
                    Require(!ownerBefore.OwnerPresent, "Road sweep cannot replace an actual live owner.");
                    var storedBefore = progress.GetOrCreate(member.Character);
                    var before = strengthening.InitializeAdventureRoad(storedBefore);
                    Require(before.Level == item.Plan.Level && before.ClassMask == item.Plan.ClassMask,
                        "Retained Road level/class changed after planning; re-plan against the actual profile.");
                    var definition = roads.Get(before.ClassMask);
                    var original = definition.ValidateSelection(before.Level, before.AdventureRoadNodes).ToArray();
                    var expected = definition.ValidateSelection(before.Level, configuration.Selection).ToArray();
                    var reset = original.Except(expected).Any();
                    var replay = original.Order().SequenceEqual(expected.Order());
                    var goldBeforeAdmission = currency.GetBalance(member.Character.AccountId, member.Character.Id, 1);
                    var resetCost = reset && original.Length > 1 ? roads.ResetGold(before.Level) : 0u;
                    var stock = inventory.Get(member.Character.AccountId, member.Character.Id);
                    var proposed = before with { AdventureRoadNodes = expected };
                    AdventureRoadEffectProjection roadProjection;
                    try
                    {
                        effects.RequireLearnable(proposed);
                        roadProjection = effects.Project(proposed,
                            new(checked((uint)member.Character.Id), PlayerAttributeMacroFactory.QualifiedDefinitions));
                        var projection = strengthening.Rebuild(proposed, stock).Profile;
                        Require(projection.AttributeBuildPlan!.CreateFactory(checked((uint)member.Character.Id))
                            .ReadSnapshot(DateTimeOffset.UtcNow).CanCalculateCombat,
                            "Current complete permanent-source projection is not qualified for this Road configuration.");
                    }
                    catch (Exception error) when (error is InvalidDataException or FormatException or OverflowException or InvalidOperationException)
                    {
                        rows.Add(new { item.Plan.ClassMask, member.Character.Id, Configuration = configuration.Index,
                            Selection = expected, Status = "source-consumer-gap-no-native-input", Diagnostic = error.ToString(),
                            EffectsTriggered = false, Retained = true });
                        await Write(prefix + "-source-gap.json", rows[^1]);
                        await Summary(completed: false);
                        continue;
                    }
                    await Write(prefix + "-before.json", new
                    {
                        member.Character.Id, member.Character.AccountId, member.Character.ClassId,
                        Level = before.Level, Budget = definition.Budget(before.Level), Original = original, Expected = expected,
                        StoredBeforeSelection = storedBefore.AdventureRoadNodes,
                        Owner = ownerBefore, ActualPriorConfirmed = HasConfirmedArchiveRelease(roster.Target, member.Character),
                        ResetRequired = reset, ExactReplay = replay, GoldBeforeAdmission = goldBeforeAdmission, RequiredResetGold = resetCost,
                        ExistingInventory = new { Containers = stock.Containers.Count, ItemStacks = stock.Items.Count },
                        RequiredItemMaterials = Array.Empty<uint>(),
                        MaterialsBoundary = "The current public Road store spends point budget and real reset gold, not item materials. "
                            + "Existing inventory is read through the shared store; no refill, new grant path, direct PG mutation or fixture is needed.",
                        roadProjection.GrantedSkills, roadProjection.SwappedSkills, roadProjection.PendingCenterEffects,
                        Events = roadProjection.Events.Select(value => value.EffectId),
                        Boundary = "Qualified learning proposal only. Center pending effects and all not-triggered combat effects remain unverified."
                    });
                    var role = new Role(member.Character, member.Account, member.Password);
                    var frames = new ConcurrentQueue<RemainingRoadNativeFrame>();
                    var taps = new List<NativePacketObservation>();
                    var phase = prefix + "/admission";
                    long sequence = 0;
                    object? native = null;
                    ulong? actualPreInputGold = null;
                    Exception? primary = null;
                    var nativeCompleted = false;
                    role.onZoneOpened = wire =>
                    {
                        role.ResetPartyView();
                        taps.Add(wire.Observe(packet =>
                        {
                            role.ObservePartyRegistration(packet, resources);
                            role.ObservePartyActor(packet);
                            frames.Enqueue(new(Volatile.Read(ref phase), Interlocked.Increment(ref sequence), Stopwatch.GetTimestamp(),
                                DateTimeOffset.UtcNow, Id(packet), Convert.ToHexString(packet)));
                            if (Id(packet) == RequestFailurePackets.FailureMessage) wire.AcknowledgeExpectedFailure(packet);
                            return false;
                        }, 1));
                    };
                    try
                    {
                        await role.Connect(initializeGm: false);
                        await Ready();
                        var admitted = roster.ReadOwner(member.Character);
                        Require(admitted.OwnerPresent && admitted.OwnerEpoch == ownerBefore.OwnerEpoch + 1,
                            "Road sweep did not acquire the exact next native owner epoch.");
                        await Write(prefix + "-admission.json", new { Before = ownerBefore, Actual = admitted,
                            InitialLearned = role.partyLearned.OrderBy(pair => pair.Key).ToArray() });
                        Require(role.LiveShopInitialized, "Road input has no completed original native currency initialization.");
                        var balanceFrames = frames.OrderBy(frame => frame.Sequence).Where(frame => frame.Opcode == 57005
                            || frame.Opcode == CurrencyPackets.BalanceMessage && Convert.FromHexString(frame.Hex) is { Length: 12 } packet
                                && BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(2)) == 1).ToArray();
                        Require(balanceFrames.Any(frame => frame.Opcode == 57005), "Completed native entry did not retain its original currency frame.");
                        var actualGoldFrame = balanceFrames[^1];
                        actualPreInputGold = actualGoldFrame.Opcode == 57005
                            ? ReadLiveShopInitialGold(Convert.FromHexString(actualGoldFrame.Hex))
                            : BinaryPrimitives.ReadUInt64LittleEndian(Convert.FromHexString(actualGoldFrame.Hex).AsSpan(4));
                        await Write(prefix + "-pre-input.json", new
                        {
                            GoldBeforeAdmission = goldBeforeAdmission, ActualPreInputGold = actualPreInputGold,
                            ActualPreInputGoldFrame = actualGoldFrame, PreInputCapturedAt = Stopwatch.GetTimestamp(),
                            PgAfterAdmissionObservation = currency.GetBalance(member.Character.AccountId, member.Character.Id, 1),
                            RequiredResetGold = resetCost,
                            Boundary = "After this exact native Connect/Ready, before any Road input. Current native initialization/balance is the operation baseline; pre-admission PG and any immediate PG prefix are recorded separately. No fixed initialization amount or ignored delta."
                        });
                        Require(actualPreInputGold.Value >= resetCost, "Insufficient actual post-Ready/pre-Road gold; no balance or ownership was fabricated.");
                        phase = prefix + "/native-road";
                        native = await role.ApplyNativeAdventureRoad(original, expected, reset);
                        // The reused helper sends no input when the exact set is already retained.
                        // Obtain a real idempotent public Learn response, without resetting/spending gold.
                        if (replay) native = new { Apply = native, ExactReplay = await role.ReplayRemainingRoadSelection(expected) };
                        await Write(prefix + "-native.json", native);
                        await WaitWhipNativeGrants(role.partyLearned, roadProjection.GrantedSkills, roadProjection.SwappedSkills);
                        phase = prefix + "/post-learn-observation";
                        await Task.Delay(observationMs);
                        await Ready();
                        Require(frames.All(frame => frame.Opcode != RequestFailurePackets.FailureMessage),
                            "Road session has an actual native failure; preserve it instead of accepting learning coverage.");
                        nativeCompleted = true;
                    }
                    catch (Exception error) when (error is not OutOfMemoryException)
                    {
                        primary = error;
                        await Write(prefix + "-failure.json", new { Error = error.ToString(), Native = native,
                            ActualLearned = role.partyLearned.OrderBy(pair => pair.Key).ToArray(), EffectsTriggered = false });
                        throw;
                    }
                    finally
                    {
                        phase = prefix + "/normal-release";
                        Exception? retirement = null;
                        try { await role.Close(); }
                        catch (Exception error) when (error is not OutOfMemoryException) { retirement = error; }
                        try
                        {
                            await WaitReleased(roster.Target, member.Character);
                            var ownerAfter = roster.ReadOwner(member.Character);
                            var confirmed = HasConfirmedArchiveRelease(roster.Target, member.Character);
                            var persisted = progress.GetOrCreate(member.Character);
                            var goldAfter = currency.GetBalance(member.Character.AccountId, member.Character.Id, 1);
                            var selectionMatched = persisted.AdventureRoadNodes.Order().SequenceEqual(expected.Order());
                            var ownerMatched = !ownerAfter.OwnerPresent && (!role.AdmissionAttempted
                                || ownerAfter.OwnerEpoch == ownerBefore.OwnerEpoch + 1);
                            var goldMatched = actualPreInputGold is { } baseline && baseline >= resetCost && goldAfter == baseline - resetCost;
                            var nativeFrames = frames.OrderBy(frame => frame.Sequence).ToArray();
                            var exact = nativeCompleted && selectionMatched && ownerMatched && confirmed && goldMatched;
                            rows.Add(new
                            {
                                item.Plan.ClassMask, member.Character.Id, Configuration = configuration.Index, Selection = expected,
                                Status = exact ? "native-selection-and-confirmed-persistence" : "incomplete-retained-original-evidence",
                                NativeCompleted = nativeCompleted, OwnerBefore = ownerBefore, OwnerAfter = ownerAfter,
                                HasActualConfirmedReceipt = confirmed, OwnerEpochMatched = ownerMatched,
                                PersistedSelection = persisted.AdventureRoadNodes, SelectionMatched = selectionMatched,
                                GoldBeforeAdmission = goldBeforeAdmission, ActualPreInputGold = actualPreInputGold,
                                GoldBefore = actualPreInputGold, GoldAfter = goldAfter, RequiredResetGold = resetCost, GoldMatched = goldMatched,
                                NativeRegistration = role.partyLearned.OrderBy(pair => pair.Key).ToArray(),
                                InitialS2Frames = nativeFrames.Where(frame => frame.Opcode == InventoryPackets.EquipmentStateMessage).ToArray(),
                                RegistrationFrames = nativeFrames.Where(frame => frame.Opcode is PlayerSkillRegistrationPackets.Message
                                    or PlayerSkillRegistrationPackets.ReplacementMessage or PlayerSkillRegistrationPackets.ValuesMessage
                                    or PlayerSkillRegistrationPackets.LearnedSetMessage).ToArray(),
                                AttributeFrames = nativeFrames.Where(frame => frame.Opcode is InitialStatsPackets.DerivedStatsMessage
                                    or ZoneCharacterPackets.StateMessage or ActorStatePackets.PropertyDeltaMessage).ToArray(),
                                EffectsTriggered = false, Retained = true,
                                EffectBoundary = "Only actual native learning/registration/attribute publications and exact final selection/save are observed. "
                                    + "Event, condition, healing, shield, movement, grant usability, damage magnitudes and each combat lifecycle were not individually triggered; none passes by learning alone."
                            });
                            if (exact)
                            {
                                if (!passed.TryGetValue(item.Plan.ClassMask, out var covered)) passed[item.Plan.ClassMask] = covered = [];
                                covered.UnionWith(expected);
                                passedConfigurations.Add((item.Plan.ClassMask, configuration.Index));
                            }
                            await Write(prefix + "-confirmed.json", rows[^1]);
                            Require(ownerMatched && confirmed, "Road session did not reach its actual next-epoch Confirmed release.");
                            if (nativeCompleted) Require(selectionMatched && goldMatched,
                                "Confirmed Road selection or exact public reset gold differs from the observed native operation.");
                        }
                        catch (Exception error) when (error is not OutOfMemoryException) { retirement ??= error; }
                        foreach (var tap in taps) tap.Dispose();
                        await Write(prefix + "-frames.json", frames.OrderBy(frame => frame.Sequence).ToArray());
                        await Summary(completed: false);
                        if (retirement is not null)
                        {
                            await Write(prefix + "-release-failure.json", new { Error = retirement.ToString(), Retained = true });
                            if (primary is null) throw retirement;
                        }
                    }
                }
            }
            var complete = requestedUniverse.All(pair => passed.TryGetValue(pair.Key, out var covered) && pair.Value.IsSubsetOf(covered))
                && work.All(value => value.Configurations.All(configuration => passedConfigurations.Contains((value.Plan.ClassMask, configuration.Index))));
            await Summary(completed: complete);
            Require(complete, "Requested Road position union has source or native/persistence gaps; no uncovered position is accepted.");
            Console.WriteLine("REMAINING ROAD requested native learning/save coverage retained; combat effects remain unverified: " + evidence);
        }
        catch (Exception error) when (error is not OutOfMemoryException)
        {
            await Write("failure.json", new { Error = error.ToString(), Retained = true, EffectsTriggered = false });
            await Summary(completed: false);
            throw;
        }

        Task Write(string file, object value) => File.WriteAllTextAsync(Path.Combine(evidence, file),
            JsonSerializer.Serialize(value, new JsonSerializerOptions { WriteIndented = true }));
        async Task Ready()
        {
            using var response = await http.GetAsync("/health");
            using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            Require(response.IsSuccessStatusCode && document.RootElement.GetProperty("status").GetString() == "ready",
                "Road sweep stopped because the selected fleet is not Ready.");
        }
        Task Summary(bool completed) => Write("summary.json", new
        {
            CompletedRequestedLearningAndSave = completed, PlanOnly = planOnly, Persistent = true, Retained = true,
            FullUniversePositions = allPlans.Sum(plan => plan.Universe.Length),
            RequestedPositions = requestedUniverse.Sum(pair => pair.Value.Count), ConfirmedCoveredPositions = passed.Sum(pair => pair.Value.Count),
            RequestedConfigurations = work.Sum(value => value.Configurations.Length), ConfirmedConfigurations = passedConfigurations.Count,
            Full630NativeCoverage = completed && passed.Sum(pair => pair.Value.Count) == allPlans.Sum(plan => plan.Universe.Length),
            Coverage = work.Select(value => new { value.Plan.ClassMask, value.Plan.Profession,
                Requested = requestedUniverse[value.Plan.ClassMask].Order().ToArray(),
                Confirmed = passed.TryGetValue(value.Plan.ClassMask, out var covered) ? covered.Order().ToArray() : [],
                Uncovered = requestedUniverse[value.Plan.ClassMask].Except(passed.GetValueOrDefault(value.Plan.ClassMask) ?? []).Order().ToArray() }),
            Rows = rows, EffectsIndividuallyTriggered = false,
            Boundary = "Filtered runs cover only their declared class/configuration union. No learning result grants combat-effect acceptance. "
                + "Every final real selection, inventory and owner/Confirmed fact is retained; no fixture, deletion, forced owner, direct PG write, automatic restoration or deployment."
        });
        static int Bound(string name, int fallback, int minimum, int maximum)
        {
            var raw = Environment.GetEnvironmentVariable(name);
            var value = raw is null ? fallback : int.Parse(raw, System.Globalization.CultureInfo.InvariantCulture);
            Require(value >= minimum && value <= maximum, name + " is outside the bounded execution range.");
            return value;
        }
    }

    private static RemainingRoadPlan PlanRemainingRoadSweep(AdventureRoadDefinition definition, ushort level,
        long character, string profession)
    {
        var budget = definition.Budget(level);
        Require(budget > 0 && definition.Nodes.ContainsKey(AdventureRoadDefinition.CenterPosition),
            "The actual retained level has no open current Road center/budget.");
        var paths = new Dictionary<uint, uint[]> { [AdventureRoadDefinition.CenterPosition] = [AdventureRoadDefinition.CenterPosition] };
        var queue = new Queue<uint>(); queue.Enqueue(AdventureRoadDefinition.CenterPosition);
        while (queue.TryDequeue(out var current))
            foreach (var next in definition.Nodes.Keys.Where(next => !paths.ContainsKey(next) && Adjacent(current, next)).Order())
            { paths[next] = paths[current].Append(next).ToArray(); queue.Enqueue(next); }
        var unreachable = definition.Nodes.Keys.Where(position => !paths.ContainsKey(position) || paths[position].Length > budget).Order().ToArray();
        Require(unreachable.Length == 0, "Current Road positions cannot be reached within the real level budget: " + string.Join(',', unreachable));
        var uncovered = definition.Nodes.Keys.ToHashSet();
        var configurations = new List<RemainingRoadConfiguration>();
        while (uncovered.Count > 0)
        {
            var selection = new HashSet<uint> { AdventureRoadDefinition.CenterPosition };
            while (true)
            {
                var candidate = paths.Where(pair => uncovered.Contains(pair.Key) && pair.Value.Any(position => !selection.Contains(position)))
                    .Select(pair => new { pair.Key, Path = pair.Value, Added = pair.Value.Count(position => !selection.Contains(position)),
                        New = pair.Value.Count(position => uncovered.Contains(position) && !selection.Contains(position)) })
                    .Where(value => value.New > 0 && selection.Count + value.Added <= budget)
                    .OrderByDescending(value => (double)value.New / value.Added).ThenByDescending(value => value.New)
                    .ThenBy(value => value.Added).ThenBy(value => value.Key).FirstOrDefault();
                if (candidate is null) break;
                selection.UnionWith(candidate.Path);
            }
            var validated = definition.ValidateSelection(level, selection.Order()).ToArray();
            var newlyCovered = validated.Where(uncovered.Contains).ToArray();
            Require(newlyCovered.Length > 0, "Current Road coverage planner made no progress; no position was silently omitted.");
            configurations.Add(new(configurations.Count + 1, validated, newlyCovered));
            uncovered.ExceptWith(newlyCovered);
        }
        Require(configurations.SelectMany(configuration => configuration.Selection).Distinct().Order()
                .SequenceEqual(definition.Nodes.Keys.Order()), "Legal Road configurations did not cover the exact current class universe.");
        return new(definition.ClassMask, profession, character, level, budget, definition.Provenance,
            definition.Nodes.Keys.Order().ToArray(), configurations.ToArray());
        static bool Adjacent(uint first, uint second) => Math.Abs((int)(first / 9) - (int)(second / 9))
            + Math.Abs((int)(first % 9) - (int)(second % 9)) == 1;
    }

    private sealed partial class Role
    {
        internal async Task<object> ReplayRemainingRoadSelection(uint[] selection)
        {
            Require(selection.Length > 0 && selection.Distinct().Count() == selection.Length,
                "An exact native Road replay needs the actual nonempty retained selection.");
            using var response = zone!.Observe(packet => Id(packet) == 52112, 4);
            var request = new PacketWriter(AdventureRoadPackets.LearnRequest).U16(checked((ushort)selection.Length));
            foreach (var position in selection) request.U32(position);
            var bytes = request.Build(); var sent = Stopwatch.GetTimestamp();
            await zone.Send(bytes);
            using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(15));
            var frame = (await response.ReadAsync(deadline.Token)).Payload;
            Require(frame.Length >= 8, "Exact replay Road state was truncated.");
            var count = BinaryPrimitives.ReadUInt16LittleEndian(frame.AsSpan(6));
            Require(frame.Length == 8 + count * 4, "Exact replay Road state count differs from its payload.");
            var actual = Enumerable.Range(0, count).Select(index => BinaryPrimitives.ReadUInt32LittleEndian(frame.AsSpan(8 + index * 4))).ToArray();
            Require(actual.Order().SequenceEqual(selection.Order()), "The public idempotent Road replay returned a different committed selection.");
            return new { RequestSentTimestamp = sent, ResponseTimestamp = Stopwatch.GetTimestamp(), RequestHex = Convert.ToHexString(bytes),
                ResponseHex = Convert.ToHexString(frame), Actual = actual, Idempotent = true, Reset = false };
        }
    }
}
