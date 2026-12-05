using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using Impact.Server.Domain;
using Impact.Server.Hosting;
using Impact.Server.Persistence;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Protocol;

internal static partial class FiveServiceLiveProtocolTests
{
    private sealed record LiveCombatDefinition(ushort Map, string Scene, uint ClassMask, ushort Level,
        ushort SkillId, CurrentTargetedSkillDefinition Skill, ItemDefinition Weapon,
        SceneBiologyDefinition Monster, MonsterRewardDefinition Reward, IReadOnlyList<ScenePoint> Positions,
        IReadOnlyList<ScenePoint> MovePositions, TimeSpan CastInterval)
    {
        public double QualifiedHitOffsetMilliseconds { get; init; }
    }
    private sealed record LiveCombatReceipt(string Phase, long Character, uint Target, uint CastId,
        ushort Skill, int Result, int HpDelta, string Outcome, uint BeforeHp, uint AfterHp,
        double StartMilliseconds, double ResultMilliseconds, double? HpMilliseconds)
    {
        // HP can include an already active periodic or secondary effect. The
        // primary S8941 amount remains separate from this observation window.
        public int ObservedWindowHpDelta { get; init; }
    }
    private sealed record LiveCombatKillReceipt(uint Target, uint AfterHp, int NativeCasts,
        int DirectDamageCasts, LiveCombatReceipt? LastPrimary);
    private sealed record LiveCombatHealthObservation(long Character, uint Target, int Delta,
        uint BeforeHp, uint AfterHp, long ObservedAt);
    private static readonly ConcurrentQueue<LiveCombatReceipt> combatReceipts = new();
    private static readonly ConcurrentQueue<LiveCombatHealthObservation> combatHealthObservations = new();

