using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Globalization;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Impact.Server.Domain;
using Impact.Server.Persistence;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Protocol;

internal static partial class FiveServiceLiveProtocolTests
{
    // Explicit live diagnosis only: no service start, restart or deployment.
    internal static async Task ScytheDummy()
    {
        var evidence = Path.GetFullPath("work/logs/20261017/scythe-dummy-" + DateTime.UtcNow.ToString("HHmmss"));
        Directory.CreateDirectory(evidence);
        using var health = await http.GetAsync("/health");
        var healthBody = await health.Content.ReadAsStringAsync();
        await File.WriteAllTextAsync(Path.Combine(evidence, "gateway-health.json"), healthBody);
        using var healthDocument = JsonDocument.Parse(healthBody);
        Require(health.IsSuccessStatusCode && healthDocument.RootElement.GetProperty("status").GetString() == "ready",
            "Live protocol probe requires a ready Gateway; no fixture created. Evidence: " + evidence);
        var fixture = await DevelopmentDatabaseTestFixture.CreateAsync("scythe-dummy");
        var resources = new ClientResourceCatalog(ClientResourceIdentity.DatabasePath(Directory.GetCurrentDirectory()),
            ClientResourceIdentity.GameSha256, ClientResourceIdentity.PackageIndexSha256);
        var items = new ClientItemCatalog(new ClientDataCatalog(resources.DatabasePath, resources.GameSha256, resources.PackageIndexSha256), resources);
        var skills = new ClientSkillCatalog(resources);
        const ushort testMap = 3;
        var testScene = resources.GetSceneForMap(testMap) ?? throw new InvalidDataException("Missing current test map.");
        var entry = new ClientSceneEntryCatalog(resources).Resolve(testMap, testScene);
        var weapons = new ClientMainWeaponCatalog(resources);
        var weapon = resources.GetAll("C_Item.ini").Where(row => row.ClientId is > 0 && row.Fields.Length == 69 && row.Fields[9] == "9")
            .Select(row => items.GetItem(row.ClientId!.Value))
            .Where(item => item is { RequiredLevel: <= 1, EquipmentSlot: 5, EquipmentGroup: 0 }
                && weapons.GetDefinition(item.Id)?.WeaponClassMask == 2048)
            .OrderBy(item => item!.Id).First()!;
        var selectedSkills = Environment.GetEnvironmentVariable("HXSY_SCYTHE_PROBE_SKILLS")?.Split(',').Select(ushort.Parse).ToHashSet();
        var strict = Environment.GetEnvironmentVariable("HXSY_SCYTHE_STRICT") == "1";
        var branch = short.TryParse(Environment.GetEnvironmentVariable("HXSY_SCYTHE_EXPERT_BRANCH"), out var chosenBranch) ? chosenBranch : (short)-1;
        var expertLevel = ushort.TryParse(Environment.GetEnvironmentVariable("HXSY_SCYTHE_EXPERT_LEVEL"), out var chosenExpertLevel) ? chosenExpertLevel : (ushort)60;
        Require(branch is >= -1 and <= 1 && expertLevel is >= 1 and <= 89, "Scythe expert branch/level is outside its supported fixture range.");
        var sharedRole = Environment.GetEnvironmentVariable("HXSY_SCYTHE_PROBE_SHARED_ROLE") == "1";
        var expectedExpertProfile = CharacterInitialProfile.Create(2048) with
        {
            Level = 85,
            WeaponExpert = branch < 0 ? WeaponExpertState.Empty : new WeaponExpertState(branch,
                new Dictionary<uint, IReadOnlyList<WeaponExpertBranch>>
                {
                    [2048] = new[] { WeaponExpertBranch.Initial with { Level = expertLevel }, WeaponExpertBranch.Initial with { Level = expertLevel } }
                }, 0)
        };
        var expectedExpertGrants = new ClientWeaponExpertEffectCatalog(resources).Project(expectedExpertProfile,
            new PlayerAttributeFactory(1, PlayerAttributeMacroFactory.QualifiedDefinitions)).GrantedSkills;
        var definitions = skills.Definitions.Where(s => s.ClassMask == 2048 && s.Kind is 2 or 18
            && (selectedSkills is not null ? selectedSkills.Contains(s.SkillId)
                : s.Kind == 2 && s.MainRequiredLevel > 0 && (s.Flags & 0x2000000020UL) == 0
                    || expectedExpertGrants.Contains(s.SkillId))).OrderBy(s => s.SkillId).ToArray();
        Require(definitions.Length != 0 && (!strict || selectedSkills is null || selectedSkills.SetEquals(definitions.Select(s => s.SkillId))),
            "The strict Scythe request must select existing current profession definitions.");
        var receipts = new List<object>();
        var released = true;
        Console.WriteLine($"SCYTHE prefix={fixture.Prefix}; weapon={weapon.Id}; skills={string.Join(',', definitions.Select(s => s.SkillId))}; target=47941; evidence={evidence}");
        await File.WriteAllTextAsync(Path.Combine(evidence, "setup.json"), JsonSerializer.Serialize(new
        {
            fixture.Prefix, Weapon = weapon.Id, Level = 85, Class = 2048, Dummy = 47941, Map = testMap, Strict = strict, Branch = branch, ExpertLevel = expertLevel,
            resources.GameSha256, resources.PackageIndexSha256, SpellSource = resources.GetSourceInfo("C_Spell.ini"),
            Definitions = definitions.Select(s => new { s.SkillId, s.Name, s.Kind, s.Flags, s.MainRequiredLevel, s.Targeting }),
            Excluded = skills.Definitions.Where(s => s.ClassMask == 2048 && s.SkillId >= 52501 && s.SkillId <= 52513
                && !definitions.Contains(s)).Select(s => new { s.SkillId, s.Name, s.Kind, s.Flags })
        }, new JsonSerializerOptions { WriteIndented = true }));
        try
        {
            foreach (var skill in sharedRole ? definitions.Take(1) : definitions)
            {
                var account = fixture.AccountName("native" + skill.SkillId);
                var password = Convert.ToHexString(RandomNumberGenerator.GetBytes(20));
                using var registered = await http.PostAsJsonAsync("/api/accounts/register", new { account, password });
                Require(registered.IsSuccessStatusCode, "Scythe fixture registration refused: HTTP " + (int)registered.StatusCode);
                var accountId = new CharacterStore(fixture.Target).GetOrCreateLocalAccount(LocalAccountStore.LegacyLogin(account));
                fixture.RecordAccount(accountId, account);
                var character = fixture.CreateCharacter(accountId, 0, "scythe" + skill.SkillId, 2048);
                new CharacterProgressStore(fixture.Target).GetOrCreate(character);
                var initial = new List<InitialInventoryItem> { new(1, 5, weapon.Id, 1, Field58: 100) };
                foreach (var cost in skills.Definitions.Where(s => s.ClassMask == 2048).Select(s => s.Source!.RawFields[35])
                    .Where(s => uint.TryParse(s, out var value) && value != 0).Select(uint.Parse).Distinct())
                    initial.Add(new(0, checked((ushort)(29 - (initial.Count - 1))), cost, 10));
                new InventoryStore(fixture.Target, items.GetItem).EnsureInitial(accountId, character.Id, "scythe-native-wire",
                    [new(0, 30), new(1, 32, InventoryContainerKind.Equipment)], initial);
                using (var db = BusinessDatabase.Open(fixture.Target))
                using (var tx = db.BeginTransaction())
                {
                    new CharacterExperienceStore(new(resources), new(resources, items.GetItem, new(resources)),
                        new ClientMainWeaponStrengtheningAdapter(resources, items.GetItem)).SetLevelInTransaction(db, tx, character.Id, 85);
                    if (branch >= 0)
                    {
                        var state = new WeaponExpertState(branch, new Dictionary<uint, IReadOnlyList<WeaponExpertBranch>>
                        {
                            [2048] = new[] { WeaponExpertBranch.Initial with { Level = expertLevel }, WeaponExpertBranch.Initial with { Level = expertLevel } }
                        }, 0);
                        var proposed = new CharacterProgressStore(fixture.Target).GetOrCreate(db, tx, character) with { WeaponExpert = state };
                        new ClientWeaponExpertEffectCatalog(resources).RequireLearnable(proposed);
                        CharacterProfilePersistence.Patch(db, tx, character.Id,
                            new Dictionary<string, object?> { [nameof(CharacterInitialProfile.WeaponExpert)] = state });
                    }
                    tx.Commit();
                }
                var profile = new CharacterProgressStore(fixture.Target).GetOrCreate(character);
                var expert = new ClientWeaponExpertEffectCatalog(resources).Project(profile,
                    new PlayerAttributeFactory(1, PlayerAttributeMacroFactory.QualifiedDefinitions));
                Require(new CharacterLocationStore(fixture.Target).Save(accountId, character.Id,
                    new(testMap, testScene, 0, entry.Position, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds())),
                    "Cannot place the offline fixture on its current resource-qualified test map.");
                var role = new Role(character, account, password);
                var learned = role.partyLearned;
                var lifecycle = new ConcurrentQueue<object>();
                byte[]? initialEquipment = null;
                NativePacketObservation? registrations = null;
                role.onZoneOpened = wire => registrations = wire.Observe(p =>
                {
                    if (Id(p) == InventoryPackets.EquipmentStateMessage) initialEquipment = p;
                    role.ObservePartyRegistration(p, resources);
                    role.ObservePartyActor(p);
                    if (IsDualBladeFrame(Id(p)) || Id(p) is SceneEntityPackets.SpawnMessage or SceneEntityPackets.RemoveMessage or MeleeAttributeResultPackets.Message or RequestFailurePackets.FailureMessage)
                        lifecycle.Enqueue(new { Id = Id(p), Hex = Convert.ToHexString(p) });
                    return false;
                }, 1);
                try
                {
                    released = false;
                    await role.Connect();
                    Require(initialEquipment is not null, "Missing initial equipment/learned-skill frame.");
                    await File.WriteAllTextAsync(Path.Combine(evidence, "initial-" + character.Id + ".hex"), Convert.ToHexString(initialEquipment!));
                    // S49133 ends with interleaved u16 skill/u8 value, then a fixed
                    // sixteen-byte footer. Qualify the unique complete current vector.
                    var candidates = new List<Dictionary<ushort, ushort>>();
                    for (var count = 1; count <= 256; count++)
                    {
                        var offset = initialEquipment!.Length - 16 - count * 3 - 2;
                        if (offset < 3) break;
                        if (BinaryPrimitives.ReadUInt16LittleEndian(initialEquipment.AsSpan(offset)) != count) continue;
                        var values = new Dictionary<ushort, ushort>();
                        for (var index = 0; index < count; index++)
                        {
                            var key = BinaryPrimitives.ReadUInt16LittleEndian(initialEquipment.AsSpan(offset + 2 + index * 3));
                            var value = initialEquipment[offset + 4 + index * 3];
                            if (key == 0 || value == 0 || resources.GetByClientId("C_Spell.ini", key).Count != 1 || !values.TryAdd(key, value)) break;
                        }
                        if (values.Count == count) candidates.Add(values);
                    }
                    Require(candidates.Count == 1, "Initial learned-skill vector is ambiguous.");
                    foreach (var value in candidates[0]) learned[value.Key] = value.Value;
                    await role.SelectScytheSummons();
                    var plannedSwaps = new Dictionary<ushort, ushort>(expert.SwappedSkills);
                    if (Environment.GetEnvironmentVariable("HXSY_SCYTHE_ROAD_EFFECTS") is { Length: > 0 } roadEffects)
                    {
                        profile = new ClientStrengtheningAttributeCatalog(resources, items.GetItem, new(resources))
                            .InitializeAdventureRoad(new CharacterProgressStore(fixture.Target).GetOrCreate(character));
                        var nodes = WhipRoadSelection(resources, profile, roadEffects.Split(',').Select(uint.Parse).ToArray());
                        await role.LearnWhipRoad(nodes.Except(profile.AdventureRoadNodes).ToArray());
                        profile = profile with { AdventureRoadNodes = nodes };
                        var roadProjection = new ClientAdventureRoadEffectCatalog(resources).Project(profile,
                            new PlayerAttributeFactory(checked((uint)character.Id), PlayerAttributeMacroFactory.QualifiedDefinitions));
                        await WaitWhipNativeGrants(learned, roadProjection.GrantedSkills, roadProjection.SwappedSkills);
                        foreach (var replacement in roadProjection.SwappedSkills) plannedSwaps[replacement.Key] = replacement.Value;
                        await File.WriteAllTextAsync(Path.Combine(evidence, "road-native-registrations-" + character.Id + ".json"),
                            JsonSerializer.Serialize(new { Nodes = nodes, roadProjection.GrantedSkills,
                                roadProjection.SwappedSkills, Observed = learned.OrderBy(pair => pair.Key) },
                                new JsonSerializerOptions { WriteIndented = true }));
                    }
                    var plannedSkills = (sharedRole ? definitions : new[] { skill }).Select(value => selectedSkills is null
                        && plannedSwaps.TryGetValue(value.SkillId, out var replacement) ? skills.GetByClientId(replacement)! : value).DistinctBy(value => value.SkillId).ToArray();
                    foreach (var plannedSkill in plannedSkills)
                    {
                        Require(learned.TryGetValue(plannedSkill.SkillId, out var level) && level > 0,
                            "Scythe sequence skill was not learned: " + plannedSkill.SkillId);
                        if (strict && plannedSkill.SkillId is 52509 or 52511 && role.partyOwnedSummons.Count != 3)
                        {
                            var summonId = plannedSwaps.GetValueOrDefault((ushort)52503, (ushort)52503);
                            var summonSkill = skills.GetByClientId(summonId) ?? throw new InvalidDataException("Missing actual registered summon prerequisite.");
                            Require(learned.TryGetValue(summonId, out var summonLevel) && summonLevel > 0, "Summon prerequisite is not natively granted.");
                            var preparation = await role.ProbeScytheSkill(summonSkill, true, CurrentProbeRootIds(resources, profile, summonSkill));
                            receipts.Add(new { Character = character.Id, Stage = "summon-preparation", Receipt = preparation });
                            role.lastScytheReceipt = null;
                        }
                        var receipt = await role.ProbeScytheSkill(plannedSkill, strict, CurrentProbeRootIds(resources, profile, plannedSkill));
                        receipts.Add(new { Character = character.Id, Learned = learned.OrderBy(p => p.Key).ToArray(), Receipt = receipt });
                        role.lastScytheReceipt = null;
                        await File.WriteAllTextAsync(Path.Combine(evidence, "receipts.json"), JsonSerializer.Serialize(receipts,
                            new JsonSerializerOptions { WriteIndented = true }));
                    }
                }
                finally
                {
                    if (role.lastScytheReceipt is not null) receipts.Add(new { Character = character.Id, Stage = "incomplete-strict-cast", Receipt = role.lastScytheReceipt });
                    await File.WriteAllTextAsync(Path.Combine(evidence, "receipts.json"), JsonSerializer.Serialize(receipts, new JsonSerializerOptions { WriteIndented = true }));
                    await File.WriteAllTextAsync(Path.Combine(evidence, "lifecycle-" + character.Id + ".json"), JsonSerializer.Serialize(lifecycle));
                    registrations?.Dispose(); await role.Close();
                    await WaitReleased(fixture.Target, character); released = true;
                }
            }
        }
        finally
        {
            if (released) { await fixture.DisposeAsync(); Console.WriteLine("SCYTHE released fixture removed: " + evidence); }
            else Console.Error.WriteLine("SCYTHE retained exact unresolved owner fixture: " + fixture.Prefix);
        }
    }

