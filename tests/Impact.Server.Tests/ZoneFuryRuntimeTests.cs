using System.Buffers.Binary;
using System.Net;
using System.Net.Sockets;
using Impact.Server.Domain;
using Impact.Server.Hosting;
using Impact.Server.Protocol;

internal static class ZoneFuryRuntimeTests
{
    public static async Task Run()
    {
        await VerifyOwnEventsAndDeath();
        await VerifyInitialRecoveryAndReplacement();
        await VerifyTrimmedRecovery();
        await VerifyWeaponBreakAndTierChangeShareLatestProfile();
        await VerifyCompletePanelRatesAndImmediateRevive();
    }

    private static async Task VerifyCompletePanelRatesAndImmediateRevive()
    {
        var f = new Fixture(typedRates: true);
        await using var own = await Transport.Open(f.Scene, f.Owner);
        await using var other = await Transport.Open(f.Scene, f.Other);
        await other.Refresh(); await other.Drain();
        await own.Refresh(); await own.Drain();
        f.Cast(40); f.Tick();
        await own.Refresh();
        VerifyRates(await own.Drain(), f.Owner.ActorId, 3);
        await other.Refresh();
        Require((await other.Drain()).All(packet => Id(packet) != ActorStatePackets.PropertyAbsoluteMessage),
            "Panel rates crossed the own-player boundary.");
        f.Kill(dispatch: false);
        // The user may click before Fury's independent timer processes death.
        Require(f.Revive(), "An immediate revive failed before the Fury timer.");
        var state = f.World.Snapshot().PlayerFurySnapshots!.Single(item => item.OwnLease == f.Owner);
        Require(state is { Value: 0, ActiveTierEffectId: null, Profile.CurrentHp: 1 }
            && state.Profile.DerivedAttributePercentages!.Attack == 2,
            "Immediate revive retained Fury or replaced permanent equipment rates.");
        await own.Refresh(); VerifyRates(await own.Drain(), f.Owner.ActorId, 2);
        await own.Refresh();
        Require((await own.Drain()).All(packet => Id(packet) != ActorStatePackets.PropertyAbsoluteMessage),
            "An unchanged panel snapshot repeated complete rates.");
        Console.WriteLine("PASS complete permanent+Fury panel rates, immediate death/revive reset and deduplication.");
    }

    private static void VerifyRates(IReadOnlyList<byte[]> packets, uint actor, float attack)
    {
        var rates = packets.Where(packet => Id(packet) == ActorStatePackets.PropertyAbsoluteMessage).ToArray();
        var expected = PlayerPanelAttributePackets.DerivedAttributeRates(actor,
            CharacterInitialProfile.Create(4) with { DerivedAttributePercentages = new(attack, 3, 1, 3, 0, 0) });
        Require(rates.Length == 6 && rates.Zip(expected).All(pair => pair.First.SequenceEqual(pair.Second)),
            "The complete typed panel rates differ from the committed full profile.");
        var stats = packets.Select((packet, index) => (packet, index))
            .Single(item => Id(item.packet) == InitialStatsPackets.DerivedStatsMessage).index;
        Require(packets.Skip(stats + 1).Take(6).Zip(expected).All(pair => pair.First.SequenceEqual(pair.Second)),
            "Full panel rates were separated from their S8825 profile.");
    }