    // Qualification uses the same current resource, learning, equipment and model
    // timeline consumers as gameplay. No sampled skill or monster gets an exception.
    private static LiveCombatDefinition QualifyLiveCombat(ClientResourceCatalog resources, bool lootTarget = false)
    {
        var path = Path.Combine(Directory.GetCurrentDirectory(), "work/runtime/sqlite/impact_client_18_0_1_58.db");
        var data = new ClientDataCatalog(path, PlayerCombatCacheSnapshot.ClientSha256,
            ClientPlayerAttributeCatalog.CurrentPackageIndexSha256);
        var scenes = new ClientSceneCatalog(path, PlayerCombatCacheSnapshot.ClientSha256,
            ClientPlayerAttributeCatalog.CurrentPackageIndexSha256);
        var shop = QualifyLiveShop(resources);
        var mapData = scenes.GetMap(shop.Map) ?? throw new InvalidDataException("Combat requires the actual merchant map.");
        var collision = mapData.Collision ?? throw new InvalidDataException("Combat placement requires current collision data: " + mapData.CollisionIssue);
        var profile = CharacterInitialProfile.Create(4);
        var items = new ClientItemCatalog(data, resources);
        var weapons = new ClientMainWeaponCatalog(resources, new ClientMainWeaponStrengtheningAdapter(resources, items.GetItem));
        var rewards = new ClientMonsterRewardCatalog(resources, items.GetItem, data);
        var monsters = mapData.Biology.DistinctBy(value => value.BiologyClientId)
            .Where(value => value.Definition.TemplateLevel is > 0 and <= 10
                && value.Definition.TemplateMaxHp is > 0 and <= 10000
                && ScenePlacementPolicy.Evaluate(value).SpawnEligible
                && LocalSceneInteraction.FromDefinition(value.Definition).IsOffensiveTarget
                && SceneOrdinaryAiProfileFactory.CreateForPlacement(value) is not null
                && SceneBiologyPlayerCombatProfile.TryCreate(value.Definition, out _, out _)
                && SceneBiologyDeathCleanupProfile.Create(value.Definition) is not null)
            .Select(value => (Placement: value, Reward: rewards.TryGet(value.BiologyClientId, out var reward, out _) ? reward : null))
            .Where(value => value.Reward is { NormalDrops.Count: > 0 })
            .OrderByDescending(value => Math.Min(1d, value.Reward!.NormalDrops.Sum(drop => drop.Weight)
                / (double)CandidateMonsterRewards.NormalDenominator))
            .ThenBy(value => lootTarget ? (long)value.Placement.Definition.TemplateMaxHp!.Value : -(long)value.Placement.Definition.TemplateMaxHp!.Value)
            .ThenBy(value => value.Placement.BiologyClientId).ToArray();
        Require(monsters.Length > 0, "No current ordinary map monster has complete AI/combat/death and nonempty qualified rewards.");
        var monster = monsters[0].Placement.Definition;
        var rewardDefinition = monsters[0].Reward!;
        var skills = new ClientSkillCatalog(resources);
        var registered = skills.GetLevelAbilities(profile).ToDictionary(value => value.SkillId, value => (ushort)value.RawValue);
        var spellCatalog = new ClientTargetedSkillCatalog(resources);
        var timingCatalog = new ClientPlayerSkillTimingCatalog(resources);
        var effects = new CurrentSkillEffectCatalog(resources);
        var appearance = new byte[32];
        var qualificationFailures = new List<string>();
        var qualificationFailureCount = 0;
        void Refused(uint weapon, ushort? skill, string stage, string? reason)
        {
            qualificationFailureCount++;
            if (qualificationFailures.Count < 32)
                qualificationFailures.Add($"weapon={weapon}; skill={skill?.ToString(CultureInfo.InvariantCulture) ?? "none"}; stage={stage}; reason={reason ?? "unavailable"}");
        }
        // Fixture characters use the actual default g-body. Do not substitute
        // the faster l-body timeline simply to improve the measured latency.
        foreach (var raw in resources.GetAll("C_Item.ini").Where(value => value.ClientId.HasValue).OrderBy(value => value.ClientId))
        {
            if (raw.Fields.Length != 69)
                throw new InvalidDataException($"C_Item.ini/{raw.ClientKey}: actual item source layout differs.");
            // Current Type(original9)/Part(original10) classify an ordinary
            // main-hand definition before invoking the complete item parser.
            // Other families include textual recipe rows; those are not weapon
            // candidates and must not be parsed as equipment merely to filter.
            if (!uint.TryParse(raw.Fields[8], NumberStyles.None, CultureInfo.InvariantCulture, out var type)
                || type is < 7 or > 27
                || !ushort.TryParse(raw.Fields[9], NumberStyles.None, CultureInfo.InvariantCulture, out var part) || part != 9
                || ((1u << checked((int)type - 7)) & profile.ClassMask) == 0) continue;
            var requiredLevel = raw.Fields[13].Length == 0 ? (byte)0
                : byte.Parse(raw.Fields[13], NumberStyles.None, CultureInfo.InvariantCulture);
            if (requiredLevel > profile.Level) continue;
            // Malformed fields in a real eligible weapon still propagate from
            // the public Catalog; no catch/exception-based candidate skipping.
            var item = items.GetItem(raw.ClientId!.Value);
            if (item is null || item.EquipmentSlot != 5 || item.EquipmentGroup != 0
                || item.RequiredLevel > profile.Level || item.ClassMask != 0 && (item.ClassMask & profile.ClassMask) == 0) continue;
            var equipment = StarterInventory.ForClass(profile.ClassMask).Select((value, index) =>
                InventoryItemFactory.CreateBase(items.GetItem(value.TemplateId)!, 1) with
                { InstanceId = index + 1, ContainerId = value.ContainerId, Slot = value.Slot, BindFlags = value.BindFlags }).ToList();
            equipment.Add(InventoryItemFactory.CreateBase(item, 1) with { InstanceId = 100, ContainerId = 1, Slot = 5 });
            var inventory = new InventorySnapshot([new(0, 30), new(1, 32, InventoryContainerKind.Equipment)], equipment);
            if (!weapons.TryCreate(profile, inventory, out var weapon, out var weaponReason))
            { Refused(item.Id, null, "equipment", weaponReason); continue; }
            // Every fixture role is newly created with no persistent/runtime
            // Buffs. The shared effect consumer qualifies that complete state;
            // null formula modifiers explicitly mean unknown, never zero.
            var freshEnchantState = new SceneKnownEnchantState(true, new Dictionary<uint, ushort>());
            var attributes = weapon.Profile.AttributeBuildPlan?.CreateFactory(1).ReadSnapshot(DateTimeOffset.MinValue);
            if (!effects.TryQualifyUnmodifiedSpellSource(freshEnchantState, out var source, out var sourceReason, attributes))
            { Refused(item.Id, null, "source-formula", sourceReason); continue; }
            foreach (var skill in skills.Definitions.Where(value => value.ClassMask == profile.ClassMask
                && registered.ContainsKey(value.SkillId)).OrderBy(value => value.MainRequiredLevel).ThenBy(value => value.SkillId))
            {
                var registration = skills.AssessLearning(skill.SkillId, new(profile.Level, profile.ClassMask, 0, registered));
                if (!registration.MeetsKnownConditions)
                { Refused(item.Id, skill.SkillId, "learning", registration.Status.ToString()); continue; }
                var definition = spellCatalog.GetRegistered(skill.SkillId, registration, source!.Formula, out var definitionReason);
                if (definition is null)
                { Refused(item.Id, skill.SkillId, "registered-definition", definitionReason); continue; }
                if (definition is not { TargetMode: 4, AreaShapeMode: 0 } || definition.Damage.Attribute is < 0 or > 6
                    || definition.Damage.AttackOffset <= 0 || definition.CooldownTenths > 50)
                { Refused(item.Id, skill.SkillId, "native-shape", $"target={definition.TargetMode}; shape={definition.AreaShapeMode}; attribute={definition.Damage.Attribute}; attackCoefficient={definition.Damage.AttackOffset}; cooldown={definition.CooldownTenths}"); continue; }
                if (!ClientMainWeaponCatalog.TryComposeSkillAttacker(weapon, definition.WeaponMask, profile.Level, 0, out var attacker, out var attackerReason))
                { Refused(item.Id, skill.SkillId, "skill-attacker", attackerReason); continue; }
                if (!float.TryParse(definition.ClientCastIntervalTenthsRaw, NumberStyles.Float, CultureInfo.InvariantCulture, out var gate)
                    || !float.IsFinite(gate) || gate is < 0 or > short.MaxValue)
                { Refused(item.Id, skill.SkillId, "cast-gate", definition.ClientCastIntervalTenthsRaw); continue; }
                if (!timingCatalog.TryCreateQualified(weapon.Profile, appearance, definition, attacker, weapon.SourceCache,
                        0, monster.CandidateModelBounds?.CandidateRadius ?? 0,
                        new(0, 0, checked((int)MathF.Round(gate, MidpointRounding.AwayFromZero)), "actual native live fixture, no active timing modifiers"),
                        out var timing, out var timingReason))
                { Refused(item.Id, skill.SkillId, "timing", timingReason); continue; }
                if (timing.HitOffsets.Count != 1 || timing.KeepingInterval is not null)
                { Refused(item.Id, skill.SkillId, "single-cut", $"hits={timing.HitOffsets.Count}; keeping={timing.KeepingInterval}"); continue; }
                var positions = new List<ScenePoint>(); var moves = new List<ScenePoint>();
                void Add(ScenePoint point)
                {
                    if (!LocalSceneRegistry.ValidPosition(point) || collision.IsBlocked(point)
                        || positions.Any(prior => Math.Abs(prior.X - point.X) < 1 && Math.Abs(prior.Y - point.Y) < 1)) return;
                    var step = new[] { new ScenePoint(point.X + .5f, point.Y), new ScenePoint(point.X - .5f, point.Y),
                        new ScenePoint(point.X, point.Y + .5f), new ScenePoint(point.X, point.Y - .5f) }
                        .FirstOrDefault(candidate => !collision.IsBlocked(candidate)
                            && collision.ClipMove(point, candidate).Position == candidate);
                    if (step == default) return;
                    positions.Add(point); moves.Add(step);
                }
                // The first ten and final loot role remain within the actual
                // merchant's interaction square. Other roles spread over checked
                // current collision cells, rather than one broadcast pile-up.
                for (var radius = 0; radius <= 8 && positions.Count < 11; radius++)
                    for (var dx = -radius; dx <= radius && positions.Count < 11; dx++)
                        for (var dy = -radius; dy <= radius && positions.Count < 11; dy++)
                        {
                            var candidate = new ScenePoint(shop.Position.X + dx, shop.Position.Y + dy);
                            if (collision.ClipMove(shop.Position, candidate).Position == candidate) Add(candidate);
                        }
                Require(positions.Count == 11, "Merchant needs eleven distinct current walkable combat positions.");
                var finalPoint = positions[10]; var finalMove = moves[10]; positions.RemoveAt(10); moves.RemoveAt(10);
                for (var radius = 24; radius <= 480 && positions.Count < 99; radius += 24)
                    for (var dx = -radius; dx <= radius && positions.Count < 99; dx += 24)
                        for (var dy = -radius; dy <= radius && positions.Count < 99; dy += 24)
                            if (Math.Max(Math.Abs(dx), Math.Abs(dy)) == radius) Add(new(shop.Position.X + dx, shop.Position.Y + dy));
                Require(positions.Count == 99, "Current collision data cannot provide the 100-role spaced combat layout.");
                positions.Add(finalPoint); moves.Add(finalMove);
                var interval = Math.Max(Math.Max(timing.CooldownTenths, timing.CastGateTenths) * 100d,
                    timing.HitOffsets.Max().TotalMilliseconds) + 350;
                Console.WriteLine($"Native combat qualified: map={shop.Map}; skill={definition.SkillId}; weapon={item.Id}; biology={monster.ClientId}; "
                    + $"hp={monster.TemplateMaxHp}; normalDropWeight={rewardDefinition.NormalDrops.Sum(drop => drop.Weight)}; "
                    + $"denominator={CandidateMonsterRewards.NormalDenominator}; intervalMs={interval:F0}; default-body actual timing; no random/drop overrides.");
                return new(shop.Map, mapData.SceneKey, profile.ClassMask, profile.Level, definition.SkillId, definition, item,
                    monster, rewardDefinition, positions.AsReadOnly(), moves.AsReadOnly(), TimeSpan.FromMilliseconds(interval))
                    { QualifiedHitOffsetMilliseconds = timing.HitOffsets[0].TotalMilliseconds };
            }
        }
        throw new InvalidDataException("No current registered single-cut ordinary single-target skill and fully qualified weapon can run the native combat matrix. "
            + $"refusals={qualificationFailureCount}; first={string.Join(" | ", qualificationFailures)}");
    }

