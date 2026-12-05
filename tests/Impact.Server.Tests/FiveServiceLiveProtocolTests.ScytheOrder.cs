using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using Impact.Server.Domain;
using Impact.Server.Persistence;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Protocol;

internal static partial class FiveServiceLiveProtocolTests
{
    // Explicit native order diagnosis; caller owns service update and startup.
    internal static async Task ScytheSummonOrder()
    {
        var evidence = Path.GetFullPath("work/logs/20261017/scythe-order-" + DateTime.UtcNow.ToString("HHmmss"));
        Directory.CreateDirectory(evidence);
        using var health = await http.GetAsync("/health");
        var healthBody = await health.Content.ReadAsStringAsync();
        await File.WriteAllTextAsync(Path.Combine(evidence, "gateway-health.json"), healthBody);
        using var document = JsonDocument.Parse(healthBody);
        Require(health.IsSuccessStatusCode && document.RootElement.GetProperty("status").GetString() == "ready",
            "Summon order requires ready Gateway; no fixture created.");
        var fixture = await DevelopmentDatabaseTestFixture.CreateAsync("scythe-order");
        var released = true;
        var resources = new ClientResourceCatalog(ClientResourceIdentity.DatabasePath(Directory.GetCurrentDirectory()),
            ClientResourceIdentity.GameSha256, ClientResourceIdentity.PackageIndexSha256);
        var items = new ClientItemCatalog(new(resources.DatabasePath, resources.GameSha256, resources.PackageIndexSha256), resources);
        var skills = new ClientSkillCatalog(resources);
        var weaponCatalog = new ClientMainWeaponCatalog(resources);
        var weapon = resources.GetAll("C_Item.ini").Where(row => row.ClientId is > 0 && row.Fields.Length == 69 && row.Fields[9] == "9")
            .Select(row => items.GetItem(row.ClientId!.Value)).Where(item => item is { RequiredLevel: <= 1, EquipmentSlot: 5, EquipmentGroup: 0 }
                && weaponCatalog.GetDefinition(item.Id)?.WeaponClassMask == 2048).OrderBy(item => item!.Id).First()!;
        var account = fixture.AccountName("native52509");
        var password = Convert.ToHexString(RandomNumberGenerator.GetBytes(20));
        Console.WriteLine($"SCYTHE ORDER prefix={fixture.Prefix}; evidence={evidence}; weapon={weapon.Id}");
        try
        {
            using var registered = await http.PostAsJsonAsync("/api/accounts/register", new { account, password });
            Require(registered.IsSuccessStatusCode, "Order account registration refused.");
            var accountId = new CharacterStore(fixture.Target).GetOrCreateLocalAccount(LocalAccountStore.LegacyLogin(account));
            fixture.RecordAccount(accountId, account);
            var character = fixture.CreateCharacter(accountId, 0, "scytheorder", 2048);
            new CharacterProgressStore(fixture.Target).GetOrCreate(character);
            var initial = new List<InitialInventoryItem> { new(1, 5, weapon.Id, 1, Field58: 100) };
            foreach (var cost in skills.Definitions.Where(skill => skill.ClassMask == 2048).Select(skill => skill.Source!.RawFields[35])
                .Where(raw => uint.TryParse(raw, out var value) && value != 0).Select(uint.Parse).Distinct())
                initial.Add(new(0, checked((ushort)(29 - (initial.Count - 1))), cost, 10));
            new InventoryStore(fixture.Target, items.GetItem).EnsureInitial(accountId, character.Id, "scythe-order-wire",
                [new(0, 30), new(1, 32, InventoryContainerKind.Equipment)], initial);
            using (var db = BusinessDatabase.Open(fixture.Target))
            using (var tx = db.BeginTransaction())
            {
                new CharacterExperienceStore(new(resources), new(resources, items.GetItem, new(resources)),
                    new ClientMainWeaponStrengtheningAdapter(resources, items.GetItem)).SetLevelInTransaction(db, tx, character.Id, 85);
                tx.Commit();
            }
            const ushort testMap = 3;
            var scene = resources.GetSceneForMap(testMap) ?? throw new InvalidDataException("Order test map missing.");
            var entry = new ClientSceneEntryCatalog(resources).Resolve(testMap, scene);
            Require(new CharacterLocationStore(fixture.Target).Save(accountId, character.Id,
                new(testMap, scene, 0, entry.Position, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds())), "Order offline placement failed.");
            var role = new Role(character, account, password);
            NativePacketObservation? state = null;
            role.onZoneOpened = wire => state = wire.Observe(packet =>
            {
                role.ObservePartyRegistration(packet, resources);
                role.ObservePartyActor(packet);
                return false;
            }, 1);
            try
            {
                released = false;
                await role.Connect();
                Require(role.partyLearned.ContainsKey(52509) && role.partyLearned.ContainsKey(52503) && role.partyLearned.ContainsKey(52501),
                    "Order/summon skills not natively registered.");
                await role.ProbeScytheOrder(resources, skills, evidence);
            }
            finally
            {
                await role.ClearWhipDummies();
                state?.Dispose(); await role.Close();
                await WaitReleased(fixture.Target, character); released = true;
            }
        }
        finally
        {
            if (released) { await fixture.DisposeAsync(); Console.WriteLine("SCYTHE ORDER released fixture removed: " + evidence); }
            else Console.Error.WriteLine("SCYTHE ORDER retained exact unresolved owner fixture: " + fixture.Prefix);
        }
    }