    private static async Task VerifyOwnEventsAndDeath()
    {
        var f = new Fixture();
        byte revision = 254;
        await using var own = await Transport.Open(f.Scene, f.Owner,
            () => revision = unchecked((byte)(revision + 1)));
        await using var other = await Transport.Open(f.Scene, f.Other);
        Require(await own.Refresh() && await other.Refresh(), "Fury observers were rejected.");
        Require(FuryPackets(await own.Drain()).Count == 0 && FuryPackets(await other.Drain()).Count == 0,
            "A fresh value0 owner replayed Fury or derived state.");
        f.Cast(40);
        Require(await own.Refresh(), "An ordinary Fury cast expired its view.");
        Require(FuryPackets(await own.Drain()).Count == 0,
            "An ordinary cast notified Fury ahead of its resource timer.");
        f.Tick();
        Require(await own.Refresh() && await other.Refresh(), "Fury timer observers expired.");
        var first = FuryPackets(await own.Drain());
        Require(first.Count == 3, "The first Fury tier lost its permanent effect, statistics or value.");
        Add(first[0], f.Owner, 51241, 255); Stats(first[1], 191); Value(first[2], 34);
        Require(FuryPackets(await other.Drain()).Count == 0, "A Fury update crossed into another own-player view.");
        Require(await own.Refresh() && FuryPackets(await own.Drain()).Count == 0,
            "A published Fury resource update replayed.");
        f.Cast(80);
        Require(await own.Refresh(), "A repeated Fury cast was rejected by the view.");
        var cap = FuryPackets(await own.Drain());
        Require(cap.Count == 1, "A cap increase prematurely replaced the tier or repeated statistics."); Value(cap[0], 100);
        f.Cast(1);
        Require(await own.Refresh() && FuryPackets(await own.Drain()).Count == 0,
            "An unchanged capped cast rejected the chain or repeated its value notification.");
        f.Tick();
        Require(await own.Refresh(), "The fourth Fury tier was rejected.");
        var fourth = FuryPackets(await own.Drain());
        Require(fourth.Count == 4, "Fury conflict replacement omitted a required native step.");
        Remove(fourth[0], f.Owner, 51241, 0); Add(fourth[1], f.Owner, 51244, 1);
        Stats(fourth[2], 195); Value(fourth[3], 94);
        f.Tick();
        Require(await own.Refresh(), "Fury decay expired its view.");
        var decay = FuryPackets(await own.Drain());
        Require(decay.Count == 1, "An unchanged permanent tier was added or recalculated at every decay."); Value(decay[0], 88);
        f.Kill();
        Require(await own.Refresh(), "A dead registered player lost Fury cleanup.");
        var death = FuryPackets(await own.Drain());
        Require(death.Count == 3, "Death failed to remove the permanent Fury tier and restore base resources.");
        Remove(death[0], f.Owner, 51244, 2); Stats(death[1], 190); Value(death[2], 0);
        Require(await own.Refresh() && FuryPackets(await own.Drain()).Count == 0,
            "Death Fury cleanup replayed.");
    }

    private static async Task VerifyInitialRecoveryAndReplacement()
    {
        var f = new Fixture(typedRates: true); f.Cast(40); f.Tick(); f.Cast(80); f.Tick();
        await using var restored = await Transport.Open(f.Scene, f.Owner);
        Require(await restored.Refresh(), "A late Fury view was rejected.");
        var restoredPackets = await restored.Drain();
        VerifyRates(restoredPackets, f.Owner.ActorId, 7);
        var current = FuryPackets(restoredPackets);
        Require(current.Count == 3, "A late Fury view replayed history instead of rebuilding the current snapshot.");
        Add(current[0], f.Owner, 51244, 1); Stats(current[1], 195); Value(current[2], 94);
        Require(await restored.Refresh() && FuryPackets(await restored.Drain()).Count == 0,
            "Initial Fury reconstruction became a repeated event.");
        var replacement = f.ReplaceOwner();
        Require(!await restored.Refresh() && (await restored.Drain()).Count == 0,
            "An old Fury lease published to its replacement.");
        await using var next = await Transport.Open(f.Scene, replacement);
        Require(await next.Refresh() && FuryPackets(await next.Drain()).Count == 0,
            "A replacement lease inherited the old Fury value, permanent tier or profile.");
        var snapshot = f.World.Snapshot().PlayerFurySnapshots!.Single(item => item.OwnLease == replacement);
        Require(snapshot.Value == 0 && snapshot.ActiveTierEffectId is null && snapshot.Profile is null,
            "A replacement Fury owner did not start independently.");
    }