    private sealed record NativeLinkedFieldProbeExpectation(ushort Parent, ushort Skill, string RawLink,
        uint[] Roots, double PeriodMilliseconds, double LifetimeMilliseconds);

    private static NativeLinkedFieldProbeExpectation? CurrentScytheLinkedField(PlayerSkillDefinition skill)
    {
        if (skill.SkillId is not (52845 or 52846 or 52847)) return null;
        var link = skill.Source!.RawFields[52];
        var parts = link.Split('$');
        Require(parts.Length == 3 && ushort.TryParse(parts[0], out _) && ushort.TryParse(parts[1], out var maximum)
            && maximum > 0 && parts[2] == "0", "Scythe specialized parent lost its current original53 link: " + link);
        var resources = new ClientResourceCatalog(ClientResourceIdentity.DatabasePath(Directory.GetCurrentDirectory()),
            ClientResourceIdentity.GameSha256, ClientResourceIdentity.PackageIndexSha256);
        var catalog = new ClientTargetedSkillCatalog(resources);
        var child = catalog.GetTriggered(ushort.Parse(parts[0], CultureInfo.InvariantCulture), 1, out var reason);
        Require(child is { TargetMode: 4, AreaShapeMode: 14, Damage.Attribute: >= 0 and <= 6, EffectIds.Count: > 0 },
            "Scythe original53 child is not its current damaging field: " + reason);
        var field = catalog.ResolveGroundField(child!, out reason);
        Require(field is not null, "Scythe current field has no complete period/lifetime: " + reason);
        return new(skill.SkillId, child!.SkillId, link, child.EffectIds.ToArray(),
            field!.Period.TotalMilliseconds, field.Lifetime.TotalMilliseconds);
    }

