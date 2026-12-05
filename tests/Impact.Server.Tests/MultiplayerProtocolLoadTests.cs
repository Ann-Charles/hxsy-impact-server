using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Text.Json;
using Impact.Server.Domain;
using Impact.Server.Hosting;
using Impact.Server.Persistence;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Protocol;

// A protocol load generator, not a rendered client or an authentication test.
// Requests cross real TCP/RSA/RC4 and the production ZoneSession dispatcher.
internal static partial class MultiplayerProtocolLoadTests
{
    private const string Canonical = "work/runtime/sqlite/impact_client_18_0_1_58.db";
    private const string IndexHash = "0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388";
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };
    private sealed record Sample(int Players, string Layout, string Phase, string Role, long Character,
        string Operation, string Outcome, double Milliseconds, string? Detail, int Packets);
    private sealed record Role(Character Character, int Index);
    private sealed record World(SceneMapData Map, ZoneSceneDefinition Definition, uint Merchant, uint Target);
    private sealed record Services(CharacterProgressStore Progress, InventoryStore Inventory,
        ClientItemCatalog Items, ClientSkillCatalog Skills, ClientNpcInteractionCatalog Dialogues,
        NpcShopPurchaseStore Purchases, PlayerWeaponResourceStore Weapons, ClientMainWeaponCatalog MainWeapon,
        ClientPlayerOrdinaryCombatCatalog Ordinary, PlayerTargetSkillServices Targeted,
        CharacterCombatStore Combat, ItemUseStore ItemUse, PlayerReviveServices Revive,
        CharacterLocationStore Locations, ushort Menu, NpcShopGoodsDefinition Goods);

    internal static async Task Run()
    {
        var counts = (Environment.GetEnvironmentVariable("HXSY_MMO_COUNTS") ?? "10,50,100")
            .Split(',').Select(int.Parse).Distinct().Order().ToArray();
        var rounds = int.Parse(Environment.GetEnvironmentVariable("HXSY_MMO_ROUNDS") ?? "3");
        if (counts.Length == 0 || counts.Any(n => n is < 2 or > 100) || rounds is < 1 or > 20)
            throw new ArgumentOutOfRangeException("Load counts must be 2..100; rounds 1..20.");
        var output = Path.GetFullPath(Environment.GetEnvironmentVariable("HXSY_MMO_OUTPUT")
            ?? "work/exports/concentrated-mmo-regression-20261013");
        Directory.CreateDirectory(output);
        var samples = new ConcurrentQueue<Sample>();
        var observations = new ConcurrentQueue<PgObservation>();
        var failures = new ConcurrentQueue<string>();
        await using var fixture = await DevelopmentDatabaseTestFixture.CreateAsync("mmo-protocol");
        var target = fixture.Target;
        if (!target.IsPostgres) throw new InvalidOperationException("Protocol load requires the selected development PostgreSQL target.");
        var resources = new ClientResourceCatalog(Canonical, PlayerCombatCacheSnapshot.ClientSha256, IndexHash);
        var data = new ClientDataCatalog(Canonical, PlayerCombatCacheSnapshot.ClientSha256, IndexHash);
        var items = new ClientItemCatalog(data, resources);
        var skills = new ClientSkillCatalog(resources);
        var shop = new ClientNpcShopCatalog(resources, items);
        var dialogues = new ClientNpcInteractionCatalog(resources);
        var inventory = new InventoryStore(target, items.GetItem);
        var progress = new CharacterProgressStore(target);
        var adapter = new ClientMainWeaponStrengtheningAdapter(resources, items.GetItem);
        var mainWeapon = new ClientMainWeaponCatalog(resources, adapter);
        var targeted = new PlayerTargetSkillServices(new(resources), new(resources), new(resources), new(resources), new(resources));
        // These fixture IDs come from the existing current-client session tests.
        // Missing/unmapped data fails setup rather than enabling a mock success.
        var goods = shop.GetStore(514)?.Goods.SingleOrDefault(g => g.NativeIndex == 2 && g.UnsupportedReason is null)
            ?? throw new InvalidDataException("Canonical store514/native2 is not currently qualified.");
        var menu = dialogues.GetDialogue(10210)?.Options.ToList().FindIndex(o => o.StoreId == 514 && o.ShopType == "equipment_shop") ?? -1;
        if (menu < 0 || items.GetItem(10002) is null || items.GetItem(10534) is null)
            throw new InvalidDataException("Canonical load items or merchant dialogue are unavailable.");
        var use = new ClientItemUseCatalog(resources);
        var services = new Services(progress, inventory, items, skills, dialogues,
            new(target, inventory, shop.GetStore), new(target, mainWeapon), mainWeapon, new(resources), targeted,
            new(target), new(target, inventory, use.GetByClientId, plans: use.Plan),
            new(new(target), new(resources)), new(target), checked((ushort)menu), goods);
        var roles = new List<Role>();
        try
        {
            for (var i = 0; i < counts.Max(); i++)
            {
                var account = fixture.CreateAccount("p" + i);
                var character = fixture.CreateCharacter(account, 0, "p" + i);
                var profile = progress.GetOrCreate(character);
                if (!skills.GetObservedInitialAbilities(profile).Any(a => a.SkillId == 51501 && a.RawValue != 0)
                    || targeted.Definitions.Get(51501, 1) is null)
                    throw new InvalidDataException("The real starter registration or canonical targeted skill51501 cannot qualify.");
                var starter = StarterInventory.ForClass(4).Select(v => new InitialInventoryItem(1, v.Slot, v.TemplateId,
                    v.Quantity, v.BindFlags, v.Field58)).Concat(new[]
                    { new InitialInventoryItem(0, 0, 10534, 100), new InitialInventoryItem(0, 1, 10002, 1), new InitialInventoryItem(0, 2, 10002, 1) }).ToArray();
                inventory.EnsureInitial(account, character.Id, "Impact58ObservedClass4-v1",
                    [new(0, 120), new(1, 32, InventoryContainerKind.Equipment)], starter);
                inventory.Move(account, character.Id, new(0, 1), new(1, 5), 1);
                new CharacterCurrencyStore(target).SetBalance(account, character.Id, 1, 1000000000);
                roles.Add(new(character, i));
                await WriteManifest(output, fixture.Prefix, roles, counts, rounds);
            }
            target.EnableAssets(); // Production defaults, including the normal unsaved-age bound.
            foreach (var count in counts)
            foreach (var layout in new[] { "same-scene", "split-scenes" })
            {
                try
                {
                    await RunStage(fixture, services, resources, roles.Take(count).ToArray(), layout, rounds,
                        samples, observations, failures, output);
                }
                catch (Exception error)
                {
                    // Setup before the stage's try/finally or cleanup can fail.
                    // Preserve that result and still attempt every requested stair.
                    failures.Enqueue($"{count}/{layout}: stage-boundary:{error.GetType().Name}");
                    samples.Enqueue(new(count, layout, "setup-or-cleanup", "all", 0, "stage-boundary",
                        "failure", 0, error.GetType().Name, 0));
                }
            }
        }
        finally
        {
            await WriteReports(output, samples, observations, failures);
        }
        if (Assessment(samples.ToArray(), observations.ToArray(), failures.ToArray()) != "observations-complete")
            throw new InvalidOperationException($"Protocol load found failed or unconfirmed observations; inspect {Path.Combine(output, "protocol-summary.json")}.");
    }

    private static async Task RunStage(DevelopmentDatabaseTestFixture fixture, Services s, ClientResourceCatalog resources,
        Role[] roles, string layout, int rounds, ConcurrentQueue<Sample> samples,
        ConcurrentQueue<PgObservation> observations, ConcurrentQueue<string> failures, string output)
    {
        var stageWatch = Stopwatch.StartNew();
        var initialized = 0;
        var worlds = Enumerable.Range(0, layout == "same-scene" ? 1 : Math.Min(10, roles.Length))
            .Select(i => CreateWorld(resources, i + 1)).ToArray();
        var wires = new ConcurrentDictionary<int, Wire>();
        using var lifetime = new CancellationTokenSource(TimeSpan.FromMinutes(15));
        // The observer uses its own target/pool so its SELECTs do not consume the
        // measured foreground lanes. Its statistics still cover the shared DB.
        await using var observer = BusinessDatabaseTarget.Postgres(fixture.Options, fixture.Schema);
        var phase = "setup";
        var observation = ObservePg(observer, fixture.Target, roles.Length, layout, () => phase, observations, lifetime.Token);
        await using var ticks = new SceneTickScheduler<ZoneSceneDefinition>(
            _ => TimeSpan.FromMilliseconds(100), world =>
            {
                world.World.DispatchPlayerFury(); world.World.DispatchPlayerOrdinaryCombat();
                world.World.DispatchPlayerTargetSkills(); world.World.DispatchOwnedSummonSkills();
            }, (_, error) => failures.Enqueue($"{roles.Length}/{layout}: tick:{error.GetType().Name}"), lifetime.Token);
        foreach (var world in worlds) ticks.EnsureStarted(world.Definition);
        try
        {
            // Bounded setup prevents the handshake generator itself from filling
            // every thread with RSA/PG initialization before workload timing starts.
            using var setup = new SemaphoreSlim(4);
            await Task.WhenAll(roles.Select(async role =>
            {
                await setup.WaitAsync(lifetime.Token);
                try
                {
                    var world = worlds[role.Index % worlds.Length];
                    // Each staircase reuses only this run's roles. Return them
                    // from their previous revive point before measuring entry.
                    s.Locations.Save(role.Character.AccountId, role.Character.Id,
                        new(2, world.Definition.World.Key.MapId, world.Definition.World.Key.InstanceId,
                            new(466.198f, 437.207f), DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()));
                    var watch = Stopwatch.StartNew();
                    var wire = await Wire.Open(role, s, world, lifetime.Token);
                    wires[role.Index] = wire;
                    await wire.Enter();
                    Interlocked.Increment(ref initialized);
                    samples.Enqueue(new(roles.Length, layout, "setup", "all", role.Character.Id,
                        "zone-initialize", "success", watch.Elapsed.TotalMilliseconds, null, 0));
                }
                finally { setup.Release(); }
            }));
            Console.WriteLine($"Protocol load initialized: players={roles.Length}, layout={layout}.");
            phase = "normal";
            await Task.WhenAll(roles.Select(role => RunRole(wires[role.Index], s, roles.Length, layout,
                "normal", rounds, samples)));

            // One owner's physical character row is held. No coordinator/scene
            // lock is taken by the fault injector. Keep its original transaction.
            await using (var blocker = BusinessDatabaseTarget.Postgres(fixture.Options, fixture.Schema))
            using (var db = BusinessDatabase.Open(blocker))
            using (var held = db.BeginTransaction())
            {
                held.LockCharacter(roles[0].Character.Id);
                phase = "A-row-lock";
                var lockWatch = Stopwatch.StartNew();
                var blocked = Task.Run(async () =>
                {
                    await RunRole(wires[0], s, roles.Length, layout, "A-row-lock", 1, samples, memoryOnly: true);
                    await fixture.Target.Assets!.FlushAsync(roles[0].Character.Id);
                });
                var others = Task.WhenAll(roles.Skip(1).Select(role =>
                    RunRole(wires[role.Index], s, roles.Length, layout, "A-row-lock", 1, samples, memoryOnly: true)));
                await Task.WhenAny(others, Task.Delay(1500, lifetime.Token));
                await Task.Delay(250, lifetime.Token); // At least one PG observation while the lock exists.
                samples.Enqueue(new(roles.Length, layout, phase, "B", roles[0].Character.Id,
                    "B-completed-before-A-unlock", others.IsCompletedSuccessfully ? "success" : "pending-at-unlock",
                    lockWatch.Elapsed.TotalMilliseconds, null, 0));
                held.Rollback();
                await Task.WhenAll(blocked, others).WaitAsync(TimeSpan.FromSeconds(40));
            }
            phase = "revive";
            await Task.WhenAll(roles.Select(role => RunRevival(wires[role.Index], roles.Length, layout, samples)));
        }
        catch (Exception error)
        {
            failures.Enqueue($"{roles.Length}/{layout}: stage:{error.GetType().Name}");
            samples.Enqueue(new(roles.Length, layout, phase, "all", 0, "stage",
                "failure", stageWatch.Elapsed.TotalMilliseconds,
                $"{error.GetType().Name}; initialized={initialized}; requested={roles.Length}; missing={roles.Length - initialized}", 0));
        }
        finally
        {
            phase = "exit";
            try { await ticks.DisposeAsync(); }
            catch (Exception error) { failures.Enqueue($"{roles.Length}/{layout}: tick-close:{error.GetType().Name}"); }
            foreach (var pair in wires.OrderBy(p => p.Key))
            {
                var watch = Stopwatch.StartNew();
                try
                {
                    var role = pair.Value.Role.Character;
                    var expectedInventory = s.Inventory.Get(role.AccountId, role.Id);
                    var expectedGold = new CharacterCurrencyStore(fixture.Target).GetBalance(role.AccountId, role.Id, 1);
                    var expectedHp = pair.Value.Actor().CurrentHp;
                    await pair.Value.DisposeAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(45));
                    samples.Enqueue(new(roles.Length, layout, "exit", "all", pair.Value.Role.Character.Id,
                        "disconnect-save", "success", watch.Elapsed.TotalMilliseconds, null, 0));
                    var persistedInventory = new InventoryStore(observer, s.Items.GetItem).Get(role.AccountId, role.Id);
                    var persistedGold = new CharacterCurrencyStore(observer).GetBalance(role.AccountId, role.Id, 1);
                    using var readDb = BusinessDatabase.Open(observer, readOnly: true);
                    using var readHp = readDb.CreateCommand();
                    readHp.CommandText = "SELECT current_hp FROM character_vitals WHERE character_id=@id;";
                    readHp.Parameters.AddWithValue("@id", role.Id);
                    var persistedHp = Convert.ToUInt32(readHp.ExecuteScalar());
                    var matches = expectedInventory.Items.OrderBy(v => v.InstanceId).SequenceEqual(persistedInventory.Items.OrderBy(v => v.InstanceId))
                        && expectedInventory.Containers.OrderBy(v => v.Id).SequenceEqual(persistedInventory.Containers.OrderBy(v => v.Id))
                        && expectedGold == persistedGold && expectedHp == persistedHp;
                    samples.Enqueue(new(roles.Length, layout, "exit", "all", role.Id,
                        "persisted-assets-and-hp", matches ? "success" : "failure", watch.Elapsed.TotalMilliseconds,
                        matches ? null : "Durable inventory, currency or HP differed from the final online state.", 0));
                }
                catch (Exception error)
                {
                    failures.Enqueue($"exit:{pair.Value.Role.Character.Id}:{error.GetType().Name}");
                    try { await pair.Value.DisposeAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(45)); }
                    catch (Exception close) { failures.Enqueue($"close:{pair.Value.Role.Character.Id}:{close.GetType().Name}"); }
                }
            }
            await lifetime.CancelAsync();
            try { await observation; } catch (OperationCanceledException) { }
            catch (Exception error) { failures.Enqueue($"{roles.Length}/{layout}: observer-close:{error.GetType().Name}"); }
            await WriteReports(output, samples, observations, failures);
        }
    }

    private static async Task RunRole(Wire wire, Services s, int players, string layout, string phase,
        int rounds, ConcurrentQueue<Sample> samples, bool memoryOnly = false)
    {
        for (var round = 0; round < rounds; round++)
        {
            await Measure(wire, players, layout, phase, "gm-hp", Chat("gm hppct 50"),
                p => GmSucceeded(p), samples);
            var actor = wire.Actor();
            await Measure(wire, players, layout, phase, "movement", new PacketWriter(MovementRequests.MoveMessage)
                .U32(Bits(actor.Position.X)).U32(Bits(actor.Position.Y)).U32(Bits(actor.Position.X + .1f))
                .U32(Bits(actor.Position.Y)).U16(0).U16(0).U16(0).U32(0).Build(),
                p => p.Any(v => Id(v) == MovementPackets.PositionAcknowledgementMessage), samples);
            await Measure(wire, players, layout, phase, "potion", new PacketWriter(ItemUseRequests.NormalMessage)
                .U16(0).U16(0).U16(0).U32((uint)wire.Role.Character.Id).U32(10534).String("").U16(0).U16(0).U16(0).Build(),
                p => p.Any(v => Id(v) == InventoryPackets.SlotUpdateMessage), samples);
            // Distinct actors exercise the two real combat inputs. Immediately
            // sending ordinary attack after a skill only measures its busy gate.
            if (wire.Role.Index % 2 == 0)
            {
                var skillSequence = wire.World.Definition.World.Snapshot().LastPlayerSkillSequence;
                await Measure(wire, players, layout, phase, "targeted-skill-admission", new PacketWriter(CombatRequests.TargetedSkillMessage)
                    .U16(51501).U32(wire.World.Target).U16(0).Build(),
                    _ => wire.World.Definition.World.Snapshot().PlayerSkillEvents!.Any(e => e.Sequence > skillSequence
                        && e.Plan.Source.ActorId == wire.Role.Character.Id && e.Kind is SceneOrdinaryCombatEventKind.Started or SceneOrdinaryCombatEventKind.Preparing), samples);
            }
            else
            {
                var ordinarySequence = wire.World.Definition.World.Snapshot().LastPlayerOrdinarySequence;
                await Measure(wire, players, layout, phase, "ordinary-attack-admission", new PacketWriter(CombatRequests.OrdinaryAttackMessage)
                    .U32(wire.World.Target).Byte(0).Build(),
                    _ => wire.World.Definition.World.Snapshot().PlayerOrdinaryEvents!.Any(e => e.Sequence > ordinarySequence
                        && e.Source.ActorId == wire.Role.Character.Id && e.Kind == SceneOrdinaryCombatEventKind.Started), samples);
            }
            await Measure(wire, players, layout, phase, "npc-dialogue", new PacketWriter(27827).U32(wire.World.Merchant).Build(),
                p => p.Any(v => Id(v) == NpcInteractionPackets.DialogueMessage), samples);
            await Measure(wire, players, layout, phase, "shop-open", new PacketWriter(58997).U16(s.Menu).Build(),
                p => p.Any(v => Id(v) == NpcInteractionPackets.EnterShopMessage), samples);
            // Consecutive native buy requests, each measured from encrypted send
            // until handler completion. No database flush is inserted between them.
            for (var buy = 0; buy < 3; buy++)
                await Measure(wire, players, layout, phase, "shop-buy", new PacketWriter(56923)
                    .U16(s.Goods.NativeIndex).U16(1).Byte(0).Build(),
                    p => p.Any(v => Id(v) == NpcInteractionPackets.BuyCompleteMessage), samples);
            if (!memoryOnly)
                await Measure(wire, players, layout, phase, "equipment-swap", new PacketWriter(InventoryRequests.MoveMessage)
                    .U16(0).U16(2).U16(0).U16(1).U16(5).U16(0).Build(),
                    p => p.Any(v => Id(v) == InventoryPackets.MoveReplyMessage && v[^1] == 1), samples);
        }
    }

    private static async Task RunRevival(Wire wire, int players, string layout, ConcurrentQueue<Sample> samples)
    {
        await Measure(wire, players, layout, "revive", "gm-death", Chat("gm hp 0"), GmSucceeded, samples);
        await Measure(wire, players, layout, "revive", "safe-point-revive", new PacketWriter(PlayerRevivePackets.RequestMessage)
            .U32(PlayerRevivePackets.NearbyMode).Build(), _ => wire.Actor().CurrentHp == 1, samples);
    }

    private static async Task Measure(Wire wire, int players, string layout, string phase, string operation,
        byte[] payload, Func<IReadOnlyList<byte[]>, bool>? success, ConcurrentQueue<Sample> samples)
    {
        var watch = Stopwatch.StartNew(); string outcome; string? detail = null; var count = 0;
        try
        {
            var result = await wire.Request(payload);
            count = result.Packets.Count;
            var rejected = result.Packets.Any(p => Id(p) == RequestFailurePackets.FailureMessage
                || Id(p) == SkillCastPackets.StartMessage && p.Length == 14 && p[12] == 0
                || Id(p) == InventoryPackets.MoveReplyMessage && p[^1] == 0
                || Id(p) == GmChatPackets.ReplyMessage && p[2] == 0
                    && System.Text.Encoding.UTF8.GetString(p).Contains("[GM]")
                    && !System.Text.Encoding.UTF8.GetString(p).Contains("成功："));
            outcome = result.Error is not null ? "failure" : rejected ? "rejected"
                : success is null ? "handled" : success(result.Packets) ? "success" : "unconfirmed";
            detail = result.Error;
        }
        catch (Exception error) { outcome = error is OperationCanceledException or TimeoutException ? "timeout" : "failure"; detail = error.GetType().Name; }
        samples.Enqueue(new(players, layout, phase, phase == "A-row-lock" ? wire.Role.Index == 0 ? "A" : "B" : "all",
            wire.Role.Character.Id, operation, outcome, watch.Elapsed.TotalMilliseconds, detail, count));
    }
    private static bool GmSucceeded(IReadOnlyList<byte[]> packets) => packets.Any(p => Id(p) == GmChatPackets.ReplyMessage
        && p[2] == 0 && System.Text.Encoding.UTF8.GetString(p).Contains("成功：", StringComparison.Ordinal));
    private static byte[] Chat(string text) => new PacketWriter(GmChatPackets.RequestMessage).String(text).Build();
    private static ushort Id(byte[] packet) => BinaryPrimitives.ReadUInt16LittleEndian(packet);
    private static uint Bits(float value) => BitConverter.SingleToUInt32Bits(value);
}