    private static async Task VerifyTrimmedRecovery()
    {
        var f = new Fixture(typedRates: true);
        await using var own = await Transport.Open(f.Scene, f.Owner);
        Require(await own.Refresh(), "Trimmed Fury view was rejected."); await own.Drain();
        f.Cast(40); f.Tick();
        Require(await own.Refresh(), "Trimmed Fury baseline failed."); await own.Drain();
        for (var i = 0; i < 1025; i++) { f.Cast(100); f.Tick(); }
        var snapshot = f.World.Snapshot();
        Require(snapshot.PlayerFuryEvents is { Count: 2048 }
            && snapshot.PlayerFurySnapshots!.Single(item => item.OwnLease == f.Owner) is
            { Value: 94, ActiveTierEffectId: 51244 }, "The Fury journal did not reach a genuine trim boundary.");
        Require(await own.Refresh(), "Trimmed Fury recovery rejected its owner.");
        var rebuiltPackets = await own.Drain();
        VerifyRates(rebuiltPackets, f.Owner.ActorId, 7);
        var rebuilt = FuryPackets(rebuiltPackets);
        Require(rebuilt.Count == 4, "Trimmed Fury recovery replayed partial history or omitted snapshot reconstruction.");
        Remove(rebuilt[0], f.Owner, 51241, 2); Add(rebuilt[1], f.Owner, 51244, 3);
        Stats(rebuilt[2], 195); Value(rebuilt[3], 94);
        Require(await own.Refresh() && FuryPackets(await own.Drain()).Count == 0,
            "Trimmed Fury reconstruction replayed.");
        // A second history gap can end in the tier already sent. Rebuild the
        // authoritative value and profile without deleting/readding its icon.
        for (var i = 0; i < 1025; i++) { f.Cast(100); f.Tick(); }
        Require(await own.Refresh(), "Repeated Fury trim recovery rejected its owner.");
        var unchangedPackets = await own.Drain();
        VerifyRates(unchangedPackets, f.Owner.ActorId, 7);
        var unchangedTier = FuryPackets(unchangedPackets);
        Require(unchangedTier.Count == 2, "An unchanged tier was needlessly replaced after a history gap.");
        Stats(unchangedTier[0], 195); Value(unchangedTier[1], 94);
    }