    private sealed partial class Role
    {
        internal object? lastScytheReceipt;
        internal Task SelectScytheSummons()
        {
            var resources = new ClientResourceCatalog(ClientResourceIdentity.DatabasePath(Directory.GetCurrentDirectory()),
                ClientResourceIdentity.GameSha256, ClientResourceIdentity.PackageIndexSha256);
            // Preserve the historical caller's explicit legal choices. Retained
            // acceptance uses the overload and its current Catalog/source view.
            return SelectScytheSummons(resources, 2048, new uint[] { 51292, 51293, 51294 });
        }

        internal async Task<object> ProbeScytheSkill(PlayerSkillDefinition skill, bool strict = false, uint[]? expectedRoots = null)
        {
            using var born = zone!.Observe(p => Id(p) == GmChatPackets.ReplyMessage
                && Encoding.UTF8.GetString(p).Contains("场景目标ID：", StringComparison.Ordinal), 8);
            using var visible = zone.Observe(p => Id(p) == SceneEntityPackets.SpawnMessage && p.Length >= 17
                && BinaryPrimitives.ReadUInt16LittleEndian(p.AsSpan(6)) == 47941, 32);
            await Gm("gm spawn 47941 1");
            using var spawnDeadline = new CancellationTokenSource(TimeSpan.FromSeconds(15));
            var reply = await born.ReadAsync(spawnDeadline.Token);
            var match = Regex.Match(Encoding.UTF8.GetString(reply.Payload), "场景目标ID：0x([0-9A-Fa-f]{8})");
            Require(match.Success, "Scythe dummy actor identity missing.");
            var target = uint.Parse(match.Groups[1].Value, NumberStyles.HexNumber);
            byte[] spawn;
            do { spawn = (await visible.ReadAsync(spawnDeadline.Token)).Payload; }
            while (BinaryPrimitives.ReadUInt32LittleEndian(spawn.AsSpan(2)) != target);
            // Visibility, rather than GM acknowledgement, is the target admission barrier.
            await Move();
            if (strict) await SeparateNativeProbeTarget(spawn, "scythe-strict-target-separation");
            else if (Environment.GetEnvironmentVariable("HXSY_SCYTHE_PROBE_SEPARATE_TARGET") == "1")
            {
                var resource = new ClientResourceCatalog(ClientResourceIdentity.DatabasePath(Directory.GetCurrentDirectory()),
                    ClientResourceIdentity.GameSha256, ClientResourceIdentity.PackageIndexSha256);
                var sceneData = new ClientSceneCatalog(resource.DatabasePath, resource.GameSha256, resource.PackageIndexSha256).GetMap(map)!;
                var collision = sceneData.Collision ?? throw new InvalidDataException("No current collision for target separation.");
                var home = new ScenePoint(x, y);
                var alternatives = new[] { new ScenePoint(x + 5, y), new ScenePoint(x - 5, y), new ScenePoint(x, y + 5), new ScenePoint(x, y - 5) };
                var next = alternatives.First(p => !collision.IsBlocked(p) && collision.ClipMove(home, p).Position == p);
                await MoveCombatPoint(next, "scythe-target-separation", 0, requireArrival: true);
            }
            await zone.Send(new PacketWriter(TargetSelectionRequests.SelectionMessage).U32(target).Build());
            var frames = new ConcurrentQueue<byte[]>();
            var timedFrames = new ConcurrentQueue<(long At, byte[] Packet)>();
            var expectedField = CurrentScytheLinkedField(skill);
            using var watch = zone.Observe(p =>
            {
                if (Id(p) is 40994 or 16863 or 42606 or 63186 or 8941 or 219 or 53742 or 23855 or 17501 or 28356 or 28336
                    or 37227 or 47988 or 61419 or 49406 or 41655 or MeleeAttributeResultPackets.Message
                    || Id(p) is SceneEntityPackets.SpawnMessage or RequestFailurePackets.FailureMessage)
                { frames.Enqueue(p); timedFrames.Enqueue((System.Diagnostics.Stopwatch.GetTimestamp(), p)); }
                if (Id(p) == RequestFailurePackets.FailureMessage) zone.AcknowledgeExpectedFailure(p);
                return false;
            }, 1);
            var mode = skill.Targeting!.TargetMode;
            var opcode = mode == 4 ? CombatRequests.TargetedSkillMessage : CombatRequests.CenteredSkillMessage;
            var request = new PacketWriter(opcode).U16(skill.SkillId).U32(mode == 4 ? target : 0).U16(0).Build();
            var summonsCast = skill.SkillId is 52503 or 52512;
            var attempts = 0;
            var started = System.Diagnostics.Stopwatch.GetTimestamp();
            var attemptEvidence = new List<object>();
            while (true)
            {
                await WaitNativeProbeCooldown(skill);
                var attemptStarted = System.Diagnostics.Stopwatch.GetTimestamp();
                attempts++;
                await zone.Send(request);
                await Task.Delay(TimeSpan.FromMilliseconds(strict && summonsCast ? 21000 : 9000));
                var attemptEnd = System.Diagnostics.Stopwatch.GetTimestamp();
                var attemptFrames = timedFrames.Where(frame => frame.At >= attemptStarted && frame.At <= attemptEnd)
                    .Select(frame => frame.Packet).ToArray();
                var attemptStarts = attemptFrames.Where(packet => Id(packet) == SkillCastPackets.StartMessage && packet.Length == 14
                    && BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(2)) == skill.SkillId).ToArray();
                var attemptFailures = attemptFrames.Count(packet => Id(packet) == RequestFailurePackets.FailureMessage);
                var attemptCancelled = attemptFrames.Count(packet => Id(packet) == SkillCastPackets.CancellationMessage && packet.Length == 9
                    && BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(2)) == Character.Id
                    && BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(6)) == skill.SkillId && packet[8] != 10);
                var attemptAccepted = attemptStarts.Any(packet => packet[12] != 0);
                var attemptRejected = attemptStarts.Any(packet => packet[12] == 0);
                var retry = strict && mode == 4 && NativeProbeHasDirectDamage(skill) && attempts < 3
                    && WhipPrimaryMissCanRetry(skill.SkillId, checked((uint)Character.Id), [target],
                        attemptFrames.Select(packet => WhipReadDamage(packet)).OfType<WhipWireResult>(), attemptAccepted, attemptRejected,
                        attemptFailures, attemptCancelled);
                attemptEvidence.Add(new { Attempt = attempts,
                    FromMilliseconds = System.Diagnostics.Stopwatch.GetElapsedTime(started, attemptStarted).TotalMilliseconds,
                    ToMilliseconds = System.Diagnostics.Stopwatch.GetElapsedTime(started, attemptEnd).TotalMilliseconds,
                    Accepted = attemptAccepted, Rejected = attemptRejected, Failures = attemptFailures, Cancellations = attemptCancelled,
                    RetryAllPrimaryMiss = retry, Frames = attemptFrames.Length });
                if (!retry) break;
            }
            var observed = frames.ToArray();
            var starts = observed.Where(p => Id(p) == SkillCastPackets.StartMessage && p.Length == 14
                && BinaryPrimitives.ReadUInt16LittleEndian(p.AsSpan(2)) == skill.SkillId).ToArray();
            var results = observed.Where(p => Id(p) == SkillResultPackets.Message && p.Length >= 20
                && BinaryPrimitives.ReadUInt32LittleEndian(p.AsSpan(8)) == Character.Id).ToArray();
            var linkedFieldCuts = timedFrames.Where(p => expectedField is not null
                && Id(p.Packet) == SkillResultPackets.Message && p.Packet.Length >= 20
                && BinaryPrimitives.ReadUInt16LittleEndian(p.Packet.AsSpan(2)) == expectedField.Skill
                && BinaryPrimitives.ReadUInt32LittleEndian(p.Packet.AsSpan(8)) == Character.Id
                && BinaryPrimitives.ReadUInt32LittleEndian(p.Packet.AsSpan(4)) == target)
                .Select(p => new { Milliseconds = System.Diagnostics.Stopwatch.GetElapsedTime(started, p.At).TotalMilliseconds,
                    Skill = BinaryPrimitives.ReadUInt16LittleEndian(p.Packet.AsSpan(2)), Target = target,
                    Source = checked((uint)Character.Id), Value = BinaryPrimitives.ReadInt32LittleEndian(p.Packet.AsSpan(12)),
                    Flags = BinaryPrimitives.ReadUInt32LittleEndian(p.Packet.AsSpan(16)) }).ToArray();
            var accepted = starts.Any(p => p[12] != 0);
            var rejected = starts.Any(p => p[12] == 0);
            var cancellations = observed.Count(packet => Id(packet) == SkillCastPackets.CancellationMessage && packet.Length == 9
                && BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(2)) == Character.Id
                && BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(6)) == skill.SkillId && packet[8] != 10);
            var failures = observed.Where(p => Id(p) == RequestFailurePackets.FailureMessage).ToArray();
            var hpDelta = NativeProbeHpDelta(observed, target);
            var ownedSummons = partyOwnedSummons.Where(p => p.Value is >= 38807 and <= 38812).ToArray();
            var bornSummons = observed.Where(p => Id(p) == SceneEntityPackets.SpawnMessage && p.Length >= 17)
                .Select(p => BinaryPrimitives.ReadUInt32LittleEndian(p.AsSpan(2))).Where(id => ownedSummons.Any(p => p.Key == id)).Distinct().ToArray();
            var summonHits = NativeProbeDamageSources(observed, target).Where(id => ownedSummons.Any(p => p.Key == id)).Distinct().ToArray();
            var receipt = new
            {
                Skill = skill.SkillId, skill.Name, Mode = mode, Opcode = opcode, Target = target, Accepted = accepted,
                Rejected = rejected, Cancellations = cancellations, Attempts = attempts, AttemptEvidence = attemptEvidence,
                SourceX = x, SourceY = y, TargetX = BitConverter.ToSingle(spawn, 9), TargetY = BitConverter.ToSingle(spawn, 13),
                Failed = failures.Length, Actions = observed.Count(p => Id(p) is 16863 or 42606), TargetHpDelta = hpDelta,
                ExpectedRoots = expectedRoots ?? [], OwnedSummons = ownedSummons, BornSummons = bornSummons, SummonHitSources = summonHits,
                ExpectedLinkedField = expectedField, LinkedFieldCuts = linkedFieldCuts,
                Results = results.Select(p => new { Skill = BinaryPrimitives.ReadUInt16LittleEndian(p.AsSpan(2)),
                    Target = BinaryPrimitives.ReadUInt32LittleEndian(p.AsSpan(4)), Value = BinaryPrimitives.ReadInt32LittleEndian(p.AsSpan(12)),
                    Flags = BinaryPrimitives.ReadUInt32LittleEndian(p.AsSpan(16)) }).ToArray(),
                Buffs = observed.Where(p => Id(p) == BuffPackets.AddMessage).Select(p => new
                    { Actor = BinaryPrimitives.ReadUInt32LittleEndian(p.AsSpan(2)), Effect = BinaryPrimitives.ReadUInt32LittleEndian(p.AsSpan(6)) }).ToArray(),
                Summons = observed.Where(p => Id(p) == SceneEntityPackets.SpawnMessage && p.Length >= 8
                    && BinaryPrimitives.ReadUInt16LittleEndian(p.AsSpan(6)) is >= 38807 and <= 38812)
                    .Select(p => new { Actor = BinaryPrimitives.ReadUInt32LittleEndian(p.AsSpan(2)), Template = BinaryPrimitives.ReadUInt16LittleEndian(p.AsSpan(6)) }).ToArray(),
                RequestHex = Convert.ToHexString(request), Frames = observed.Select(p => new { Id = Id(p), Hex = Convert.ToHexString(p) }).ToArray()
            };
            Console.WriteLine($"SCYTHE skill={skill.SkillId}/{skill.Name}; accepted={accepted}; failure={failures.Length}; actions={receipt.Actions}; results={results.Length}; hpDelta={hpDelta}; buffs={receipt.Buffs.Length}");
            lastScytheReceipt = receipt;
            try
            {
                if (strict)
                {
                    Require(accepted && !rejected && failures.Length == 0 && cancellations == 0, "Strict Scythe cast was not accepted: " + skill.SkillId);
                    if (mode == 4 && NativeProbeHasDirectDamage(skill))
                        Require(results.Any(p => BinaryPrimitives.ReadUInt16LittleEndian(p.AsSpan(2)) == skill.SkillId
                            && BinaryPrimitives.ReadUInt32LittleEndian(p.AsSpan(4)) == target
                            && BinaryPrimitives.ReadInt32LittleEndian(p.AsSpan(12)) > 0) && hpDelta < 0,
                            "Strict Scythe cast lacked exact primary damage and authoritative target HP: " + skill.SkillId);
                    else if (summonsCast)
                        Require(bornSummons.Length == 3 && ownedSummons.Select(p => p.Value).Distinct().Count() == 3
                            && bornSummons.All(summonHits.Contains) && hpDelta < 0,
                            "Strict Scythe summon cast requires three actual distinct owned births and damage from each exact actor.");
                    else if (skill.SkillId == 52509)
                        Require(ownedSummons.Length == 3 && ownedSummons.All(p => summonHits.Contains(p.Key)) && hpDelta < 0,
                            "Strict Scythe summon instruction requires existing three owned actors to hit the exact dummy.");
                    else if (mode is 1 or 3)
                        Require((expectedRoots ?? []).Length > 0 && expectedRoots!.All(root => NativeProbeHasBuff(observed, checked((uint)Character.Id), root)),
                            "Strict Scythe auxiliary cast lacked its current exact root Buff: " + skill.SkillId);
                    else throw new InvalidDataException("Strict Scythe cast has no qualified direct/auxiliary acceptance rule: " + skill.SkillId);
                    if (skill.SkillId == 52511)
                        Require(ownedSummons.Length == 3 && ownedSummons.All(p => NativeProbeHasBuff(observed, p.Key, 120625)),
                            "Strict Scythe protection must reach each actual owned summon.");
                    if (expectedField is not null)
                    {
                        Require(linkedFieldCuts.Any(cut => cut.Value > 0) && hpDelta < 0,
                            "Strict Scythe original53 field lacked its exact owned child damage: " + expectedField.Skill);
                        Require(linkedFieldCuts.Length >= 2,
                            "Strict Scythe original53 field did not produce a subsequent actual cut: " + expectedField.Skill);
                        Require(expectedField.Roots.All(root => NativeProbeHasBuff(observed, target, root)),
                            "Strict Scythe linked field omitted its exact recipient root: " + expectedField.Skill);
                    }
                }
                return receipt;
            }
            finally { await Gm("gm killtarget " + target); }
        }
    }
}