    private sealed partial class Role
    {
        internal async Task ProbeScytheOrder(ClientResourceCatalog resources, ClientSkillCatalog skills, string evidence)
        {
            var frames = new ConcurrentQueue<(long At, string Phase, byte[] Packet)>();
            var phase = "setup";
            using var watch = zone!.Observe(packet =>
            {
                frames.Enqueue((Stopwatch.GetTimestamp(), Volatile.Read(ref phase), packet));
                if (Id(packet) == RequestFailurePackets.FailureMessage) zone.AcknowledgeExpectedFailure(packet);
                return false;
            }, 1);
            try
            {
                await Gm("gm god on"); await Move();
                var a = (await SpawnWhipDummies(1)).Single(); var aPosition = whipSpawnPosition;
                var collision = new ClientSceneCatalog(resources.DatabasePath, resources.GameSha256, resources.PackageIndexSha256)
                    .GetMap(map)?.Collision ?? throw new InvalidDataException("Order test requires current collision.");
                var home = new ScenePoint(x, y);
                var far = new[] { new ScenePoint(x + 18, y), new ScenePoint(x - 18, y), new ScenePoint(x, y + 18), new ScenePoint(x, y - 18) }
                    .First(point => !collision.IsBlocked(point) && collision.ClipMove(home, point).Position == point);
                await MoveCombatPoint(far, "scythe-order-spawn-B", 0, requireArrival: true);
                var b = (await SpawnWhipDummies(1)).Single(); var bPosition = whipSpawnPosition;
                Require(LocalScenePatrolPosition.DistanceSquared(aPosition, bPosition) >= 17.5 * 17.5,
                    "Actual A/B spawn positions are too close for order isolation.");
                await MoveCombatPoint(home, "scythe-order-return", 0, requireArrival: true);
                await Reject("empty-own-pets", b);
                await Reject("invalid-target", 0xBFFFFFFF);
                await SelectScytheSummons();
                Volatile.Write(ref phase, "summon-preparation");
                var preparation = await ProbeScytheSkill(skills.GetByClientId(52503)!, true);
                lastScytheReceipt = null;
                await File.WriteAllTextAsync(Path.Combine(evidence, "preparation.json"), JsonSerializer.Serialize(preparation));
                await MoveCombatPoint(home, "scythe-order-after-summon", 0, requireArrival: true);
                var pets = partyOwnedSummons.ToDictionary(pair => pair.Key, pair => pair.Value);
                Require(pets.Count == 3 && pets.Values.Distinct().Count() == 3, "Three distinct exact owned pets were not retained.");
                var biology = new ClientSceneCatalog(resources.DatabasePath, resources.GameSha256, resources.PackageIndexSha256);
                var monsterSkills = new ClientMonsterSkillCatalog(resources);
                var directSkills = pets.ToDictionary(pair => pair.Key, pair => monsterSkills.GetOwned(biology.GetBiologyDefinition(pair.Value))!
                    .Actions.Values.Where(action => action.Definition.TargetMode == 4).Select(action => action.Definition.SkillId).ToHashSet());
                Require(directSkills.All(pair => pair.Value.Count > 0), "A pet has no current exact target4 direct action.");
                Volatile.Write(ref phase, "baseline-A");
                var baseline = Stopwatch.GetTimestamp();
                await SelectPartyTarget(a);
                await AwaitAllDirect(a, baseline);
                Require(!Direct(b, baseline).Any(), "Pets already directly attacked B before its order.");
                Require(PartyTargetAlive(a) && PartyTargetAlive(b), "An order target died during preparation.");
                var hpBefore = partyTargetHp[b];
                Volatile.Write(ref phase, "order-B");
                var sent = Stopwatch.GetTimestamp();
                using var start = zone.Observe(packet => IsOrderStart(packet), 8);
                using var cd = zone.Observe(packet => Id(packet) == SkillCooldownPackets.UpdateMessage && packet.Length == 18
                    && BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(14)) == 52509, 8);
                await SendOrder(b);
                using (var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(10)))
                {
                    var accepted = await start.ReadAsync(deadline.Token);
                    Require(accepted.Payload[12] == 1, "Order B returned explicit rejected Start.");
                    var cooldown = await cd.ReadAsync(deadline.Token);
                    Require(BinaryPrimitives.ReadUInt32LittleEndian(cooldown.Payload.AsSpan(6)) > 0, "Order B lost its normal cooldown.");
                }
                // Admission also updates ordinary selection. Reset it to A only
                // after a frame can commit, then require all pets to keep B.
                await Task.Delay(700);
                await SelectPartyTarget(a);
                Volatile.Write(ref phase, "ordinary-A-command-B");
                // A remains a live alternative. The player's own registered
                // attack on A also updates ordinary selection to A; exact own
                // positive results and HP must commit before pet B evidence.
                var ownAttackAt = Stopwatch.GetTimestamp();
                var ownAttackHp = partyTargetHp[a];
                var attack = skills.GetByClientId(52501)!;
                var attackCooldown = double.Parse(attack.Source!.RawFields[37], System.Globalization.CultureInfo.InvariantCulture) * 100;
                var ownAttackPassed = false;
                for (var attempt = 0; attempt < 3 && !ownAttackPassed; attempt++)
                {
                    var attemptAt = Stopwatch.GetTimestamp();
                    await zone.Send(new PacketWriter(CombatRequests.TargetedSkillMessage).U16(52501).U32(a).U16(0).Build());
                    while (Stopwatch.GetElapsedTime(attemptAt) < TimeSpan.FromSeconds(8))
                    {
                        ownAttackPassed = frames.Any(frame => frame.At >= attemptAt && IsOwnAResult(frame.Packet)
                            && BinaryPrimitives.ReadInt32LittleEndian(frame.Packet.AsSpan(12)) > 0
                            && (BinaryPrimitives.ReadUInt32LittleEndian(frame.Packet.AsSpan(16)) & SkillResultPackets.MissPresentation) == 0)
                            && partyTargetHp[a] < ownAttackHp;
                        if (ownAttackPassed) break;
                        await Task.Delay(100);
                    }
                    if (!ownAttackPassed)
                    {
                        var attemptFrames = frames.Where(frame => frame.At >= attemptAt).Select(frame => frame.Packet).ToArray();
                        Require(attemptFrames.Any(packet => IsOwnAResult(packet)
                            && (BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(16)) & SkillResultPackets.MissPresentation) != 0)
                            && attemptFrames.Where(IsOwnAResult).All(packet => BinaryPrimitives.ReadInt32LittleEndian(packet.AsSpan(12)) == 0
                                && (BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(16)) & SkillResultPackets.MissPresentation) != 0)
                            && attemptFrames.Any(packet => Id(packet) == SkillCastPackets.StartMessage && packet.Length == 14
                                && BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(2)) == 52501 && packet[12] == 1)
                            && !attemptFrames.Any(packet => Id(packet) == SkillCastPackets.StartMessage && packet.Length == 14
                                && BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(2)) == 52501 && packet[12] == 0)
                            && !attemptFrames.Any(packet => Id(packet) == SkillCastPackets.CancellationMessage && packet.Length == 9
                                && BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(2)) == Character.Id
                                && BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(6)) == 52501)
                            && !attemptFrames.Any(packet => Id(packet) == RequestFailurePackets.FailureMessage
                                && packet.Length == 10 && BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(2)) == CombatRequests.TargetedSkillMessage),
                            "Player attack A lacked exact positive damage or a qualified real Miss retry.");
                        await Task.Delay(TimeSpan.FromMilliseconds(Math.Max(0, attackCooldown + 700 - Stopwatch.GetElapsedTime(attemptAt).TotalMilliseconds)));
                    }
                }
                Require(ownAttackPassed && PartyTargetAlive(a) && PartyTargetAlive(b), "Player did not actually attack live A before pet B proof.");
                var reselected = Stopwatch.GetTimestamp();
                await AwaitAllDirect(b, reselected);
                var observed = frames.Where(frame => frame.At >= sent).Select(frame => frame.Packet).ToArray();
                Require(observed.Count(IsOrderStart) == 1 && observed.Where(IsOrderStart).All(packet => packet[12] == 1),
                    "Order emitted duplicate or failed Start.");
                Require(!observed.Any(packet => Id(packet) == RequestFailurePackets.FailureMessage
                    && packet.Length == 10 && BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(2)) == CombatRequests.TargetedSkillMessage),
                    "Order generated a targeted request failure.");
                Require(!observed.Any(packet => Id(packet) == SkillCastPackets.ActionMessage && packet.Length >= 12
                    && BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(10)) == 52509), "Actionless order emitted a fake action0.");
                Require(!observed.Any(packet => Id(packet) == SkillCastPackets.CancellationMessage && packet.Length == 9
                    && BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(2)) == Character.Id
                    && BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(6)) == 52509), "Order was interrupted after its accepted Start.");
                Require(!observed.Any(packet => Id(packet) == SkillResultPackets.Message && packet.Length == 26
                    && BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(2)) == 52509
                    && BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(8)) == Character.Id), "Order emitted fake parent damage.");
                Require(partyTargetHp[b] < hpBefore && PartyTargetAlive(b), "Order B lacked committed HP loss or killed its fixture.");
                Require(!Direct(a, reselected).Any(), "A pet returned to ordinary A despite its committed order B.");
                Require(PartyTargetAlive(a), "A must remain alive throughout the command-B proof.");
                // Final selection check is supplemental: B proof above occurs
                // while A lives. This no-ID command reads actual Map selection.
                Volatile.Write(ref phase, "final-selected-A-confirmation");
                await Gm("gm killtarget");
                var selectionDeadline = Stopwatch.GetTimestamp();
                while (PartyTargetAlive(a) && Stopwatch.GetElapsedTime(selectionDeadline) < TimeSpan.FromSeconds(10))
                    await Task.Delay(100);
                Require(!PartyTargetAlive(a) && PartyTargetAlive(b), "Final no-ID action did not confirm actual selection A.");
                whipDummies.Remove(a);
                var receipt = new { Character = Character.Id, A = a, B = b, APosition = aPosition, BPosition = bPosition,
                    Pets = pets, DirectSkills = directSkills, HpBefore = hpBefore, HpAfter = partyTargetHp[b],
                    OwnAttackA = frames.Where(frame => frame.At >= ownAttackAt && IsOwnAResult(frame.Packet))
                        .Select(frame => Convert.ToHexString(frame.Packet)).ToArray(),
                    SelectedAProvedByOwnAttackAndFinalNoIdTargetAction = true,
                    DirectB = Direct(b, reselected).ToArray(), Stage = "PASS exact direct target B while owner attacks live A" };
                await File.WriteAllTextAsync(Path.Combine(evidence, "receipt.json"), JsonSerializer.Serialize(receipt, new JsonSerializerOptions { WriteIndented = true }));
                Console.WriteLine("SCYTHE ORDER native A/B all three exact direct targets PASS: " + evidence);

                IEnumerable<object> Direct(uint target, long after) => frames.Where(frame => frame.At >= after)
                    .Select(frame => frame.Packet).Where(packet => Id(packet) == SkillResultPackets.Message && packet.Length == 26
                        && BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(4)) == target
                        && directSkills.TryGetValue(BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(8)), out var allowed)
                        && allowed.Contains(BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(2)))
                        && BinaryPrimitives.ReadInt32LittleEndian(packet.AsSpan(12)) > 0
                        && (BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(16)) & SkillResultPackets.MissPresentation) == 0)
                    .Select(packet => (object)new { Source = BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(8)),
                        Skill = BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(2)), Target = target, Value = BinaryPrimitives.ReadInt32LittleEndian(packet.AsSpan(12)) });
                bool IsOwnAResult(byte[] packet) => Id(packet) == SkillResultPackets.Message && packet.Length == 26
                    && BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(2)) == 52501
                    && BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(4)) == a
                    && BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(8)) == Character.Id;
                async Task AwaitAllDirect(uint target, long after)
                {
                    var deadline = Stopwatch.GetTimestamp();
                    while (Stopwatch.GetElapsedTime(deadline) < TimeSpan.FromSeconds(35))
                    {
                        var hit = frames.Where(frame => frame.At >= after).Select(frame => frame.Packet)
                            .Where(packet => Id(packet) == SkillResultPackets.Message && packet.Length == 26
                                && BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(4)) == target
                                && directSkills.TryGetValue(BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(8)), out var allowed)
                                && allowed.Contains(BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(2)))
                                && BinaryPrimitives.ReadInt32LittleEndian(packet.AsSpan(12)) > 0
                                && (BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(16)) & SkillResultPackets.MissPresentation) == 0)
                            .Select(packet => BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(8))).ToHashSet();
                        if (hit.SetEquals(pets.Keys)) return;
                        Require(PartyTargetAlive(target), "Exact order target died before all pets produced direct results.");
                        await Task.Delay(100);
                    }
                    throw new InvalidDataException("Not every exact owned pet directly attacked target 0x" + target.ToString("X8"));
                }
            }
            finally
            {
                await File.WriteAllTextAsync(Path.Combine(evidence, "frames.json"), JsonSerializer.Serialize(frames.Select(frame => new
                    { frame.At, frame.Phase, Id = Id(frame.Packet), Hex = Convert.ToHexString(frame.Packet) })));
            }

            static bool IsOrderStart(byte[] packet) => Id(packet) == SkillCastPackets.StartMessage && packet.Length == 14
                && BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(2)) == 52509;
            Task SendOrder(uint target) => zone.Send(new PacketWriter(CombatRequests.TargetedSkillMessage).U16(52509).U32(target).U16(0).Build());
            async Task Reject(string stage, uint target)
            {
                Volatile.Write(ref phase, stage);
                var at = Stopwatch.GetTimestamp();
                using var observed = zone.Observe(IsOrderStart, 8);
                await SendOrder(target);
                using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(10));
                var result = await observed.ReadAsync(deadline.Token);
                Require(result.Payload[12] == 0, stage + " must explicitly reject Start.");
                await Task.Delay(700);
                Require(!frames.Any(frame => frame.At >= at && IsOrderStart(frame.Packet) && frame.Packet[12] != 0),
                    stage + " also emitted an accepted Start.");
            }
        }
    }
}