    private static async Task VerifyWeaponBreakAndTierChangeShareLatestProfile()
    {
        var f = new Fixture(typedRates: true);
        var itemDefinition = new ItemDefinition(10002, 1, 1, 5, false, "Synthetic weapon")
        { WireUsesDurability = true };
        ItemDefinition? Resolve(uint id) => id == itemDefinition.Id ? itemDefinition : null;
        await using var own = await Transport.Open(f.Scene, f.Owner, itemDefinitions: Resolve);
        Require(await own.Refresh(), "The weapon/Fury observer was rejected."); await own.Drain();
        f.Cast(40); f.Tick();
        Require(await own.Refresh(), "The weapon/Fury baseline failed."); await own.Drain();

        var weapon = new InventoryItem(1, 1, 1, 5, itemDefinition.Id, 1, Durability: 1);
        InventoryContainer[] containers = [new(1, 32, InventoryContainerKind.Equipment)];
        var receipt = new PlayerWeaponResourceReceipt(new(containers, [weapon]),
            new(containers, [weapon with { Durability = 0 }]),
            CharacterInitialProfile.Create(4) with
            {
                CurrentHp = 351,
                MaxHp = 351,
                DerivedField72 = 190,
                DerivedField76 = 190
            }, null, true, true);
        f.CastWithFirstHitReceipt(80, receipt);
        Require(f.World.Snapshot().PlayerFurySnapshots!.Single(item => item.OwnLease == f.Owner).Profile
            == receipt.Profile, "The first hit did not commit the broken weapon profile before the tier change.");
        f.Tick();
        var snapshot = f.World.Snapshot();
        var latest = snapshot.PlayerFurySnapshots!.Single(item => item.OwnLease == f.Owner).Profile;
        Require(latest is { DerivedField72: 195, DerivedField76: 195 } && latest != receipt.Profile
            && snapshot.Actors.Single(actor => actor.ActorId == f.Owner.ActorId).OffensiveCache!.WeaponDamage1 == 195
            && snapshot.PlayerSkillEvents!.Last().WeaponResources == receipt,
            "The combined snapshot did not contain both the old weapon receipt and the latest Fury profile.");

        Require(await own.Refresh(), "The combined weapon/Fury refresh was rejected.");
        var packets = await own.Drain();
        VerifyRates(packets, f.Owner.ActorId, 7);
        var statistics = packets.Where(packet => Id(packet) == InitialStatsPackets.DerivedStatsMessage).ToArray();
        Require(statistics.Length == 1 && statistics[0].AsSpan().SequenceEqual(InitialStatsPackets.DerivedStats(latest!)),
            "The combined refresh repeated or overwrote the latest Fury statistics with the old weapon receipt.");
        var inventory = packets.Where(packet => Id(packet) == InventoryPackets.SlotUpdateMessage).ToArray();
        var expectedInventory = InventoryPackets.Updates(receipt.Before, receipt.After, Resolve);
        Require(inventory.Length == 1 && expectedInventory.Count == 1
            && inventory[0].AsSpan().SequenceEqual(expectedInventory[0]),
            "Deduplicating statistics lost the native last-durability inventory receipt.");
        var values = packets.Where(packet => Id(packet) == CharacterResourcePackets.ClassResourceMessage).ToArray();
        Require(values.Length != 0, "The combined refresh lost Fury's native value notification."); Value(values[^1], 94);
        Require(await own.Refresh(), "The combined snapshot observer expired after publication.");
        var repeated = await own.Drain();
        Require(FuryPackets(repeated).Count == 0 && repeated.All(packet => Id(packet) != InventoryPackets.SlotUpdateMessage),
            "The combined snapshot replayed its Fury statistics or weapon receipt.");
    }

