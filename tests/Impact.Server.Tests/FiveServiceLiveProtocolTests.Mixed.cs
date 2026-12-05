using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading.Channels;
using Impact.Server.Persistence;
using Npgsql;

internal static partial class FiveServiceLiveProtocolTests
{
    internal static async Task RunMixedCombat()
    {
        var count = int.TryParse(Environment.GetEnvironmentVariable("HXSY_FIVE_SERVICE_LIVE_PLAYERS"), out var configured) ? configured : 100;
        var rounds = Environment.GetEnvironmentVariable("HXSY_FIVE_SERVICE_MIXED_PROBE") == "1" ? 2 : 4;
        Require(count is >= 2 and <= 100, "Mixed native player count must be 2..100.");
        Directory.CreateDirectory(Evidence);
        var fixture = await DevelopmentDatabaseTestFixture.CreateAsync("five-service-mixed-combat");
        var roles = new List<Role>(); var clean = false;
        Console.WriteLine($"Mixed native preparation: prefix={fixture.Prefix}; players={count}; rounds={rounds}; selected development database.");
        try
        {
            var resources = Resources(); var shop = QualifyLiveShop(resources); var combat = QualifyLiveCombat(resources);
            var lootCombat = QualifyLiveCombat(resources, lootTarget: true);
            LiveCombatDefinition CombatFor(Role role) => role.IsMixedLootRole ? lootCombat : combat;
            var prepared = new Role[count];
            await Parallel.ForEachAsync(Enumerable.Range(0, count), new ParallelOptions { MaxDegreeOfParallelism = 4 }, async (index, _) =>
            {
                var account = fixture.AccountName("native" + index);
                var password = "Concentrated" + Convert.ToHexString(RandomNumberGenerator.GetBytes(12));
                using var registered = await http.PostAsJsonAsync("/api/accounts/register", new { account, password });
                Require(registered.IsSuccessStatusCode, "Mixed native registration failed: HTTP " + (int)registered.StatusCode);
                var accountId = new CharacterStore(fixture.Target).GetOrCreateLocalAccount(LocalAccountStore.LegacyLogin(account));
                fixture.RecordAccount(accountId, account);
                var character = fixture.CreateCharacter(accountId, 0, "native" + index, checked((int)combat.ClassMask));
                PrepareLiveShopRole(fixture.Target, character, shop);
                PrepareLiveCombatRole(fixture.Target, character, combat, index);
                prepared[index] = new(character, account, password);
            });
            roles.AddRange(prepared);
            PrepareMixedAssetRoles(fixture.Target, roles, resources, lootCombat.Reward);
            using var loginSlots = new SemaphoreSlim(8);
            await Task.WhenAll(roles.Select(async role =>
            { await loginSlots.WaitAsync(); try { await role.Connect(); } finally { loginSlots.Release(); } }));
            foreach (var role in roles) role.StartMixedProgressObservation();
            await Parallel.ForEachAsync(Enumerable.Range(0, count), new ParallelOptions { MaxDegreeOfParallelism = 8 }, async (index, _) =>
            { await roles[index].PrepareMixedAssets(shop); await roles[index].PrepareLiveCombat(CombatFor(roles[index]), index); });
            Require(roles.Select(role => role.LiveCombatTarget).Distinct().Count() == count,
                "Mixed roles do not have independent actual native monster targets.");
            await File.WriteAllTextAsync(Path.Combine(Evidence, "live-mixed-" + fixture.Prefix + "-roles.json"), JsonSerializer.Serialize(new
            {
                fixture.Prefix, Players = count, Rounds = rounds, combat.Map, combat.Scene, combat.SkillId,
                Weapon = combat.Weapon.Id, Biology = combat.Monster.ClientId, Hp = combat.Monster.TemplateMaxHp,
                LootBiology = lootCombat.Monster.ClientId, LootHp = lootCombat.Monster.TemplateMaxHp,
                CastIntervalMs = combat.CastInterval.TotalMilliseconds,
                combat.QualifiedHitOffsetMilliseconds,
                Roles = roles.Select((role, index) => new { Index = index, Character = role.Character.Id, role.LiveCombatTarget,
                    role.IsMixedShopRole, role.IsMixedPotionRole, role.IsMixedLootRole })
            }, new JsonSerializerOptions { WriteIndented = true }));

            // Warm the same real skill/effect/resource route for all roles;
            // baseline and mixed windows then compare steady admitted work.
            await Task.WhenAll(roles.Select(role => role.CastAndObserve(CombatFor(role), "combat-warmup", count)));
            await MixedPhase("combat-baseline", false, false);
            await MixedPhase("combat-mixed", true, true);
            // Administrative HP/target setup is outside the save-lock load.
            // Actual purchase, potion and combat inputs still run while A's
            // real writer is blocked; setup cannot become an all-role gate.
            await PrepareMixedPhase(assets: true);
            Console.WriteLine($"Mixed locked-window preparation completed before A PG row lock: players={count}; utc={DateTimeOffset.UtcNow:O}.");
            var a = roles[0];
            await using (var locked = new NpgsqlConnection(fixture.Options.Build(fixture.Schema).ConnectionString))
            {
                await locked.OpenAsync(); await using var tx = await locked.BeginTransactionAsync();
                await using var command = new NpgsqlCommand("SELECT character_id FROM character_asset_state WHERE character_id=@id FOR UPDATE", locked, tx);
                command.Parameters.AddWithValue("@id", a.Character.Id);
                Require(await command.ExecuteScalarAsync() is not null, "Mixed A role has no actual owned asset state.");
                await a.Gm("gm exp 1");
                a.RecordMixedExperienceGrant(1);
                var heldAt = Stopwatch.GetTimestamp();
                var blockedWriters = 0L;
                while (blockedWriters == 0 && Stopwatch.GetElapsedTime(heldAt) < TimeSpan.FromSeconds(8))
                {
                    await using var check = new NpgsqlCommand("SELECT count(*) FROM pg_stat_activity WHERE @blocker=ANY(pg_blocking_pids(pid)) AND wait_event_type='Lock'", locked, tx);
                    check.Parameters.AddWithValue("@blocker", locked.ProcessID);
                    blockedWriters = Convert.ToInt64(await check.ExecuteScalarAsync());
                    if (blockedWriters == 0) await Task.Delay(100);
                }
                Require(blockedWriters > 0, "The A save-row lock never blocked an actual PostgreSQL writer; isolation would not be exercised.");
                Console.WriteLine($"Mixed actual background writer waits on A: character={a.Character.Id}; blockedBackends={blockedWriters}; utc={DateTimeOffset.UtcNow:O}.");
                await MixedPhase("combat-mixed-A-save-locked", true, false, prepared: true);
                Console.WriteLine($"Mixed A actual PG row stayed locked while all {count} roles completed combat: character={a.Character.Id}; heldMs={Stopwatch.GetElapsedTime(heldAt).TotalMilliseconds:F1}.");
                await tx.RollbackAsync();
            }
            // Actual terminal retirement must save the complete acknowledged
            // prefix; no lease is cleared or test-side flush substituted.
            await Task.WhenAll(roles.Select(role => role.WaitMixedRewardPublication()));
            // Fan out all physical EOFs before starting bounded PG observation;
            // an observer lane must not turn this into sequential disconnects.
            await Task.WhenAll(roles.Select(role => role.Close()));
            await Parallel.ForEachAsync(roles, new ParallelOptions { MaxDegreeOfParallelism = 8 }, async (role, _) =>
            {
                // Real combat can legitimately refuse menu logout. Exercise
                // the actual EOF retirement route, without GM-clearing aggro,
                // changing death state or fabricating a menu countdown.
                await WaitReleased(fixture.Target, role.Character);
                await role.StopMixedProgressObservation(); VerifyMixedAssetsSaved(fixture.Target, role, resources);
            });
            clean = true;
            Console.WriteLine($"Mixed native final exact assets/progress and actual owner release verified: players={count}; prefix={fixture.Prefix}.");

            async Task PrepareMixedPhase(bool assets)
            {
                await Task.WhenAll(roles.Select(async role =>
                {
                    if (assets && role.IsMixedPotionRole) await role.PrepareMixedPotionDamage();
                    await role.PrepareLiveCombatPhase(CombatFor(role));
                }));
                if (assets)
                    await Task.WhenAll(roles.Where(role => role.IsMixedShopRole)
                        .Select(role => role.PrepareMixedShopContext(shop)));
            }

            async Task MixedPhase(string phase, bool assets, bool loot, bool prepared = false)
            {
                if (!prepared) await PrepareMixedPhase(assets);
                var spawnsBefore = roles.Sum(role => role.LiveCombatSpawnCount); var started = Stopwatch.GetTimestamp();
                Console.WriteLine($"Mixed phase begin: phase={phase}; utc={DateTimeOffset.UtcNow:O}; players={count}; rounds={rounds}; shops={(assets ? roles.Count(role => role.IsMixedShopRole) : 0)}.");
                try
                {
                    await Task.WhenAll(roles.Select(async role =>
                    {
                        // Start the physical purchase first, then immediately
                        // send movement and a legal skill on that same socket.
                        var buy = assets && role.IsMixedShopRole ? role.BuyMixedOnce(shop, count, phase) : Task.CompletedTask;
                        var potion = Task.CompletedTask;
                        for (var round = 0; round < rounds; round++)
                        {
                            await role.MoveForCombat(phase, count);
                            await role.CastAndObserve(CombatFor(role), phase, count);
                            if (round == 0 && assets && role.IsMixedPotionRole) potion = DrinkAfterBuy();
                        }
                        if (loot && role.IsMixedLootRole)
                        {
                            await role.KillLiveCombatTarget(CombatFor(role), phase + "-loot", count);
                            await role.PrepareMixedPotionDamage();
                            await role.DrinkMixedPotion(count, phase + "-loot");
                            await role.PickUpMixedGround(count, phase + "-loot");
                        }
                        await buy; await potion;
                        async Task DrinkAfterBuy() { await buy; await role.DrinkMixedPotion(count, phase); }
                    }));
                    var damagedCharacters = combatReceipts.Where(receipt => receipt.Phase == phase && receipt.Outcome == "damage")
                        .Select(receipt => receipt.Character).ToHashSet();
                    Require(roles.All(role => damagedCharacters.Contains(role.Character.Id)),
                        "Mixed phase lacks confirmed native skill damage and HP loss for characters: "
                        + string.Join(',', roles.Where(role => !damagedCharacters.Contains(role.Character.Id)).Select(role => role.Character.Id))
                        + "; phase=" + phase);
                    Require(roles.All(role => role.HasLiveCombatMovement(phase)),
                        "Mixed phase lacks an actual accepted movement for characters: "
                        + string.Join(',', roles.Where(role => !role.HasLiveCombatMovement(phase)).Select(role => role.Character.Id))
                        + "; phase=" + phase);
                }
                finally
                {
                    Console.WriteLine($"Mixed phase end: phase={phase}; utc={DateTimeOffset.UtcNow:O}; elapsedMs={Stopwatch.GetElapsedTime(started).TotalMilliseconds:F1}; extraRealSpawns={roles.Sum(role => role.LiveCombatSpawnCount) - spawnsBefore}.");
                }
            }
        }
        finally
        {
            foreach (var role in roles) await role.Close();
            foreach (var role in roles)
                try { await role.StopMixedProgressObservation(); }
                catch (Exception error) { Console.Error.WriteLine($"Mixed observer failure retained: character={role.Character.Id}; {error}"); }
            if (!clean && roles.All(role => !role.AdmissionAttempted))
            {
                try { foreach (var role in roles) await WaitReleased(fixture.Target, role.Character); clean = true; }
                catch (TimeoutException) { }
            }
            await WriteLiveCombatEvidence(fixture.Prefix); await WriteMixedAssetEvidence(fixture.Prefix);
            var report = samples.ToArray();
            await File.WriteAllTextAsync(Path.Combine(Evidence, $"live-mixed-{count}-{fixture.Prefix}-samples.json"),
                JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true }));
            foreach (var group in report.GroupBy(sample => (sample.Phase, sample.Operation)))
            {
                var ordered = group.Select(sample => sample.Milliseconds).Order().ToArray();
                Console.WriteLine($"Mixed native latency {count}/{group.Key.Phase}/{group.Key.Operation}: n={ordered.Length}; p50={ordered[(ordered.Length - 1) / 2]:F1}ms; p95={ordered[(int)Math.Ceiling(ordered.Length * .95) - 1]:F1}ms; max={ordered[^1]:F1}ms.");
            }
            if (clean) await fixture.DisposeAsync();
            else Console.Error.WriteLine($"Mixed fixture retained for exact owner recovery: prefix={fixture.Prefix}; no active lease was cleared by cleanup.");
        }
    }

    // A single receive loop timestamps and fans out immutable frame buffers.
    // Independent combat/assets observers cannot consume each other's frames
    // or remove legacy initialization/menu replies from Native.Read.
    private sealed record NativeObservedPacket(byte[] Payload, long ReceivedAt);

    private sealed class NativePacketObservation : IDisposable
    {
        private readonly Func<byte[], bool> accept;
        private readonly Action detach;
        private readonly Channel<NativeObservedPacket> incoming;
        private int disposed;

        internal NativePacketObservation(Func<byte[], bool> accept, int capacity, Action detach)
        {
            this.accept = accept; this.detach = detach;
            incoming = Channel.CreateBounded<NativeObservedPacket>(new BoundedChannelOptions(capacity)
            { SingleReader = true, SingleWriter = true, FullMode = BoundedChannelFullMode.Wait,
                AllowSynchronousContinuations = false });
        }
        internal void Publish(byte[] payload, long receivedAt)
        {
            if (Volatile.Read(ref disposed) != 0) return;
            try { if (!accept(payload)) return; }
            catch (Exception error) { incoming.Writer.TryComplete(error); return; }
            if (!incoming.Writer.TryWrite(new(payload, receivedAt)))
                incoming.Writer.TryComplete(new InvalidOperationException("Native observation exceeded its explicit frame budget; no event was silently dropped."));
        }
        internal void Complete(Exception? error) => incoming.Writer.TryComplete(error);
        internal ValueTask<NativeObservedPacket> ReadAsync(CancellationToken cancellationToken)
            => incoming.Reader.ReadAsync(cancellationToken);
        public void Dispose()
        {
            if (Interlocked.Exchange(ref disposed, 1) != 0) return;
            detach(); incoming.Writer.TryComplete();
        }
    }

    private sealed partial class Native
    {
        private readonly ConcurrentDictionary<byte[], byte> acknowledgedFailures = new();
        internal void AcknowledgeExpectedFailure(byte[] packet)
        {
            Require(Id(packet) == Impact.Server.Protocol.RequestFailurePackets.FailureMessage,
                "Only an explicitly verified native rejection may be acknowledged.");
            acknowledgedFailures.TryAdd(packet, 0);
        }
        private readonly ConcurrentDictionary<Guid, NativePacketObservation> observations = new();
        internal NativePacketObservation Observe(Func<byte[], bool> accept, int capacity = 2048)
        {
            ArgumentNullException.ThrowIfNull(accept);
            if (capacity < 1) throw new ArgumentOutOfRangeException(nameof(capacity));
            var id = Guid.NewGuid();
            var result = new NativePacketObservation(accept, capacity, () => observations.TryRemove(id, out _));
            if (!observations.TryAdd(id, result)) throw new InvalidOperationException("Native observation identity collided.");
            return result;
        }
        private void PublishObservedPacket(byte[] packet)
        {
            if (observations.IsEmpty) return;
            var receivedAt = Stopwatch.GetTimestamp();
            foreach (var pair in observations) pair.Value.Publish(packet, receivedAt);
        }
        private void CompleteObservedPackets(Exception? error)
        {
            foreach (var pair in observations) pair.Value.Complete(error);
        }
    }
}