    // Called by the root fixture only before actual owner admission. Runtime
    // operations themselves use native packets; this helper is not executed by
    // the source author while preparing the concentrated test.
    private static void PrepareLiveCombatRole(BusinessDatabaseTarget target, Character character, LiveCombatDefinition definition, int index)
    {
        Require(character.ClassId == definition.ClassMask, "Combat fixture class differs from current qualified weapon/skill.");
        new CharacterProgressStore(target).GetOrCreate(character);
        var resources = Resources();
        var data = new ClientDataCatalog(Path.Combine(Directory.GetCurrentDirectory(), "work/runtime/sqlite/impact_client_18_0_1_58.db"),
            PlayerCombatCacheSnapshot.ClientSha256, ClientPlayerAttributeCatalog.CurrentPackageIndexSha256);
        var items = new ClientItemCatalog(data, resources);
        var initial = StarterInventory.ForClass(definition.ClassMask).Select(value =>
            new InitialInventoryItem(value.ContainerId, value.Slot, value.TemplateId, value.Quantity, value.BindFlags, value.Field58)).ToList();
        initial.Add(new(1, 5, definition.Weapon.Id, 1));
        var snapshot = new InventoryStore(target, items.GetItem).EnsureInitial(character.AccountId, character.Id,
            "native-concentrated-combat-current-catalog", [new(0, 30), new(1, 32, InventoryContainerKind.Equipment)], initial);
        Require(snapshot.Items.Any(value => value.ContainerId == 1 && value.Slot == 5 && value.TemplateId == definition.Weapon.Id),
            "Actual fixture inventory did not install the qualified main-hand instance.");
        Require(new CharacterLocationStore(target).Save(character.AccountId, character.Id,
            new(definition.Map, definition.Scene, 0, definition.Positions[index], DateTimeOffset.UtcNow.ToUnixTimeMilliseconds())),
            "Released fixture location did not accept the current collision-qualified combat position.");
    }