    private sealed class Fixture
    {
        public Clock Clock { get; } = new();
        public ZoneSceneDefinition Scene { get; }
        public SharedSceneInstance World => Scene.World;
        public ScenePlayerLease Owner { get; }
        public ScenePlayerLease Other { get; }
        private readonly SceneBiologyCombatTarget target;
        private uint playerHp = 351;
        private readonly CurrentFuryDefinition fury;
        private readonly CandidateFuryPolicy policy;
        private readonly bool typedRates;
        public Fixture(bool typedRates = false)
        {
            this.typedRates = typedRates;
            var fields = Enumerable.Repeat("", 71).ToArray(); fields[0] = "1"; fields[1] = "M1"; fields[10] = "5";
            var definition = new SceneBiologyDefinition(1, "Synthetic", null, "1", fields,
                TemplateMaxHp: 1000000, TemplateLevel: 1, TemplateCategory: 1);
            var map = new SceneMapData(2, "Synthetic", "S002", [SceneTestData.Placement(1, definition, 0, 0)], [], []);
            Scene = ZoneSceneRuntime.CreateSharedScene(map, Clock, new(SpawnRadius: 20, DespawnRadius: 25), new HitRandom());
            Require(PlayerOffensiveCacheSnapshot.TryCreate(BaseProfile(), out var cache), "The Fury cache fixture failed.");
            Owner = World.RegisterPlayer(1, 1, new(0, 0), 351, 351, offensiveCache: cache);
            Other = World.RegisterPlayer(2, 2, new(0, 0), 351, 351);
            var id = World.Snapshot().Actors.Single(a => a.Kind == SceneActorKind.Biology).ActorId;
            Require(World.TryGetBiologyCombatTarget(Owner, id, out var capability), "The Fury target fixture failed.");
            target = capability!;
            float[] percentages = [1, 2, 3, 5];
            fury = new(Array.AsReadOnly(Enumerable.Range(0, 4).Select(i => new CurrentFuryTierDefinition(
                (uint)(51241 + i), percentages[i], new(-1, -1, 0), 10, 11241, 0, 1,
                new((uint)(51529 + i), 10, new(51545, 1, 1, true, false), []), null, [])).ToArray()),
                "synthetic", "explicit transport fixture");
            policy = new(6, [51241, 51242, 51243, 51244], "explicit fixture", "explicit fixture");
            Require(World.RegisterPlayerFury(Owner, Authority()), "Fury fixture qualification failed.");
        }
        public void Cast(int delta)
        {
            var cache = World.Snapshot().Actors.Single(a => a.ActorId == Owner.ActorId).OffensiveCache!;
            var definition = new CurrentTargetedSkillDefinition(51501, 4, 2010, 11241, 10, 0, 10, 0, 0, 1,
                new(100, 0, 0, 0, 0, 0, 0, 0, 0), "synthetic-spell", "synthetic-formula", [])
            { Presentation = new(0, 0, 1) };
            var profile = new ScenePlayerTargetSkillProfile(definition, new(1, 1, 100, 0, 100, 0, 0),
                cache, [TimeSpan.Zero], 1, 0, 10, "explicit transport fixture");
            Require(World.TryBeginPlayerTargetSkill(Owner, target, new(1, 1, 0, 0), profile,
                () => new(true), out _, delta) is null && World.DispatchPlayerTargetSkills() == 1,
                "A valid repeated Fury cast failed before native resource publication.");
            Clock.Advance(TimeSpan.FromMilliseconds(100));
        }
        public void CastWithFirstHitReceipt(int delta, PlayerWeaponResourceReceipt receipt)
        {
            var cache = World.Snapshot().Actors.Single(a => a.ActorId == Owner.ActorId).OffensiveCache!;
            Require(PlayerOffensiveCacheSnapshot.TryCreate(receipt.Profile, out var committedCache),
                "The broken weapon cache fixture failed.");
            var definition = new CurrentTargetedSkillDefinition(51501, 4, 2010, 11241, 10, 0, 10, 0, 0, 1,
                new(100, 0, 0, 0, 0, 0, 0, 0, 0), "synthetic-spell", "synthetic-formula", [])
            { Presentation = new(0, 0, 1) };
            var profile = new ScenePlayerTargetSkillProfile(definition, new(1, 1, 191, 0, 100, 0, 0),
                cache, [TimeSpan.Zero], 1, 0, 10, "explicit first-hit resource fixture");
            var commits = 0;
            Require(World.TryBeginPlayerTargetSkill(Owner, target, new(1, 1, 0, 0), profile,
                () => new(true), out _, delta, (_, _) =>
                {
                    commits++;
                    return new(true, receipt.Profile, new(1, 1, 190, 0, 100, 0, 0), committedCache,
                        WeaponReceipt: receipt);
                }) is null && World.DispatchPlayerTargetSkills() == 1 && commits == 1,
                "The first hit failed to commit its weapon resources exactly once.");
            Clock.Advance(TimeSpan.FromMilliseconds(100));
        }
        public void Tick()
        {
            Clock.Advance(TimeSpan.FromSeconds(1));
            var result = World.DispatchPlayerFury();
            Require(result.Updates == 1 && result.Faults.Count == 0, "Fury timer fixture failed.");
        }
        public void Kill(bool dispatch = true)
        {
            Require(World.TryCommitPlayerHealth(Owner, _ => new ScenePersistedHealth<bool>(true, 0, 351), out _),
                "Fury death fixture failed.");
            playerHp = 0;
            if (dispatch) World.DispatchPlayerFury();
        }
        public bool Revive() => World.TryRevivePlayer(Owner, new(1, 1), _ =>
        {
            playerHp = 1;
            var profile = BaseProfile() with { DerivedAttributePercentages = typedRates ? new(2, 3, 1, 3, 0, 0) : null };
            return new ScenePersistedHealth<bool>(true, 1, 351, profile);
        }, out _);
        public ScenePlayerLease ReplaceOwner()
        {
            playerHp = 351;
            Require(PlayerOffensiveCacheSnapshot.TryCreate(BaseProfile(), out var cache), "Replacement base cache failed.");
            var lease = World.RegisterPlayer(Owner.ActorId, 1, new(0, 0), 351, 351, offensiveCache: cache);
            Require(World.RegisterPlayerFury(lease, Authority()), "Replacement Fury qualification failed."); return lease;
        }
        private CharacterInitialProfile BaseProfile() => CharacterInitialProfile.Create(4) with { CurrentHp = playerHp, MaxHp = 351 };
        private ScenePlayerFuryAuthority Authority() => new(fury, policy, () => SceneKnownEnchantState.KnownEmpty,
            attackPercent =>
            {
                var profile = BaseProfile() with
                {
                    DerivedField72 = (uint)(190 + attackPercent), DerivedField76 = (uint)(190 + attackPercent),
                    DerivedAttributePercentages = typedRates ? new(2 + attackPercent, 3, 1, 3, 0, 0) : null
                };
                return new(profile, new(1, 1, (int)profile.DerivedField72, 0, 100, 0, 0));
            }, new Dictionary<uint, CandidatePlayerMeleeTarget>());
    }

