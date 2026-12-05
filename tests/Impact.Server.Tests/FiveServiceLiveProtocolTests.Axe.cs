using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Impact.Server.Domain;
using Impact.Server.Persistence;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Protocol;

internal static partial class FiveServiceLiveProtocolTests
{
    // Explicit opt-in live protocol diagnostic. It never starts/stops a host.
    internal static async Task AxeDummy()
    {
        var evidence = Path.GetFullPath("work/logs/20261017/axe-dummy-" + DateTime.UtcNow.ToString("HHmmss"));
        Directory.CreateDirectory(evidence);
        await using var fixture = await DevelopmentDatabaseTestFixture.CreateAsync("axe-dummy");
        var path = ClientResourceIdentity.DatabasePath(Directory.GetCurrentDirectory());
        var resources = new ClientResourceCatalog(path, ClientResourceIdentity.GameSha256, ClientResourceIdentity.PackageIndexSha256);
        var data = new ClientDataCatalog(path, ClientResourceIdentity.GameSha256, ClientResourceIdentity.PackageIndexSha256);
        var skills = new ClientSkillCatalog(resources);
        var items = new ClientItemCatalog(data, resources);
        var requested = Environment.GetEnvironmentVariable("HXSY_AXE_SKILLS")?.Split(',').Select(ushort.Parse).ToHashSet();
        var strict = Environment.GetEnvironmentVariable("HXSY_AXE_STRICT") == "1";
        var comboOnly = Environment.GetEnvironmentVariable("HXSY_AXE_COMBO_ONLY") == "1";
        var rounds = int.TryParse(Environment.GetEnvironmentVariable("HXSY_AXE_ROUNDS"), out var requestedRounds) ? requestedRounds : 2;
        Require(rounds is >= 1 and <= 3, "Axe probe rounds must be 1..3.");
        var branch = short.TryParse(Environment.GetEnvironmentVariable("HXSY_AXE_EXPERT_BRANCH"), out var requestedBranch) ? requestedBranch : (short)-1;
        Require(branch is >= -1 and <= 1, "Axe expert branch must be -1..1.");
        var expertLevel = ushort.TryParse(Environment.GetEnvironmentVariable("HXSY_AXE_EXPERT_LEVEL"), out var requestedExpertLevel) ? requestedExpertLevel : (ushort)60;
        Require(expertLevel is >= 1 and <= 89, "Axe expert fixture level must be 1..89.");
        var account = fixture.AccountName("axe");
        var password = Convert.ToHexString(RandomNumberGenerator.GetBytes(20));
        using var registered = await http.PostAsJsonAsync("/api/accounts/register", new { account, password });
        Require(registered.IsSuccessStatusCode, "Axe fixture registration failed: HTTP " + (int)registered.StatusCode);
        var accountId = new CharacterStore(fixture.Target).GetOrCreateLocalAccount(LocalAccountStore.LegacyLogin(account));
        fixture.RecordAccount(accountId, account);
        var character = fixture.CreateCharacter(accountId, 0, "axe", 4);
        var progress = new CharacterProgressStore(fixture.Target);
        progress.GetOrCreate(character);
        var inventory = new InventoryStore(fixture.Target, items.GetItem);
        var definitions = skills.Definitions.Where(s => s.ClassMask == 4).ToArray();
        var initial = new List<InitialInventoryItem> { new(1, 5, 10002, 1) };
        foreach (var cost in definitions.Select(s => uint.TryParse(s.Source!.RawFields[35], out var id) ? id : 0).Where(id => id != 0).Distinct())
            initial.Add(new(0, checked((ushort)initial.Count), cost, 10));
        inventory.EnsureInitial(accountId, character.Id, "live-axe-dummy", [new(0, 30), new(1, 32, InventoryContainerKind.Equipment)], initial);
        var experience = new CharacterExperienceStore(new(resources), new(resources, items.GetItem, new(resources)));
        using (var db = BusinessDatabase.Open(fixture.Target))
        using (var tx = db.BeginTransaction())
        {
            experience.SetLevelInTransaction(db, tx, character.Id, 85);
            if (branch >= 0)
            {
                var state = new WeaponExpertState(branch, new Dictionary<uint, IReadOnlyList<WeaponExpertBranch>>
                {
                    [4] = new[] { WeaponExpertBranch.Initial with { Level = expertLevel }, WeaponExpertBranch.Initial with { Level = expertLevel } }
                }, 0);
                var proposed = progress.GetOrCreate(db, tx, character) with { WeaponExpert = state };
                new ClientWeaponExpertEffectCatalog(resources).RequireLearnable(proposed);
                CharacterProfilePersistence.Patch(db, tx, character.Id, new Dictionary<string, object?> { [nameof(CharacterInitialProfile.WeaponExpert)] = state });
            }
            tx.Commit();
        }
        var profile = progress.GetOrCreate(character);
        if (ushort.TryParse(Environment.GetEnvironmentVariable("HXSY_AXE_MAP"), out var destination))
        {
            var scene = resources.GetSceneForMap(destination) ?? throw new InvalidDataException("Axe diagnostic map is missing.");
            var entry = new ClientSceneEntryCatalog(resources).Resolve(destination, scene);
            Require(new CharacterLocationStore(fixture.Target).Save(accountId, character.Id,
                new(destination, scene, 0, entry.Position, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds())), "Axe fixture location was rejected.");
        }
        var planned = skills.GetLevelAbilities(profile).ToDictionary(v => v.SkillId, v => (ushort)v.RawValue);
        var expert = new ClientWeaponExpertEffectCatalog(resources).Project(profile, new PlayerAttributeFactory(1, PlayerAttributeMacroFactory.QualifiedDefinitions));
        var roadSources = new ClientAdventureRoadEffectCatalog(resources).Project(profile,
            new PlayerAttributeFactory(1, PlayerAttributeMacroFactory.QualifiedDefinitions));
        var passiveEffects = roadSources.ActiveSources.Concat(expert.Sources).SelectMany(source => source.Contributions)
            .Select(row => row.EffectId).ToHashSet();
        await File.WriteAllTextAsync(Path.Combine(evidence, "setup.json"), JsonSerializer.Serialize(new
        {
            Character = character.Id, Level = profile.Level, Class = character.ClassId, Weapon = 10002, Dummy = 47941, Branch = branch, ExpertLevel = expertLevel,
            ExpertGrantedSkills = expert.GrantedSkills, ExpertSwaps = expert.SwappedSkills, InitialItems = initial,
            ClientResourceIdentity.GameSha256, ClientResourceIdentity.PackageIndexSha256,
            SpellSource = resources.GetSourceInfo("C_Spell.ini"), PlannedRegistrations = planned,
            Definitions = definitions.Select(s => new { s.SkillId, s.Name, s.Kind, s.Flags, s.MainRequiredLevel, s.Targeting })
        }, new JsonSerializerOptions { WriteIndented = true }));
        var role = new Role(character, account, password);
        var frames = new ConcurrentQueue<object>();
        var learned = new ConcurrentDictionary<ushort, ushort>();
        var receipts = new List<object>();
        NativePacketObservation? capture = null;
        role.onZoneOpened = wire => capture = wire.Observe(packet =>
        {
            var id = Id(packet);
            if (id == InventoryPackets.EquipmentStateMessage)
            {
                // Fixture owns the complete equipment snapshot, including variable item records.
                // The fixed tail is 16 bytes; qualify the unique known-skill vector before it.
                var candidates = new List<Dictionary<ushort, ushort>>();
                for (var count = 1; count <= 256; count++)
                {
                    var offset = packet.Length - 16 - count * 3 - 2;
                    if (offset < 3) break;
                    if (BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(offset)) != count) continue;
                    var values = new Dictionary<ushort, ushort>();
                    for (var index = 0; index < count; index++)
                    {
                        var key = BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(offset + 2 + index * 3));
                        var value = packet[offset + 4 + index * 3];
                        if (key == 0 || value == 0 || resources.GetByClientId("C_Spell.ini", key).Count != 1 || !values.TryAdd(key, value)) break;
                    }
                    if (values.Count == count) candidates.Add(values);
                }
                Require(candidates.Count == 1, "Axe initial learned vector is ambiguous.");
                foreach (var value in candidates[0]) learned[value.Key] = value.Value;
            }
            if (id == PlayerSkillRegistrationPackets.Message && packet.Length == 12)
                learned[BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(2))] = BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(6));
            if (id == PlayerSkillRegistrationPackets.ValuesMessage)
            {
                var reader = new PacketReader(packet); _ = reader.U16(); var count = reader.U16();
                for (var index = 0; index < count; index++) learned[reader.U16()] = reader.U16();
                reader.End();
            }
            if (id == PlayerSkillRegistrationPackets.ReplacementMessage)
            {
                var previous = BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(2));
                var next = BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(4));
                learned.TryRemove(previous, out _); learned[next] = BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(10));
            }
            if (id is 40994 or 16863 or 42606 or 63186 or 8941 or 219 or 41655 or 61419 or 49406 or 23181 or 23855
                or 37227 or 45144 or 53742 or 28336 or 47988 or 65238 or 17501 or 28356 or 4480 or 59414
                || id == RequestFailurePackets.FailureMessage)
                frames.Enqueue(new { Utc = DateTimeOffset.UtcNow, Id = id, Hex = Convert.ToHexString(packet) });
            return false;
        }, 1);
        try
        {
            await role.Connect();
            Console.WriteLine($"AXE live role={character.Id}; level={profile.Level}; evidence={evidence}; registered={string.Join(',', learned.Keys.Order())}");
            if (comboOnly)
            {
                Require(strict && passiveEffects.Contains(50370)
                    && new ushort[] { 51503, 51501 }.All(skill => learned.TryGetValue(skill, out var value) && value > 0),
                    "Axe combo requires strict mode, its real50370 main-weapon source and native51503/51501 grants.");
                receipts.Add(await role.ProbeAxeCombo(resources, skills.GetByClientId(51503)!, skills.GetByClientId(51501)!));
                role.lastAxeReceipt = null;
                return;
            }
            var basic = definitions.Where(s => requested is not null ? requested.Contains(s.SkillId)
                : s.Kind == 2 && s.MainRequiredLevel > 0 && (s.Flags & 0x2000000020UL) == 0)
                .Select(s => requested is null && expert.SwappedSkills.TryGetValue(s.SkillId, out var replacement)
                    ? skills.GetByClientId(replacement)! : s)
                .Concat(requested is null ? expert.GrantedSkills.Select(skills.GetByClientId).OfType<PlayerSkillDefinition>()
                    .Where(s => s.ClassMask == 4 && s.Kind is 2 or 18) : [])
                .DistinctBy(s => s.SkillId).OrderBy(s => s.SkillId).ToArray();
            Require(basic.Length != 0, "No Axe skills were selected.");
            if (strict)
            {
                Require(requested is null || requested.SetEquals(basic.Select(s => s.SkillId)), "A strict Axe requested skill has no current definition.");
                Require(basic.All(s => learned.TryGetValue(s.SkillId, out var value) && value > 0),
                    "Strict Axe positives require actual native grants: " + string.Join(',', basic.Where(s => !learned.TryGetValue(s.SkillId, out var value) || value == 0).Select(s => s.SkillId)));
            }
            for (var round = 1; round <= rounds; round++)
            foreach (var skill in basic)
            {
                await role.ProbeAxeSkill(skill, round, strict, CurrentProbeRootIds(resources, profile, skill),
                    skill.SkillId == 51511 && passiveEffects.Contains(50370) && passiveEffects.Contains(50778));
                receipts.Add(role.lastAxeReceipt!); role.lastAxeReceipt = null;
                await File.WriteAllTextAsync(Path.Combine(evidence, "receipts.json"), JsonSerializer.Serialize(receipts, new JsonSerializerOptions { WriteIndented = true }));
            }
            await File.WriteAllTextAsync(Path.Combine(evidence, "registrations.json"), JsonSerializer.Serialize(learned.OrderBy(p => p.Key)));
        }
        finally
        {
            if (role.lastAxeReceipt is not null) receipts.Add(role.lastAxeReceipt);
            await File.WriteAllTextAsync(Path.Combine(evidence, "receipts.json"), JsonSerializer.Serialize(receipts, new JsonSerializerOptions { WriteIndented = true }));
            await File.WriteAllTextAsync(Path.Combine(evidence, "registrations.json"), JsonSerializer.Serialize(learned.OrderBy(p => p.Key)));
            capture?.Dispose();
            await File.WriteAllTextAsync(Path.Combine(evidence, "frames.json"), JsonSerializer.Serialize(frames, new JsonSerializerOptions { WriteIndented = true }));
            await role.Close();
            await WaitReleased(fixture.Target, character);
            Console.WriteLine("AXE capture and released fixture cleanup: " + evidence);
        }
    }

    private static bool NativeProbeHasDirectDamage(PlayerSkillDefinition skill)
        => new[] { 55, 56, 57, 58 }.Any(index => decimal.TryParse(skill.Source!.RawFields[index],
            NumberStyles.Float, CultureInfo.InvariantCulture, out var value) && value != 0);

    private static bool NativeProbeHasBuff(IEnumerable<byte[]> frames, uint owner, uint effect)
        => frames.Any(p => Id(p) == BuffPackets.AddMessage && p.Length >= 17
            && BinaryPrimitives.ReadUInt32LittleEndian(p.AsSpan(2)) == owner
            && BinaryPrimitives.ReadUInt32LittleEndian(p.AsSpan(6)) == effect);

    private static bool NativeProbeHasPrimary(IEnumerable<byte[]> frames, ushort skill, uint source, uint target, bool miss = false)
        => frames.Any(p => Id(p) == SkillResultPackets.Message && p.Length >= 20
            && BinaryPrimitives.ReadUInt16LittleEndian(p.AsSpan(2)) == skill
            && BinaryPrimitives.ReadUInt32LittleEndian(p.AsSpan(8)) == source
            && BinaryPrimitives.ReadUInt32LittleEndian(p.AsSpan(4)) == target
            && (miss ? (BinaryPrimitives.ReadUInt32LittleEndian(p.AsSpan(16)) & SkillResultPackets.MissPresentation) != 0
                : BinaryPrimitives.ReadInt32LittleEndian(p.AsSpan(12)) > 0));

    private static long NativeProbeHpDelta(IEnumerable<byte[]> frames, uint target)
    {
        long delta = 0;
        foreach (var packet in frames)
        {
            if (Id(packet) == ActorStatePackets.PropertyDeltaMessage && packet.Length == 12
                && BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(2)) == target
                && BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(6)) == ActorStatePackets.CurrentHpProperty)
                delta += BinaryPrimitives.ReadInt32LittleEndian(packet.AsSpan(8));
            else if (Id(packet) == MeleeAttributeResultPackets.Message)
            {
                var result = MeleeAttributeResultPackets.Parse(packet[2..]);
                if (result.TargetActorId == target && result.AttributeKey == ActorStatePackets.CurrentHpProperty)
                    delta += result.RawValues.Sum(value => (long)value);
            }
        }
        return delta;
    }

    private static uint[] NativeProbeDamageSources(IEnumerable<byte[]> frames, uint target)
    {
        var sources = new HashSet<uint>();
        foreach (var packet in frames)
        {
            if (Id(packet) == SkillResultPackets.Message && packet.Length >= 20
                && BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(4)) == target
                && BinaryPrimitives.ReadInt32LittleEndian(packet.AsSpan(12)) > 0)
                sources.Add(BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(8)));
            else if (Id(packet) == OrdinaryMeleePackets.Message && packet.Length >= 20
                && BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(6)) == target
                && BinaryPrimitives.ReadInt32LittleEndian(packet.AsSpan(10)) > 0
                && (BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(14)) & (8 | 0x200)) == 0)
                sources.Add(BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(2)));
            else if (Id(packet) == MeleeAttributeResultPackets.Message)
            {
                var result = MeleeAttributeResultPackets.Parse(packet[2..]);
                if (result.TargetActorId == target && result.AttributeKey == ActorStatePackets.CurrentHpProperty
                    && result.RawValues.Any(value => value < 0)) sources.Add(result.SourceActorId);
            }
        }
        return sources.ToArray();
    }

    private static uint[] CurrentProbeRootIds(ClientResourceCatalog resources, CharacterInitialProfile profile, PlayerSkillDefinition skill)
    {
        var factory = new PlayerAttributeFactory(1, PlayerAttributeMacroFactory.QualifiedDefinitions);
        var road = new ClientAdventureRoadEffectCatalog(resources).Project(profile, factory);
        var expert = new ClientWeaponExpertEffectCatalog(resources).Project(profile, factory);
        factory.ApplyBatch(road.ActiveSources.Concat(expert.Sources));
        var replacements = factory.ReadSnapshot(DateTimeOffset.UnixEpoch).Skills.EffectReplacements;
        if (ushort.TryParse(skill.Source!.RawFields[74], NumberStyles.None, CultureInfo.InvariantCulture, out var group)
            && replacements.TryGetValue(group, out var replacement)) return [replacement];
        return skill.Source.RawFields[62].Split(';', StringSplitOptions.RemoveEmptyEntries).Select(value => uint.Parse(value, CultureInfo.InvariantCulture)).ToArray();
    }

    private sealed record NativeAxeImpactChild(ushort Skill, string RawLink, ushort MaximumImpactCentersCandidate);
    private static NativeAxeImpactChild? CurrentAxeImpactChild(PlayerSkillDefinition parent)
    {
        if (parent.SkillId is not (52873 or 52874 or 52875)) return null;
        var raw = parent.Source!.RawFields[52];
        var tokens = raw.Split('$');
        Require(tokens.Length == 3 && ushort.TryParse(tokens[0], out _) && ushort.TryParse(tokens[1], out var maximum)
            && maximum > 0 && tokens[2] == "0", "Axe current original53 impact generator is malformed: " + raw);
        var resources = new ClientResourceCatalog(ClientResourceIdentity.DatabasePath(Directory.GetCurrentDirectory()),
            ClientResourceIdentity.GameSha256, ClientResourceIdentity.PackageIndexSha256);
        var child = new ClientTargetedSkillCatalog(resources).GetTriggered(ushort.Parse(tokens[0], CultureInfo.InvariantCulture), 1, out var reason);
        Require(child is { TargetMode: 4, AreaShapeMode: 9, Damage.Attribute: >= 0 and <= 6, AreaShapeExtent: > 0 },
            "Axe current linked child has no qualified impact-area shape: " + reason);
        return new(child!.SkillId, raw, ushort.Parse(tokens[1], CultureInfo.InvariantCulture));
    }

    private sealed partial class Role
    {
        internal async Task SeparateNativeProbeTarget(byte[] spawn, string stage)
        {
            var resources = new ClientResourceCatalog(ClientResourceIdentity.DatabasePath(Directory.GetCurrentDirectory()),
                ClientResourceIdentity.GameSha256, ClientResourceIdentity.PackageIndexSha256);
            var collision = new ClientSceneCatalog(resources.DatabasePath, resources.GameSha256, resources.PackageIndexSha256)
                .GetMap(map)?.Collision ?? throw new InvalidDataException("Native strict probe requires the actual map collision.");
            var home = new ScenePoint(x, y);
            var target = new ScenePoint(BitConverter.ToSingle(spawn, 9), BitConverter.ToSingle(spawn, 13));
            var next = new[] { new ScenePoint(target.X - 2, target.Y), new ScenePoint(target.X + 2, target.Y),
                new ScenePoint(target.X, target.Y - 2), new ScenePoint(target.X, target.Y + 2) }
                .First(p => !collision.IsBlocked(p) && collision.ClipMove(home, p).Position == p);
            await MoveCombatPoint(next, stage, 0, requireArrival: true);
        }
        internal Action<Native>? onZoneOpened;
        internal object? lastAxeReceipt;
        internal async Task<object> ProbeAxeSkill(PlayerSkillDefinition skill, int round, bool strict = false, uint[]? expectedRoots = null,
            bool expectStormField = false)
        {
            using var born = zone!.Observe(p => Id(p) == GmChatPackets.ReplyMessage && Encoding.UTF8.GetString(p).Contains("场景目标ID：", StringComparison.Ordinal), 8);
            using var visible = zone.Observe(p => Id(p) == SceneEntityPackets.SpawnMessage && p.Length >= 17
                && BinaryPrimitives.ReadUInt16LittleEndian(p.AsSpan(6)) == 47941, 32);
            await Gm("gm spawn 47941 1");
            using var spawnDeadline = new CancellationTokenSource(TimeSpan.FromSeconds(15));
            var reply = await born.ReadAsync(spawnDeadline.Token);
            var match = System.Text.RegularExpressions.Regex.Match(Encoding.UTF8.GetString(reply.Payload), "场景目标ID：0x([0-9A-Fa-f]{8})");
            Require(match.Success, "Dummy exact actor identity is missing.");
            var target = uint.Parse(match.Groups[1].Value, NumberStyles.HexNumber);
            byte[] spawn;
            do { spawn = (await visible.ReadAsync(spawnDeadline.Token)).Payload; }
            while (BinaryPrimitives.ReadUInt32LittleEndian(spawn.AsSpan(2)) != target);
            if (strict) await SeparateNativeProbeTarget(spawn, "axe-target-separation");
            // Spawn is at the current role position; preserve its native position for diagnostics.
            await zone.Send(new PacketWriter(TargetSelectionRequests.SelectionMessage).U32(target).Build());
            await WaitNativeProbeCooldown(skill);
            var observations = new ConcurrentQueue<(long At, byte[] Packet)>();
            using var watch = zone.Observe(p =>
            {
                if (Id(p) is 40994 or 16863 or 42606 or 63186 or 8941 or 219 or 23181 or 23855 or 45144 or 53742 or 28336 or 37227 or 17501 or 28356
                    || Id(p) == RequestFailurePackets.FailureMessage)
                    observations.Enqueue((Stopwatch.GetTimestamp(), p));
                if (Id(p) == RequestFailurePackets.FailureMessage) zone.AcknowledgeExpectedFailure(p);
                return false;
            }, 1);
            var mode = skill.Targeting?.TargetMode ?? 0;
            var opcode = mode == 4 ? CombatRequests.TargetedSkillMessage : CombatRequests.CenteredSkillMessage;
            var packet = mode == 4
                ? new PacketWriter(opcode).U16(skill.SkillId).U32(target).U16(0).Build()
                : new PacketWriter(opcode).U16(skill.SkillId).U32(0).U16(0).Build();
            var started = Stopwatch.GetTimestamp();
            var attempts = 0;
            var attemptEvidence = new List<object>();
            var expectedImpact = CurrentAxeImpactChild(skill);
            while (true)
            {
                if (attempts != 0) await WaitNativeProbeCooldown(skill);
                var attemptStarted = Stopwatch.GetTimestamp();
                attempts++;
                await zone.Send(packet);
                // Retain complete periodic-root/DOT/field observation. A long
                // cooldown is waited only before a repeat of this native group.
                await Task.Delay(TimeSpan.FromMilliseconds(8500));
                var attemptEnd = Stopwatch.GetTimestamp();
                var attemptFrames = observations.Where(frame => frame.At >= attemptStarted && frame.At <= attemptEnd)
                    .Select(frame => frame.Packet).ToArray();
                var attemptStarts = attemptFrames.Where(frame => Id(frame) == SkillCastPackets.StartMessage && frame.Length == 14
                    && BinaryPrimitives.ReadUInt16LittleEndian(frame.AsSpan(2)) == skill.SkillId).ToArray();
                var attemptFailures = attemptFrames.Count(frame => Id(frame) == RequestFailurePackets.FailureMessage);
                var attemptCancelled = attemptFrames.Count(frame => Id(frame) == SkillCastPackets.CancellationMessage && frame.Length == 9
                    && BinaryPrimitives.ReadUInt32LittleEndian(frame.AsSpan(2)) == Character.Id
                    && BinaryPrimitives.ReadUInt16LittleEndian(frame.AsSpan(6)) == skill.SkillId && frame[8] != 10);
                var attemptAccepted = attemptStarts.Any(frame => frame[12] != 0);
                var attemptRejected = attemptStarts.Any(frame => frame[12] == 0);
                var primaryMiss = strict && (mode is 0 or 4) && NativeProbeHasDirectDamage(skill) && attempts < 3
                    && WhipPrimaryMissCanRetry(skill.SkillId, checked((uint)Character.Id), [target],
                        attemptFrames.Select(frame => WhipReadDamage(frame)).OfType<WhipWireResult>(), attemptAccepted,
                        attemptRejected, attemptFailures, attemptCancelled);
                var childMiss = strict && expectedImpact is not null && attempts < 3
                    && NativeProbeHasPrimary(attemptFrames, skill.SkillId, checked((uint)Character.Id), target)
                    && WhipPrimaryMissCanRetry(expectedImpact.Skill, checked((uint)Character.Id), [target],
                        attemptFrames.Select(frame => WhipReadDamage(frame)).OfType<WhipWireResult>(), attemptAccepted,
                        attemptRejected, attemptFailures, attemptCancelled);
                attemptEvidence.Add(new { Attempt = attempts,
                    FromMilliseconds = Stopwatch.GetElapsedTime(started, attemptStarted).TotalMilliseconds,
                    ToMilliseconds = Stopwatch.GetElapsedTime(started, attemptEnd).TotalMilliseconds,
                    Accepted = attemptAccepted, Rejected = attemptRejected, Failures = attemptFailures, Cancellations = attemptCancelled,
                    RetryAllPrimaryMiss = primaryMiss, RetryAllImpactChildMiss = childMiss, Frames = attemptFrames.Length });
                if (!primaryMiss && !childMiss) break;
            }
            var observed = observations.ToArray();
            var starts = observed.Where(p => Id(p.Packet) == 40994 && p.Packet.Length == 14
                && BinaryPrimitives.ReadUInt16LittleEndian(p.Packet.AsSpan(2)) == skill.SkillId).ToArray();
            var results = observed.Where(p => Id(p.Packet) == 8941 && p.Packet.Length >= 20
                && BinaryPrimitives.ReadUInt32LittleEndian(p.Packet.AsSpan(8)) == Character.Id).ToArray();
            var effectResults = observed.Where(p => Id(p.Packet) == MeleeAttributeResultPackets.Message)
                .Select(p => MeleeAttributeResultPackets.Parse(p.Packet[2..]))
                .Where(p => p.SourceActorId == Character.Id && p.AttributeKey == ActorStatePackets.CurrentHpProperty).ToArray();
            var hp = NativeProbeHpDelta(observed.Select(p => p.Packet), target);
            var failures = observed.Count(p => Id(p.Packet) == RequestFailurePackets.FailureMessage);
            var accepted = starts.Any(p => p.Packet[12] != 0);
            var rejected = starts.Any(p => p.Packet[12] == 0);
            var cancellations = observed.Count(frame => Id(frame.Packet) == SkillCastPackets.CancellationMessage && frame.Packet.Length == 9
                && BinaryPrimitives.ReadUInt32LittleEndian(frame.Packet.AsSpan(2)) == Character.Id
                && BinaryPrimitives.ReadUInt16LittleEndian(frame.Packet.AsSpan(6)) == skill.SkillId && frame.Packet[8] != 10);
            var impactCuts = observed.Where(frame => expectedImpact is not null && Id(frame.Packet) == SkillResultPackets.Message
                && frame.Packet.Length >= 20 && BinaryPrimitives.ReadUInt16LittleEndian(frame.Packet.AsSpan(2)) == expectedImpact.Skill
                && BinaryPrimitives.ReadUInt32LittleEndian(frame.Packet.AsSpan(8)) == Character.Id
                && BinaryPrimitives.ReadUInt32LittleEndian(frame.Packet.AsSpan(4)) == target)
                .Select(frame => new { Milliseconds = Stopwatch.GetElapsedTime(started, frame.At).TotalMilliseconds,
                    Skill = BinaryPrimitives.ReadUInt16LittleEndian(frame.Packet.AsSpan(2)), Source = checked((uint)Character.Id), Target = target,
                    Value = BinaryPrimitives.ReadInt32LittleEndian(frame.Packet.AsSpan(12)), Flags = BinaryPrimitives.ReadUInt32LittleEndian(frame.Packet.AsSpan(16)) }).ToArray();
            var parentHitTargets = results.Where(frame => BinaryPrimitives.ReadUInt16LittleEndian(frame.Packet.AsSpan(2)) == skill.SkillId
                && BinaryPrimitives.ReadInt32LittleEndian(frame.Packet.AsSpan(12)) > 0)
                .Select(frame => BinaryPrimitives.ReadUInt32LittleEndian(frame.Packet.AsSpan(4))).Distinct().ToArray();
            var receipt = new
            {
                Round = round, Skill = skill.SkillId, skill.Name, Mode = mode, Opcode = opcode, Target = target, Attempts = attempts,
                TargetX = BitConverter.ToSingle(spawn, 9), TargetY = BitConverter.ToSingle(spawn, 13), Accepted = accepted,
                Rejected = rejected, Cancellations = cancellations, AttemptEvidence = attemptEvidence,
                Actions = observed.Count(p => Id(p.Packet) is 16863 or 42606),
                Failed = failures, ExpectedRoots = expectedRoots ?? [],
                Results = results.Select(p => new { Skill = BinaryPrimitives.ReadUInt16LittleEndian(p.Packet.AsSpan(2)), Target = BinaryPrimitives.ReadUInt32LittleEndian(p.Packet.AsSpan(4)), Value = BinaryPrimitives.ReadInt32LittleEndian(p.Packet.AsSpan(12)), Flags = BinaryPrimitives.ReadUInt32LittleEndian(p.Packet.AsSpan(16)) }),
                EffectResults = effectResults,
                ExpectedImpactChild = expectedImpact, ParentHitTargets = parentHitTargets, ExactImpactChildCuts = impactCuts,
                CandidateImpactCentersPerCast = expectedImpact is null ? 0 : Math.Min(expectedImpact.MaximumImpactCentersCandidate, parentHitTargets.Length),
                ImpactCountBoundary = expectedImpact is null ? null
                    : "Current original53 maximum impact centers is a local candidate; one dummy does not saturate declared2/3/4 centers. Missing child is refused; only exact explicit child Miss may retry.",
                ExpectedPeriodicSkill = skill.SkillId == 51506 ? 51107 : skill.SkillId == 51511 ? 51520 : 0,
                ExpectedPeriodicTargetRoots = skill.SkillId == 51511 ? new uint[] { 51585 } : [],
                ExpectedStormField = expectStormField ? 51515 : 0,
                StormFieldCuts = observed.Where(p => Id(p.Packet) == SkillResultPackets.Message && p.Packet.Length >= 20
                    && BinaryPrimitives.ReadUInt16LittleEndian(p.Packet.AsSpan(2)) == 51515
                    && BinaryPrimitives.ReadUInt32LittleEndian(p.Packet.AsSpan(8)) == Character.Id
                    && BinaryPrimitives.ReadUInt32LittleEndian(p.Packet.AsSpan(4)) == target)
                    .Select(p => new { Milliseconds = Stopwatch.GetElapsedTime(started, p.At).TotalMilliseconds,
                        Value = BinaryPrimitives.ReadInt32LittleEndian(p.Packet.AsSpan(12)),
                        Flags = BinaryPrimitives.ReadUInt32LittleEndian(p.Packet.AsSpan(16)) }).ToArray(),
                TargetHpDelta = hp,
                Frames = observed.Select(p => new { Milliseconds = Stopwatch.GetElapsedTime(started, p.At).TotalMilliseconds, Id = Id(p.Packet), Hex = Convert.ToHexString(p.Packet) }).ToArray()
            };
            Console.WriteLine($"AXE round={round}; skill={skill.SkillId}/{skill.Name}; mode={mode}; accepted={accepted}; actions={receipt.Actions}; results={results.Length}; targetHpDelta={hp}");
            lastAxeReceipt = receipt;
            try
            {
                if (strict)
                {
                    Require(accepted && !rejected && failures == 0 && cancellations == 0, "Strict Axe cast was not accepted: " + skill.SkillId);
                    if ((mode is 0 or 4) && NativeProbeHasDirectDamage(skill))
                        Require(results.Any(p => BinaryPrimitives.ReadUInt16LittleEndian(p.Packet.AsSpan(2)) == skill.SkillId
                            && BinaryPrimitives.ReadUInt32LittleEndian(p.Packet.AsSpan(4)) == target
                            && BinaryPrimitives.ReadInt32LittleEndian(p.Packet.AsSpan(12)) > 0) && hp < 0,
                            "Strict Axe cast lacked exact primary damage and authoritative target HP: " + skill.SkillId);
                    else if (mode is 1 or 3)
                        Require((expectedRoots ?? []).Length > 0 && expectedRoots!.All(root => NativeProbeHasBuff(observed.Select(p => p.Packet), checked((uint)Character.Id), root)),
                            "Strict Axe self/party cast lacked its current exact root Buff: " + skill.SkillId);
                    if (expectedImpact is not null)
                        Require(impactCuts.Any(cut => cut.Value > 0
                                && (cut.Flags & (SkillResultPackets.MissPresentation | SkillResultPackets.HealingPresentation)) == 0)
                            && hp < 0 && impactCuts.Length <= attempts * Math.Min(expectedImpact.MaximumImpactCentersCandidate, parentHitTargets.Length),
                            "Strict Axe linked impact lacked exact own child damage/HP or exceeded its candidate center bound: " + expectedImpact.RawLink);
                    if (skill.SkillId is 51506 or 51511)
                    {
                        var periodicSkill = skill.SkillId == 51506 ? (ushort)51107 : (ushort)51520;
                        Require(effectResults.Any(p => p.Field40 == periodicSkill && p.TargetActorId == target
                            && p.RawValues.Any(value => value < 0)) && hp < 0,
                            "Strict Axe whirlwind root did not execute its corresponding periodic skill: " + periodicSkill);
                        if (skill.SkillId == 51511)
                            Require(NativeProbeHasBuff(observed.Select(p => p.Packet), target, 51585),
                                "Strict specialized whirlwind lacked its actual50778-qualified51585 recipient root.");
                        if (expectStormField)
                            Require(receipt.StormFieldCuts.Any(cut => cut.Value > 0) && receipt.StormFieldCuts.Length >= 2
                                && NativeProbeHasBuff(observed.Select(p => p.Packet), target, 120712)
                                && NativeProbeHasBuff(observed.Select(p => p.Packet), target, 51515),
                                "Strict50370+50778 whirlwind lacked automatic120712/51515 roots and exact own multi-tick51515 damage.");
                    }
                }
                return receipt;
            }
            finally { await Gm("gm killtarget " + target); }
        }
    }
}