    private static Task WriteLiveCombatEvidence(string prefix) => Task.WhenAll(File.WriteAllTextAsync(
            Path.Combine(Evidence, "live-combat-" + prefix + "-receipts.json"), JsonSerializer.Serialize(combatReceipts.ToArray(), new JsonSerializerOptions { WriteIndented = true })),
        File.WriteAllTextAsync(Path.Combine(Evidence, "live-combat-" + prefix + "-health-observations.json"),
            JsonSerializer.Serialize(combatHealthObservations.ToArray(), new JsonSerializerOptions { WriteIndented = true })));

    private sealed partial class Role
    {
        private ScenePoint combatHome, combatMove;
        private uint combatTarget, combatTargetHp;
        private uint combatTargetMaxHp;
        private long nextCombatCast;
        private readonly HashSet<uint> observedCombatCasts = [];
        private readonly object combatHealthGate = new();
        private NativePacketObservation? combatHealthObservation;
        private byte[]? lastCombatHealthPacket;
        private string? combatHealthFailure;
        private bool combatTargetRemoved;
        private int combatTargetCastCount, combatTargetDirectHits;
        private LiveCombatReceipt? lastCombatPrimary;
        internal int LiveCombatSpawnCount { get; private set; }
        internal uint LiveCombatTarget => combatTarget;
        internal uint LiveCombatTargetHp => ReadLiveCombatHp();