    private static IReadOnlyList<byte[]> FuryPackets(IReadOnlyList<byte[]> packets) => packets.Where(packet =>
        Id(packet) is CharacterResourcePackets.ClassResourceMessage or BuffPackets.AddMessage or BuffPackets.RemoveMessage or
            InitialStatsPackets.DerivedStatsMessage).ToArray();
    private static ushort Id(byte[] packet) => BinaryPrimitives.ReadUInt16LittleEndian(packet);
    private static void Value(byte[] packet, uint value)
    {
        var r = new PacketReader(packet);
        Require(r.U16() == CharacterResourcePackets.ClassResourceMessage && r.U32() == 4 && r.U32() == value,
            "Fury used a guessed attribute or a different native resource value."); r.End();
    }
    private static void Add(byte[] packet, ScenePlayerLease lease, uint effect, byte revision)
    {
        var r = new PacketReader(packet);
        Require(r.U16() == BuffPackets.AddMessage && r.U32() == lease.ActorId && r.U32() == effect
            && unchecked((int)r.U32()) == -2 && r.Byte() == revision && r.U16() == 1 && r.U32() == 0
            && r.U16() == 1 && r.U16() == 10 && r.U32() == lease.ActorId && r.U32() == 0 && r.Byte() == 0,
            "Fury lost its permanent sentinel, explicit metadata, shared revision or own source identity."); r.End();
    }
    private static void Remove(byte[] packet, ScenePlayerLease lease, uint effect, byte revision)
    {
        var r = new PacketReader(packet);
        Require(r.U16() == BuffPackets.RemoveMessage && r.U32() == lease.ActorId && r.U32() == effect
            && r.Byte() == revision && r.U32() == 0 && r.U32() == lease.ActorId && r.U32() == 0,
            "Fury removal changed its source identity or conflict ordering."); r.End();
    }
    private static void Stats(byte[] packet, uint attack)
    {
        var r = new PacketReader(packet); Require(r.U16() == InitialStatsPackets.DerivedStatsMessage, "Fury statistics used another RMI.");
        for (var i = 0; i < 8; i++) r.U32(); r.U16(); r.U32(); r.U32();
        Require(r.U32() == attack && r.U32() == attack, "Fury published a stale derived attack profile."); r.U32(); r.End();
    }
    private sealed class Clock : TimeProvider
    {
        private long ticks;
        public override long TimestampFrequency => TimeSpan.TicksPerSecond;
        public override long GetTimestamp() => ticks;
        public void Advance(TimeSpan value) => ticks += value.Ticks;
    }
    private sealed class HitRandom : ICandidateOrdinaryMeleeRandom { public int Next(int maximum) => maximum / 2; }
    private sealed class Transport(TcpClient client, TcpClient accepted, GameConnection connection,
        Peer peer, ZoneSceneRuntime runtime, CancellationTokenSource timeout, Clock publicationClock) : IAsyncDisposable
    {
        public static async Task<Transport> Open(ZoneSceneDefinition scene, ScenePlayerLease lease, Func<byte>? nextBuffRevision = null,
            Func<uint, ItemDefinition?>? itemDefinitions = null)
        {
            var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
            var listener = new TcpListener(IPAddress.Loopback, 0); listener.Start();
            try
            {
                var accept = listener.AcceptTcpClientAsync(timeout.Token); var client = new TcpClient();
                await client.ConnectAsync(IPAddress.Loopback, ((IPEndPoint)listener.LocalEndpoint).Port, timeout.Token);
                var accepted = await accept; var connection = new GameConnection(accepted.GetStream());
                var handshake = connection.HandshakeAsync(timeout.Token);
                var peer = await Peer.OpenAsync(client.GetStream(), timeout.Token); await handshake;
                var publicationClock = new Clock();
                var publisher = new BuffStatePublisher(nextBuffRevision, publicationClock);
                return new(client, accepted, connection, peer,
                    new(scene, lease, itemDefinitions: itemDefinitions, buffPublisher: publisher), timeout, publicationClock);
            }
            finally { listener.Stop(); }
        }
        public Task<bool> Refresh() => runtime.RefreshAsync(connection, timeout.Token);
        public async Task<IReadOnlyList<byte[]>> Drain()
        {
            var packets = new List<byte[]>();
            async Task ReadBoundary()
            {
                await connection.SendAsync(new PacketWriter(65535).Build(), timeout.Token);
                while (true)
                {
                    var packet = await peer.ReadAsync(timeout.Token);
                    if (Id(packet) == 65535) return;
                    packets.Add(packet);
                }
            }
            await ReadBoundary();
            if (packets.Any(packet => Id(packet) == BuffPackets.RemoveMessage))
            {
                Require(packets.All(packet => Id(packet) != 28336),
                    "Fury cleanup ran in the immediate deletion turn.");
                publicationClock.Advance(TimeSpan.FromMilliseconds(250));
                await runtime.RefreshAsync(connection, timeout.Token);
                await ReadBoundary();
            }
            VerifyRemovalRefreshPairs(packets);
            return packets;
        }
        public async ValueTask DisposeAsync()
        {
            await timeout.CancelAsync(); await runtime.DisposeAsync(); await connection.DisposeAsync();
            accepted.Dispose(); client.Dispose(); timeout.Dispose();
        }
    }
    private static void Require(bool value, string message) { if (!value) throw new Exception(message); }

