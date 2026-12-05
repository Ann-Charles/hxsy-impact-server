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
    // Explicitly selected wire diagnosis, never included by another live matrix.
    // Fresh owners isolate each skill from earlier casts' Buff/control state.
    internal static async Task DualBladeWireProbe()
    {
        Directory.CreateDirectory(Evidence);
        var fixture = await DevelopmentDatabaseTestFixture.CreateAsync("dual-blade-wire");
        var resources = new ClientResourceCatalog(ClientResourceIdentity.DatabasePath(Directory.GetCurrentDirectory()),
            ClientResourceIdentity.GameSha256, ClientResourceIdentity.PackageIndexSha256);
        var items = new ClientItemCatalog(new ClientDataCatalog(resources.DatabasePath, resources.GameSha256, resources.PackageIndexSha256), resources);
        var receipts = new List<object>();
        var released = true;
        Console.WriteLine($"Dual-blade wire scope: prefix={fixture.Prefix}; skills=51801..51811; target=47941; level=60; fresh class1 owners; no service update.");
        try
        {
            var selected = Environment.GetEnvironmentVariable("HXSY_DUAL_BLADE_PROBE_SKILLS")?.Split(',').Select(ushort.Parse).ToHashSet();
            for (ushort skill = 51801; skill <= 51811; skill++)
            {
                if (selected is not null && !selected.Contains(skill)) continue;
                var account = fixture.AccountName("native" + (skill - 51801));
                var password = Convert.ToHexString(RandomNumberGenerator.GetBytes(20));
                using var registration = await http.PostAsJsonAsync("/api/accounts/register", new { account, password });
                Require(registration.IsSuccessStatusCode, "Wire probe account registration refused.");
                var accountId = new CharacterStore(fixture.Target).GetOrCreateLocalAccount(LocalAccountStore.LegacyLogin(account));
                fixture.RecordAccount(accountId, account);
                var character = fixture.CreateCharacter(accountId, 0, "dual" + skill, 1);
                new CharacterProgressStore(fixture.Target).GetOrCreate(character);
                var weapon = resources.GetAll("C_Item.ini").Where(row => row.ClientId is > 0
                    && row.Fields.Length == 69 && row.Fields[8] == "7" && row.Fields[9] == "9")
                    .Select(row => items.GetItem(row.ClientId!.Value)).Where(item => item is { RequiredLevel: <= 1, EquipmentSlot: 5, EquipmentGroup: 0 })
                    .OrderBy(item => item!.Id).FirstOrDefault() ?? throw new InvalidDataException("No current starter dual-blade weapon definition.");
                var initial = StarterInventory.ForClass(1).Where(value => value.ContainerId != 1 || value.Slot != 5)
                    .Select(value => new InitialInventoryItem(value.ContainerId, value.Slot, value.TemplateId, value.Quantity, value.BindFlags, value.Field58)).ToList();
                initial.Add(new(1, 5, weapon.Id, 1, Field58: 100));
                var spell = resources.GetByClientId("C_Spell.ini", skill).Single();
                var requiredItem = uint.TryParse(spell.Fields[35], out var cost) ? cost : 0;
                if (requiredItem != 0) initial.Add(new(0, 29, requiredItem, 10));
                new InventoryStore(fixture.Target, items.GetItem).EnsureInitial(accountId, character.Id,
                    "dual-blade-native-wire-probe", [new(0, 30), new(1, 32, InventoryContainerKind.Equipment)], initial);
                var equipment = new ClientStrengtheningAttributeCatalog(resources, items.GetItem, new(resources));
                var adapter = new ClientMainWeaponStrengtheningAdapter(resources, items.GetItem);
                using (var db = BusinessDatabase.Open(fixture.Target))
                using (var tx = db.BeginTransaction())
                {
                    new CharacterExperienceStore(new(resources), equipment, adapter).SetLevelInTransaction(db, tx, character.Id, 60);
                    tx.Commit();
                }
                var profile = new CharacterProgressStore(fixture.Target).GetOrCreate(character);
                var roadDefinition = new ClientAdventureRoadCatalog(resources, new(resources)).Get(1);
                var road = new ClientAdventureRoadEffectCatalog(resources).Project(profile,
                    new PlayerAttributeFactory(1, PlayerAttributeMacroFactory.QualifiedDefinitions));
                await File.WriteAllTextAsync(Path.Combine(Evidence, $"setup-{character.Id}-{skill}.json"), JsonSerializer.Serialize(new
                {
                    fixture.Prefix, Character = character.Id, profile.Level, profile.ClassMask, profile.AdventureRoadNodes,
                    RoadDefinitions = profile.AdventureRoadNodes.Select(position => new { Position = position, roadDefinition.Nodes[position].DefinitionIds }),
                    road.PendingCenterEffects, RoadSources = road.ActiveSources.Select(value => value.Source)
                }, new JsonSerializerOptions { WriteIndented = true }));
                var expert = new ClientWeaponExpertCatalog(resources);
                var expertEffects = new ClientWeaponExpertEffectCatalog(resources);
                var expertState = expert.Initialize(profile.Level, 1, profile.WeaponExpert);
                var expertBranches = new[] { (short)0, (short)1 }.Select(branch => new
                {
                    Branch = branch,
                    Projection = expertEffects.Project(profile with { WeaponExpert = expertState with { SelectedBranch = branch } },
                        new PlayerAttributeFactory(1, PlayerAttributeMacroFactory.QualifiedDefinitions))
                }).ToArray();
                var branches = expertBranches.Where(value => value.Projection.GrantedSkills.Contains(skill)).ToArray();
                var branchToSelect = new ClientSkillCatalog(resources).Definitions.Single(value => value.SkillId == skill).Kind == 18
                    ? branches.Single().Branch : (short)-1;
                var role = new Role(character, account, password);
                var activeProfile = profile;
                var lifecycle = new ConcurrentQueue<object>();
                NativePacketObservation? capture = null;
                role.onZoneOpened = wire => capture = wire.Observe(packet =>
                {
                    role.ObserveNativeProbeState(packet);
                    role.ObservePartyRegistration(packet, resources);
                    if (IsDualBladeFrame(Id(packet))) lifecycle.Enqueue(new { Utc = DateTimeOffset.UtcNow, Id = Id(packet), Hex = Convert.ToHexString(packet) });
                    return false;
                }, 1);
                try
                {
                    released = false;
                    await role.Connect();
                    var target = await role.SpawnDualBladeDummy();
                    async Task<JsonElement> Cast(ushort id, string stage, int milliseconds = 4500)
                    {
                        var row = resources.GetByClientId("C_Spell.ini", id).Single();
                        var definition = new ClientSkillCatalog(resources).GetByClientId(id)!;
                        await role.WaitNativeProbeCooldown(definition);
                        if (id == 51807 && (stage == "main" || stage.StartsWith("hit-recheck-", StringComparison.Ordinal)))
                        {
                            Require(role.HasNativeProbeBuff(51850), "Butterfly positive cast requires its still-active real breath after cooldown.");
                            var fence = await role.PrepareNativeProbeHealth("gm hp 1", hp => hp == 1, "butterfly-heal-room/" + stage);
                            await File.WriteAllTextAsync(Path.Combine(Evidence, $"hp-fence-{character.Id}-{id}-{stage}.json"), JsonSerializer.Serialize(fence));
                            Require(role.HasNativeProbeBuff(51850), "Butterfly real breath expired during the authoritative HP preparation fence.");
                        }
                        var receipt = await role.ProbeDualBladeSkill(id, row.Fields[32], target, stage, milliseconds,
                            CurrentProbeRootIds(resources, activeProfile, definition));
                        receipts.Add(receipt);
                        Console.WriteLine(JsonSerializer.Serialize(receipt));
                        await File.WriteAllTextAsync(Path.Combine(Evidence, "dual-blade-wire.json"),
                            JsonSerializer.Serialize(new { fixture.Prefix, Receipts = receipts }, new JsonSerializerOptions { WriteIndented = true }));
                        return JsonSerializer.SerializeToElement(receipt);
                    }
                    if (branchToSelect >= 0)
                    {
                        var ungranted = await Cast(skill, "ungranted-negative", 1300);
                        Require(ungranted.GetProperty("Outcome").GetString() == "refused",
                            "A specialization skill executed before its native source was selected.");
                        var grant = await role.SelectDualBladeExpert(branchToSelect, skill);
                        activeProfile = profile with { WeaponExpert = expertState with { SelectedBranch = branchToSelect } };
                        await File.WriteAllTextAsync(Path.Combine(Evidence, $"grant-{skill}.json"), JsonSerializer.Serialize(new
                        {
                            Character = character.Id, Branch = branchToSelect, Level = expertState.Weapons[1][branchToSelect].Level,
                            Source = expert.Route(1, branchToSelect).Select(value => new { value.Id, Effects = value.EffectsAt(1) }),
                            GrantedSkills = branches.Single().Projection.GrantedSkills, Native = grant
                        }, new JsonSerializerOptions { WriteIndented = true }));
                    }
                    bool HasBuff(JsonElement receipt, uint effect, uint owner) => receipt.GetProperty("Packets").EnumerateArray().Any(frame =>
                    {
                        if (frame.GetProperty("Id").GetUInt16() != BuffPackets.AddMessage) return false;
                        var packet = Convert.FromHexString(frame.GetProperty("Hex").GetString()!);
                        return packet.Length >= 17 && BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(2)) == owner
                            && BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(6)) == effect;
                    });
                    bool Hit(JsonElement receipt) => receipt.GetProperty("Results").EnumerateArray().Any(result =>
                        result.GetProperty("Skill").GetUInt16() == skill && result.GetProperty("Target").GetUInt32() == target
                        && result.GetProperty("Value").GetInt32() > 0);
                    bool GenuineMiss(JsonElement receipt) => receipt.GetProperty("Accepted").GetBoolean()
                        && receipt.GetProperty("Failed").GetInt32() == 0 && receipt.GetProperty("Cancellations").GetInt32() == 0
                        && receipt.GetProperty("Results").EnumerateArray().Any(result => result.GetProperty("Skill").GetUInt16() == skill
                            && result.GetProperty("Target").GetUInt32() == target
                            && (result.GetProperty("Flags").GetUInt32() & SkillResultPackets.MissPresentation) != 0);
                    bool Linked(JsonElement receipt, ushort child) => receipt.GetProperty("EffectResults").EnumerateArray().Any(result =>
                        result.GetProperty("Field40").GetInt32() == child && result.GetProperty("Source").GetUInt32() == character.Id
                        && result.GetProperty("Target").GetUInt32() == target
                        && result.GetProperty("AttributeKey").GetUInt16() == ActorStatePackets.CurrentHpProperty
                        && result.GetProperty("RawValues").EnumerateArray().Any(value => value.GetInt32() < 0));
                    bool CompoundComplete(JsonElement receipt) => skill == 51807
                        ? receipt.GetProperty("OwnHpDelta").GetInt64() > 0 && Linked(receipt, 51813)
                        : skill == 51810 && HasBuff(receipt, 120523, checked((uint)character.Id)) && Linked(receipt, 51814);
                    if (skill is 51805 or 51806)
                    {
                        var purple = await Cast(51804, "purple-preparation", 1800);
                        Require(purple.GetProperty("Accepted").GetBoolean() && role.HasNativeProbeBuff(51804),
                            "Purple preparation did not publish its exact current caster root.");
                    }
                    if (skill == 51807)
                    {
                        var prepared = false;
                        for (var attempt = 1; attempt <= 3 && !prepared; attempt++)
                        {
                            var generation = await Cast(51802, "breath-preparation-" + attempt);
                            prepared = generation.GetProperty("Accepted").GetBoolean() && role.HasNativeProbeBuff(51850);
                        }
                        Require(prepared, "Native breath preparation did not produce a real 51850 grant within three casts.");
                    }
                    if (skill == 51810)
                    {
                        var prepared = false;
                        for (var attempt = 1; attempt <= 3 && !prepared; attempt++)
                        {
                            var generation = await Cast(51801, "blood-preparation-" + attempt, 2500);
                            prepared = generation.GetProperty("Accepted").GetBoolean() && role.HasNativeProbeBuff(120521);
                        }
                        Require(prepared, "Native selected blood branch did not grant a real120521 layer after three ordinary slashes.");
                    }
                    var main = await Cast(skill, "main");
                    var compound = main;
                    Require(main.GetProperty("Outcome").GetString() is "result" or "action-only",
                        "Dual-blade main cast was refused or received no native acceptance: " + skill);
                    Require(main.GetProperty("Accepted").GetBoolean() && main.GetProperty("Failed").GetInt32() == 0
                        && main.GetProperty("Cancellations").GetInt32() == 0, "Dual-blade accepted cast was cancelled or failed: " + skill);
                    var attacking = NativeProbeHasDirectDamage(new ClientSkillCatalog(resources).GetByClientId(skill)!);
                    if (attacking)
                    {
                        for (var attempt = 2; attempt <= 3 && !Hit(main) && GenuineMiss(main); attempt++)
                        {
                            if (skill is 51807 or 51810 && !CompoundComplete(compound))
                                Require(role.HasNativeProbeBuff(skill == 51807 ? 51850u : 120521u),
                                    "The compound cast consumed its real resource without publishing its complete child chain: " + skill);
                            main = await Cast(skill, "hit-recheck-" + attempt);
                            Require(main.GetProperty("Cancellations").GetInt32() == 0 && main.GetProperty("Failed").GetInt32() == 0,
                                "A legitimate Miss retry was cancelled or failed: " + skill);
                            if (CompoundComplete(main)) compound = main;
                        }
                        Require(Hit(main), "Dual-blade attack did not produce positive primary damage within three legitimate casts: " + skill);
                        Require(main.GetProperty("TargetHpDelta").GetInt64() < 0,
                            "Positive dual-blade result lacked an authoritative negative target HP delta: " + skill);
                    }
                    if (skill == 51807)
                        Require(compound.GetProperty("OwnHpDelta").GetInt64() > 0 && Linked(compound, 51813),
                            "Butterfly cast with a real breath grant must heal and execute its linked child.");
                    if (skill == 51810)
                        Require(HasBuff(compound, 120523, checked((uint)character.Id)) && Linked(compound, 51814),
                            "Blood cast with real blood layers must publish its critical bonus and linked child.");
                    if (skill is 51802 or 51806 || uint.TryParse(spell.Fields[32], out var targetMode) && targetMode is 1 or 3)
                    {
                        var owner = skill is 51802 or 51806 ? target : checked((uint)character.Id);
                        Require(main.GetProperty("ExpectedRoots").GetArrayLength() > 0
                            && main.GetProperty("ExpectedRoots").EnumerateArray().All(root => HasBuff(main, root.GetUInt32(), owner)),
                            "The cast did not publish its current effective root: " + skill);
                    }
                    if (skill == 51803)
                    {
                        var silenced = false;
                        for (var attempt = 1; attempt <= 4 && !silenced; attempt++)
                        {
                            var stacked = await Cast(skill, "second-stack-" + attempt);
                            silenced = HasBuff(stacked, 120538, target);
                        }
                        Require(silenced, "Repeated legitimate Snow casts did not publish the current silence child.");
                    }
                    if (branchToSelect >= 0)
                    {
                        var other = expertBranches.Single(value => value.Branch != branchToSelect);
                        await role.ClearDualBladeDummies();
                        await role.SelectDualBladeExpert(other.Branch, other.Projection.GrantedSkills.Single());
                        activeProfile = profile with { WeaponExpert = expertState with { SelectedBranch = other.Branch } };
                        target = await role.SpawnDualBladeDummy();
                        var revoked = await Cast(skill, "revoked-source-negative", 1300);
                        Require(revoked.GetProperty("Outcome").GetString() == "refused",
                            "A specialization skill remained castable after its source branch was revoked.");
                    }
                }
                finally
                {
                    try { await role.ClearDualBladeDummies(); }
                    finally
                    {
                        capture?.Dispose();
                        await File.WriteAllTextAsync(Path.Combine(Evidence, $"lifecycle-{character.Id}-{skill}.json"),
                            JsonSerializer.Serialize(lifecycle, new JsonSerializerOptions { WriteIndented = true }));
                        await role.Close(); await WaitReleased(fixture.Target, character); released = true;
                    }
                }
            }
        }
        finally
        {
            if (released) await fixture.DisposeAsync();
            else Console.Error.WriteLine($"Retained exact wire fixture for owner recovery: prefix={fixture.Prefix}; no owner token cleared.");
        }
    }

    private static bool IsDualBladeFrame(ushort id) => id is 40994 or 16863 or 42606 or 63186 or 8941 or 219
        or 17501 or 28356 or 28336 or 53742 or 57191 or 47988 or 41655 or 61419 or 49406 or 59414 or 37227
        or MeleeAttributeResultPackets.Message or RequestFailurePackets.FailureMessage or ZoneCharacterPackets.StateMessage
        or InitialStatsPackets.DerivedStatsMessage or SkillCooldownPackets.UpdateMessage or PlayerSkillRegistrationPackets.LearnedSetMessage;

    private sealed partial class Role
    {
        private readonly HashSet<uint> dualBladeDummies = [];
        private long nativeProbeOwnHp = -1, nativeProbeMaxHp, nativeProbeHealthRevision, dualExpertSelectionAt;
        private readonly ConcurrentDictionary<(uint Effect, uint Source), (ushort Stack, long ExpiresUtcMs)> nativeProbeOwnBuffs = new();

        internal void ResetNativeProbeState()
        {
            Interlocked.Exchange(ref nativeProbeOwnHp, -1); Interlocked.Exchange(ref nativeProbeMaxHp, 0);
            nativeProbeOwnBuffs.Clear();
        }

        internal void ObserveNativeProbeState(byte[] packet)
        {
            var id = Id(packet);
            if (id == ZoneCharacterPackets.StateMessage)
            {
                var reader = new PacketReader(packet); reader.U16();
                if (reader.U32() != Character.Id) return;
                reader.String(); reader.String(); reader.String(); reader.U32(); reader.Byte(); reader.U32(); reader.U16();
                Interlocked.Exchange(ref nativeProbeOwnHp, reader.U32());
                Interlocked.Exchange(ref nativeProbeMaxHp, reader.U32());
                Interlocked.Increment(ref nativeProbeHealthRevision);
            }
            else if (id == InitialStatsPackets.DerivedStatsMessage && packet.Length >= 14)
                Interlocked.Exchange(ref nativeProbeMaxHp, BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(10)));
            else if (id is ActorStatePackets.PropertyDeltaMessage or MeleeAttributeResultPackets.Message)
            {
                var delta = NativeProbeHpDelta([packet], checked((uint)Character.Id));
                if (delta != 0)
                {
                    Require(Volatile.Read(ref nativeProbeOwnHp) >= 0, "Own HP delta arrived before the actual native owner baseline.");
                    Interlocked.Add(ref nativeProbeOwnHp, delta);
                    Interlocked.Increment(ref nativeProbeHealthRevision);
                }
            }
            else if (id == BuffPackets.AddMessage && packet.Length >= 29
                && BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(2)) == Character.Id)
            {
                var remaining = BinaryPrimitives.ReadInt32LittleEndian(packet.AsSpan(10));
                nativeProbeOwnBuffs[(BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(6)), BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(25)))]
                    = (BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(15)), remaining < 0 ? long.MaxValue
                        : checked(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() + remaining * 100L));
            }
            else if (id == BuffPackets.RemoveMessage && packet.Length >= 19
                && BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(2)) == Character.Id)
                nativeProbeOwnBuffs.TryRemove((BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(6)),
                    BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(15))), out _);
        }

        internal bool HasNativeProbeBuff(uint effect) => nativeProbeOwnBuffs.Any(pair => pair.Key.Effect == effect
            && pair.Value.Stack > 0 && pair.Value.ExpiresUtcMs > DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());

        internal async Task<object> PrepareNativeProbeHealth(string command, Func<long, bool> expected, string stage)
        {
            var before = Volatile.Read(ref nativeProbeOwnHp);
            Require(before >= 0 && Volatile.Read(ref nativeProbeMaxHp) > 1, "HP preparation requires a real current owner baseline.");
            var revision = Volatile.Read(ref nativeProbeHealthRevision);
            var started = Stopwatch.GetTimestamp();
            var witnessedHp = before;
            var matched = new TaskCompletionSource<(long Hp, string? Hex)>(TaskCreationOptions.RunContinuationsAsynchronously);
            if (expected(before)) matched.TrySetResult((before, null));
            using var healthCut = zone!.Observe(packet =>
            {
                var delta = NativeProbeHpDelta([packet], checked((uint)Character.Id));
                if (delta != 0)
                {
                    witnessedHp += delta;
                    if (expected(witnessedHp)) matched.TrySetResult((witnessedHp, Convert.ToHexString(packet)));
                }
                return false;
            }, 1);
            await Gm(command);
            using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(15));
            // A real HOT may follow the GM delta in the same scene output cut.
            // Preserve the witnessed authoritative HP even when a later heal
            // changes the live value before a polling continuation can run.
            var actualMatch = await matched.Task.WaitAsync(deadline.Token);
            var receipt = new { Character = Character.Id, Stage = stage, Command = command, BeforeHp = before,
                MatchedHp = actualMatch.Hp, MatchFrameHex = actualMatch.Hex,
                AfterHp = Volatile.Read(ref nativeProbeOwnHp), MaxHp = Volatile.Read(ref nativeProbeMaxHp),
                BeforeRevision = revision, AfterRevision = Volatile.Read(ref nativeProbeHealthRevision),
                FenceMilliseconds = Stopwatch.GetElapsedTime(started).TotalMilliseconds };
            Console.WriteLine("NATIVE HP fence " + JsonSerializer.Serialize(receipt));
            return receipt;
        }

        internal Task<object> HealNativeProbeOwner(string stage)
            => PrepareNativeProbeHealth("gm heal", hp => hp == Volatile.Read(ref nativeProbeMaxHp), stage);

        internal async Task<object> SelectDualBladeExpert(short branch, ushort skill)
        {
            var previous = Volatile.Read(ref dualExpertSelectionAt);
            if (previous != 0)
            {
                // CharacterWeaponExpertStore's current local branch policy is ten seconds.
                var remaining = 10100 - Stopwatch.GetElapsedTime(previous).TotalMilliseconds;
                if (remaining > 0) await Task.Delay(TimeSpan.FromMilliseconds(remaining));
            }
            using var selected = zone!.Observe(packet => Id(packet) == ActorStatePackets.PropertyAbsoluteMessage
                && packet.Length >= 12 && BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(2)) == Character.Id
                && BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(6)) == 1049 && BitConverter.ToSingle(packet, 8) == branch, 4);
            var nativeFrames = new ConcurrentQueue<byte[]>();
            using var granted = zone.Observe(packet =>
            {
                if (Id(packet) is PlayerSkillRegistrationPackets.Message or PlayerSkillRegistrationPackets.ValuesMessage
                    or PlayerSkillRegistrationPackets.ReplacementMessage or PlayerSkillRegistrationPackets.LearnedSetMessage)
                    nativeFrames.Enqueue(packet);
                return false;
            }, 1);
            await zone.Send(new PacketWriter(WeaponExpertPackets.ChangeRequest).U16(checked((ushort)branch)).Build());
            using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(15));
            var selection = await selected.ReadAsync(deadline.Token);
            while (!partyLearned.TryGetValue(skill, out var learned) || learned == 0)
                await Task.Delay(10, deadline.Token);
            Volatile.Write(ref dualExpertSelectionAt, Stopwatch.GetTimestamp());
            Console.WriteLine($"DUAL native specialization branch={branch}; skill={skill}; complete native grant={partyLearned[skill]}");
            return new { Selection = Convert.ToHexString(selection.Payload), Learned = partyLearned[skill],
                Registrations = nativeFrames.Select(packet => new { Id = Id(packet), Hex = Convert.ToHexString(packet) }).ToArray() };
        }

        internal async Task<uint> SpawnDualBladeDummy()
        {
            using var visible = zone!.Observe(packet => Id(packet) == SceneEntityPackets.SpawnMessage
                && packet.Length >= 17 && BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(6)) == 47941, 128);
            using var birth = zone!.Observe(packet => Id(packet) == GmChatPackets.ReplyMessage
                && Encoding.UTF8.GetString(packet).Contains("场景目标ID：", StringComparison.Ordinal), 8);
            await Gm("gm spawn 47941 1");
            using var birthDeadline = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            var auxiliary = await birth.ReadAsync(birthDeadline.Token);
            var match = Regex.Match(Encoding.UTF8.GetString(auxiliary.Payload), "场景目标ID：0x([0-9A-Fa-f]{8})");
            Require(match.Success, "Probe dummy did not return its precise actor ID.");
            var target = Convert.ToUInt32(match.Groups[1].Value, 16);
            dualBladeDummies.Add(target);
            Console.WriteLine($"DUAL spawned exact dummy: character={Character.Id}; actor=0x{target:X8}");
            await File.WriteAllTextAsync(Path.Combine(Evidence, $"dummy-{Character.Id}.json"),
                JsonSerializer.Serialize(new { Character = Character.Id, Target = target, Template = 47941 }));
            byte[] packet;
            do { packet = (await visible.ReadAsync(birthDeadline.Token)).Payload; }
            while (BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(2)) != target);
            await SeparateNativeProbeTarget(packet, "dual-blade-target-separation");
            return target;
        }

        internal async Task ClearDualBladeDummies()
        {
            foreach (var target in dualBladeDummies.ToArray())
            {
                await Gm("gm killtarget 0x" + target.ToString("X8"));
                dualBladeDummies.Remove(target);
                Console.WriteLine($"DUAL exact dummy cleanup acknowledged: actor=0x{target:X8}");
            }
        }

        internal async Task<object> ProbeDualBladeSkill(ushort skill, string targetMode, uint target, string stage, int milliseconds,
            uint[]? expectedRoots = null)
        {
            await zone!.Send(new PacketWriter(TargetSelectionRequests.SelectionMessage).U32(target).Build());
            var frames = new List<(long At, byte[] Payload)>();
            var started = Stopwatch.GetTimestamp();
            using var observed = zone.Observe(packet =>
            {
                var id = Id(packet);
                if (id == RequestFailurePackets.FailureMessage) zone.AcknowledgeExpectedFailure(packet);
                return IsDualBladeFrame(id) || id == RequestFailurePackets.FailureMessage;
            }, 256);
            var centered = uint.TryParse(targetMode, out var mode) && mode <= 3;
            var request = centered ? CombatRequests.CenteredSkillMessage : CombatRequests.TargetedSkillMessage;
            await zone.Send(centered
                ? new PacketWriter(request).U16(skill).U32(0).U16(0).Build()
                : new PacketWriter(request).U16(skill).U32(target).U16(0).Build());
            using var window = new CancellationTokenSource(TimeSpan.FromMilliseconds(milliseconds));
            try { while (true) { var frame = await observed.ReadAsync(window.Token); frames.Add((frame.ReceivedAt, frame.Payload)); } }
            catch (OperationCanceledException) when (window.IsCancellationRequested) { }
            var packets = frames.Select(frame => frame.Payload).ToArray();
            var starts = packets.Where(p => Id(p) == SkillCastPackets.StartMessage && p.Length == 14
                && BinaryPrimitives.ReadUInt16LittleEndian(p.AsSpan(2)) == skill).ToArray();
            var results = packets.Where(p => Id(p) == SkillResultPackets.Message && p.Length >= 20
                && BinaryPrimitives.ReadUInt32LittleEndian(p.AsSpan(8)) == Character.Id).ToArray();
            var effectResults = packets.Where(packet => Id(packet) == MeleeAttributeResultPackets.Message)
                .Select(packet => MeleeAttributeResultPackets.Parse(packet[2..])).Select(result => new
                {
                    Source = result.SourceActorId, Target = result.TargetActorId, result.Field40,
                    result.AttributeKey, result.RawValues, result.Flags,
                    NativeMiss = MeleeAttributeResultPackets.IsSingleZeroMiss(result)
                }).ToArray();
            var failures = packets.Where(p => Id(p) == RequestFailurePackets.FailureMessage && p.Length == 10
                && BinaryPrimitives.ReadUInt32LittleEndian(p.AsSpan(2)) == request).ToArray();
            var cancellations = packets.Where(p => Id(p) == SkillCastPackets.CancellationMessage && p.Length == 9
                && BinaryPrimitives.ReadUInt32LittleEndian(p.AsSpan(2)) == Character.Id
                && BinaryPrimitives.ReadUInt16LittleEndian(p.AsSpan(6)) == skill && p[8] != 10).ToArray();
            var actionCount = packets.Select(PartyAction).Count(action => action is { } value && value.Skill == skill);
            var accepted = starts.Any(p => p[12] != 0);
            var refused = starts.Any(p => p[12] == 0) || failures.Length != 0;
            var outcome = refused ? "refused" : results.Any(p => BinaryPrimitives.ReadUInt16LittleEndian(p.AsSpan(2)) == skill)
                ? "result" : accepted || actionCount != 0 ? "action-only" : "no-receipt";
            return new { Character = Character.Id, Skill = skill, Stage = stage, Request = request, Target = target, Outcome = outcome,
                Accepted = accepted, Failed = failures.Length, Cancellations = cancellations.Length, ExpectedRoots = expectedRoots ?? [],
                TargetHpDelta = NativeProbeHpDelta(packets, target), OwnHpDelta = NativeProbeHpDelta(packets, checked((uint)Character.Id)),
                Results = results.Select(p => new { Skill = BinaryPrimitives.ReadUInt16LittleEndian(p.AsSpan(2)),
                    Target = BinaryPrimitives.ReadUInt32LittleEndian(p.AsSpan(4)), Value = BinaryPrimitives.ReadInt32LittleEndian(p.AsSpan(12)),
                    Flags = BinaryPrimitives.ReadUInt32LittleEndian(p.AsSpan(16)) }),
                EffectResults = effectResults,
                Packets = frames.Select(p => new { Ms = Stopwatch.GetElapsedTime(started, p.At).TotalMilliseconds,
                    Id = Id(p.Payload), Hex = Convert.ToHexString(p.Payload) }).ToArray() };
        }
    }
}