        // The native read loop invokes observation predicates synchronously.
        // Returning false retains no frames and creates no consumer task. The
        // focused per-cast predicate also calls this idempotent tap before it
        // queues a result, so observer iteration order cannot stale its HP.
        private bool ObserveLiveCombatHealth(byte[] packet)
        {
            lock (combatHealthGate)
            {
                if (ReferenceEquals(lastCombatHealthPacket, packet)) return false;
                lastCombatHealthPacket = packet;
                if (Id(packet) == ActorStatePackets.PropertyDeltaMessage && packet.Length == 12
                    && BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(2, 4)) == combatTarget
                    && BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(6, 2)) == ActorStatePackets.CurrentHpProperty)
                {
                    var delta = BinaryPrimitives.ReadInt32LittleEndian(packet.AsSpan(8, 4));
                    var before = combatTargetHp; var next = (long)before + delta;
                    if (next < 0 || next > combatTargetMaxHp)
                        combatHealthFailure = $"Actual target HP observation exceeds its published baseline: actor={combatTarget}; before={combatTargetHp}; next={next}; max={combatTargetMaxHp}.";
                    else
                    {
                        combatTargetHp = checked((uint)next);
                        if (before > 0 && combatTargetHp == 0) ObserveMixedRewardDeath(combatTarget);
                        combatHealthObservations.Enqueue(new(Character.Id, combatTarget, delta, before, combatTargetHp, Stopwatch.GetTimestamp()));
                    }
                }
                else if (Id(packet) == SceneEntityPackets.RemoveMessage && packet.Length == 6
                    && BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(2, 4)) == combatTarget)
                    combatTargetRemoved = true;
                return false;
            }
        }

        private uint ReadLiveCombatHp()
        {
            lock (combatHealthGate)
            {
                Require(combatHealthFailure is null, combatHealthFailure ?? "Native combat health observation failed.");
                Require(!combatTargetRemoved || combatTargetHp == 0,
                    "The live independent combat target left published visibility while still alive.");
                return combatTargetHp;
            }
        }

        internal void StopLiveCombatObservation()
        {
            combatHealthObservation?.Dispose(); combatHealthObservation = null;
            lock (combatHealthGate) lastCombatHealthPacket = null;
        }

        internal async Task PrepareLiveCombat(LiveCombatDefinition definition, int index)
        {
            Require(zone is not null && map == definition.Map, "Combat role did not enter its actual qualified map.");
            StopLiveCombatObservation();
            combatHealthObservation = zone!.Observe(ObserveLiveCombatHealth, 1);
            combatHome = definition.Positions[index]; combatMove = definition.MovePositions[index];
            observedCombatCasts.Clear(); nextCombatCast = 0;
            await MoveCombatPoint(combatHome, "combat-setup", 0, requireArrival: true);
            await SpawnLiveCombatTarget(definition);
        }

        private async Task SpawnLiveCombatTarget(LiveCombatDefinition definition)
        {
            var started = Stopwatch.GetTimestamp(); var before = new ScenePoint(x, y);
            var diagnosticsGate = new object();
            var births = new List<(uint Actor, float X, float Y, long At)>();
            var removals = new List<(uint Actor, long At)>();
            var auxiliaries = new List<(string Text, long At)>();
            uint? expectedActor = null; string? auxiliary = null; var stage = "gm-request";
            using var observed = zone!.Observe(packet =>
            {
                if (Id(packet) == SceneEntityPackets.RemoveMessage && packet.Length == 6)
                {
                    lock (diagnosticsGate) removals.Add((BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(2)), Stopwatch.GetTimestamp()));
                    return false;
                }
                if (Id(packet) != SceneEntityPackets.SpawnMessage || packet.Length < 17
                    || BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(6, 2)) != definition.Monster.ClientId) return false;
                lock (diagnosticsGate) births.Add((BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(2)),
                    BitConverter.ToSingle(packet, 9), BitConverter.ToSingle(packet, 13), Stopwatch.GetTimestamp()));
                return true;
            }, 128);
            using var source = zone.Observe(packet =>
            {
                if (Id(packet) != GmChatPackets.ReplyMessage) return false;
                var text = System.Text.Encoding.UTF8.GetString(packet);
                if (!text.Contains("[GM] 场景目标ID：", StringComparison.Ordinal)) return false;
                lock (diagnosticsGate) auxiliaries.Add((text, Stopwatch.GetTimestamp()));
                return true;
            }, 8);
            NativeObservedPacket spawn;
            try
            {
                await Gm("gm spawn " + definition.Monster.ClientId + " 1");
                using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(30));
                stage = "gm-auxiliary";
                var sourceReply = await source.ReadAsync(deadline.Token);
                auxiliary = System.Text.Encoding.UTF8.GetString(sourceReply.Payload);
                var match = System.Text.RegularExpressions.Regex.Match(auxiliary, "场景目标ID：0x([0-9A-Fa-f]{8})");
                Require(match.Success, "Actual administrative birth lacks its precise returned actor identity.");
                expectedActor = uint.Parse(match.Groups[1].Value, NumberStyles.HexNumber, CultureInfo.InvariantCulture);
                stage = "exact-native-birth";
                do { spawn = await observed.ReadAsync(deadline.Token); }
                while (BinaryPrimitives.ReadUInt32LittleEndian(spawn.Payload.AsSpan(2, 4)) != expectedActor);
            }
            catch (Exception error) when (error is OperationCanceledException or TimeoutException)
            {
                lock (diagnosticsGate)
                {
                    var expectedBirthAt = births.Where(value => value.Actor == expectedActor).Select(value => value.At).DefaultIfEmpty(long.MaxValue).Min();
                    var removedBeforeBirth = expectedActor.HasValue && removals.Any(value => value.Actor == expectedActor
                        && value.At < expectedBirthAt);
                    mixedAssetReceipts.Enqueue(new { Kind = "spawn-timeout", Character = Character.Id, Template = definition.Monster.ClientId,
                        Stage = stage, ExpectedActor = expectedActor, ActualX = x, ActualY = y, PositionAtRequest = before,
                        OriginalGmAuxiliary = auxiliary, NativeRemoveBeforeBirth = removedBeforeBirth,
                        Milliseconds = Stopwatch.GetElapsedTime(started).TotalMilliseconds,
                        MatchingBirths = births.Select(value => new { value.Actor, value.X, value.Y,
                            Milliseconds = Stopwatch.GetElapsedTime(started, value.At).TotalMilliseconds }).ToArray(),
                        NativeRemovals = removals.Select(value => new { value.Actor,
                            Milliseconds = Stopwatch.GetElapsedTime(started, value.At).TotalMilliseconds }).ToArray(),
                        GmAuxiliaries = auxiliaries.Select(value => new { value.Text,
                            Milliseconds = Stopwatch.GetElapsedTime(started, value.At).TotalMilliseconds }).ToArray() });
                    throw new TimeoutException($"Actual native birth timed out: character={Character.Id}; template={definition.Monster.ClientId}; "
                        + $"stage={stage}; expectedActor={expectedActor?.ToString("X8", CultureInfo.InvariantCulture) ?? "unknown"}; "
                        + $"actual=({x},{y}); requestPosition={before}; auxiliary={auxiliary ?? "none"}; removedBeforeBirth={removedBeforeBirth}; "
                        + "matchingBirths=" + string.Join('|', births.Select(value =>
                            $"0x{value.Actor:X8}@({value.X},{value.Y})/{Stopwatch.GetElapsedTime(started, value.At).TotalMilliseconds:F1}ms"))
                        + "; nativeRemovals=" + string.Join('|', removals.Select(value =>
                            $"0x{value.Actor:X8}/{Stopwatch.GetElapsedTime(started, value.At).TotalMilliseconds:F1}ms")), error);
                }
            }
            // The authoritative source may have moved through an actual skill
            // or monster control. Bind by the returned birth identity, never a
            // stale fixture coordinate shared by other nearby actors.
            x = BitConverter.ToSingle(spawn.Payload, 9); y = BitConverter.ToSingle(spawn.Payload, 13);
            var reader = new PacketReader(spawn.Payload);
            _ = reader.U16(); var actor = reader.U32(); var biology = reader.U16(); _ = reader.Byte();
            _ = reader.Raw(20); _ = reader.Byte(); _ = reader.U32(); _ = reader.String();
            _ = reader.U16(); _ = reader.Raw(12); _ = reader.Raw(8); _ = reader.Raw(12); _ = reader.U16();
            var mask = reader.Raw(3);
            Require((mask[0] & 3) == 3, "Actual temporary biology spawn lacks its current/max HP baseline.");
            var hp = reader.U32(); var maxHp = reader.U32();
            Require(actor != 0 && actor != combatTarget && biology == definition.Monster.ClientId
                && hp == definition.Monster.TemplateMaxHp && hp == maxHp,
                "Actual GM setup did not publish a new complete current monster instance.");
            lock (combatHealthGate)
            {
                combatTarget = actor; combatTargetHp = hp; combatTargetMaxHp = maxHp;
                combatTargetRemoved = false; combatHealthFailure = null;
                combatTargetCastCount = 0; combatTargetDirectHits = 0; lastCombatPrimary = null;
                RegisterMixedRewardTarget(actor, definition.Reward);
                LiveCombatSpawnCount++;
            }
        }

        private async Task WaitLiveCombatCastWindow()
        {
            var wait = nextCombatCast - Stopwatch.GetTimestamp();
            if (wait > 0) await Task.Delay(TimeSpan.FromSeconds(wait / (double)Stopwatch.Frequency));
        }
        internal async Task PrepareLiveCombatPhase(LiveCombatDefinition definition)
        {
            await WaitLiveCombatCastWindow();
            if (ReadLiveCombatHp() == 0) await SpawnLiveCombatTarget(definition);
        }
        private sealed class LiveCombatTargetAlreadyDeadException : Exception { }

        private readonly SemaphoreSlim combatCastInput = new(1);
        internal async Task<LiveCombatReceipt> CastAndObserve(LiveCombatDefinition definition, string phase, int players,
            bool replaceDeadTarget = true)
        {
            await combatCastInput.WaitAsync();
            try { return await CastAndObserveCore(definition, phase, players, replaceDeadTarget); }
            finally { combatCastInput.Release(); }
        }

        private async Task<LiveCombatReceipt> CastAndObserveCore(LiveCombatDefinition definition, string phase, int players,
            bool replaceDeadTarget)
        {
            await WaitLiveCombatCastWindow();
            if (ReadLiveCombatHp() == 0)
            {
                if (!replaceDeadTarget) throw new LiveCombatTargetAlreadyDeadException();
                await SpawnLiveCombatTarget(definition);
            }
            var target = combatTarget; var beforeHp = ReadLiveCombatHp();
            using var observed = zone!.Observe(packet =>
            {
                ObserveLiveCombatHealth(packet);
                return IsLiveCombatFrame(packet, checked((uint)Character.Id), target, definition.SkillId);
            }, 128);
            var sentAt = Stopwatch.GetTimestamp();
            nextCombatCast = sentAt + checked((long)(definition.CastInterval.TotalSeconds * Stopwatch.Frequency));
            await zone.Send(new PacketWriter(CombatRequests.TargetedSkillMessage).U16(definition.SkillId).U32(target).U16(0).Build());
            using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(45));
            long startAt = 0, resultAt = 0, hpAt = 0; uint cast = 0; int? resultValue = null; uint resultFlags = 0; var hpDelta = 0;
            while (startAt == 0 || cast == 0 || resultValue is null || ((resultFlags & SkillResultPackets.MissPresentation) == 0 && hpDelta >= 0))
            {
                NativeObservedPacket received;
                try { received = await observed.ReadAsync(deadline.Token); }
                catch (OperationCanceledException error) when (deadline.IsCancellationRequested)
                {
                    throw new TimeoutException($"Native cast did not complete: character={Character.Id}; phase={phase}; skill={definition.SkillId}; target={target}; "
                        + $"startObserved={startAt != 0}; castId={cast}; result={resultValue}; hpWindowDelta={hpDelta}; beforeHp={beforeHp}; lastHp={ReadLiveCombatHp()}.", error);
                }
                var packet = received.Payload;
                if (received.ReceivedAt < sentAt) continue;
                switch (Id(packet))
                {
                    case RequestFailurePackets.FailureMessage:
                        throw new InvalidDataException($"Actual skill rejected: actor={Character.Id}; skill={definition.SkillId}; target={target}; request={CombatRequests.TargetedSkillMessage}; nativeContext={BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(6, 4))}.");
                    case SkillCastPackets.StartMessage:
                        Require(packet.Length == 14, "Native targeted skill start/refusal has an unexpected current layout.");
                        if (packet[12] == 0)
                        {
                            // A real monster can float/stun/knock back this god
                            // mode role. Keep the refused input as its own
                            // measurement; it is never a cast or damage success.
                            // Log analysis must still qualify the actual reason.
                            var refusedMs = Stopwatch.GetElapsedTime(sentAt, received.ReceivedAt).TotalMilliseconds;
                            samples.Enqueue(new(players, phase, Character.Id, "skill-refused", refusedMs));
                            mixedAssetReceipts.Enqueue(new { Kind = "skill-refused", Character = Character.Id,
                                Phase = phase, Target = target, Skill = definition.SkillId,
                                Frame = Convert.ToHexString(packet), Milliseconds = refusedMs });
                            return new(phase, Character.Id, target, 0, definition.SkillId, 0, 0, "refused",
                                beforeHp, ReadLiveCombatHp(), refusedMs, refusedMs, null);
                        }
                        startAt = startAt == 0 ? received.ReceivedAt : startAt; break;
                    case SkillCastPackets.ActionMessage:
                        cast = BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(2, 4)); break;
                    case SkillCastPackets.CancellationMessage:
                        // S63186 has actor/skill but no cast ID. Each role has
                        // one cast in flight; accept it only after this exact
                        // request received its own start and action identity.
                        if (startAt == 0 || cast == 0) break;
                        Require(observedCombatCasts.Add(cast), "A cancelled native action reused a completed cast identity.");
                        var cancelledMs = Stopwatch.GetElapsedTime(sentAt, received.ReceivedAt).TotalMilliseconds;
                        var cancelledStartMs = Stopwatch.GetElapsedTime(sentAt, startAt).TotalMilliseconds;
                        nextCombatCast = Math.Max(nextCombatCast,
                            startAt + checked((long)(definition.CastInterval.TotalSeconds * Stopwatch.Frequency)));
                        combatTargetCastCount++;
                        samples.Enqueue(new(players, phase, Character.Id, "skill-start", cancelledStartMs));
                        samples.Enqueue(new(players, phase, Character.Id, "skill-cancelled", cancelledMs));
                        mixedAssetReceipts.Enqueue(new { Kind = "skill-cancelled", Character = Character.Id,
                            Phase = phase, Target = target, Skill = definition.SkillId, CastId = cast,
                            StartObserved = true, Frame = Convert.ToHexString(packet),
                            NativeReason = packet[8], StartMilliseconds = cancelledStartMs, Milliseconds = cancelledMs });
                        // Exact Map fault logs must distinguish lawful control
                        // from a failed proposal. Cancellation is never damage.
                        return new(phase, Character.Id, target, cast, definition.SkillId, 0,
                            checked((int)((long)ReadLiveCombatHp() - beforeHp)), "cancelled",
                            beforeHp, ReadLiveCombatHp(), cancelledStartMs, cancelledMs, null)
                            { ObservedWindowHpDelta = hpDelta };
                    case SkillResultPackets.Message:
                        resultValue = BinaryPrimitives.ReadInt32LittleEndian(packet.AsSpan(12, 4));
                        resultFlags = BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(16, 4)); resultAt = received.ReceivedAt; break;
                    case ActorStatePackets.PropertyDeltaMessage:
                        hpDelta = checked(hpDelta + BinaryPrimitives.ReadInt32LittleEndian(packet.AsSpan(8, 4)));
                        if (hpDelta < 0 && hpAt == 0) hpAt = received.ReceivedAt; break;
                }
            }
            var miss = (resultFlags & SkillResultPackets.MissPresentation) != 0;
            Require(observedCombatCasts.Add(cast), "A native skill action reused an already completed cast identity in the same scene lease.");
            Require(miss ? resultValue == 0 : resultValue > 0 && hpDelta < 0
                && (resultFlags & SkillResultPackets.HitPresentation) != 0 && (resultFlags & SkillResultPackets.HealingPresentation) == 0,
                "A native skill presentation was not backed by its real HP loss, or a miss was incorrectly counted as damage.");
            var afterHp = ReadLiveCombatHp();
            var receipt = new LiveCombatReceipt(phase, Character.Id, target, cast, definition.SkillId, resultValue!.Value,
                checked((int)((long)afterHp - beforeHp)), miss ? "miss" : "damage", beforeHp, afterHp,
                Stopwatch.GetElapsedTime(sentAt, startAt).TotalMilliseconds,
                Stopwatch.GetElapsedTime(sentAt, resultAt).TotalMilliseconds,
                hpAt == 0 ? null : Stopwatch.GetElapsedTime(sentAt, hpAt).TotalMilliseconds)
                { ObservedWindowHpDelta = hpDelta };
            // The server starts cooldown at actual admission, which can follow
            // socket send after qualification/asset work. Do not turn measured
            // admission latency into an accidental early repeat request.
            nextCombatCast = Math.Max(nextCombatCast,
                startAt + checked((long)(definition.CastInterval.TotalSeconds * Stopwatch.Frequency)));
            combatTargetCastCount++; if (!miss) combatTargetDirectHits++;
            lastCombatPrimary = receipt;
            combatReceipts.Enqueue(receipt);
            samples.Enqueue(new(players, phase, Character.Id, "skill-start", receipt.StartMilliseconds));
            samples.Enqueue(new(players, phase, Character.Id, miss ? "skill-miss" : "skill-damage", receipt.ResultMilliseconds));
            if (!miss && receipt.HpMilliseconds is { } hpMs) samples.Enqueue(new(players, phase, Character.Id, "skill-hp", hpMs));
            return receipt;
        }

        internal async Task<LiveCombatKillReceipt> KillLiveCombatTarget(LiveCombatDefinition definition, string phase, int players)
        {
            var target = combatTarget;
            for (var attempt = 0; attempt < 64 && ReadLiveCombatHp() > 0; attempt++)
            {
                await WaitLiveCombatCastWindow();
                if (ReadLiveCombatHp() == 0) break;
                try { await CastAndObserve(definition, phase, players, replaceDeadTarget: false); }
                catch (LiveCombatTargetAlreadyDeadException) { break; }
            }
            var hp = ReadLiveCombatHp();
            Require(combatTarget == target && hp == 0 && combatTargetDirectHits > 0,
                "Actual native skills did not kill their original independent target within 64 casts.");
            return new(target, hp, combatTargetCastCount, combatTargetDirectHits, lastCombatPrimary);
        }

        internal Task MoveForCombat(string phase, int players)
            => MoveCombatPoint(Math.Abs(x - combatHome.X) < .01f && Math.Abs(y - combatHome.Y) < .01f ? combatMove : combatHome, phase, players);

        private readonly SemaphoreSlim combatMovementInput = new(1);
        private readonly ConcurrentDictionary<string, int> combatMovementSuccesses = new(StringComparer.Ordinal);
        internal bool HasLiveCombatMovement(string phase) => combatMovementSuccesses.GetValueOrDefault(phase) > 0;

        private async Task MoveCombatPoint(ScenePoint point, string phase, int players,
            bool requireArrival = false, CancellationToken cancellation = default)
        {
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
            deadline.CancelAfter(TimeSpan.FromSeconds(45));
            await combatMovementInput.WaitAsync(deadline.Token);
            try
            {
                // Only one explicit movement input for this role is in flight.
                // A refused control/collision acknowledgement is a real result,
                // not a queue delay or permission to claim the requested point.
                var attempt = 0;
                while (true)
                {
                    attempt++;
                    using var observed = zone!.Observe(packet => Id(packet) == MovementPackets.PositionAcknowledgementMessage
                        && packet.Length == 14 && BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(2, 4)) == Character.Id, 8);
                    var before = new ScenePoint(x, y); var sentAt = Stopwatch.GetTimestamp();
                    await zone.Send(new PacketWriter(MovementRequests.MoveMessage).U32(BitConverter.SingleToUInt32Bits(point.X))
                        .U32(BitConverter.SingleToUInt32Bits(point.Y)).U32(BitConverter.SingleToUInt32Bits(point.X))
                        .U32(BitConverter.SingleToUInt32Bits(point.Y)).U16(0).U16(0).U16(0).U32(0).Build());
                    var reply = await observed.ReadAsync(deadline.Token);
                    var actual = new ScenePoint(BitConverter.ToSingle(reply.Payload, 6), BitConverter.ToSingle(reply.Payload, 10));
                    Require(float.IsFinite(actual.X) && float.IsFinite(actual.Y),
                        $"Native movement returned invalid actual coordinates: actor={Character.Id}; actual={actual}.");
                    x = actual.X; y = actual.Y;
                    var arrived = Math.Abs(actual.X - point.X) < .01f && Math.Abs(actual.Y - point.Y) < .01f;
                    var elapsed = Stopwatch.GetElapsedTime(sentAt, reply.ReceivedAt).TotalMilliseconds;
                    if (players > 0)
                    {
                        samples.Enqueue(new(players, phase, Character.Id, arrived ? "combat-move" : "combat-move-refused", elapsed));
                        if (arrived && (Math.Abs(before.X - actual.X) >= .01f || Math.Abs(before.Y - actual.Y) >= .01f))
                            combatMovementSuccesses.AddOrUpdate(phase, 1, (_, count) => checked(count + 1));
                    }
                    mixedAssetReceipts.Enqueue(new { Kind = arrived ? "movement-accepted" : "movement-refused",
                        Phase = phase, Character = Character.Id, Players = players, Attempt = attempt,
                        Requested = point, Actual = actual, Before = before, Milliseconds = elapsed });
                    if (arrived || !requireArrival) return;
                    // Setup/pickup require a real reached point. A new input
                    // after an explicit refusal gets its own timestamp/sample;
                    // this wait and preceding refusals never inflate success RTT.
                    await Task.Delay(TimeSpan.FromMilliseconds(200), deadline.Token);
                }
            }
            finally { combatMovementInput.Release(); }
        }
    }

    private static bool IsLiveCombatFrame(byte[] packet, uint actor, uint target, ushort skill)
    {
        var id = Id(packet);
        if (id == RequestFailurePackets.FailureMessage) return packet.Length == 10
            && BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(2, 4)) == CombatRequests.TargetedSkillMessage;
        if (id == SkillCastPackets.StartMessage) return packet.Length >= 4 && BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(2, 2)) == skill;
        if (id == SkillCastPackets.ActionMessage) return packet.Length >= 12
            && BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(6, 4)) == target
            && BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(10, 2)) == skill;
        if (id == SkillCastPackets.CancellationMessage) return packet.Length == 9
            && BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(2, 4)) == actor
            && BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(6, 2)) == skill;
        if (id == SkillResultPackets.Message) return packet.Length == 26
            && BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(2, 2)) == skill
            && BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(4, 4)) == target
            && BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(8, 4)) == actor;
        return id == ActorStatePackets.PropertyDeltaMessage && packet.Length == 12
            && BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(2, 4)) == target
            && BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(6, 2)) == ActorStatePackets.CurrentHpProperty;
    }
}