    private static void VerifyRemovalRefreshPairs(IReadOnlyList<byte[]> packets)
    {
        var expectedRefreshes = 0;
        for (var index = 0; index < packets.Count; index++)
        {
            if (Id(packets[index]) != BuffPackets.RemoveMessage) continue;
            var remove = new PacketReader(packets[index]); remove.U16();
            var actor = remove.U32(); var effect = remove.U32(); var revision = remove.Byte();
            var renewed = packets.Skip(index + 1).Any(packet => Id(packet) == BuffPackets.AddMessage
                && BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(2)) == actor
                && BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(6)) == effect);
            var refreshes = packets.Skip(index + 1).Where(packet => Id(packet) == 28336
                && BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(2)) == actor
                && BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(6)) == effect).ToArray();
            Require(refreshes.Length == (renewed ? 0 : 1),
                "Fury deferred cleanup missed removal or cleared a renewed effect.");
            if (renewed) continue;
            var refresh = new PacketReader(refreshes.Single()); refresh.U16();
            Require(refresh.U32() == actor && refresh.U32() == effect && refresh.Byte() == revision
                && refresh.U32() == 0, "Fury removal refresh changed identity or used an extra revision.");
            refresh.End(); expectedRefreshes++;
        }
        Require(packets.Count(packet => Id(packet) == 28336) == expectedRefreshes,
            "Fury sent an unmatched presentation refresh.");
    }
}
