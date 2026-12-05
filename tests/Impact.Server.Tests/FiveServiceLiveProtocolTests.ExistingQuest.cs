using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Text.Json;
using Impact.Server.Domain;
using Impact.Server.Persistence;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Protocol;

internal static partial class FiveServiceLiveProtocolTests
{
    // Explicit real-user fault reproduction. No account/quest preparation,
    // equipment grants, GM combat, owner clearing or database cleanup.
    internal static async Task ExistingCharacterQuest()
    {
        var path = Environment.GetEnvironmentVariable("HXSY_EXISTING_QUEST_AUTH")
            ?? throw new InvalidOperationException("HXSY_EXISTING_QUEST_AUTH must name a private existing credential file.");
        using var auth = JsonDocument.Parse(File.ReadAllText(path));
        var name = auth.RootElement.GetProperty("CharacterName").GetString()!;
        var account = auth.RootElement.GetProperty("Account").GetString()!;
        var password = auth.RootElement.GetProperty("Password").GetString()!;
        await using var settings = BusinessRuntimeSettings.Load(Directory.GetCurrentDirectory());
        var target = settings.Business;
        long accountId;
        using (var db = BusinessDatabase.Open(target, readOnly: true))
        using (var command = db.CreateCommand())
        {
            command.CommandText = "SELECT c.account_id FROM characters c JOIN accounts a ON a.id=c.account_id WHERE c.name=@name AND a.login=@login";
            command.Parameters.AddWithValue("@name", name);
            command.Parameters.AddWithValue("@login", LocalAccountStore.LegacyLogin(account));
            accountId = command.ExecuteScalar() is long id ? id : throw new InvalidDataException("Saved credentials do not own the requested existing character.");
        }
        var character = new CharacterStore(target).List(accountId).Single(c => c.Name == name);
        if (Environment.GetEnvironmentVariable("HXSY_EXISTING_QUEST_PHASE") == "native-gateway-proposal")
        {
            var result = SceneGatewayActivationTests.VerifyCanonical(Resources());
            var gatewayEvidence = Path.GetFullPath(Environment.GetEnvironmentVariable("HXSY_EXISTING_QUEST_EVIDENCE")!);
            Directory.CreateDirectory(gatewayEvidence);
            await File.WriteAllTextAsync(Path.Combine(gatewayEvidence, "native-gateway-proposal.json"), JsonSerializer.Serialize(result,
                new JsonSerializerOptions { WriteIndented = true }));
            Console.WriteLine("Canonical native gateway confirmation admission replay passed; no persistent write or native gameplay claim.");
            return;
        }
        if (Environment.GetEnvironmentVariable("HXSY_EXISTING_QUEST_PHASE") == "scene-actor-proposal")
        {
            var result = SceneGeneratorScriptActionTests.VerifyCanonical(Resources());
            var actorEvidence = Path.GetFullPath(Environment.GetEnvironmentVariable("HXSY_EXISTING_QUEST_EVIDENCE")!);
            Directory.CreateDirectory(actorEvidence);
            await File.WriteAllTextAsync(Path.Combine(actorEvidence, "scene-actor-proposal.json"), JsonSerializer.Serialize(result,
                new JsonSerializerOptions { WriteIndented = true }));
            Console.WriteLine("Canonical actor speech/patrol/direction and effect event closure replay passed; no persistent gameplay or GUI claim.");
            return;
        }
        if (Environment.GetEnvironmentVariable("HXSY_EXISTING_QUEST_PHASE") == "scene-cycle-proposal")
        {
            var result = SceneEventCycleQualificationTests.VerifyCanonical(Resources());
            var cycleEvidence = Path.GetFullPath(Environment.GetEnvironmentVariable("HXSY_EXISTING_QUEST_EVIDENCE")!);
            Directory.CreateDirectory(cycleEvidence);
            await File.WriteAllTextAsync(Path.Combine(cycleEvidence, "scene-cycle-proposal.json"), JsonSerializer.Serialize(result,
                new JsonSerializerOptions { WriteIndented = true }));
            Console.WriteLine("Canonical delayed scene-event cycle/mode54 replay passed; no persistent write or native gameplay claim.");
            return;
        }
        if (Environment.GetEnvironmentVariable("HXSY_EXISTING_QUEST_PHASE") == "limited-skills-proposal")
        {
            await ExistingQuestLimitedSkillsProposal(target, character);
            return;
        }
        if (Environment.GetEnvironmentVariable("HXSY_EXISTING_QUEST_PHASE") == "preface-proposal")
        {
            try { await ExistingQuestPrefaceProposal(target, character); }
            catch (Exception error)
            {
                Console.Error.WriteLine($"Preface component replay failed: {error.GetType().FullName}: {error.Message}");
                throw;
            }
            return;
        }
        if (Environment.GetEnvironmentVariable("HXSY_EXISTING_QUEST_PHASE") == "npc-transport-proposal")
        {
            await ExistingQuestNpcTransportProposal(target, character);
            return;
        }
        Require(HasConfirmedArchiveRelease(target, character), "Existing character is online or its previous owner release is not Confirmed; no session takeover attempted.");
        var evidence = Path.GetFullPath(Environment.GetEnvironmentVariable("HXSY_EXISTING_QUEST_EVIDENCE")
            ?? "work/logs/20261018/quest-real-role/native-" + DateTimeOffset.UtcNow.ToString("HHmmss"));
        Directory.CreateDirectory(evidence);
        var profile = new CharacterProgressStore(target).GetOrCreate(character);
        await File.WriteAllTextAsync(Path.Combine(evidence, "before.json"), JsonSerializer.Serialize(new
        { character.Id, character.Name, profile.ClassMask, profile.Level, profile.Experience, profile.CurrentHp, profile.MaxHp,
            Gold = profile.ExtendedProperties.GetValueOrDefault((ushort)1), Quests = QuestEvidence(ReadQuests(target, character)) }));
        var frames = new ConcurrentQueue<object>();
        var taps = new List<NativePacketObservation>();
        var role = new Role(character, account, password);
        var resources = Resources();
        var items = new ClientItemCatalog(new ClientDataCatalog(resources.DatabasePath, resources.GameSha256,
            resources.PackageIndexSha256), resources);
        var inventory = new InventoryStore(target, items.GetItem).Get(accountId, character.Id);
        await File.WriteAllTextAsync(Path.Combine(evidence, "inventory.json"), JsonSerializer.Serialize(new
        { inventory.Containers, Items = inventory.Items.Select(i => new { Item = i, Name = items.GetItem(i.TemplateId)?.Name }) }));
        if (Environment.GetEnvironmentVariable("HXSY_EXISTING_QUEST_PHASE") == "wear-proposal")
        {
            var weapons = new ClientMainWeaponCatalog(resources, new ClientMainWeaponStrengtheningAdapter(resources, items.GetItem));
            var store = new PlayerWeaponResourceStore(target, weapons);
            var projection = store.ProjectSnapshot(profile, inventory);
            var state = new CharacterAssetSnapshot(inventory, profile, 0, 0, 0);
            var context = new CharacterAssetMutationContext(state, () => throw new InvalidOperationException("No allocation in a wear proposal."),
                () => throw new InvalidOperationException("No drop allocation in a wear proposal."),
                _ => throw new InvalidOperationException("Wear does not inspect death history."),
                _ => throw new InvalidOperationException("Wear does not inspect ground history."));
            var before = projection.Capability!.Weapon;
            var proposed = store.PlanFixedSnapshotWear(context, projection, 0, null, true, profile.ClassMask, profile.CurrentHp);
            Require(proposed.Inventory.Items.Single(i => i.InstanceId == before.InstanceId).Durability == before.Durability - 1,
                "Real equipped gem source still blocks the ordinary first-hit wear proposal.");
            Require(inventory.Items.Single(i => i.InstanceId == before.InstanceId) == before,
                "Pure wear qualification mutated the retained inventory.");
            Console.WriteLine($"PASS actual existing character wear proposal with {projection.Capability.EquipmentContributions.Count} complete contributions including gems; no persistence or fabricated completion.");
            return;
        }
        var uses = new ClientItemUseCatalog(resources, itemCatalog: items);
        role.existingQuestPotions = inventory.Items.Where(i => inventory.Containers.Single(c => c.Id == i.ContainerId).Kind == InventoryContainerKind.Bag)
            .Select(i => (Item: i, Container: inventory.Containers.Single(c => c.Id == i.ContainerId), Use: uses.GetByClientId(i.TemplateId)))
            .Where(p => p.Use is not null && p.Use.RequiredLevel <= profile.Level
                && (p.Use.ClassMask == 0 || (p.Use.ClassMask & profile.ClassMask) != 0) && p.Use.RecoveryEffects.Any(e => e.HpPerTick > 0))
            .Select(p => (p.Item, p.Container, Use: p.Use!)).ToList();
        var sceneData = new ClientSceneCatalog(resources.DatabasePath, resources.GameSha256, resources.PackageIndexSha256).GetMap(622)!;
        Console.WriteLine($"Actual dungeon collision available={sceneData.Collision is not null}; issue={sceneData.CollisionIssue}.");
        await File.WriteAllTextAsync(Path.Combine(evidence, "geometry.json"), JsonSerializer.Serialize(new
        { Available = sceneData.Collision is not null, sceneData.CollisionIssue,
            OwnBlocked = sceneData.Collision?.IsBlocked(new(31.695877f,89.93373f)),
            BossBlocked = sceneData.Collision?.IsBlocked(new(21.5722f,88.1021f)),
            ExitBlocked = sceneData.Collision?.IsBlocked(new(117.192f,90.277f)) }));
        role.bossExpectedTemplates = new HashSet<uint> { 41165 };
        role.onZoneOpened = native => taps.Add(native.Observe(packet =>
        {
            role.ObservePartyRegistration(packet, resources);
            role.ObservePartyActor(packet);
            role.ObserveWhipResource(packet);
            role.ObserveBossNative(packet);
            if (Id(packet) == SceneEntityPackets.SpawnMessage && packet.Length >= 8
                && BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(6)) == 41165)
                role.existingQuestBossBirth.TrySetResult(BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(2)));
            frames.Enqueue(new { Utc = DateTimeOffset.UtcNow, Message = Id(packet), Hex = Convert.ToHexString(packet) });
            if (Id(packet) == RequestFailurePackets.FailureMessage) native.AcknowledgeExpectedFailure(packet);
            return false;
        }, 1));
        try
        {
            await role.Connect(initializeGm: false);
            Console.WriteLine($"Existing character {character.Id} {character.Name}: level={profile.Level}; hp={profile.CurrentHp}/{profile.MaxHp}.");
            await role.ExistingQuestFlow(evidence);
        }
        finally
        {
            await role.Close();
            foreach (var tap in taps) tap.Dispose();
            await File.WriteAllTextAsync(Path.Combine(evidence, "frames.json"), JsonSerializer.Serialize(frames));
            await WaitReleased(target, character);
            await File.WriteAllTextAsync(Path.Combine(evidence, "after.json"), JsonSerializer.Serialize(new
            { ConfirmedRelease = true, Quests = QuestEvidence(ReadQuests(target, character)) }));
            Console.WriteLine("Existing character retained with Confirmed Archive release; evidence=" + evidence);
        }
    }

    private static object QuestEvidence(CharacterQuestAssetState state) => new
    { Progress = state.Progress.Values, Objectives = state.Objectives.Select(pair => new { pair.Key, pair.Value }) };

    private sealed partial class Role
    {
        internal readonly TaskCompletionSource<uint> existingQuestBossBirth = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal List<(InventoryItem Item, InventoryContainer Container, ItemUseDefinition Use)> existingQuestPotions = [];
        private long existingQuestPotionReady;
        internal async Task ExistingQuestFlow(string evidence)
        {
            await Task.Delay(1000);
            await File.WriteAllTextAsync(Path.Combine(evidence, "position.json"), JsonSerializer.Serialize(new { Map = map, X = x, Y = y }));
            var resources = Resources(); var catalog = new ClientSkillCatalog(resources);
            await File.WriteAllTextAsync(Path.Combine(evidence, "skills.json"), JsonSerializer.Serialize(partyLearned.OrderBy(p => p.Key)
                .Select(p => new { Skill = p.Key, Registered = p.Value, Definition = catalog.GetByClientId(p.Key),
                    Raw = resources.GetByClientId("C_Spell.ini", p.Key).Single().Fields })));
            var full = Environment.GetEnvironmentVariable("HXSY_EXISTING_QUEST_PHASE") == "full";
            if (Environment.GetEnvironmentVariable("HXSY_EXISTING_QUEST_PHASE") == "deliver")
            { await ExistingQuestReport(resources); return; }
            if (!full && Environment.GetEnvironmentVariable("HXSY_EXISTING_QUEST_PHASE") != "combat") return;
            Require(map == 622 && BossOwnHp > 0, "This fault batch requires the existing living dungeon entry.");
            if (!bossNativeActors.Values.Any(a => a.Template == 41165 && a.Hp > 0))
            {
                var entry = new ClientSceneGatewayCatalog(resources).Get(map).Gateways.Single(g => g.EventId == 1);
                Console.WriteLine($"Cold dungeon requires its ordinary gateway at {entry.Center}.");
                await MoveCombatPoint(entry.Center, "existing-quest-entry", 1, requireArrival: true);
                await existingQuestBossBirth.Task.WaitAsync(TimeSpan.FromSeconds(25));
                await Task.Delay(2000);
            }
            var boss = bossNativeActors.Values.Single(a => a.Template == 41165 && a.Hp > 0).Actor;
            var results = new List<object>();
            var sequence = (Environment.GetEnvironmentVariable("HXSY_EXISTING_QUEST_SKILLS") ?? "52555,52556,52557,52561,52551,52552")
                .Split(',').Select(ushort.Parse).ToArray();
            try
            {
                foreach (var id in full ? Enumerable.Range(0, 48).Select(i => sequence[i % sequence.Length]) : sequence)
                {
                    if (!PartyTargetAlive(boss)) break;
                    Require(BossOwnHp > 0 && PartyTargetAlive(boss), "Natural combat stopped on actual player or boss death.");
                    await ExistingQuestDrink();
                    Require(partyLearned.GetValueOrDefault(id) > 0, "Requested probe skill is not actually registered: " + id);
                    var skill = catalog.GetByClientId(id) ?? throw new InvalidDataException("Actual registered skill definition missing.");
                    var point = partyTargetPositions[boss];
                    await MoveCombatPoint(new(point.X + 1, point.Y), "existing-quest-skill", 1, requireArrival: true);
                    await SelectPartyTarget(boss);
                    var before = new { Hp = partyTargetHp[boss], OwnHp = BossOwnHp, Blood = whipBloodEnergy, Forms = whipForms };
                    var result = await ProbeWhipSkill(skill, [boss], results.Count + 1, id == 52555 ? 6000 : 4000);
                    results.Add(new { Before = before, Receipt = result, After = new
                    { Hp = partyTargetHp.GetValueOrDefault(boss), OwnHp = BossOwnHp, Blood = whipBloodEnergy, Forms = whipForms } });
                    Console.WriteLine($"Real quest cast {id}: bossHP={partyTargetHp.GetValueOrDefault(boss)}; ownHP={BossOwnHp}; blood={whipBloodEnergy}; forms={whipForms}; accepted={result.Accepted}.");
                }
                if (full)
                {
                    Require(!PartyTargetAlive(boss), "Natural bounded skill rotation did not kill the real dungeon boss.");
                    Console.WriteLine("Natural boss death observed; awaiting its original exit/reward events.");
                    await Task.Delay(14000);
                    var exit = new ClientSceneGatewayCatalog(resources).Get(map).Gateways.Single(g => g.EventId == 101);
                    zone!.ExpectGracefulClose();
                    await MoveCombatPoint(exit.Center, "existing-quest-exit", 1, requireArrival: true);
                    await WaitSelection(); await EnterZone(initializeGm: false);
                    Require(map == 2, "Original dungeon exit did not enter the declared world map.");
                    await ExistingQuestReport(resources);
                }
            }
            finally { await File.WriteAllTextAsync(Path.Combine(evidence, "casts.json"), JsonSerializer.Serialize(results)); }
        }

        private async Task ExistingQuestReport(ClientResourceCatalog resources)
        {
                    Require(map == 2 && BossOwnHp > 0, "Reward continuation requires the real living world-map actor.");
                    await Task.Delay(1000);
                    var npc = partyActorBiology.Single(p => p.Value == 10221).Key;
                    await MoveCombatPoint(partyTargetPositions[npc], "existing-quest-report", 1, requireArrival: true);
                    using var window = zone!.Observe(p => Id(p) == QuestPackets.WindowMessage);
                    using var delta = zone.Observe(p => Id(p) == QuestPackets.ProgressMessage);
                    await zone.Send(new PacketWriter(NpcInteractionPackets.InteractMessage).U32(npc).Build());
                    using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(20));
                    var offered = (await window.ReadAsync(timeout.Token)).Payload;
                    Require(BinaryPrimitives.ReadUInt16LittleEndian(offered.AsSpan(2)) == 2
                        && BinaryPrimitives.ReadUInt32LittleEndian(offered.AsSpan(4)) == 3243,
                        "Original reporting NPC did not offer the completed mission reward window.");
                    await zone.Send(new PacketWriter(QuestPackets.OperationMessage).U16(2).U32(3243).U32(uint.MaxValue).Build());
                    while (true)
                    {
                        var p = (await delta.ReadAsync(timeout.Token)).Payload;
                        if (p.Length >= 13 && p[2] == 0 && BinaryPrimitives.ReadUInt32LittleEndian(p.AsSpan(3)) == 3243
                            && BinaryPrimitives.ReadUInt16LittleEndian(p.AsSpan(11)) == 1) break;
                    }
                    Console.WriteLine("Native 3243 reward committed; opening original successor offer.");
                    await zone.Send(new PacketWriter(NpcInteractionPackets.InteractMessage).U32(npc).Build());
                    byte[] next;
                    do { next = (await window.ReadAsync(timeout.Token)).Payload; }
                    while (BinaryPrimitives.ReadUInt16LittleEndian(next.AsSpan(2)) == 4);
                    Require(BinaryPrimitives.ReadUInt16LittleEndian(next.AsSpan(2)) == 1
                        && BinaryPrimitives.ReadUInt32LittleEndian(next.AsSpan(4)) == 3244,
                        "Original NPC did not open the canonical successor offer.");
                    await zone.Send(new PacketWriter(QuestPackets.OperationMessage).U16(1).U32(3244).U32(uint.MaxValue).Build());
                    await Task.Delay(3000);
                    Console.WriteLine("Native successor acceptance sent; durable final proof follows normal release.");
        }

        private async Task ExistingQuestDrink()
        {
            if (BossOwnHp >= 1000 || DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() < existingQuestPotionReady
                || existingQuestPotions.Count == 0) return;
            var potion = existingQuestPotions[0];
            if (potion.Item.Quantity <= 0) { existingQuestPotions.RemoveAt(0); return; }
            var before = BossOwnHp;
            await zone!.Send(new PacketWriter(ItemUseRequests.NormalMessage).U16(0).U16(potion.Container.GroupId)
                .U16(potion.Item.Slot).U32(0).U32(potion.Item.TemplateId).String("").U16(0).U16(0).U16(0).Build());
            existingQuestPotions[0] = (potion.Item with { Quantity = potion.Item.Quantity - 1 }, potion.Container, potion.Use);
            existingQuestPotionReady = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()
                + Math.Max(potion.Use.CooldownMilliseconds, potion.Use.RecoveryEffects.Max(e => e.TickCount * e.TickIntervalMilliseconds)) + 250;
            await Task.Delay(1250);
            Console.WriteLine($"Existing owned potion {potion.Item.TemplateId} requested through native item use; HP={before}->{BossOwnHp}.");
        }
    }
}
