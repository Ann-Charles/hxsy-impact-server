using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Diagnostics;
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
    private const uint StarballProfessionMask = 524288;
    private const ushort StarballDummyBiologyId = 47941;
    // data-package recommendation (work/exports/starball-live-20261017): a
    // current level-85 type26 main hand with C_StrengthEnchant rows. It is only
    // a preference; the live catalog still has to qualify the full definition.
    private const uint StarballRecommendedWeaponId = 23075;

    // Explicit opt-in current-client wire diagnosis for the starball profession.
    // It never starts/stops a host, never fakes a registration and never turns a
    // refusal into an accepted result. Every combat input is native input.
    internal static async Task StarballDummy()
    {
        var evidence = Path.GetFullPath("work/logs/20261017/starball-native-" + DateTimeOffset.UtcNow.ToString("HHmmss"));
        Directory.CreateDirectory(evidence);
        // Every HXSY_STARBALL_* value actually visible to this process, so a
        // later analyst can reproduce the exact run without guessing defaults.
        var starballEnvironment = Environment.GetEnvironmentVariables().Keys.Cast<object>()
            .Select(key => key.ToString() ?? string.Empty)
            .Where(key => key.StartsWith("HXSY_STARBALL_", StringComparison.Ordinal))
            .Order(StringComparer.Ordinal)
            .ToDictionary(key => key, key => Environment.GetEnvironmentVariable(key));
        await File.WriteAllTextAsync(Path.Combine(evidence, "env.json"),
            JsonSerializer.Serialize(starballEnvironment, new JsonSerializerOptions { WriteIndented = true }));
        var fixture = await DevelopmentDatabaseTestFixture.CreateAsync("starball-native");
        Character? character = null;
        Role? role = null;
        NativePacketObservation? capture = null;
        var released = false;
        var disposed = false;
        var receipts = new List<StarballWireReceipt>();
        var learned = new ConcurrentDictionary<ushort, ushort>();
        var initialVector = new Dictionary<ushort, ushort>();
        var registrationFrames = new ConcurrentQueue<object>();
        var setup = new Dictionary<string, object?>();
        string? aborted = null;
        try
        {
            var path = ClientResourceIdentity.DatabasePath(Directory.GetCurrentDirectory());
            var resources = new ClientResourceCatalog(path, ClientResourceIdentity.GameSha256, ClientResourceIdentity.PackageIndexSha256);
            var data = new ClientDataCatalog(path, ClientResourceIdentity.GameSha256, ClientResourceIdentity.PackageIndexSha256);
            var catalog = new ClientSkillCatalog(resources);
            var items = new ClientItemCatalog(data, resources);
            var strengthening = new ClientStrengtheningAttributeCatalog(resources, items.GetItem, new(resources));
            var rounds = int.TryParse(Environment.GetEnvironmentVariable("HXSY_STARBALL_ROUNDS"), out var requestedRounds)
                ? requestedRounds : 2;
            Require(rounds is >= 1 and <= 2, "Starball probe rounds must be 1..2.");
            var branch = short.TryParse(Environment.GetEnvironmentVariable("HXSY_STARBALL_EXPERT_BRANCH"), out var requestedBranch)
                ? requestedBranch : (short)-1;
            Require(branch is >= -1 and <= 1, "Starball expert branch must be -1..1.");
            var expertLevel = ushort.TryParse(Environment.GetEnvironmentVariable("HXSY_STARBALL_EXPERT_LEVEL"), out var requestedExpertLevel)
                ? requestedExpertLevel : (ushort)60;
            Require(expertLevel is >= 1 and <= 89, "Starball expert fixture level must be 1..89.");
            var releasePoints = int.TryParse(Environment.GetEnvironmentVariable("HXSY_STARBALL_RELEASE_POINTS"), out var requestedPoints)
                ? requestedPoints : 1;
            Require(releasePoints is >= 1 and <= 12, "Starball release points must be 1..12.");
            var observeMilliseconds = int.TryParse(Environment.GetEnvironmentVariable("HXSY_STARBALL_OBSERVE_MS"), out var requestedObserve)
                ? requestedObserve : 6500;
            Require(observeMilliseconds is >= 1000 and <= 60000, "Starball observation window must be 1000..60000 ms.");
            var roundTwoCount = int.TryParse(Environment.GetEnvironmentVariable("HXSY_STARBALL_ROUND2_COUNT"), out var requestedRoundTwo)
                ? requestedRoundTwo : 3;
            Require(roundTwoCount is >= 0 and <= 25, "Starball second-round skill count must be 0..25.");
            uint? requestedWeapon = uint.TryParse(Environment.GetEnvironmentVariable("HXSY_STARBALL_WEAPON"), out var configuredWeapon)
                ? configuredWeapon : null;
            var preferredWeapon = requestedWeapon ?? StarballRecommendedWeaponId;
            var professionDefinitions = catalog.Definitions.Where(s => s.ClassMask == StarballProfessionMask)
                .OrderBy(s => s.SkillId).ToArray();
            Require(professionDefinitions.Length > 0, "The current catalog has no starball profession definitions.");
            var destinyGenerator = professionDefinitions.FirstOrDefault(s => StarballSelector(s) == 33)
                ?? throw new InvalidDataException("The current starball catalog has no selector33 destiny generator.");
            var definitions = professionDefinitions;
            if (Environment.GetEnvironmentVariable("HXSY_STARBALL_SKILLS") is { Length: > 0 } requestedText)
            {
                var known = professionDefinitions.ToDictionary(s => s.SkillId);
                definitions = requestedText.Split(',', StringSplitOptions.RemoveEmptyEntries).Select(ushort.Parse)
                    .Select(id => known.TryGetValue(id, out var definition) ? definition
                        : throw new InvalidDataException("Requested starball skill is outside the current profession catalog: " + id))
                    .ToArray();
            }
            // Current normal type26/part9 main hands for this profession only. A
            // low level and a plain base-effect template are preferred; a caller
            // may pin one exact qualified ID through HXSY_STARBALL_WEAPON.
            var weapon = resources.GetAll("C_Item.ini").Where(row => row.ClientId is > 0 && row.Fields.Length == 69
                    && row.Fields[8] == "26" && row.Fields[9] == "9" && row.Fields[68] == "524288")
                .Select(row => items.GetItem(row.ClientId!.Value))
                .Where(item => item is { RequiredLevel: <= 85, EquipmentSlot: 5, EquipmentGroup: 0 }
                    && (item!.RequiredClassMask & StarballProfessionMask) != 0)
                .OrderBy(item => item!.Id == preferredWeapon ? 0 : 1)
                .ThenBy(item => item!.RequiredLevel).ThenBy(item => item!.EffectIds.Count).ThenBy(item => item!.Id)
                .FirstOrDefault(item =>
                {
                    try { _ = strengthening.GetDefinition(item!.Id); return true; }
                    catch (InvalidDataException error)
                    { Console.WriteLine($"STARBALL setup weapon={item!.Id}: {error.Message}"); return false; }
                }) ?? throw new InvalidDataException("No current starball main weapon with a qualified strengthening definition.");
            var account = fixture.AccountName("starball");
            var password = Convert.ToHexString(RandomNumberGenerator.GetBytes(20));
            using var registered = await http.PostAsJsonAsync("/api/accounts/register", new { account, password });
            Require(registered.IsSuccessStatusCode, "Starball fixture registration failed: HTTP " + (int)registered.StatusCode);
            var accountId = new CharacterStore(fixture.Target).GetOrCreateLocalAccount(LocalAccountStore.LegacyLogin(account));
            fixture.RecordAccount(accountId, account);
            character = fixture.CreateCharacter(accountId, 0, "starball", (int)StarballProfessionMask);
            var progress = new CharacterProgressStore(fixture.Target);
            progress.GetOrCreate(character);
            // The profession has no observed starter kit. Preserve the Whip
            // container shape and own only the fixture weapon and native cast
            // consumables (current required item field is source ordinal35).
            var initial = StarterInventory.ForClass(StarballProfessionMask)
                .Where(value => value.ContainerId != 1 || value.Slot != 5)
                .Select(value => new InitialInventoryItem(value.ContainerId, value.Slot, value.TemplateId,
                    value.Quantity, value.BindFlags, value.Field58)).ToList();
            initial.Add(new(1, 5, weapon.Id, 1, Field58: 100));
            var castItems = definitions.Select(s => uint.TryParse(s.Source!.RawFields[35], out var item) ? item : 0)
                .Where(id => id != 0).Distinct().Order().ToArray();
            foreach (var id in castItems)
                initial.Add(new(0, checked((ushort)(29 - initial.Count(value => value.ContainerId == 0))), id, 10));
            new InventoryStore(fixture.Target, items.GetItem).EnsureInitial(accountId, character.Id, "starball-native-dummy",
                [new(0, 30), new(1, 32, InventoryContainerKind.Equipment)], initial);
            using (var db = BusinessDatabase.Open(fixture.Target))
            using (var tx = db.BeginTransaction())
            {
                new CharacterExperienceStore(new(resources), new(resources, items.GetItem, new(resources)))
                    .SetLevelInTransaction(db, tx, character.Id, 85);
                if (branch >= 0)
                {
                    var profile = progress.GetOrCreate(db, tx, character);
                    var state = new ClientWeaponExpertCatalog(resources).Initialize(85, StarballProfessionMask, profile.WeaponExpert);
                    state = state.Replace(StarballProfessionMask, branch,
                        state.Weapons[StarballProfessionMask][branch] with { Level = expertLevel });
                    new ClientWeaponExpertEffectCatalog(resources).RequireLearnable(profile with
                    { WeaponExpert = state with { SelectedBranch = branch } });
                    CharacterProfilePersistence.Patch(db, tx, character.Id,
                        new Dictionary<string, object?> { [nameof(CharacterInitialProfile.WeaponExpert)] = state });
                }
                tx.Commit();
            }
            var loaded = progress.GetOrCreate(character);
            if (ushort.TryParse(Environment.GetEnvironmentVariable("HXSY_STARBALL_MAP"), out var destination))
            {
                var scene = resources.GetSceneForMap(destination) ?? throw new InvalidDataException("Starball diagnostic map is missing.");
                var entry = new ClientSceneEntryCatalog(resources).Resolve(destination, scene);
                Require(new CharacterLocationStore(fixture.Target).Save(accountId, character.Id,
                    new(destination, scene, 0, entry.Position, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds())),
                    "Starball fixture location was rejected.");
            }
            setup = new Dictionary<string, object?>
            {
                ["Prefix"] = fixture.Prefix, ["Character"] = character.Id, ["Account"] = accountId,
                ["Class"] = StarballProfessionMask, ["Level"] = loaded.Level, ["Weapon"] = weapon.Id, ["WeaponName"] = weapon.Name,
                ["Dummy"] = StarballDummyBiologyId, ["ExpertBranch"] = branch, ["ExpertLevel"] = expertLevel,
                ["ReleasePoints"] = releasePoints, ["Rounds"] = rounds, ["RoundTwoCount"] = roundTwoCount,
                ["ObserveMilliseconds"] = observeMilliseconds, ["CastItems"] = castItems,
                ["DestinyGenerator"] = destinyGenerator.SkillId,
                ["ClientResourceIdentity.GameSha256"] = ClientResourceIdentity.GameSha256,
                ["ClientResourceIdentity.PackageIndexSha256"] = ClientResourceIdentity.PackageIndexSha256,
                ["DummyDefinition"] = resources.GetByClientId("C_Biology.ini", StarballDummyBiologyId),
                ["Definitions"] = definitions.Select(s => new
                {
                    s.SkillId, s.Name, s.Kind, s.Flags, s.MainRequiredLevel,
                    Selector = s.Source!.RawFields[31], TargetMode = s.Source.RawFields[32],
                    RequiredCastItem = s.Source.RawFields[35], CooldownTenths = s.Source.RawFields[37],
                    DurationTenths = s.Source.RawFields[64], RootEffects = s.Source.RawFields[62], s.Targeting
                })
            };
            await File.WriteAllTextAsync(Path.Combine(evidence, "setup.json"),
                JsonSerializer.Serialize(setup, new JsonSerializerOptions { WriteIndented = true }));
            byte[]? initialEquipment = null;
            var probe = new Role(character, account, password);
            role = probe;
            probe.onZoneOpened = wire => capture = wire.Observe(packet =>
            {
                var id = Id(packet);
                probe.ObserveStarballResource(packet);
                if (id == InventoryPackets.EquipmentStateMessage) initialEquipment = packet;
                if (id is PlayerSkillRegistrationPackets.Message or PlayerSkillRegistrationPackets.ValuesMessage
                    or PlayerSkillRegistrationPackets.ReplacementMessage or PlayerSkillRegistrationPackets.LearnedSetMessage)
                {
                    registrationFrames.Enqueue(new { Utc = DateTimeOffset.UtcNow, Id = id, Hex = Convert.ToHexString(packet) });
                    ObserveStarballRegistration(packet, learned);
                }
                return false;
            }, 1);
            try
            {
                await probe.Connect();
                Require(initialEquipment is not null, "Missing initial native equipment/skill vector.");
                await File.WriteAllTextAsync(Path.Combine(evidence, "initial.hex"), Convert.ToHexString(initialEquipment!));
                // The fixed 16-byte equipment tail is preceded by the learned
                // vector. Qualify the one unique current-skill vector before it.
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
                Require(candidates.Count == 1, "Starball initial learned vector is ambiguous.");
                foreach (var value in candidates[0]) { initialVector[value.Key] = value.Value; learned[value.Key] = value.Value; }
                if (branch >= 0) await probe.SelectStarballExpert(branch);
                if (Environment.GetEnvironmentVariable("HXSY_STARBALL_ROAD_EFFECTS") is { Length: > 0 } roadEffects)
                {
                    var profile = progress.GetOrCreate(character);
                    var nodes = StarballRoadSelection(resources, profile, roadEffects.Split(',').Select(uint.Parse).ToArray());
                    await File.WriteAllTextAsync(Path.Combine(evidence, "road-selection.json"), JsonSerializer.Serialize(nodes));
                    var pendingNodes = nodes.Except(profile.AdventureRoadNodes).ToArray();
                    if (pendingNodes.Length != 0) await probe.LearnStarballRoad(pendingNodes);
                }
                await WriteStarballRegistrationsAsync(evidence, initialVector, learned, registrationFrames);
                Console.WriteLine($"STARBALL native role={character.Id}; level={loaded.Level}; weapon={weapon.Id}; " +
                    $"skills={definitions.Length}; registered={string.Join(',', learned.Keys.Order())}; evidence={evidence}");
                var executed = 0;
                var accepted = 0;
                for (var round = 1; round <= rounds; round++)
                {
                    var roundSkills = round == 1
                        ? definitions
                        : definitions.Take(Math.Min(roundTwoCount, definitions.Length)).ToArray();
                    foreach (var skill in roundSkills)
                    {
                        var receipt = await probe.ProbeStarballSkill(skill, round, observeMilliseconds, releasePoints,
                            destinyGenerator, learned.ContainsKey(skill.SkillId));
                        receipts.Add(receipt);
                        executed++;
                        if (receipt.Accepted) accepted++;
                        await File.WriteAllTextAsync(Path.Combine(evidence, "receipts.json"),
                            JsonSerializer.Serialize(receipts, new JsonSerializerOptions { WriteIndented = true }));
                        await WriteStarballSummaryAsync(evidence, receipts, aborted);
                        Console.WriteLine($"STARBALL skill={skill.SkillId}/{skill.Name} accepted={receipt.Accepted} " +
                            $"actions={receipt.Actions} results={receipt.Results.Length} hp={receipt.TargetHpDelta} " +
                            $"buffs={receipt.SelfBuffs.Length + receipt.TargetBuffs.Length} " +
                            $"points={receipt.DestinyBefore}->{receipt.DestinyAfter}");
                    }
                }
                await WriteStarballRegistrationsAsync(evidence, initialVector, learned, registrationFrames);
                Console.WriteLine($"STARBALL accepted={accepted}/{executed}; evidence={evidence}");
                // A qualified-cast assertion is opt-in: partial refusal is the
                // normal diagnostic outcome for unregistered definitions, and
                // must not hide the remaining skills' evidence.
                if (Environment.GetEnvironmentVariable("HXSY_STARBALL_REQUIRE_ACCEPTED") == "1")
                    Require(receipts.All(receipt => receipt.Accepted),
                        "A starball cast was refused; inspect receipts.json for the native refusal frames.");
            }
            catch (Exception error)
            {
                aborted = error.GetType().Name + ": " + error.Message;
                Console.WriteLine($"STARBALL aborted after {receipts.Count} skill(s): {aborted}; evidence={evidence}");
                throw;
            }
            finally
            {
                try
                {
                    capture?.Dispose();
                    capture = null;
                    await File.WriteAllTextAsync(Path.Combine(evidence, "receipts.json"),
                        JsonSerializer.Serialize(receipts, new JsonSerializerOptions { WriteIndented = true }));
                    await WriteStarballSummaryAsync(evidence, receipts, aborted);
                    await WriteStarballRegistrationsAsync(evidence, initialVector, learned, registrationFrames);
                }
                catch (Exception error) { Console.Error.WriteLine($"STARBALL evidence write incomplete: {error.Message}"); }
            }
        }
        catch (Exception error)
        {
            if (aborted is null) aborted = error.GetType().Name + ": " + error.Message;
            Console.Error.WriteLine($"STARBALL setup/run failure: {error.GetType().Name}: {error.Message}; evidence={evidence}");
            throw;
        }
        finally
        {
            try
            {
                if (role is not null)
                {
                    try { await role.ClearStarballDummies(); }
                    catch (Exception error) when (error is IOException or InvalidOperationException
                        or InvalidDataException or ObjectDisposedException or OperationCanceledException)
                    { Console.Error.WriteLine($"STARBALL remaining dummy cleanup: {error.Message}"); }
                    await role.Close();
                }
                if (character is not null)
                {
                    await WaitReleased(fixture.Target, character);
                    released = true;
                }
                await fixture.DisposeAsync();
                disposed = true;
            }
            catch (Exception error)
            {
                Console.Error.WriteLine($"STARBALL fixture retained for exact owner recovery: {error.Message}; " +
                    $"evidence={evidence}; released={released}; disposed={disposed}");
            }
            Console.WriteLine($"STARBALL fixture released={released}; disposed={disposed}; evidence={evidence}");
        }
    }

    private static uint StarballSelector(PlayerSkillDefinition skill)
        => uint.TryParse(skill.Source!.RawFields[31], NumberStyles.Integer, CultureInfo.InvariantCulture, out var selector)
            ? selector : 0;

    private static int StarballWindowMilliseconds(PlayerSkillDefinition skill, int observeMilliseconds)
    {
        var cooldownMilliseconds = double.TryParse(skill.Source!.RawFields[37], NumberStyles.Float,
            CultureInfo.InvariantCulture, out var cooldown) ? cooldown * 100 : 0;
        var window = Math.Max(observeMilliseconds, cooldownMilliseconds + 1000);
        // Release selectors consume their current destiny points and block the
        // next generation for duration*2 tenths; keep their own full window.
        if (StarballSelector(skill) is 35 or 36)
        {
            var durationTenths = double.TryParse(skill.Source.RawFields[64], NumberStyles.Float,
                CultureInfo.InvariantCulture, out var duration) ? duration : 0;
            window += durationTenths * 2 * 100 + 1500;
        }
        return checked((int)Math.Min(window, 120000));
    }

    private static void ObserveStarballRegistration(byte[] packet, ConcurrentDictionary<ushort, ushort> learned)
    {
        var id = Id(packet);
        if (id == PlayerSkillRegistrationPackets.Message && packet.Length == 12)
            learned[BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(2))] = BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(6));
        else if (id == PlayerSkillRegistrationPackets.ValuesMessage && packet.Length >= 6)
        {
            var count = BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(2));
            if (packet.Length < 4 + count * 4) return;
            for (var index = 0; index < count; index++)
                learned[BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(4 + index * 4))] =
                    BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(6 + index * 4));
        }
        else if (id == PlayerSkillRegistrationPackets.ReplacementMessage && packet.Length >= 12)
        {
            var previous = BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(2));
            learned.TryRemove(previous, out _);
            learned[BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(4))] = BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(10));
        }
        else if (id == PlayerSkillRegistrationPackets.LearnedSetMessage && packet.Length >= 8)
        {
            // Full learned-set replacement: u32 field32, u16 count, then
            // interleaved key/value/definition words. Raw0 is native identity.
            var count = BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(6));
            if (count > 512 || packet.Length < 8 + count * 6) return;
            learned.Clear();
            for (var index = 0; index < count; index++)
                learned[BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(8 + index * 6))] =
                    BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(10 + index * 6));
        }
    }

    private static async Task WriteStarballRegistrationsAsync(string evidence, IReadOnlyDictionary<ushort, ushort> initialVector,
        IReadOnlyDictionary<ushort, ushort> learned, IEnumerable<object> frames)
    {
        var payload = new
        {
            InitialVector = initialVector.OrderBy(pair => pair.Key).ToArray(),
            Registrations = learned.OrderBy(pair => pair.Key).ToArray(),
            NativeRegistrationPackets = frames.ToArray()
        };
        await File.WriteAllTextAsync(Path.Combine(evidence, "registrations.json"),
            JsonSerializer.Serialize(payload, new JsonSerializerOptions { WriteIndented = true }));
    }

    private static async Task WriteStarballSummaryAsync(string evidence, IReadOnlyList<StarballWireReceipt> receipts, string? aborted)
    {
        var summary = new
        {
            Skills = receipts.Select(receipt => new
            {
                receipt.Round, receipt.Skill, receipt.Name, receipt.Registered, receipt.Accepted, receipt.Actions,
                Results = receipt.Results.Length, HpDelta = receipt.TargetHpDelta,
                BuffCount = receipt.SelfBuffs.Length + receipt.TargetBuffs.Length,
                SelfBuffEffectIds = receipt.SelfBuffs.Select(buff => buff.Effect).ToArray(),
                TargetBuffEffectIds = receipt.TargetBuffs.Select(buff => buff.Effect).ToArray(),
                PointsBefore = receipt.DestinyBefore, PointsAfter = receipt.DestinyAfter,
                receipt.FailureHex, receipt.RefusalHex
            }),
            AcceptedSkills = receipts.Where(receipt => receipt.Accepted)
                .Select(receipt => new { receipt.Round, receipt.Skill, receipt.Name }).ToArray(),
            RefusedSkills = receipts.Where(receipt => !receipt.Accepted)
                .Select(receipt => new { receipt.Round, receipt.Skill, receipt.Name, receipt.FailureHex, receipt.RefusalHex }).ToArray(),
            Totals = new
            {
                Attempts = receipts.Count,
                Accepted = receipts.Count(receipt => receipt.Accepted),
                Refused = receipts.Count(receipt => !receipt.Accepted),
                Registered = receipts.Count(receipt => receipt.Registered),
                Actions = receipts.Sum(receipt => receipt.Actions),
                Results = receipts.Sum(receipt => receipt.Results.Length),
                HpDelta = receipts.Sum(receipt => receipt.TargetHpDelta),
                Buffs = receipts.Sum(receipt => receipt.SelfBuffs.Length + receipt.TargetBuffs.Length)
            },
            Aborted = aborted
        };
        await File.WriteAllTextAsync(Path.Combine(evidence, "summary.json"),
            JsonSerializer.Serialize(summary, new JsonSerializerOptions { WriteIndented = true }));
    }

    private static async Task<byte[]?> WaitStarballFrameAsync(ConcurrentQueue<(long At, byte[] Packet)> observed, int baseline,
        Func<byte[], bool> accept, TimeSpan timeout)
    {
        var started = Stopwatch.GetTimestamp();
        while (Stopwatch.GetElapsedTime(started) < timeout)
        {
            var frames = observed.ToArray();
            for (var index = baseline; index < frames.Length; index++)
                if (accept(frames[index].Packet)) return frames[index].Packet;
            await Task.Delay(20);
        }
        return null;
    }

    private static StarballBuffObservation StarballBuff((long At, byte[] Packet) frame, long started)
    {
        var id = Id(frame.Packet);
        return new(Stopwatch.GetElapsedTime(started, frame.At).TotalMilliseconds, id,
            BinaryPrimitives.ReadUInt32LittleEndian(frame.Packet.AsSpan(2)),
            BinaryPrimitives.ReadUInt32LittleEndian(frame.Packet.AsSpan(6)),
            id == BuffPackets.AddMessage ? BinaryPrimitives.ReadInt32LittleEndian(frame.Packet.AsSpan(10)) : null,
            Convert.ToHexString(frame.Packet));
    }

    private static bool IsStarballFrame(ushort id) => id is 40994 or 16863 or 42606 or 63186 or 8941 or 219
        or 17501 or 28356 or 28336 or 41655 or 61419 or 49406 or 45144 or 53742 or 59414 or 65238
        or 23855 or 23181 or 37227 or 47988 or 57191 or CharacterResourcePackets.ClassResourceMessage
        or RequestFailurePackets.FailureMessage;

    // Connected, fully qualified road path to each requested passive. It copies
    // the Whip probe's current BFS policy; no path is fabricated from index order.
    private static IReadOnlyList<uint> StarballRoadSelection(ClientResourceCatalog resources,
        CharacterInitialProfile profile, uint[] wanted)
    {
        var road = new ClientAdventureRoadCatalog(resources, new(resources)).Get(profile.ClassMask);
        var effects = new ClientAdventureRoadEffectCatalog(resources);
        var selected = profile.AdventureRoadNodes.ToHashSet();
        foreach (var effectId in wanted)
        {
            var targets = road.Nodes.Values.Where(node => node.DefinitionIds.Contains(effectId))
                .Select(node => node.Position).ToHashSet();
            Require(targets.Count > 0, "Requested passive has no current road source: " + effectId);
            var queue = new Queue<uint[]>();
            queue.Enqueue(selected.ToArray());
            var visited = selected.ToHashSet();
            uint[]? chosen = null;
            while (queue.TryDequeue(out var path))
            {
                if (path.Any(targets.Contains)) { chosen = path; break; }
                foreach (var next in road.Nodes.Keys.Where(position => !visited.Contains(position)
                    && path.Any(value => Math.Abs((int)(value / 9) - (int)(position / 9))
                        + Math.Abs((int)(value % 9) - (int)(position % 9)) == 1)))
                {
                    var proposal = path.Append(next).ToArray();
                    try { effects.RequireLearnable(profile with { AdventureRoadNodes = road.ValidateSelection(profile.Level, proposal) }); }
                    catch (InvalidDataException error)
                    { Console.WriteLine($"STARBALL road candidate={next}; reason={error.Message}"); continue; }
                    visited.Add(next);
                    queue.Enqueue(proposal);
                }
            }
            Require(chosen is not null, "No fully qualified connected road path to passive " + effectId);
            selected.UnionWith(chosen!);
        }
        return road.ValidateSelection(profile.Level, selected.Order());
    }

    private sealed record StarballSelectionAttempt(int Attempt, double PreparationMilliseconds, bool Accepted,
        string? PreparationHex, double ReleaseMilliseconds, bool Cancelled, string? CancellationHex, bool ConnectionAlive);

    // Duration/actor/effect are the native BuffPackets fields decoded verbatim;
    // effect ids are what the class-resource and Buff consumers actually read.
    private sealed record StarballBuffObservation(double Ms, ushort Id, uint Actor, uint Effect,
        int? RemainingTenths, string Hex);

    private sealed record StarballWireReceipt(int Round, ushort Skill, string Name, uint Mode, int Opcode, uint Target,
        bool Registered, bool Accepted, int Actions, object[] Results, long TargetHpDelta,
        StarballBuffObservation[] SelfBuffs, StarballBuffObservation[] TargetBuffs,
        int DestinyBefore, int DestinyAfter, string? FailureHex, string? RefusalHex, object[] Frames,
        object[] Gather, StarballSelectionAttempt[]? Selection);

    private sealed partial class Role
    {
        private readonly HashSet<uint> starballDummies = [];
        private int starballDestiny;

        internal void ObserveStarballResource(byte[] packet)
        {
            if (Id(packet) == CharacterResourcePackets.ClassResourceMessage && packet.Length == 10
                && BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(2)) == StarballProfessionMask)
            {
                var value = BinaryPrimitives.ReadInt32LittleEndian(packet.AsSpan(6));
                if (value >= 0) Volatile.Write(ref starballDestiny, value);
            }
        }

        private int StarballDestiny => Volatile.Read(ref starballDestiny);

        internal async Task SelectStarballExpert(short branch)
        {
            using var selected = zone!.Observe(packet => Id(packet) == ActorStatePackets.PropertyAbsoluteMessage
                && packet.Length >= 12 && BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(2)) == Character.Id
                && BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(6)) == 1049
                && BitConverter.ToSingle(packet, 8) == branch, 4);
            await zone.Send(new PacketWriter(WeaponExpertPackets.ChangeRequest).U16(checked((ushort)branch)).Build());
            using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(15));
            _ = await selected.ReadAsync(deadline.Token);
            // The native change publishes the branch's genuine registration
            // frames; record them, never synthesize a learned entry here.
            await Task.Delay(250);
            Console.WriteLine($"STARBALL specialization selected through native request: branch={branch}");
        }

        internal async Task LearnStarballRoad(uint[] nodes)
        {
            using var learned = zone!.Observe(packet => Id(packet) == 52112, 4);
            var request = new PacketWriter(AdventureRoadPackets.LearnRequest).U16(checked((ushort)nodes.Length));
            foreach (var node in nodes) request.U32(node);
            await zone.Send(request.Build());
            using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(15));
            var state = (await learned.ReadAsync(deadline.Token)).Payload;
            var count = BinaryPrimitives.ReadUInt16LittleEndian(state.AsSpan(6));
            var actual = Enumerable.Range(0, count)
                .Select(index => BinaryPrimitives.ReadUInt32LittleEndian(state.AsSpan(8 + 4 * index))).ToHashSet();
            Require(nodes.All(actual.Contains), "Native road result did not commit the requested connected starball selection.");
            Console.WriteLine($"STARBALL adventure road selected through native request: nodes={string.Join(',', nodes)}");
        }

        internal async Task<uint> SpawnStarballDummy()
        {
            using var born = zone!.Observe(packet => Id(packet) == GmChatPackets.ReplyMessage
                && Encoding.UTF8.GetString(packet).Contains("场景目标ID：", StringComparison.Ordinal), 8);
            using var visible = zone.Observe(packet => Id(packet) == SceneEntityPackets.SpawnMessage
                && packet.Length >= 8 && BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(6)) == StarballDummyBiologyId, 32);
            await Gm("gm spawn " + StarballDummyBiologyId + " 1");
            using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(15));
            var reply = await born.ReadAsync(deadline.Token);
            var match = Regex.Match(Encoding.UTF8.GetString(reply.Payload), "场景目标ID：0x([0-9A-Fa-f]{8})");
            Require(match.Success, "Starball dummy exact actor identity is missing.");
            var target = uint.Parse(match.Groups[1].Value, NumberStyles.HexNumber);
            starballDummies.Add(target);
            byte[] spawn;
            do { spawn = (await visible.ReadAsync(deadline.Token)).Payload; }
            while (BinaryPrimitives.ReadUInt32LittleEndian(spawn.AsSpan(2)) != target);
            // Spawn is at the current role position; preserve the native target
            // selection so targeted modes4/5 and the HP delta share one actor.
            await zone.Send(new PacketWriter(TargetSelectionRequests.SelectionMessage).U32(target).Build());
            return target;
        }

        internal async Task KillStarballDummy(uint target)
        {
            try { await Gm("gm killtarget " + target); }
            catch (Exception error) when (error is InvalidOperationException or InvalidDataException
                or IOException or ObjectDisposedException or OperationCanceledException)
            { Console.WriteLine($"STARBALL exact dummy cleanup actor=0x{target:X8}: {error.Message}"); }
            starballDummies.Remove(target);
        }

        internal async Task ClearStarballDummies()
        {
            foreach (var target in starballDummies.ToArray()) await KillStarballDummy(target);
        }

        internal async Task<object[]> GatherStarballDestiny(PlayerSkillDefinition generator, uint target,
            int desired, int observeMilliseconds)
        {
            Require(StarballSelector(generator) == 33, "Starball destiny generation requires a current selector33 skill.");
            var mode = generator.Targeting?.TargetMode ?? 0;
            var centered = mode <= 3;
            var opcode = centered ? CombatRequests.CenteredSkillMessage : CombatRequests.TargetedSkillMessage;
            var cooldownMilliseconds = double.TryParse(generator.Source!.RawFields[37], NumberStyles.Float,
                CultureInfo.InvariantCulture, out var cooldown) ? cooldown * 100 : 0;
            var windowMilliseconds = Math.Max(observeMilliseconds, cooldownMilliseconds + 1000);
            var attempts = new List<object>();
            var failures = 0;
            var lastCastAt = 0L;
            var generatorFrames = new ConcurrentQueue<(long At, byte[] Packet)>();
            // A short-lived guard acknowledges genuine native rejections so a
            // refused generator never poisons the next bounded native read.
            using var guard = zone!.Observe(packet =>
            {
                var id = Id(packet);
                if (id == RequestFailurePackets.FailureMessage) zone.AcknowledgeExpectedFailure(packet);
                if (id == SkillCastPackets.StartMessage) generatorFrames.Enqueue((Stopwatch.GetTimestamp(), packet));
                return false;
            }, 8);
            while (StarballDestiny < desired && attempts.Count < 12)
            {
                var before = StarballDestiny;
                var baseline = generatorFrames.Count;
                await zone.Send(new PacketWriter(opcode)
                    .U16(generator.SkillId).U32(centered ? 0 : target).U16(0).Build());
                lastCastAt = Stopwatch.GetTimestamp();
                var started = Stopwatch.GetTimestamp();
                var refused = false;
                while (true)
                {
                    if (StarballDestiny > before) break;
                    refused = generatorFrames.ToArray().Skip(baseline).Any(frame =>
                        Id(frame.Packet) == SkillCastPackets.StartMessage && frame.Packet.Length == 14
                        && BinaryPrimitives.ReadUInt16LittleEndian(frame.Packet.AsSpan(2)) == generator.SkillId
                        && frame.Packet[12] == 0);
                    if (refused) break;
                    if (Stopwatch.GetElapsedTime(started) >= TimeSpan.FromMilliseconds(Math.Min(windowMilliseconds, 6000))) break;
                    await Task.Delay(25);
                }
                var increased = StarballDestiny > before;
                attempts.Add(new { Skill = generator.SkillId, Before = before, After = StarballDestiny, Increased = increased, Refused = refused });
                if (refused) break;
                if (!increased)
                {
                    failures++;
                    if (failures >= 2) break;
                    await Task.Delay(1000);
                    continue;
                }
                failures = 0;
                if (StarballDestiny >= desired) break;
                var remaining = windowMilliseconds - Stopwatch.GetElapsedTime(started).TotalMilliseconds;
                if (remaining > 0) await Task.Delay(TimeSpan.FromMilliseconds(remaining));
            }
            // The generator's native cast interval (source ordinal9, tenths) is
            // an authoritative short-skill gate. The consumer cast must not
            // arrive inside it, or a qualified release is honestly refused.
            if (attempts.Count != 0)
            {
                var castGateMilliseconds = double.TryParse(generator.Source!.RawFields[9], NumberStyles.Float,
                    CultureInfo.InvariantCulture, out var castGate) ? castGate * 100 : 0;
                var settle = Stopwatch.GetElapsedTime(lastCastAt).TotalMilliseconds;
                var wait = castGateMilliseconds + 250 - settle;
                if (wait > 0) await Task.Delay(TimeSpan.FromMilliseconds(wait));
            }
            if (attempts.Count != 0)
                Console.WriteLine($"STARBALL destiny generator={generator.SkillId} points={StarballDestiny}/{desired} attempts={attempts.Count}");
            return attempts.ToArray();
        }

        private async Task<StarballSelectionAttempt[]> CastStarballSelection(
            ConcurrentQueue<(long At, byte[] Packet)> observed, PlayerSkillDefinition skill)
        {
            var attempts = new List<StarballSelectionAttempt>();
            var centered = new PacketWriter(CombatRequests.CenteredSkillMessage).U16(skill.SkillId).U32(0).U16(0).Build();
            for (var attempt = 1; attempt <= 2; attempt++)
            {
                var baseline = observed.Count;
                var sentAt = Stopwatch.GetTimestamp();
                await zone!.Send(centered);
                var preparation = await WaitStarballFrameAsync(observed, baseline,
                    packet => Id(packet) == SkillCastPackets.StartMessage && packet.Length == 14
                        && BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(2)) == skill.SkillId, TimeSpan.FromSeconds(5));
                var preparationMilliseconds = Stopwatch.GetElapsedTime(sentAt).TotalMilliseconds;
                var acceptedPreparation = preparation is not null && preparation[12] != 0;
                byte[]? cancellation = null;
                var releaseMilliseconds = 0d;
                if (acceptedPreparation)
                {
                    // Current held input: preparation first, short release after
                    // a roughly 500 ms hold. ReleasePreparationMessage is the
                    // empty current C44639 cancel entry; it is not a skill.
                    var hold = 500 - Stopwatch.GetElapsedTime(sentAt).TotalMilliseconds;
                    if (hold > 0) await Task.Delay(TimeSpan.FromMilliseconds(hold));
                    var releaseSentAt = Stopwatch.GetTimestamp();
                    await zone.Send(new PacketWriter(CombatRequests.ReleasePreparationMessage).Build());
                    cancellation = await WaitStarballFrameAsync(observed, baseline,
                        packet => Id(packet) == SkillCastPackets.CancellationMessage && packet.Length >= 9
                            && BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(2)) == Character.Id
                            && BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(6)) == skill.SkillId, TimeSpan.FromSeconds(5));
                    releaseMilliseconds = Stopwatch.GetElapsedTime(releaseSentAt).TotalMilliseconds;
                }
                var alive = true;
                try { await Move(); }
                catch (Exception error) when (error is IOException or InvalidOperationException
                    or ObjectDisposedException or OperationCanceledException)
                {
                    alive = false;
                    Console.WriteLine($"STARBALL selection liveness check failed: {error.Message}");
                }
                attempts.Add(new(attempt, preparationMilliseconds, acceptedPreparation,
                    preparation is null ? null : Convert.ToHexString(preparation),
                    releaseMilliseconds, cancellation is not null, cancellation is null ? null : Convert.ToHexString(cancellation), alive));
                if (!alive) break;
                // Allow one genuine retry after the native cancel has settled.
                if (attempt == 1) await Task.Delay(1000);
            }
            return attempts.ToArray();
        }

        internal async Task<StarballWireReceipt> ProbeStarballSkill(PlayerSkillDefinition skill, int round,
            int observeMilliseconds, int releasePoints, PlayerSkillDefinition destinyGenerator, bool registered)
        {
            var selector = StarballSelector(skill);
            var target = await SpawnStarballDummy();
            try
            {
                var gather = new List<object>();
                // Every selector 35/36 definition is prepared through the real
                // native resource path even when its registration is absent:
                // the point accumulation and the honest refusal are both
                // evidence. No skill is gated out of the matrix.
                if (selector is 35 or 36)
                    gather.AddRange(await GatherStarballDestiny(destinyGenerator, target, releasePoints, observeMilliseconds));
                var observed = new ConcurrentQueue<(long At, byte[] Packet)>();
                // This local queue is the single fan-out owned by this skill; the
                // observation channel is not read here, so the callback must
                // store the immutable frame and never depend on its capacity.
                using var watch = zone!.Observe(packet =>
                {
                    var id = Id(packet);
                    if (id == RequestFailurePackets.FailureMessage) zone.AcknowledgeExpectedFailure(packet);
                    if (IsStarballFrame(id)) observed.Enqueue((Stopwatch.GetTimestamp(), packet));
                    return false;
                }, 16);
                var destinyBefore = StarballDestiny;
                var started = Stopwatch.GetTimestamp();
                var mode = skill.Targeting?.TargetMode ?? 0;
                // Current Map admission requires centered == (target mode <= 3);
                // modes 4 and 5 are both targeted requests.
                var centered = mode <= 3;
                var opcode = centered ? CombatRequests.CenteredSkillMessage : CombatRequests.TargetedSkillMessage;
                StarballSelectionAttempt[]? selection = null;
                if (selector == 34) selection = await CastStarballSelection(observed, skill);
                else
                {
                    await zone.Send(new PacketWriter(opcode).U16(skill.SkillId).U32(centered ? 0 : target).U16(0).Build());
                    await Task.Delay(TimeSpan.FromMilliseconds(StarballWindowMilliseconds(skill, observeMilliseconds)));
                }
                var frames = observed.ToArray();
                var destinyAfter = StarballDestiny;
                var starts = frames.Where(frame => Id(frame.Packet) == SkillCastPackets.StartMessage && frame.Packet.Length == 14
                    && BinaryPrimitives.ReadUInt16LittleEndian(frame.Packet.AsSpan(2)) == skill.SkillId).ToArray();
                var results = frames.Where(frame => Id(frame.Packet) == SkillResultPackets.Message && frame.Packet.Length >= 20
                        && BinaryPrimitives.ReadUInt32LittleEndian(frame.Packet.AsSpan(8)) == Character.Id)
                    .Select(frame => (object)new
                    {
                        Ms = Stopwatch.GetElapsedTime(started, frame.At).TotalMilliseconds,
                        Caster = BinaryPrimitives.ReadUInt32LittleEndian(frame.Packet.AsSpan(8)),
                        Skill = BinaryPrimitives.ReadUInt16LittleEndian(frame.Packet.AsSpan(2)),
                        Target = BinaryPrimitives.ReadUInt32LittleEndian(frame.Packet.AsSpan(4)),
                        Value = BinaryPrimitives.ReadInt32LittleEndian(frame.Packet.AsSpan(12)),
                        Flags = BinaryPrimitives.ReadUInt32LittleEndian(frame.Packet.AsSpan(16)),
                        Hex = Convert.ToHexString(frame.Packet)
                    }).ToArray();
                var buffPackets = frames.Where(frame => Id(frame.Packet) is BuffPackets.AddMessage or BuffPackets.RemoveMessage
                    && frame.Packet.Length >= 11).ToArray();
                var selfBuffs = buffPackets.Where(frame =>
                        BinaryPrimitives.ReadUInt32LittleEndian(frame.Packet.AsSpan(2)) == Character.Id)
                    .Select(frame => StarballBuff(frame, started)).ToArray();
                var targetBuffs = buffPackets.Where(frame =>
                        BinaryPrimitives.ReadUInt32LittleEndian(frame.Packet.AsSpan(2)) == target)
                    .Select(frame => StarballBuff(frame, started)).ToArray();
                var hp = frames.Where(frame => Id(frame.Packet) == ActorStatePackets.PropertyDeltaMessage
                        && frame.Packet.Length == 12
                        && BinaryPrimitives.ReadUInt32LittleEndian(frame.Packet.AsSpan(2)) == target
                        && BinaryPrimitives.ReadUInt16LittleEndian(frame.Packet.AsSpan(6)) == ActorStatePackets.CurrentHpProperty)
                    .Sum(frame => (long)BinaryPrimitives.ReadInt32LittleEndian(frame.Packet.AsSpan(8)));
                var failurePacket = frames.Where(frame => Id(frame.Packet) == RequestFailurePackets.FailureMessage)
                    .Select(frame => frame.Packet).FirstOrDefault();
                var refusalPacket = frames.Where(frame => Id(frame.Packet) == SkillCastPackets.StartMessage
                        && frame.Packet.Length == 14
                        && BinaryPrimitives.ReadUInt16LittleEndian(frame.Packet.AsSpan(2)) == skill.SkillId
                        && frame.Packet[12] == 0)
                    .Select(frame => frame.Packet).FirstOrDefault();
                var actions = frames.Count(frame => Id(frame.Packet) is SkillCastPackets.ActionMessage or SkillCastPackets.ChainTargetsMessage);
                // 53309 acceptance is owned by its explicit preparation/cancel
                // attempts (raw S40994/S63186 hex retained there), never by a
                // generic start vector alone.
                var accepted = selector == 34
                    ? selection is not null && selection.Any(attempt => attempt.Accepted)
                    : starts.Any(frame => frame.Packet[12] != 0);
                var receipt = new StarballWireReceipt(round, skill.SkillId, skill.Name, mode, opcode, target, registered,
                    accepted, actions, results, hp, selfBuffs, targetBuffs,
                    destinyBefore, destinyAfter,
                    failurePacket is null ? null : Convert.ToHexString(failurePacket),
                    refusalPacket is null ? null : Convert.ToHexString(refusalPacket),
                    frames.Select(frame => (object)new
                    {
                        Ms = Stopwatch.GetElapsedTime(started, frame.At).TotalMilliseconds,
                        Id = Id(frame.Packet), Hex = Convert.ToHexString(frame.Packet)
                    }).ToArray(), gather.ToArray(), selection);
                return receipt;
            }
            finally
            {
                await KillStarballDummy(target);
            }
        }
    }
}
