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
    // Explicit current-client wire diagnosis against the running development fleet.
    // Setup touches this fixture's released owner only; combat uses native input.
    internal static async Task WhipDummy()
    {
        var evidence = Path.GetFullPath("work/logs/20261017/whip-native-" + DateTimeOffset.UtcNow.ToString("HHmmss"));
        Directory.CreateDirectory(evidence);
        using var health = await http.GetAsync("/health");
        var healthBody = await health.Content.ReadAsStringAsync();
        await File.WriteAllTextAsync(Path.Combine(evidence, "gateway-health.json"), healthBody);
        using var healthDocument = JsonDocument.Parse(healthBody);
        Require(health.IsSuccessStatusCode && healthDocument.RootElement.GetProperty("status").GetString() == "ready",
            "Whip wire probe requires a ready Gateway; no fixture created.");
        var fixture = await DevelopmentDatabaseTestFixture.CreateAsync("whip-native");
        Console.WriteLine($"WHIP setup prefix={fixture.Prefix}; evidence={evidence}");
        var resources = new ClientResourceCatalog(ClientResourceIdentity.DatabasePath(Directory.GetCurrentDirectory()),
            ClientResourceIdentity.GameSha256, ClientResourceIdentity.PackageIndexSha256);
        var items = new ClientItemCatalog(new(resources.DatabasePath, resources.GameSha256, resources.PackageIndexSha256), resources);
        var catalog = new ClientSkillCatalog(resources);
        var programs = new ClientCombatEffectProgramCatalog(new(resources), new(resources));
        var strict = Environment.GetEnvironmentVariable("HXSY_WHIP_STRICT") == "1";
        var autoPrepare = strict && Environment.GetEnvironmentVariable("HXSY_WHIP_AUTO_PREPARE") != "0";
        ushort[] order = [52555, 52560, 52551, 52552, 52553, 52554, 52556, 52557, 52558, 52559, 52561, 53000];
        if (Environment.GetEnvironmentVariable("HXSY_WHIP_PROBE_SKILLS") is { Length: > 0 } selected)
            order = selected.Split(',').Select(ushort.Parse).ToArray();
        var branch = short.TryParse(Environment.GetEnvironmentVariable("HXSY_WHIP_EXPERT_BRANCH"), out var requestedBranch)
            ? requestedBranch : (short)-1;
        Require(branch is >= -1 and <= 1, "Select one actual specialization branch or the unselected baseline.");
        var expertLevel = ushort.TryParse(Environment.GetEnvironmentVariable("HXSY_WHIP_EXPERT_LEVEL"), out var requestedLevel)
            ? requestedLevel : (ushort)1;
        var definitions = order.Select(id => catalog.Definitions.Single(s => s.SkillId == id && s.ClassMask == 131072)).ToArray();
        var includeRegisteredSkills = Environment.GetEnvironmentVariable("HXSY_WHIP_ALL_REGISTERED") == "1";
        // Native grants are observed after entry. Prepare the current profession's
        // possible appended costs before inventory admission, as in Scythe; the
        // normal learned/owner gates still decide which inputs may actually cast.
        IEnumerable<PlayerSkillDefinition> costSources = includeRegisteredSkills
            ? catalog.Definitions.Where(skill => skill.ClassMask == 131072 && skill.Kind is 2 or 18
                && skill.Targeting is { TargetMode: <= 4 }) : definitions;
        var castItemSupplies = costSources.Select(skill => uint.TryParse(skill.Source!.RawFields[35], out var item) ? item : 0)
            .Where(item => item != 0).Distinct().Order().ToArray();
        var strengthening = new ClientStrengtheningAttributeCatalog(resources, items.GetItem, new(resources));
        var weapon = resources.GetAll("C_Item.ini").Where(row => row.ClientId is > 0 && row.Fields.Length == 69
            && row.Fields[8] == "24" && row.Fields[9] == "9").Select(row => items.GetItem(row.ClientId!.Value))
            .Where(item => item is { RequiredLevel: <= 85, EquipmentSlot: 5, EquipmentGroup: 0 })
            .OrderBy(item => item!.RequiredLevel).ThenBy(item => item!.Id).FirstOrDefault(item =>
            {
                try { _ = strengthening.GetDefinition(item!.Id); return true; }
                catch (InvalidDataException error) { Console.WriteLine($"WHIP setup weapon={item!.Id}: {error.Message}"); return false; }
            }) ?? throw new InvalidDataException("No current whip with qualified equipment/strengthening definitions.");
        var account = fixture.AccountName("whip");
        var password = Convert.ToHexString(RandomNumberGenerator.GetBytes(20));
        using var registered = await http.PostAsJsonAsync("/api/accounts/register", new { account, password });
        Require(registered.IsSuccessStatusCode, "Whip fixture registration failed.");
        var accountId = new CharacterStore(fixture.Target).GetOrCreateLocalAccount(LocalAccountStore.LegacyLogin(account));
        fixture.RecordAccount(accountId, account);
        var character = fixture.CreateCharacter(accountId, 0, "whip", 131072);
        new CharacterProgressStore(fixture.Target).GetOrCreate(character);
        var initial = StarterInventory.ForClass(131072).Where(value => value.ContainerId != 1 || value.Slot != 5)
            .Select(value => new InitialInventoryItem(value.ContainerId, value.Slot, value.TemplateId, value.Quantity, value.BindFlags, value.Field58)).ToList();
        initial.Add(new(1, 5, weapon.Id, 1, Field58: 100));
        foreach (var id in castItemSupplies)
            initial.Add(new(0, checked((ushort)(29 - initial.Count(value => value.ContainerId == 0))), id, 10));
        new InventoryStore(fixture.Target, items.GetItem).EnsureInitial(accountId, character.Id, "whip-native-dummy",
            [new(0, 30), new(1, 32, InventoryContainerKind.Equipment)], initial);
        try
        {
        using (var db = BusinessDatabase.Open(fixture.Target))
        using (var tx = db.BeginTransaction())
        {
            new CharacterExperienceStore(new(resources), new(resources, items.GetItem, new(resources)))
                .SetLevelInTransaction(db, tx, character.Id, 85);
            if (branch >= 0)
            {
                var progress = new CharacterProgressStore(fixture.Target);
                var profile = progress.GetOrCreate(db, tx, character);
                var state = new ClientWeaponExpertCatalog(resources).Initialize(85, 131072, profile.WeaponExpert);
                state = state.Replace(131072, branch, state.Weapons[131072][branch] with { Level = expertLevel });
                new ClientWeaponExpertEffectCatalog(resources).RequireLearnable(profile with { WeaponExpert = state with { SelectedBranch = branch } });
                CharacterProfilePersistence.Patch(db, tx, character.Id,
                    new Dictionary<string, object?> { [nameof(CharacterInitialProfile.WeaponExpert)] = state });
            }
            tx.Commit();
        }
        }
        catch { await fixture.DisposeAsync(); throw; }
        if (ushort.TryParse(Environment.GetEnvironmentVariable("HXSY_WHIP_PROBE_MAP"), out var destination))
        {
            var scene = resources.GetSceneForMap(destination) ?? throw new InvalidDataException("Whip diagnostic map is missing.");
            var entry = new ClientSceneEntryCatalog(resources).Resolve(destination, scene);
            Require(new CharacterLocationStore(fixture.Target).Save(accountId, character.Id,
                new(destination, scene, 0, entry.Position, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds())), "Whip fixture location was rejected.");
        }
        // Capture only the fixture's offline inputs. Native specialization/road
        // acknowledgements below update this expected profile before rebuilding.
        var preparedProfile = strengthening.InitializeAdventureRoad(new CharacterProgressStore(fixture.Target).GetOrCreate(character));
        var preparedInventory = new InventoryStore(fixture.Target, items.GetItem).Get(accountId, character.Id);
        Require(castItemSupplies.All(id => preparedInventory.Items.Where(item => item.ContainerId == 0 && item.TemplateId == id)
            .Sum(item => item.Quantity) >= 10), "Whip fixture lacks a current requested/appended skill's prepared cast item.");
        await File.WriteAllTextAsync(Path.Combine(evidence, "inventory-preparation.json"), JsonSerializer.Serialize(new
        {
            IncludeRegisteredSkills = includeRegisteredSkills, RequestedSkills = definitions.Select(skill => skill.SkillId),
            CostSources = costSources.Select(skill => new { skill.SkillId, RequiredItemRaw = skill.Source!.RawFields[35] }),
            CastItemSupplies = castItemSupplies, preparedInventory.Containers, preparedInventory.Items
        }, new JsonSerializerOptions { WriteIndented = true }));
        await File.WriteAllTextAsync(Path.Combine(evidence, "setup.json"), JsonSerializer.Serialize(new
        {
            fixture.Prefix, Character = character.Id, Class = 131072, Level = 85, Weapon = weapon.Id, Dummy = 47941, ExpertBranch = branch, ExpertLevel = expertLevel,
            ClientResourceIdentity.GameSha256, ClientResourceIdentity.PackageIndexSha256,
            DummyDefinition = resources.GetByClientId("C_Biology.ini", 47941),
            Skills = definitions.Select(s => new { s.SkillId, s.Name, s.Kind, s.Flags, s.Targeting,
                Root = s.Source!.RawFields[62], Duration = s.Source.RawFields[64], Selector = s.Source.RawFields[31], Variables = s.Source.RawFields.Skip(79).Take(4) })
        }, new JsonSerializerOptions { WriteIndented = true }));
        var role = new Role(character, account, password);
        var allFrames = new ConcurrentQueue<object>();
        var learned = new ConcurrentDictionary<ushort, ushort>();
        byte[]? initialEquipment = null;
        byte[]? initialInventory = null;
        var receipts = new List<WhipWireReceipt>();
        NativePacketObservation? capture = null;
        var released = false;
        role.onZoneOpened = wire => capture = wire.Observe(packet =>
        {
            var id = Id(packet);
            role.ObserveWhipResource(packet);
            if (id == InventoryPackets.EquipmentStateMessage) initialEquipment = packet;
            if (id == InventoryPackets.FinalStateMessage) initialInventory = packet;
            if (id == PlayerSkillRegistrationPackets.Message && packet.Length == 12)
                learned[BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(2))] = BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(6));
            if (id == PlayerSkillRegistrationPackets.ReplacementMessage && packet.Length == 12)
            {
                learned.TryRemove(BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(2)), out _);
                learned[BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(4))] = BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(10));
            }
            if (id == PlayerSkillRegistrationPackets.ValuesMessage && packet.Length >= 4)
            {
                var count = BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(2));
                Require(packet.Length == 4 + count * 4, "Malformed native learned-value vector.");
                for (var index = 0; index < count; index++)
                    learned[BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(4 + index * 4))] =
                        BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(6 + index * 4));
            }
            if (id == PlayerSkillRegistrationPackets.LearnedSetMessage && packet.Length >= 8)
            {
                var count = BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(6));
                Require(packet.Length >= 8 + count * 6, "Malformed native learned-set replacement.");
                learned.Clear();
                for (var index = 0; index < count; index++)
                    learned[BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(8 + index * 6))] =
                        BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(10 + index * 6));
            }
            if (IsWhipFrame(id)) allFrames.Enqueue(new { Utc = DateTimeOffset.UtcNow, Id = id, Hex = Convert.ToHexString(packet) });
            return false;
        }, 1);
        try
        {
            await role.Connect();
            Require(initialEquipment is not null, "Missing initial native equipment/skill vector.");
            Require(initialInventory is not null, "Missing initial native bag inventory vector.");
            await File.WriteAllTextAsync(Path.Combine(evidence, "initial.hex"), Convert.ToHexString(initialEquipment!));
            await File.WriteAllTextAsync(Path.Combine(evidence, "initial-inventory.hex"), Convert.ToHexString(initialInventory!));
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
            Require(candidates.Count == 1, "Initial native learned-skill vector is ambiguous.");
            foreach (var value in candidates[0]) learned[value.Key] = value.Value;
            if (branch >= 0)
            {
                await role.SelectWhipExpert(branch);
                preparedProfile = preparedProfile with { WeaponExpert = preparedProfile.WeaponExpert with { SelectedBranch = branch } };
                var selectedExpert = new ClientWeaponExpertEffectCatalog(resources).Project(preparedProfile,
                    new PlayerAttributeFactory(checked((uint)character.Id), PlayerAttributeMacroFactory.QualifiedDefinitions));
                await WaitWhipNativeGrants(learned, selectedExpert.GrantedSkills, selectedExpert.SwappedSkills);
                await File.WriteAllTextAsync(Path.Combine(evidence, "expert-native-registrations.json"), JsonSerializer.Serialize(new
                {
                    Branch = branch, Level = expertLevel, Source = resources.GetSourceInfo("C_WeaponExpert.ini"),
                    Routes = new ClientWeaponExpertCatalog(resources).Route(131072, branch)
                        .Select(route => new { route.Id, Effects = route.EffectsAt(expertLevel) }),
                    selectedExpert.GrantedSkills, selectedExpert.SwappedSkills, Observed = learned.OrderBy(pair => pair.Key)
                }, new JsonSerializerOptions { WriteIndented = true }));
            }
            if (Environment.GetEnvironmentVariable("HXSY_WHIP_ROAD_EFFECTS") is { Length: > 0 } roadEffects)
            {
                var profile = preparedProfile;
                var nodes = WhipRoadSelection(resources, profile, roadEffects.Split(',').Select(uint.Parse).ToArray());
                await File.WriteAllTextAsync(Path.Combine(evidence, "road-selection.json"), JsonSerializer.Serialize(nodes));
                await role.LearnWhipRoad(nodes.Except(profile.AdventureRoadNodes).ToArray());
                var projection = new ClientAdventureRoadEffectCatalog(resources).Project(profile with { AdventureRoadNodes = nodes },
                    new PlayerAttributeFactory(1, PlayerAttributeMacroFactory.QualifiedDefinitions));
                await WaitWhipNativeGrants(learned, projection.GrantedSkills, projection.SwappedSkills);
                await File.WriteAllTextAsync(Path.Combine(evidence, "road-native-registrations.json"), JsonSerializer.Serialize(new
                {
                    projection.GrantedSkills, projection.SwappedSkills,
                    Observed = learned.OrderBy(pair => pair.Key)
                }, new JsonSerializerOptions { WriteIndented = true }));
                preparedProfile = profile with { AdventureRoadNodes = nodes };
            }
            var expectedProfile = strengthening.Rebuild(preparedProfile, preparedInventory).Profile;
            var expectedFrame = expectedProfile.AttributeBuildPlan!.CreateFactory(checked((uint)character.Id)).ReadSnapshot(DateTimeOffset.UtcNow);
            Require(expectedFrame.CanCalculateCombat, "Whip expected complete attribute inputs were not qualified.");
            var expertProjection = new ClientWeaponExpertEffectCatalog(resources).Project(expectedProfile,
                new PlayerAttributeFactory(checked((uint)character.Id), PlayerAttributeMacroFactory.QualifiedDefinitions));
            await File.WriteAllTextAsync(Path.Combine(evidence, "expected-root-projection.json"), JsonSerializer.Serialize(new
            {
                expectedProfile.ClassMask, expectedProfile.Level, expectedProfile.AdventureRoadNodes,
                expectedProfile.WeaponExpert.SelectedBranch, expertProjection.SwappedSkills,
                expectedFrame.Skills.EffectReplacements,
                Sources = expectedFrame.Totals.Where(total => total.Definition.Id.StartsWith("skill.effect-replacement.", StringComparison.Ordinal))
                    .Select(total => new { total.Definition.Id, total.Value, Contributions = total.Sources.Select(contribution => new
                    { Source = contribution.Source.ToString(), contribution.SourceSlot, contribution.MacroKind, contribution.EffectId, contribution.Value, contribution.EvaluationOrder }) })
            }, new JsonSerializerOptions { WriteIndented = true }));
            Console.WriteLine($"WHIP native role={character.Id}; weapon={weapon.Id}; dummy=47941; evidence={evidence}; registered={string.Join(',', learned.Keys.Order())}");
            if (includeRegisteredSkills)
                definitions = definitions.Concat(learned.Where(pair => pair.Value > 0).Select(pair => catalog.GetByClientId(pair.Key))
                    .OfType<PlayerSkillDefinition>().Where(s => s.ClassMask == 131072 && s.Kind is 2 or 18
                        && s.Targeting is { TargetMode: <= 4 })).DistinctBy(s => s.SkillId).ToArray();
            uint[] targets = [];
            foreach (var skill in Environment.GetEnvironmentVariable("HXSY_WHIP_NO_REPEAT") == "1" ? definitions : definitions.Concat(definitions.Take(2)))
            {
                var round = receipts.Count < definitions.Length ? 1 : 2;
                // Keeping -> sweep deliberately uses the SAME current actors,
                // retaining the prior debuff to test the actual qualification gate.
                if (targets.Length == 0 || Environment.GetEnvironmentVariable("HXSY_WHIP_KEEP_TARGETS") != "1" && skill.Kind != 18)
                {
                    await role.ClearWhipDummies();
                    var count = int.TryParse(Environment.GetEnvironmentVariable("HXSY_WHIP_TARGET_COUNT"), out var requestedCount)
                        ? requestedCount : (skill.Flags & (1UL << 36)) != 0 ? 3 : 1;
                    targets = await role.SpawnWhipDummies(count);
                    if (float.TryParse(Environment.GetEnvironmentVariable("HXSY_WHIP_PROBE_DISTANCE"), NumberStyles.Float,
                        CultureInfo.InvariantCulture, out var distance)) await role.PositionWhipAtRange(distance);
                }
                if (receipts.Count == 0 && int.TryParse(Environment.GetEnvironmentVariable("HXSY_WHIP_FILL_TO"), out var desiredBlood))
                {
                    var generatorId = learned.TryGetValue(52987, out var generatorValue) && generatorValue > 0 ? (ushort)52987 : (ushort)52551;
                    var preparation = await role.FillWhipBlood(catalog.Definitions.Single(s => s.SkillId == generatorId), targets, desiredBlood);
                    await File.WriteAllTextAsync(Path.Combine(evidence, "blood-preparation.json"), JsonSerializer.Serialize(preparation,
                        new JsonSerializerOptions { WriteIndented = true }));
                }
                var skillRegistered = learned.TryGetValue(skill.SkillId, out var raw) && raw > 0;
                var sourceSkill = expertProjection.SwappedSkills.TryGetValue(skill.SkillId, out var sourceSkillId)
                    ? catalog.GetByClientId(sourceSkillId) ?? throw new InvalidDataException("Whip current swapped definition is missing.") : skill;
                var roots = WhipEffectiveRoots(sourceSkill, expectedFrame);
                var rootPrograms = roots.Select(id => programs.Get(id).Program).OfType<CandidateCombatEffectProgram>().ToArray();
                var requiresSouls = rootPrograms.Any(p => p.Once.OfType<CandidateEffectBloodSoulCommand>().Any());
                var requiresEnergy = rootPrograms.Any(p => p.Forms.Any(form => form.Form == 8));
                if (autoPrepare && skillRegistered)
                {
                    await role.WaitWhipNonBurst();
                    var minimum = requiresSouls ? 2 : requiresEnergy ? 1 + WhipBurstInitialCost(rootPrograms) : 0;
                    Require(minimum <= 10, "Current burst first-debit policy leaves no resource for an observable form.");
                    if (role.CurrentWhipBlood < minimum)
                    {
                        var generatorId = learned.TryGetValue(52987, out var generatorValue) && generatorValue > 0 ? (ushort)52987 : (ushort)52551;
                        var preparation = await role.FillWhipBlood(catalog.Definitions.Single(s => s.SkillId == generatorId), targets, minimum);
                        await File.WriteAllTextAsync(Path.Combine(evidence, $"blood-preparation-{receipts.Count}.json"),
                            JsonSerializer.Serialize(preparation, new JsonSerializerOptions { WriteIndented = true }));
                    }
                    // Recovery needs missing HP to prove a committed heal.
                    if (requiresSouls)
                    {
                        var preparedDelta = await role.PrepareWhipMissingHp();
                        await File.WriteAllTextAsync(Path.Combine(evidence, $"hp-preparation-{receipts.Count}.json"),
                            JsonSerializer.Serialize(new { Delta = preparedDelta, ObservedUtc = DateTimeOffset.UtcNow }));
                    }
                }
                var observeMilliseconds = int.TryParse(Environment.GetEnvironmentVariable("HXSY_WHIP_OBSERVE_MS"), out var requestedObservation)
                    ? requestedObservation : 6500;
                Require(observeMilliseconds is >= 1500 and <= 20000, "Whip observation must cover a bounded native completion window.");
                // Short combo windows retain the earlier 15-second brands;
                // a keeping cast still needs its full natural completion.
                if ((skill.Flags & (1UL << 36)) != 0) observeMilliseconds = Math.Max(6500, observeMilliseconds);
                var group = ushort.TryParse(sourceSkill.Source!.RawFields[74], out var currentGroup) ? currentGroup : (ushort)0;
                // The registered raw base plus the complete passive weapon-level
                // projection matches Map's currently qualified formula selection.
                // The graph uses this only to resolve current1999 definitions.
                var graphReference = skillRegistered ? expectedFrame.Skills.EffectiveLevel(raw, sourceSkill.ClassMask) : (ushort?)null;
                var observationRoots = roots.Concat(expectedFrame.Skills.HitEffects.Where(hit => hit.SpellGroup == group)
                    .Select(hit => hit.EffectId)).Distinct().ToArray();
                var priorMisses = new List<WhipWireReceipt>();
                WhipWireReceipt receipt;
                while (true)
                {
                    var attempt = priorMisses.Count + 1;
                    receipt = await role.ProbeWhipSkill(skill, targets, round, observeMilliseconds);
                    receipt = receipt with
                    {
                        Attempt = attempt, PriorMissAttempts = priorMisses.ToArray(),
                        ChildEvidencePolicy = graphReference is { } reference
                            ? WhipResolveChildEvidencePolicy(observationRoots, receipt.BloodBefore, programs, reference)
                            : new(false, [], [], []),
                        ExpectedEffects = new(skill.SkillId, sourceSkill.SkillId, group,
                        skill.Source!.RawFields[62].Split(';', StringSplitOptions.RemoveEmptyEntries).Select(uint.Parse).ToArray(),
                        sourceSkill.Source.RawFields[62].Split(';', StringSplitOptions.RemoveEmptyEntries).Select(uint.Parse).ToArray(), roots,
                        sourceSkill.Source.SourceSha256,
                        expectedFrame.Totals.Where(total => total.Definition.Id == PlayerPassiveAttributeChannels.ReplacementId(group))
                            .SelectMany(total => total.Sources).Select(contribution => (object)new
                            { Source = contribution.Source.ToString(), contribution.SourceSlot, contribution.MacroKind, contribution.EffectId, contribution.Value, contribution.EvaluationOrder }).ToArray())
                    };
                    var assertedSkill = sourceSkill with { SkillId = skill.SkillId };
                    var required = assertedSkill.Targeting?.TargetMode == 4 ? WhipRequiredChildren(assertedSkill, targets) : [];
                    var childIds = WhipEffectGraph(observationRoots, receipt.BloodBefore, programs, graphReference).Values.SelectMany(program => program.Once.Concat(program.End))
                        .OfType<CandidateEffectTriggeredSpellCommand>().Select(command => (uint)command.Skill).Concat(required.Select(value => value.Skill)).ToHashSet();
                    if (uint.TryParse(sourceSkill.Source.RawFields[52].Split('$')[0], out var linkedChild)) childIds.Add(linkedChild);
                    receipt = receipt with { ChildObservations = childIds.Order().SelectMany(child => targets.Select(target =>
                        new WhipChildObservation(child, checked((uint)character.Id), target,
                            WhipChildOutcome(child, checked((uint)character.Id), target, receipt.NativeResults, receipt.TargetHpByActor),
                            required.Any(value => value.Skill == child && (value.Target == 0 || value.Target == target))))).ToArray() };
                    await File.WriteAllTextAsync(Path.Combine(evidence, $"attempt-{receipts.Count}-{skill.SkillId}-{attempt}.json"),
                        JsonSerializer.Serialize(receipt, new JsonSerializerOptions { WriteIndented = true }));
                    if (!strict || attempt >= 3 || !WhipRetryAfterMiss(assertedSkill, receipt, character.Id, rootPrograms, programs,
                        role.CurrentWhipBlood, role.CurrentWhipForms)) break;
                    Console.WriteLine($"WHIP exact genuine Miss: skill={skill.SkillId}; attempt={attempt}; blood={receipt.BloodBefore}->{receipt.BloodAfter}; retry after current cooldown.");
                    priorMisses.Add(receipt with { PriorMissAttempts = [] });
                }
                receipts.Add(receipt);
                await File.WriteAllTextAsync(Path.Combine(evidence, "receipts.json"), JsonSerializer.Serialize(receipts, new JsonSerializerOptions { WriteIndented = true }));
                await File.WriteAllTextAsync(Path.Combine(evidence, "frames.json"), JsonSerializer.Serialize(allFrames, new JsonSerializerOptions { WriteIndented = true }));
                if (strict) AssertWhipReceipt(sourceSkill with { SkillId = skill.SkillId }, receipt, skillRegistered, roots, rootPrograms, programs, character.Id);
            }
            await File.WriteAllTextAsync(Path.Combine(evidence, "registrations.json"), JsonSerializer.Serialize(learned.OrderBy(p => p.Key)));
            Console.WriteLine($"WHIP observations complete: attempts={receipts.Count}; accepted={receipts.Count(r => r.Accepted)}; refused={receipts.Count(r => !r.Accepted)}; evidence={evidence}");
            if (!strict && Environment.GetEnvironmentVariable("HXSY_WHIP_REQUIRE_ACCEPTED") == "1")
                Require(receipts.All(r => r.Accepted && r.Actions > 0), "A qualified whip cast was refused or had no action; inspect receipts.");
        }
        finally
        {
            try { await role.ClearWhipDummies(); }
            finally
            {
                capture?.Dispose();
                await File.WriteAllTextAsync(Path.Combine(evidence, "frames.json"), JsonSerializer.Serialize(allFrames, new JsonSerializerOptions { WriteIndented = true }));
                await role.Close();
                await WaitReleased(fixture.Target, character); released = true;
                await fixture.DisposeAsync();
            }
            Console.WriteLine($"WHIP fixture released={released}; evidence={evidence}");
        }
    }

    internal static uint[] WhipEffectiveRoots(PlayerSkillDefinition source, PlayerBattleAttributeSnapshot attributes)
    {
        if (ushort.TryParse(source.Source!.RawFields[74], NumberStyles.None, CultureInfo.InvariantCulture, out var group)
            && attributes.Skills.EffectReplacements.TryGetValue(group, out var replacement)) return [replacement];
        return source.Source.RawFields[62].Split(';', StringSplitOptions.RemoveEmptyEntries)
            .Select(value => uint.Parse(value, CultureInfo.InvariantCulture)).ToArray();
    }

    internal static bool WhipNativeGrantsReady(IReadOnlyDictionary<ushort, ushort> learned,
        IEnumerable<ushort> grants, IReadOnlyDictionary<ushort, ushort> swaps)
        => grants.All(id => learned.TryGetValue(id, out var value) && value > 0)
            && swaps.Keys.All(id => !learned.TryGetValue(id, out var value) || value == 0);

    private static async Task WaitWhipNativeGrants(IReadOnlyDictionary<ushort, ushort> learned,
        IReadOnlySet<ushort> grants, IReadOnlyDictionary<ushort, ushort> swaps)
    {
        var started = Stopwatch.GetTimestamp();
        while (!WhipNativeGrantsReady(learned, grants, swaps))
        {
            Require(Stopwatch.GetElapsedTime(started) < TimeSpan.FromSeconds(15),
                $"Whip native grant barrier expired: missing={string.Join(',', grants.Where(id => !learned.TryGetValue(id, out var value) || value == 0))}; "
                + $"oldActive={string.Join(',', swaps.Keys.Where(id => learned.TryGetValue(id, out var value) && value > 0))}.");
            await Task.Delay(25);
        }
    }

    private static void AssertWhipReceipt(PlayerSkillDefinition skill, WhipWireReceipt receipt, bool registered,
        uint[] roots, CandidateCombatEffectProgram[] rootPrograms, ClientCombatEffectProgramCatalog programs, long character)
    {
        var souls = rootPrograms.SelectMany(p => p.Once).OfType<CandidateEffectBloodSoulCommand>().ToArray();
        var burst = (receipt.FormsBefore & 128) != 0;
        var needsEnergy = rootPrograms.Any(p => p.Forms.Any(form => form.Form == 8));
        var requiredForm = ushort.TryParse(skill.Source!.RawFields[34], out var mask) ? mask : (ushort)0;
        var shouldReject = !registered || souls.Length != 0 && (receipt.BloodBefore < 2 || burst)
            || needsEnergy && receipt.BloodBefore == 0 && !burst
            || requiredForm != 0 && (receipt.FormsBefore & requiredForm) == 0;
        if (shouldReject)
        {
            Require(receipt.Rejected && !receipt.Accepted && receipt.Actions == 0
                && !receipt.NativeResults.Any(r => r.Skill == skill.SkillId && r.Value > 0)
                && (burst ? receipt.BloodAfter <= receipt.BloodBefore : receipt.BloodAfter == receipt.BloodBefore),
                $"Whip negative case lacked explicit refusal or changed state: skill={skill.SkillId}; registered={registered}.");
            return;
        }
        Require(receipt.Accepted && !receipt.Rejected && receipt.Failures == 0 && receipt.Cancellations == 0,
            $"Qualified whip input did not complete: skill={skill.SkillId}.");
        var graph = WhipEffectGraph(roots, receipt.BloodBefore, programs);
        if (skill.Targeting!.TargetMode == 4)
        {
            Require(receipt.Actions > 0 && WhipHasPrimaryHit(skill.SkillId, checked((uint)character), receipt.Targets,
                    receipt.NativeResults, receipt.TargetHpByActor),
                $"Whip attack lacked its exact own primary damage and corresponding target HP commit: skill={skill.SkillId}.");
            if (Environment.GetEnvironmentVariable("HXSY_WHIP_REQUIRE_LINKED") == "1"
                || WhipExpectedEffects("HXSY_WHIP_REQUIRE_LINKED_SKILLS").Contains(skill.SkillId))
            {
                Require(ushort.TryParse(skill.Source.RawFields[52].Split('$')[0], out var requiredChild),
                    "A linked-only assertion requires the current explicit link: " + skill.SkillId);
                Require(receipt.Targets.Any(target => WhipAttempts(receipt).Any(attempt => WhipChildOutcome(requiredChild,
                        checked((uint)character), target, attempt.NativeResults, attempt.TargetHpByActor) == "hit")),
                    $"Whip linked child did not commit damage: parent={skill.SkillId}; child={requiredChild}.");
            }
            foreach (var requiredChild in WhipPerSkillValues(Environment.GetEnvironmentVariable("HXSY_WHIP_EXPECT_RESULTS"), skill.SkillId))
                Require(receipt.Targets.All(target => WhipAttempts(receipt).Any(attempt => WhipChildOutcome(requiredChild,
                        checked((uint)character), target, attempt.NativeResults, attempt.TargetHpByActor) == "hit")),
                    $"Whip required child did not commit damage: parent={skill.SkillId}; child={requiredChild}.");
        }
        else
        {
            Require(receipt.NativeBuffs.Any(buff => buff.Id == BuffPackets.AddMessage && buff.Actor == character
                && graph.ContainsKey(buff.Effect)), $"Whip auxiliary lacked a source-qualified self Buff: skill={skill.SkillId}.");
        }
        if (souls.Length != 0)
        {
            var count = receipt.BloodBefore / 2;
            var choice = souls.Where(command => count >= command.FirstSoul && count - command.FirstSoul < command.Choices.Count)
                .Select(command => command.Choices[count - command.FirstSoul]).Single();
            var branch = WhipEffectGraph([choice.EffectId], receipt.BloodBefore, programs);
            Require(receipt.NativeBuffs.Any(buff => buff.Id == BuffPackets.AddMessage && buff.Actor == character
                    && branch.ContainsKey(buff.Effect)) && receipt.PositiveSelfHpDelta > 0
                    && receipt.RecoveryPresented > 0 && receipt.PositiveSelfHpDelta >= receipt.RecoveryPresented,
                $"Whip blood-soul branch lacked its own self Buff and committed recovery: skill={skill.SkillId}; souls={count}; netHp={receipt.SelfHpDelta}; positiveHp={receipt.PositiveSelfHpDelta}; recovery={receipt.RecoveryPresented}.");
            var possible = new HashSet<int> { receipt.BloodBefore % 2 };
            foreach (var delta in branch.Values.SelectMany(p => p.Once).OfType<CandidateEffectBloodEnergyCommand>().Where(c => c.Delta > 0))
                foreach (var prior in possible.ToArray()) possible.Add(Math.Min(10, prior + delta.Delta));
            Require(possible.Contains(receipt.BloodAfter),
                $"Whip blood-soul consumption/refund was outside its current branch: skill={skill.SkillId}; blood={receipt.BloodBefore}->{receipt.BloodAfter}.");
        }
        if ((skill.Flags & (1UL << 36)) != 0)
            Require(receipt.Actions == 1 && receipt.KeepingCompletions == 1,
                $"Whip keeping repeated/omitted its action or natural completion: skill={skill.SkillId}.");
        if (needsEnergy && !burst)
        {
            if (WhipBurstNeedsPublishedForm(rootPrograms, receipt.BloodBefore))
                Require(receipt.FormUpdates.Any(value => (value & 128) != 0),
                    $"Whip burst did not publish its actual active form: skill={skill.SkillId}; blood={receipt.BloodBefore}; firstCost={WhipBurstInitialCost(rootPrograms)}.");
            else
            {
                Require(receipt.BloodAfter == 0,
                    $"Whip burst exhausted at its first debit but retained resource: skill={skill.SkillId}.");
                var endRoots = rootPrograms.SelectMany(program => program.End).OfType<CandidateEffectTargetChildCommand>()
                    .Select(command => command.ChildId).ToArray();
                if (endRoots.Length != 0)
                {
                    var ending = WhipEffectGraph(endRoots, 0, programs);
                    Require(receipt.NativeBuffs.Any(buff => buff.Id == BuffPackets.AddMessage && buff.Actor == character
                        && ending.ContainsKey(buff.Effect)), "Exhausted whip burst did not publish its current End cleanup graph.");
                }
            }
        }
        foreach (var effect in WhipExpectedEffects("HXSY_WHIP_EXPECT_SELF_EFFECTS")
            .Concat(WhipPerSkillValues(Environment.GetEnvironmentVariable("HXSY_WHIP_EXPECT_SELF_EFFECTS_BY_SKILL"), skill.SkillId)))
            Require(receipt.NativeBuffs.Any(buff => buff.Id == BuffPackets.AddMessage && buff.Actor == character && buff.Effect == effect),
                $"Whip self effect was not added: skill={skill.SkillId}; effect={effect}.");
        foreach (var effect in WhipExpectedEffects("HXSY_WHIP_EXPECT_TARGET_EFFECTS")
            .Concat(WhipPerSkillValues(Environment.GetEnvironmentVariable("HXSY_WHIP_EXPECT_TARGET_EFFECTS_BY_SKILL"), skill.SkillId)))
            Require(receipt.Targets.All(target => receipt.NativeBuffs.Any(buff => buff.Id == BuffPackets.AddMessage
                    && buff.Actor == target && buff.Effect == effect)),
                $"Whip target effect did not reach every selected dummy: skill={skill.SkillId}; effect={effect}.");
    }

    private static IEnumerable<uint> WhipExpectedEffects(string name) =>
        (Environment.GetEnvironmentVariable(name) ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries).Select(uint.Parse);

    internal static WhipWireResult? WhipReadDamage(byte[] packet, double milliseconds = 0)
    {
        if (Id(packet) == SkillResultPackets.Message && packet.Length >= 20)
            return new(milliseconds, BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(2)),
                BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(4)), BinaryPrimitives.ReadInt32LittleEndian(packet.AsSpan(12)),
                BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(16)))
            { Source = BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(8)) };
        if (Id(packet) != MeleeAttributeResultPackets.Message) return null;
        var effect = MeleeAttributeResultPackets.Parse(packet[2..]);
        if (effect.Field40 <= 0) return null;
        var delta = effect.RawValues.Sum(value => (long)value);
        // Current B16 producer rebuilds low cache bits; S45144 raw flags are
        // not S8941 masks. Only the proven single-zero HP case is a damage
        // Miss. Unknown/non-HP vectors cannot acquire that qualification.
        var flags = effect.Flags & 0xFFFFFF00u;
        if ((effect.Flags & 0x11u) == 0x10u) flags |= 0x80000000u;
        if ((effect.Flags & 0x04000000u) != 0) flags |= 0x2u;
        if (effect.AttributeKey == ActorStatePackets.CurrentHpProperty && MeleeAttributeResultPackets.IsSingleZeroMiss(effect))
            flags = SkillResultPackets.MissPresentation;
        return new(milliseconds, checked((uint)effect.Field40), effect.TargetActorId, -delta, flags)
        { Source = effect.SourceActorId, Channel = MeleeAttributeResultPackets.Message, AttributeKey = effect.AttributeKey,
            HpDelta = effect.AttributeKey == ActorStatePackets.CurrentHpProperty ? delta : null, RawFlags = effect.Flags };
    }

    internal static bool WhipPrimaryMissCanRetry(ushort skill, uint source, uint[] targets,
        IEnumerable<WhipWireResult> results, bool accepted, bool rejected, int failures, int cancellations)
    {
        if (!accepted || rejected || failures != 0 || cancellations != 0) return false;
        var primary = results.Where(result => result.Channel == SkillResultPackets.Message && result.Source == source
            && result.Skill == skill && targets.Contains(result.Target)).ToArray();
        return primary.Length > 0 && primary.All(result => result.Value == 0
            && (result.Flags & SkillResultPackets.MissPresentation) != 0
            && (result.Flags & SkillResultPackets.HealingPresentation) == 0);
    }

    internal static bool WhipHasPrimaryHit(ushort skill, uint source, uint[] targets, IEnumerable<WhipWireResult> results,
        IReadOnlyDictionary<uint, long> hp)
        => results.Any(result => result.Channel == SkillResultPackets.Message && result.Source == source && result.Skill == skill
            && targets.Contains(result.Target) && result.Value > 0 && hp.GetValueOrDefault(result.Target) < 0
            && (result.Flags & (SkillResultPackets.MissPresentation | SkillResultPackets.HealingPresentation)) == 0);

    internal static string WhipChildOutcome(uint child, uint source, uint target, IEnumerable<WhipWireResult> results,
        IReadOnlyDictionary<uint, long> hp)
    {
        var exact = results.Where(result => result.Skill == child && result.Source == source && result.Target == target
            && (result.Channel == SkillResultPackets.Message || result.AttributeKey == ActorStatePackets.CurrentHpProperty)).ToArray();
        if (exact.Length == 0) return "missing";
        if (exact.Any(result => result.Value > 0
            && (result.Flags & (SkillResultPackets.MissPresentation | SkillResultPackets.HealingPresentation)) == 0
            && (result.Channel == MeleeAttributeResultPackets.Message ? result.HpDelta < 0 : hp.GetValueOrDefault(target) < 0))) return "hit";
        if (exact.All(result => result.Value == 0 && (result.Flags & SkillResultPackets.MissPresentation) != 0
            && (result.Flags & SkillResultPackets.HealingPresentation) == 0)) return "miss";
        return "non-hit"; // An unflagged zero is not proof of a random Miss.
    }

    private static IEnumerable<WhipWireReceipt> WhipAttempts(WhipWireReceipt receipt)
        => WhipEvidenceAttempts(receipt, receipt.PriorMissAttempts, receipt.ChildEvidencePolicy.SinglePreparationOnly);

    internal static IEnumerable<T> WhipEvidenceAttempts<T>(T current, IEnumerable<T> prior, bool singlePreparationOnly)
        => singlePreparationOnly ? [current] : prior.Append(current);

    internal sealed record WhipChildEvidencePolicy(bool SinglePreparationOnly, string[] Reasons,
        uint[] EffectIds, ushort[] TriggeredSkills);

    internal static WhipChildEvidencePolicy WhipResolveChildEvidencePolicy(IEnumerable<uint> roots, int blood,
        ClientCombatEffectProgramCatalog programs, ushort reference)
    {
        var graph = WhipEffectGraph(roots, blood, programs, reference);
        var reasons = new List<string>();
        foreach (var (id, program) in graph)
        {
            if (program.Conditions.Count != 0 || program.ActorConditions.Count != 0)
                reasons.Add($"effect{id}: state-dependent-condition");
            if (program.Gaps.Count != 0) reasons.Add($"effect{id}: unqualified-graph");
            foreach (var command in program.Once.Concat(program.End))
            {
                var reason = command switch
                {
                    CandidateEffectRemoveCommand { EffectIds.Count: > 0 } => "effect-removal",
                    CandidateEffectChildByTypeCommand { ConsumeGroup: true } => "consumed-type-group",
                    CandidateEffectBloodSoulCommand => "consumed-blood-souls",
                    CandidateEffectBloodEnergyCommand { Delta: < 0 } => "consumed-blood-energy",
                    _ => null
                };
                if (reason is not null) reasons.Add($"effect{id}/slot{command.SourceSlot}: {reason}");
            }
        }
        return new(reasons.Count != 0, reasons.Distinct().ToArray(), graph.Keys.Order().ToArray(),
            graph.Values.SelectMany(program => program.Once.Concat(program.End)).OfType<CandidateEffectTriggeredSpellCommand>()
                .Select(command => command.Skill).Distinct().Order().ToArray());
    }

    private static (uint Skill, uint Target)[] WhipRequiredChildren(PlayerSkillDefinition skill, uint[] targets)
    {
        var required = new List<(uint, uint)>();
        if (Environment.GetEnvironmentVariable("HXSY_WHIP_REQUIRE_LINKED") == "1"
            || WhipExpectedEffects("HXSY_WHIP_REQUIRE_LINKED_SKILLS").Contains(skill.SkillId))
        {
            Require(ushort.TryParse(skill.Source!.RawFields[52].Split('$')[0], out var child), "Linked expectation lacks a current child.");
            required.Add((child, 0)); // Any actual selected recipient, as in the existing linked assertion.
        }
        foreach (var child in WhipPerSkillValues(Environment.GetEnvironmentVariable("HXSY_WHIP_EXPECT_RESULTS"), skill.SkillId))
            required.AddRange(targets.Select(target => (child, target)));
        return required.Distinct().ToArray();
    }

    private static bool WhipRetryAfterMiss(PlayerSkillDefinition skill, WhipWireReceipt receipt, long source,
        CandidateCombatEffectProgram[] roots, ClientCombatEffectProgramCatalog programs, int currentBlood, int currentForms)
    {
        if (skill.Targeting?.TargetMode != 4 || !NativeProbeHasDirectDamage(skill)
            || !receipt.Accepted || receipt.Rejected || receipt.Failures != 0 || receipt.Cancellations != 0) return false;
        // Exact parent Miss does not consume its hit roots, but a brand can
        // expire during observation/CD. A consuming/state-dependent required
        // child must be proved by one complete preparation, never a terminal
        // replay or a union of prior child outcomes.
        if (receipt.ChildEvidencePolicy.SinglePreparationOnly && WhipRequiredChildren(skill, receipt.Targets).Length != 0)
            return false;
        var burst = (currentForms & 128) != 0;
        var requiredForm = ushort.TryParse(skill.Source!.RawFields[34], out var form) ? form : (ushort)0;
        if (requiredForm != 0 && (currentForms & requiredForm) == 0
            || roots.Any(root => root.Once.OfType<CandidateEffectBloodSoulCommand>().Any()) && (currentBlood < 2 || burst)
            || roots.Any(root => root.Forms.Any(value => value.Form == 8)) && currentBlood == 0 && !burst) return false;
        if (WhipPrimaryMissCanRetry(skill.SkillId, checked((uint)source), receipt.Targets, receipt.NativeResults,
            receipt.Accepted, receipt.Rejected, receipt.Failures, receipt.Cancellations)) return true;
        if (!WhipHasPrimaryHit(skill.SkillId, checked((uint)source), receipt.Targets, receipt.NativeResults, receipt.TargetHpByActor)) return false;
        // A child-only retry must not replay a consumed mark/soul/blood premise.
        var graph = WhipEffectGraph(roots.Select(root => root.Definition.EffectId), receipt.BloodBefore, programs);
        if (graph.Values.SelectMany(root => root.Once.Concat(root.End)).Any(command => command is CandidateEffectBloodSoulCommand
            or CandidateEffectChildByTypeCommand { ConsumeGroup: true } or CandidateEffectBloodEnergyCommand { Delta: < 0 })) return false;
        var outstanding = WhipRequiredChildren(skill, receipt.Targets).Where(requirement => !(requirement.Target == 0 ? receipt.Targets : [requirement.Target])
            .Any(target => WhipAttempts(receipt).Any(attempt => WhipChildOutcome(requirement.Skill, checked((uint)source), target,
                attempt.NativeResults, attempt.TargetHpByActor) == "hit"))).ToArray();
        return outstanding.Length != 0 && outstanding.All(requirement => (requirement.Target == 0 ? receipt.Targets : [requirement.Target])
            .Any(target => WhipChildOutcome(requirement.Skill, checked((uint)source), target, receipt.NativeResults, receipt.TargetHpByActor) == "miss"));
    }

    internal static uint[] WhipPerSkillValues(string? input, ushort skill)
    {
        var entries = (input ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries)
            .Select(entry => entry.Split(':')).ToArray();
        Require(entries.All(parts => parts.Length == 2 && ushort.TryParse(parts[0], out var parent) && parent != 0),
            "Whip scoped expectation requires parent:value1,value2 entries separated by semicolons.");
        var values = entries.ToDictionary(parts => ushort.Parse(parts[0]), parts => parts[1]
            .Split(',', StringSplitOptions.RemoveEmptyEntries).Select(uint.Parse).ToArray());
        Require(values.Values.All(ids => ids.Length > 0 && ids.All(id => id > 0)), "Whip scoped expectation has an empty/zero child.");
        return values.GetValueOrDefault(skill) ?? [];
    }

    private static int WhipBurstInitialCost(IEnumerable<CandidateCombatEffectProgram> roots) =>
        roots.SelectMany(program => program.Once).OfType<CandidateEffectBloodEnergyCommand>()
            .Where(command => command.Delta < 0).Sum(command => checked(-command.Delta));

    internal static bool WhipBurstNeedsPublishedForm(IEnumerable<CandidateCombatEffectProgram> roots, int blood) =>
        blood > WhipBurstInitialCost(roots);

    internal static (long Net, long Positive, long Presented) WhipHealingEvidence(uint actor, IEnumerable<byte[]> packets)
    {
        long net = 0, positive = 0, presented = 0;
        foreach (var packet in packets)
        {
            if (Id(packet) == ActorStatePackets.PropertyDeltaMessage && packet.Length == 12
                && BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(2)) == actor
                && BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(6)) == ActorStatePackets.CurrentHpProperty)
            {
                var value = BinaryPrimitives.ReadInt32LittleEndian(packet.AsSpan(8));
                net += value; if (value > 0) positive += value;
            }
            if (Id(packet) == HealingPackets.RecoveryPresentationMessage && packet.Length == 20
                && BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(6)) == actor
                && (BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(14)) & HealingPackets.RecoveryFlag) != 0)
            {
                var value = BinaryPrimitives.ReadInt32LittleEndian(packet.AsSpan(10));
                if (value > 0) presented += value;
            }
        }
        return (net, positive, presented);
    }

    private static Dictionary<uint, CandidateCombatEffectProgram> WhipEffectGraph(IEnumerable<uint> roots, int blood,
        ClientCombatEffectProgramCatalog programs, ushort? reference = null)
    {
        var graph = new Dictionary<uint, CandidateCombatEffectProgram>();
        var pending = new Queue<uint>(roots);
        while (pending.TryDequeue(out var id))
        {
            if (graph.ContainsKey(id)) continue;
            Require(graph.Count < 512, "Whip assertion effect graph exceeded its bound.");
            var program = programs.Get(id).Program ?? throw new InvalidDataException("Whip assertion source missing: " + id);
            graph.Add(id, program);
            foreach (var command in program.Once.Concat(program.End))
            {
                IEnumerable<uint> children = command switch
                {
                    CandidateEffectTargetChildCommand child => [child.ChildId],
                    CandidateEffectChildCommand child => child.ChildIds,
                    CandidateEffectConditionalChildrenCommand child => child.ChildIds,
                    CandidateEffectChildByTypeCommand child => [child.ChildId],
                    CandidateEffectTriggeredSpellCommand child when reference is { } level => TriggeredRoots(child.Resolve(level)),
                    CandidateEffectBloodSoulCommand soul when blood / 2 >= soul.FirstSoul && blood / 2 - soul.FirstSoul < soul.Choices.Count
                        => [soul.Choices[blood / 2 - soul.FirstSoul].EffectId],
                    _ => []
                };
                foreach (var child in children) pending.Enqueue(child);
            }
        }
        return graph;

        static IEnumerable<uint> TriggeredRoots(CurrentTargetedSkillDefinition definition)
            => definition.EffectIds.Concat(definition.AdditionalRootEffects is { } additional ? [additional.EffectId] : []);
    }

    private static IReadOnlyList<uint> WhipRoadSelection(ClientResourceCatalog resources, CharacterInitialProfile profile, uint[] wanted)
    {
        var road = new ClientAdventureRoadCatalog(resources, new(resources)).Get(profile.ClassMask);
        var effects = new ClientAdventureRoadEffectCatalog(resources);
        var selected = profile.AdventureRoadNodes.ToHashSet();
        foreach (var effectId in wanted)
        {
            var targets = road.Nodes.Values.Where(n => n.DefinitionIds.Contains(effectId)).Select(n => n.Position).ToHashSet();
            Require(targets.Count > 0, "Requested passive has no current road source: " + effectId);
            var queue = new Queue<uint[]>(); queue.Enqueue(selected.ToArray());
            var visited = selected.ToHashSet(); uint[]? chosen = null;
            while (queue.TryDequeue(out var path))
            {
                if (path.Any(targets.Contains)) { chosen = path; break; }
                foreach (var next in road.Nodes.Keys.Where(p => !visited.Contains(p)
                    && path.Any(v => Math.Abs((int)(v / 9) - (int)(p / 9)) + Math.Abs((int)(v % 9) - (int)(p % 9)) == 1)))
                {
                    var proposal = path.Append(next).ToArray();
                    try { effects.RequireLearnable(profile with { AdventureRoadNodes = road.ValidateSelection(profile.Level, proposal) }); }
                    catch (InvalidDataException error) { Console.WriteLine($"WHIP road candidate={next}; reason={error.Message}"); continue; }
                    visited.Add(next); queue.Enqueue(proposal);
                }
            }
            Require(chosen is not null, "No fully qualified connected road path to passive " + effectId);
            selected.UnionWith(chosen!);
        }
        return road.ValidateSelection(profile.Level, selected.Order());
    }

    private static bool IsWhipFrame(ushort id) => id is 40994 or 16863 or 42606 or 63186 or 8941 or 219
        or 47988 or 17501 or 28356 or 28336 or 37227 or 65238 or 41655 or 61419 or 49406 or 45144 or 53742 or 59414
        or PlayerSkillRegistrationPackets.LearnedSetMessage
        or GroundFieldPackets.AddMessage
        or SkillCooldownPackets.UpdateMessage
        or RequestFailurePackets.FailureMessage
        or CharacterResourcePackets.ClassResourceMessage or CharacterResourcePackets.ShurikenEnergyMessage
        or ActorAttributePackets.OverrideMessage
        or ActorStatePackets.PropertyAbsoluteMessage;
    private sealed record WhipWireReceipt(int Round, ushort Skill, string Name, uint[] Targets, bool Accepted,
        int BloodBefore, int BloodAfter, int Actions, int Waves, long TargetHpDelta, object[] Results, object[] Buffs, object[] Frames)
    {
        public bool Rejected { get; init; }
        public int Failures { get; init; }
        public int Cancellations { get; init; }
        public int FormsBefore { get; init; }
        public int FormsAfter { get; init; }
        public IReadOnlyList<int> FormUpdates { get; init; } = [];
        public int KeepingCompletions { get; init; }
        public long SelfHpDelta { get; init; }
        public long PositiveSelfHpDelta { get; init; }
        public long RecoveryPresented { get; init; }
        public IReadOnlyList<WhipWireResult> NativeResults { get; init; } = [];
        public IReadOnlyList<WhipWireBuff> NativeBuffs { get; init; } = [];
        public WhipEffectExpectation? ExpectedEffects { get; init; }
        public int Attempt { get; init; } = 1;
        public IReadOnlyList<WhipWireReceipt> PriorMissAttempts { get; init; } = [];
        public IReadOnlyDictionary<uint, long> TargetHpByActor { get; init; } = new Dictionary<uint, long>();
        public IReadOnlyList<WhipChildObservation> ChildObservations { get; init; } = [];
        public WhipChildEvidencePolicy ChildEvidencePolicy { get; init; } = new(false, [], [], []);
    }
    private sealed record WhipEffectExpectation(ushort RequestedSkill, ushort SourceSkill, ushort Group,
        uint[] RawRoots, uint[] SourceRoots, uint[] EffectiveRoots, string SourceSpellSha256, object[] ReplacementSources);
    internal sealed record WhipWireResult(double Ms, uint Skill, uint Target, long Value, uint Flags)
    {
        public uint Source { get; init; }
        public ushort Channel { get; init; } = SkillResultPackets.Message;
        public ushort? AttributeKey { get; init; }
        public long? HpDelta { get; init; }
        public uint? RawFlags { get; init; }
    }
    private sealed record WhipChildObservation(uint Skill, uint Source, uint Target, string Outcome, bool Required);
    private sealed record WhipWireBuff(double Ms, ushort Id, uint Actor, uint Effect, int? RemainingTenths, uint SourceKey, string Hex);
    private sealed partial class Role
    {
        private readonly HashSet<uint> whipDummies = [];
        private ScenePoint whipSpawnPosition;
        private int whipBloodEnergy;
        private int whipForms;
        internal int CurrentWhipBlood => Volatile.Read(ref whipBloodEnergy);
        internal int CurrentWhipForms => Volatile.Read(ref whipForms);
        internal async Task WaitWhipNonBurst()
        {
            using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(20));
            while ((Volatile.Read(ref whipForms) & 128) != 0) await Task.Delay(100, deadline.Token);
        }
        internal async Task<int> PrepareWhipMissingHp()
        {
            // GM completion chat can precede its ordinary HP publication.
            // Restore first so hppct50 always has an observable negative delta.
            await Gm("gm heal");
            using var changed = zone!.Observe(packet => Id(packet) == ActorStatePackets.PropertyDeltaMessage && packet.Length == 12
                && BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(2)) == Character.Id
                && BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(6)) == ActorStatePackets.CurrentHpProperty
                && BinaryPrimitives.ReadInt32LittleEndian(packet.AsSpan(8)) < 0, 8);
            await Gm("gm hppct 50");
            using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            var packet = (await changed.ReadAsync(deadline.Token)).Payload;
            var delta = BinaryPrimitives.ReadInt32LittleEndian(packet.AsSpan(8));
            Console.WriteLine($"WHIP missing-HP preparation observed: actor={Character.Id}; delta={delta}");
            return delta;
        }
        internal async Task<IReadOnlyList<WhipWireReceipt>> FillWhipBlood(PlayerSkillDefinition generator, uint[] targets, int desired)
        {
            Require(desired is >= 0 and <= 10, "Native blood preparation must stay in the current resource domain.");
            var receipts = new List<WhipWireReceipt>();
            while (Volatile.Read(ref whipBloodEnergy) < desired && receipts.Count < 10)
            {
                var receipt = await ProbeWhipSkill(generator, targets, 0, 2500);
                receipts.Add(receipt);
                var primary = receipt.NativeResults.Where(result => result.Channel == SkillResultPackets.Message
                    && result.Source == Character.Id && result.Skill == generator.SkillId && targets.Contains(result.Target)).ToArray();
                var genuineMiss = primary.Length > 0 && primary.All(result => (result.Flags & SkillResultPackets.MissPresentation) != 0);
                Require(receipt.Accepted && !receipt.Rejected && receipt.Failures == 0 && receipt.Cancellations == 0
                    && receipt.BloodAfter > receipt.BloodBefore
                    && (primary.Any(result => result.Value > 0 && (result.Flags & SkillResultPackets.MissPresentation) == 0)
                        && receipt.TargetHpDelta < 0 || genuineMiss),
                    "Native generator lacked a qualified primary hit/Miss and its corresponding blood-energy update.");
            }
            Require(Volatile.Read(ref whipBloodEnergy) == desired, "Native resource preparation did not reach the exact requested value.");
            return receipts;
        }
        internal void ObserveWhipResource(byte[] packet)
        {
            if (Id(packet) == ActorStatePackets.PropertyAbsoluteMessage && packet.Length == 13
                && BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(2)) == Character.Id
                && BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(6)) == 13)
                Volatile.Write(ref whipForms, checked((int)BitConverter.ToSingle(packet, 8)));
            if (Id(packet) == CharacterResourcePackets.ClassResourceMessage && packet.Length == 10
                && BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(2)) == 131072)
            {
                var value = BinaryPrimitives.ReadInt32LittleEndian(packet.AsSpan(6));
                if (value >= 0) Volatile.Write(ref whipBloodEnergy, value);
            }
        }
        internal async Task LearnWhipRoad(uint[] nodes)
        {
            using var learned = zone!.Observe(p => Id(p) == 52112, 4);
            var request = new PacketWriter(AdventureRoadPackets.LearnRequest).U16(checked((ushort)nodes.Length));
            foreach (var node in nodes) request.U32(node);
            await zone.Send(request.Build());
            using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(15));
            var state = (await learned.ReadAsync(deadline.Token)).Payload;
            var count = BinaryPrimitives.ReadUInt16LittleEndian(state.AsSpan(6));
            var actual = Enumerable.Range(0, count).Select(i => BinaryPrimitives.ReadUInt32LittleEndian(state.AsSpan(8 + 4 * i))).ToHashSet();
            Require(nodes.All(actual.Contains), "Native road result did not commit the requested connected selection.");
            Console.WriteLine($"WHIP adventure road selected through native request: nodes={string.Join(',', nodes)}");
        }
        internal async Task PositionWhipAtRange(float distance)
        {
            Require(float.IsFinite(distance) && distance is >= 0 and <= 5, "Whip probe range must be a finite short movement.");
            await MoveCombatPoint(new(whipSpawnPosition.X - distance, whipSpawnPosition.Y), "whip-probe-setup", 0, requireArrival: true);
        }
        internal async Task SelectWhipExpert(short branch, Action<long, byte[]>? beforeSend = null)
        {
            using var selected = zone!.Observe(p => Id(p) == ActorStatePackets.PropertyAbsoluteMessage && p.Length >= 12
                && BinaryPrimitives.ReadUInt32LittleEndian(p.AsSpan(2)) == Character.Id
                && BinaryPrimitives.ReadUInt16LittleEndian(p.AsSpan(6)) == 1049
                && BitConverter.ToSingle(p, 8) == branch, 4);
            var request = new PacketWriter(WeaponExpertPackets.ChangeRequest).U16(checked((ushort)branch)).Build();
            beforeSend?.Invoke(Stopwatch.GetTimestamp(), request.ToArray());
            await zone.Send(request);
            using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(15));
            _ = await selected.ReadAsync(deadline.Token);
            Console.WriteLine($"WHIP specialization selected through native request: branch={branch}");
        }
        internal async Task<uint[]> SpawnWhipDummies(int count)
        {
            using var born = zone!.Observe(p => Id(p) == GmChatPackets.ReplyMessage
                && Encoding.UTF8.GetString(p).Contains("场景目标ID：", StringComparison.Ordinal), 8);
            using var visible = zone.Observe(p => Id(p) == SceneEntityPackets.SpawnMessage && p.Length >= 8
                && BinaryPrimitives.ReadUInt16LittleEndian(p.AsSpan(6)) == 47941, 32);
            await Gm("gm spawn 47941 " + count);
            using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(15));
            var reply = await born.ReadAsync(deadline.Token);
            var ids = Regex.Matches(Encoding.UTF8.GetString(reply.Payload), "0x([0-9A-Fa-f]{8})")
                .Select(m => uint.Parse(m.Groups[1].Value, NumberStyles.HexNumber)).Distinct().ToArray();
            Require(ids.Length == count, "Dummy spawn did not return the exact expected identities.");
            whipDummies.UnionWith(ids);
            var pending = ids.ToHashSet();
            while (pending.Count != 0)
            {
                var packet = (await visible.ReadAsync(deadline.Token)).Payload;
                if (pending.Remove(BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(2))))
                    whipSpawnPosition = new(BitConverter.ToSingle(packet, 9), BitConverter.ToSingle(packet, 13));
            }
            return ids;
        }
        internal async Task ClearWhipDummies()
        {
            if (zone is null) return;
            foreach (var id in whipDummies.ToArray())
            {
                try { await Gm("gm killtarget " + id); }
                catch (Exception error) when (error is InvalidOperationException or InvalidDataException)
                { Console.WriteLine($"WHIP exact dummy cleanup actor=0x{id:X8}: {error.Message}"); }
                whipDummies.Remove(id);
            }
        }
        internal async Task<WhipWireReceipt> ProbeWhipSkill(PlayerSkillDefinition skill, uint[] targets, int round, int observeMilliseconds = 6500)
        {
            await WaitNativeProbeCooldown(skill);
            await zone!.Send(new PacketWriter(TargetSelectionRequests.SelectionMessage).U32(targets[0]).Build());
            var observed = new ConcurrentQueue<(long At, byte[] Packet)>();
            using var watch = zone.Observe(packet =>
            {
                if (IsWhipFrame(Id(packet))) observed.Enqueue((Stopwatch.GetTimestamp(), packet));
                if (Id(packet) == RequestFailurePackets.FailureMessage) zone.AcknowledgeExpectedFailure(packet);
                return false;
            }, 1);
            var mode = skill.Targeting?.TargetMode ?? 0;
            var opcode = mode == 4 ? CombatRequests.TargetedSkillMessage : CombatRequests.CenteredSkillMessage;
            var started = Stopwatch.GetTimestamp();
            var bloodBefore = Volatile.Read(ref whipBloodEnergy);
            var formsBefore = Volatile.Read(ref whipForms);
            await zone.Send(new PacketWriter(opcode).U16(skill.SkillId).U32(mode == 4 ? targets[0] : 0).U16(0).Build());
            await Task.Delay(TimeSpan.FromMilliseconds(observeMilliseconds));
            var frames = observed.ToArray();
            var accepted = frames.Any(v => Id(v.Packet) == SkillCastPackets.StartMessage && v.Packet.Length == 14
                && BinaryPrimitives.ReadUInt16LittleEndian(v.Packet.AsSpan(2)) == skill.SkillId && v.Packet[12] != 0);
            var results = frames.Where(v => Id(v.Packet) == SkillResultPackets.Message && v.Packet.Length >= 20
                && BinaryPrimitives.ReadUInt32LittleEndian(v.Packet.AsSpan(8)) == Character.Id).Select(v => (object)new
            {
                Ms = Stopwatch.GetElapsedTime(started, v.At).TotalMilliseconds,
                Skill = BinaryPrimitives.ReadUInt16LittleEndian(v.Packet.AsSpan(2)), Target = BinaryPrimitives.ReadUInt32LittleEndian(v.Packet.AsSpan(4)),
                Value = BinaryPrimitives.ReadInt32LittleEndian(v.Packet.AsSpan(12)), Flags = BinaryPrimitives.ReadUInt32LittleEndian(v.Packet.AsSpan(16))
            }).ToArray();
            var buffs = frames.Where(v => Id(v.Packet) == BuffPackets.AddMessage && v.Packet.Length >= 14
                    || Id(v.Packet) == BuffPackets.RemoveMessage && v.Packet.Length >= 11)
                .Where(v => targets.Contains(BinaryPrimitives.ReadUInt32LittleEndian(v.Packet.AsSpan(2)))
                    || BinaryPrimitives.ReadUInt32LittleEndian(v.Packet.AsSpan(2)) == Character.Id)
                .Select(v => (object)new { Ms = Stopwatch.GetElapsedTime(started, v.At).TotalMilliseconds, Id = Id(v.Packet),
                    Actor = BinaryPrimitives.ReadUInt32LittleEndian(v.Packet.AsSpan(2)), Effect = BinaryPrimitives.ReadUInt32LittleEndian(v.Packet.AsSpan(6)),
                    RemainingTenths = Id(v.Packet) == BuffPackets.AddMessage ? BinaryPrimitives.ReadInt32LittleEndian(v.Packet.AsSpan(10)) : (int?)null,
                    Hex = Convert.ToHexString(v.Packet) }).ToArray();
            var hpByActor = targets.ToDictionary(target => target, target => NativeProbeHpDelta(frames.Select(frame => frame.Packet), target));
            var hp = hpByActor.Values.Sum();
            var failures = frames.Count(v => Id(v.Packet) == RequestFailurePackets.FailureMessage && v.Packet.Length == 10
                && BinaryPrimitives.ReadUInt32LittleEndian(v.Packet.AsSpan(2)) == opcode);
            var stops = frames.Where(v => Id(v.Packet) == SkillCastPackets.CancellationMessage && v.Packet.Length == 9
                && BinaryPrimitives.ReadUInt32LittleEndian(v.Packet.AsSpan(2)) == Character.Id
                && BinaryPrimitives.ReadUInt16LittleEndian(v.Packet.AsSpan(6)) == skill.SkillId).ToArray();
            var healing = WhipHealingEvidence(checked((uint)Character.Id), frames.Select(frame => frame.Packet));
            var receipt = new WhipWireReceipt(round, skill.SkillId, skill.Name, targets, accepted,
                bloodBefore, Volatile.Read(ref whipBloodEnergy),
                frames.Count(v => WhipActionSkill(v.Packet) == skill.SkillId),
                frames.Count(v => Id(v.Packet) == MonsterSkillEventPackets.ActionMessage && v.Packet.Length >= 12
                    && BinaryPrimitives.ReadUInt32LittleEndian(v.Packet.AsSpan(8)) == Character.Id), hp, results, buffs,
                frames.Select(v => (object)new { Ms = Stopwatch.GetElapsedTime(started, v.At).TotalMilliseconds, Id = Id(v.Packet), Hex = Convert.ToHexString(v.Packet) }).ToArray())
            {
                Rejected = failures > 0 || frames.Any(v => Id(v.Packet) == SkillCastPackets.StartMessage && v.Packet.Length == 14
                    && BinaryPrimitives.ReadUInt16LittleEndian(v.Packet.AsSpan(2)) == skill.SkillId && v.Packet[12] == 0),
                Failures = failures, Cancellations = stops.Count(v => v.Packet[8] != 10),
                KeepingCompletions = stops.Count(v => v.Packet[8] == 10),
                FormsBefore = formsBefore, FormsAfter = Volatile.Read(ref whipForms),
                FormUpdates = frames.Where(v => Id(v.Packet) == ActorStatePackets.PropertyAbsoluteMessage && v.Packet.Length == 13
                    && BinaryPrimitives.ReadUInt32LittleEndian(v.Packet.AsSpan(2)) == Character.Id
                    && BinaryPrimitives.ReadUInt16LittleEndian(v.Packet.AsSpan(6)) == 13)
                    .Select(v => checked((int)BitConverter.ToSingle(v.Packet, 8))).ToArray(),
                SelfHpDelta = healing.Net, PositiveSelfHpDelta = healing.Positive, RecoveryPresented = healing.Presented,
                NativeResults = frames.Select(frame => WhipReadDamage(frame.Packet, Stopwatch.GetElapsedTime(started, frame.At).TotalMilliseconds))
                    .OfType<WhipWireResult>().Where(result => result.Source == Character.Id).ToArray(),
                TargetHpByActor = hpByActor,
                NativeBuffs = frames.Where(v => Id(v.Packet) == BuffPackets.AddMessage && v.Packet.Length >= 29
                        || Id(v.Packet) == BuffPackets.RemoveMessage && v.Packet.Length >= 19)
                    .Select(v => new WhipWireBuff(Stopwatch.GetElapsedTime(started, v.At).TotalMilliseconds, Id(v.Packet),
                        BinaryPrimitives.ReadUInt32LittleEndian(v.Packet.AsSpan(2)), BinaryPrimitives.ReadUInt32LittleEndian(v.Packet.AsSpan(6)),
                        Id(v.Packet) == BuffPackets.AddMessage ? BinaryPrimitives.ReadInt32LittleEndian(v.Packet.AsSpan(10)) : null,
                        BinaryPrimitives.ReadUInt32LittleEndian(v.Packet.AsSpan(Id(v.Packet) == BuffPackets.AddMessage ? 25 : 15)), Convert.ToHexString(v.Packet))).ToArray()
            };
            Console.WriteLine($"WHIP round={round}; skill={skill.SkillId}/{skill.Name}; mode={mode}; accepted={accepted}; blood={receipt.BloodBefore}->{receipt.BloodAfter}; actions={receipt.Actions}; waves={receipt.Waves}; results={results.Length}; buffs={buffs.Length}; hpDelta={hp}; selfHp={receipt.SelfHpDelta}; positiveSelfHp={receipt.PositiveSelfHpDelta}; recovery={receipt.RecoveryPresented}");
            return receipt;
        }

        private static ushort? WhipActionSkill(byte[] packet)
        {
            if (Id(packet) == SkillCastPackets.ActionMessage && packet.Length >= 12)
                return BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(10));
            if (Id(packet) != SkillCastPackets.ChainTargetsMessage || packet.Length < 8) return null;
            var count = BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(6));
            var offset = 8 + 4 * count;
            return packet.Length >= offset + 2 ? BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(offset)) : null;
        }
    }
}
