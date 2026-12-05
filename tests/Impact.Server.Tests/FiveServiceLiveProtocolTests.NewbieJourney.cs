using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using Impact.Server.Domain;
using Impact.Server.Domain.Quests;
using Impact.Server.Persistence;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Protocol;

internal static partial class FiveServiceLiveProtocolTests
{
    // Explicit whole-newbie acceptance. The journal survives partial progress and
    // unknown replies; no fixture, offline grant/reset or cleanup is involved.
    internal static async Task NewbieQuestJourney()
    {
        var workspace = Directory.GetCurrentDirectory();
        var journalPath = Path.GetFullPath(Environment.GetEnvironmentVariable("HXSY_NEWBIE_JOURNEY_JOURNAL")
            ?? "work/runtime/newbie-quest-journey.local.json");
        Directory.CreateDirectory(Path.GetDirectoryName(journalPath)!);
        using var held = new FileStream(journalPath + ".lock", FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        var identity = File.Exists(journalPath) ? JsonSerializer.Deserialize<NewbieJourneyIdentity>(File.ReadAllText(journalPath))!
            : new NewbieJourneyIdentity { Account = "newbiejourney" + DateTimeOffset.UtcNow.ToString("MMddHHmmss"),
                Password = Convert.ToHexString(RandomNumberGenerator.GetBytes(24)), CharacterName = "新村旅程" + DateTimeOffset.UtcNow.ToString("HHmmss"), ClassMask = 1 };
        void Save() => File.WriteAllText(journalPath, JsonSerializer.Serialize(identity, new JsonSerializerOptions { WriteIndented = true }));
        Save();
        await using var settings = BusinessRuntimeSettings.Load(workspace);
        var target = settings.Business;
        long FindAccount()
        {
            using var db = BusinessDatabase.Open(target, readOnly: true); using var cmd = db.CreateCommand();
            cmd.CommandText = "SELECT id FROM accounts WHERE login=@login";
            cmd.Parameters.AddWithValue("@login", LocalAccountStore.LegacyLogin(identity.Account));
            return cmd.ExecuteScalar() is long id ? id : 0;
        }
        if (FindAccount() == 0)
        {
            using var registered = await http.PostAsJsonAsync("/api/accounts/register", new { account = identity.Account, password = identity.Password });
            Require(registered.IsSuccessStatusCode, "Journey account registration failed: " + (int)registered.StatusCode);
        }
        var accountId = FindAccount(); Require(accountId > 0 && (identity.AccountId == 0 || identity.AccountId == accountId), "Journey retained account changed.");
        identity.AccountId = accountId; Save();
        var store = new CharacterStore(target);
        var characters = store.List(accountId);
        if (characters.Count == 0)
        {
            Require(identity.CharacterId == 0, "Retained journey character is missing; it was not recreated.");
            await CreateNewbieCharacter(identity);
            characters = store.List(accountId);
        }
        var character = characters.Single();
        Require(character.Name == identity.CharacterName && character.ClassId == identity.ClassMask
            && (identity.CharacterId == 0 || character.Id == identity.CharacterId), "Journey character ownership/class differs; nothing replaced.");
        identity.CharacterId = character.Id; Save();
        Require(HasConfirmedArchiveRelease(target, character), "Journey character previous release is not Confirmed; no takeover attempted.");
        var evidence = Path.GetFullPath(Environment.GetEnvironmentVariable("HXSY_NEWBIE_JOURNEY_EVIDENCE")
            ?? "work/logs/20261018/newbie-quest-journey/" + DateTimeOffset.UtcNow.ToString("HHmmss"));
        Directory.CreateDirectory(evidence);
        var role = new Role(character, identity.Account, identity.Password);
        foreach(var template in identity.NativeMountCycles.Keys) role.journeyVerifiedMounts.Add(template);
        role.journeyMountVerified = template => { identity.NativeMountCycles[template]=evidence; Save(); };
        var resources = Resources(); var packets = new ConcurrentQueue<object>(); var taps = new List<NativePacketObservation>();
        role.journeyFollowerTemplate = new ClientEidolonCatalog(resources).GetPrefaceFollower().Definition.ClientId;
        var initial = ReadQuests(target, character);
        foreach (var entry in initial.Progress) role.journeyProgress[entry.Key] = entry.Value.Status;
        var items = new ClientItemCatalog(new ClientDataCatalog(resources.DatabasePath, resources.GameSha256, resources.PackageIndexSha256), resources);
        var inventory = new InventoryStore(target, items.GetItem).Get(accountId, character.Id);
        foreach (var item in inventory.Items)
        {
            var container = inventory.Containers.Single(c => c.Id == item.ContainerId);
            role.journeyItems[new((ushort)container.Kind, container.GroupId, item.Slot)] = new(item.TemplateId, item.Quantity);
        }
        role.onZoneOpened = native =>
        {
            role.JourneyOpenCutsceneChannel();
            role.journeyMovementEpoch = 0;
            role.ResetJourneyNativeState();
            native.JourneySent = packet => packets.Enqueue(new { Utc = DateTimeOffset.UtcNow, Direction = "C->S", Message = Id(packet),
                Hex = Id(packet) == 56142 ? "<consumed authentication ticket redacted>" : Convert.ToHexString(packet) });
            taps.Add(native.Observe(packet =>
            {
            role.ObservePartyRegistration(packet, resources); role.ObservePartyActor(packet); role.ObserveBossNative(packet);
            role.ObserveNewbieJourney(packet, items);
            role.ObserveJourneyCutscene(packet,native,resources);
            packets.Enqueue(new { Utc = DateTimeOffset.UtcNow, Direction = "S->C", Message = Id(packet), Hex = Convert.ToHexString(packet) });
            if (Id(packet) == RequestFailurePackets.FailureMessage) native.AcknowledgeExpectedFailure(packet);
            return false;
            }, 1));
        };
        try
        {
            Console.WriteLine($"Persistent newbie journey account={accountId}; character={character.Id} {character.Name}; no GM progression or offline preparation.");
            await role.Connect(initializeGm: false);
            await role.JourneyCaptureWorldCapabilities();
            await role.RunNewbieJourney(resources, evidence);
        }
        finally
        {
            await role.StopJourneyCutscenes();
            await role.Close(); foreach (var tap in taps) tap.Dispose();
            await File.WriteAllTextAsync(Path.Combine(evidence, "frames.json"), JsonSerializer.Serialize(packets));
            await File.WriteAllTextAsync(Path.Combine(evidence, "feature-events.json"), JsonSerializer.Serialize(role.journeyFeatureEvents,
                new JsonSerializerOptions { WriteIndented = true }));
            await WaitReleased(target, character);
            await File.WriteAllTextAsync(Path.Combine(evidence, "after.json"), JsonSerializer.Serialize(new
            { character.Id, character.Name, ConfirmedRelease = true, Quests = QuestEvidence(ReadQuests(target, character)) }, new JsonSerializerOptions { WriteIndented = true }));
            Console.WriteLine("Journey retained with Confirmed release; evidence=" + evidence);
        }
    }

    private sealed class NewbieJourneyIdentity
    {
        public string Account { get; set; } = "";
        public string Password { get; set; } = "";
        public long AccountId { get; set; }
        public string CharacterName { get; set; } = "";
        public long CharacterId { get; set; }
        public uint ClassMask { get; set; }
        public Dictionary<uint,string> NativeMountCycles { get; set; } = new();
    }
    private sealed partial class Native
    {
        internal Action<byte[]>? JourneySent { get; set; }
    }
    private static async Task CreateNewbieCharacter(NewbieJourneyIdentity identity)
    {
        using var response = await http.PostAsJsonAsync("/api/accounts/login", new { account = identity.Account, password = identity.Password });
        response.EnsureSuccessStatusCode(); using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        await using var login = await Native.Open(6546); await login.Read(p => Id(p) == 3);
        await login.Send(new PacketWriter(8).String(identity.Account).String(doc.RootElement.GetProperty("token").GetString()!)
            .String("").String("").String("0").String("18.0.1.58").Build());
        await login.Read(p => Id(p) == 5); await login.Send(new PacketWriter(2).U16(1).String("").String("").Build());
        var ticket = (await login.Read(p => Id(p) == 6)).AsSpan(2).ToArray();
        await using var world = await Native.Open(6547); var enter = new PacketWriter(17100).Raw(ticket);
        for (var i = 0; i < 5; i++) enter.String(""); await world.Send(enter.Build());
        await world.Read(p => Id(p) == CharacterPackets.ListMessage && p.Length > 3 && p[2] == 2);
        using var result = world.Observe(p => Id(p) == CharacterPackets.CreationResultMessage, 4);
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        await world.Send(new PacketWriter(5161).String(identity.CharacterName).Build());
        Require(BinaryPrimitives.ReadUInt16LittleEndian((await result.ReadAsync(timeout.Token)).Payload.AsSpan(2)) == 0, "Native name check rejected intended identity.");
        await world.Send(new PacketWriter(27843).String(identity.CharacterName).String("").U32(uint.MaxValue).Build());
        Require(BinaryPrimitives.ReadUInt16LittleEndian((await result.ReadAsync(timeout.Token)).Payload.AsSpan(2)) == 0, "Native create-name rejected intended identity.");
        await world.Send(new PacketWriter(27094).U32(identity.ClassMask).Byte(0).Byte(0).U16(0).U16(0).U16(0).Raw(new byte[32]).Byte(0).Build());
        await world.Read(p => Id(p) == CharacterPackets.ListMessage && p.Length > 3 && p[2] == 2);
        Console.WriteLine("Native World character creation completed.");
    }

    private sealed partial class Role
    {
        internal sealed record JourneyItem(uint Template, int Quantity);
        internal readonly ConcurrentDictionary<uint, QuestStatus> journeyProgress = new();
        internal readonly ConcurrentDictionary<InventoryAddress, JourneyItem> journeyItems = new();
        private readonly ConcurrentDictionary<ushort,ushort> journeyBagCapacities = new();
        private ushort journeyLevel;
        private readonly ConcurrentDictionary<ulong, ushort> journeyGoals = new();
        private readonly ConcurrentDictionary<ushort,uint> journeyGems = new();
        private readonly ConcurrentDictionary<ushort,uint> journeyPartners = new();
        internal uint journeyFollowerTemplate;
        private readonly ConcurrentDictionary<uint,byte> journeyFollowerActors = new();
        internal readonly ConcurrentQueue<object> journeyFeatureEvents = new();
        private readonly ConcurrentQueue<BossNativeFrame> journeyWire = new();
        private readonly ConcurrentDictionary<uint, float> journeySpeeds = new();
        private readonly ConcurrentDictionary<uint, (ScenePoint From, ScenePoint To, long Started)> journeyMotions = new();
        private ScenePoint JourneyPosition(uint actor)
        {
            if (!journeyMotions.TryGetValue(actor, out var motion)) return partyTargetPositions[actor];
            var dx = motion.To.X - motion.From.X; var dy = motion.To.Y - motion.From.Y;
            var distance = MathF.Sqrt(dx * dx + dy * dy);
            var seconds = (DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() - motion.Started) / 1000f;
            var fraction = distance > 0 ? Math.Clamp(seconds * journeySpeeds.GetValueOrDefault(actor) / distance, 0, 1) : 1;
            return new(motion.From.X + fraction * dx, motion.From.Y + fraction * dy);
        }
        internal void ObserveNewbieJourney(byte[] packet, ClientItemCatalog items)
        {
            var id = Id(packet);
            JourneyObserveBuffSource(packet);
            journeyWire.Enqueue(new(Character.Id,"newbie-journey",Stopwatch.GetTimestamp(),id,Convert.ToHexString(packet)));
            if(id==ZoneCharacterPackets.StateMessage)
            {
                var reader=new PacketReader(packet); reader.U16();
                Require(reader.U32()==Character.Id,"Journey initial state belongs to another actor.");
                reader.String(); reader.String(); reader.String(); reader.U32(); reader.Byte(); reader.U32();
                journeyLevel=reader.U16();
            }
            else if(id==CharacterExperiencePackets.LevelUpMessage && packet.Length==17
                && BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(2))==Character.Id && packet[6]==0)
                journeyLevel=BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(7));
            if (id == SceneEntityPackets.SpawnMessage && packet.Length >= 17)
            {
                var actor = BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(2));
                partyActorBiology[actor] = BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(6));
                partyTargetPositions[actor] = new(BitConverter.ToSingle(packet, 9), BitConverter.ToSingle(packet, 13));
                journeySpeeds[actor] = BitConverter.ToSingle(packet, 25);
                journeyMotions.TryRemove(actor, out _);
                if (partyOwnedSummons.GetValueOrDefault(actor) == journeyFollowerTemplate)
                {
                    journeyFollowerActors[actor] = 0;
                    journeyFeatureEvents.Enqueue(new { Utc=DateTimeOffset.UtcNow,Kind="preface-follower-born",Actor=actor,
                        Template=journeyFollowerTemplate,Owner=Character.Id,Map=map,Hex=Convert.ToHexString(packet) });
                }
            }
            else if (id == SceneEntityPackets.MoveMessage && packet.Length >= 34)
            {
                var actor = BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(2));
                var mode = BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(10));
                if (actor == Character.Id && mode >= 100)
                {
                    var epochAt = (BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(12)) & 1) == 0 ? 14 : 18;
                    journeyMovementEpoch = BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(epochAt));
                }
                var from = new ScenePoint(BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(6)) / 16f,
                    BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(8)) / 16f);
                if (mode == 7 && (BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(12)) & 1) != 0)
                    journeyMotions[actor] = (from, new(BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(14)) / 16f,
                        BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(16)) / 16f), DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
                else journeyMotions.TryRemove(actor, out _);
                if (journeyFollowerActors.ContainsKey(actor)) journeyFeatureEvents.Enqueue(new { Utc=DateTimeOffset.UtcNow,
                    Kind="preface-follower-motion",Actor=actor,Map=map,Mode=mode,Hex=Convert.ToHexString(packet) });
            }
            else if (id == SceneEntityPackets.RemoveMessage && packet.Length == 6
                && journeyFollowerActors.ContainsKey(BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(2))))
                journeyFeatureEvents.Enqueue(new { Utc=DateTimeOffset.UtcNow,Kind="preface-follower-removed",
                    Actor=BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(2)),Map=map,Hex=Convert.ToHexString(packet) });
            else if (id == MovementPackets.PositionResetMessage && packet.Length == 14)
            {
                x=BitConverter.ToSingle(packet,2); y=BitConverter.ToSingle(packet,6);
                journeyMovementEpoch=BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(10));
                journeyFeatureEvents.Enqueue(new { Utc=DateTimeOffset.UtcNow,Kind="own-position-reset",Map=map,x,y,
                    Epoch=journeyMovementEpoch,Hex=Convert.ToHexString(packet) });
            }
            else if (id==ActorStatePackets.ControlFlagsMessage && packet.Length==11)
            {
                var actor=BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(2));
                var flags=BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(6));
                // Gatherable births need not expose HP, but their native dead
                // bit still makes them unavailable before their AOI removal.
                if((flags&ActorStatePackets.DeadActorFlag)!=0 && partyActorBiology.ContainsKey(actor)) partyTargetHp[actor]=0;
                if(actor==Character.Id)
                {
                    journeyInCombat=(flags&ActorStatePackets.InCombatFlag)!=0;
                    journeyFeatureEvents.Enqueue(new { Utc=DateTimeOffset.UtcNow,Kind="native-combat-state",InCombat=journeyInCombat,Hex=Convert.ToHexString(packet) });
                }
            }
            else if(id==ActorStatePackets.PropertyAbsoluteMessage && packet.Length==13
                && BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(2))==Character.Id
                && BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(6))==ActorStatePackets.MovementSpeedProperty)
                journeyMovementSpeed=BitConverter.ToSingle(packet,8)/100f;
            else if(id==ActorStatePackets.PropertyAbsoluteMessage && packet.Length==13
                && BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(2))==Character.Id
                && BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(6))==1045)
                journeyFeatureEvents.Enqueue(new { Utc=DateTimeOffset.UtcNow,Kind="native-eudemon-stage",Stage=BitConverter.ToSingle(packet,8),Hex=Convert.ToHexString(packet) });
            else if(id==EidolonPackets.StateMessage && packet.Length>=5)
            {
                journeyEidolonActive=packet[2]!=0;
                journeyActiveEidolonSlot=BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(3));
                journeyFeatureEvents.Enqueue(new { Utc=DateTimeOffset.UtcNow,Kind="native-eidolon-state",Active=journeyEidolonActive,
                    Slot=journeyActiveEidolonSlot,Hex=Convert.ToHexString(packet) });
            }
            else if (id == QuestPackets.ProgressMessage && packet.Length >= 13)
                JourneyObserveQuestProgress(packet);
            else if (id == QuestPackets.SnapshotMessage)
            {
                var r = new PacketReader(packet); r.U16(); var count = r.U16();
                for (var n = 0; n < count; n++) journeyProgress[r.U16()] = (QuestStatus)r.U16();
                Require(r.U16() == 0, "Journey task snapshot has an unmapped B section.");
                var goals = r.U16();
                for (var n = 0; n < goals; n++) { var low = r.U32(); var high = r.U32(); journeyGoals[(ulong)high << 32 | low] = r.U16(); }
            }
            else if (id == InventoryPackets.SlotUpdateMessage && packet.Length >= 12)
            {
                var r = new PacketReader(packet); r.U16(); var address = new InventoryAddress(r.U16(), r.U16(), r.U16());
                ReadJourneyItem(r, address, items);
            }
            else if (id == InventoryPackets.QuantityUpdateMessage)
            {
                var address = new InventoryAddress(BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(2)),
                    BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(10)), BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(4)));
                if (journeyItems.TryGetValue(address, out var old)) journeyItems[address] = old with { Quantity = BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(6)) };
            }
            else if (id == InventoryPackets.RemoveItemMessage)
                journeyItems.TryRemove(new(BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(2)),
                    BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(6)), BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(4))), out _);
            else if (id == StrengtheningPackets.GoldMessage && packet.Length == 12 && BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(2)) == 1)
                LiveShopGold = BinaryPrimitives.ReadUInt64LittleEndian(packet.AsSpan(4));
            else if (id == WeaponGemPackets.StateMessage)
            {
                var r = new PacketReader(packet); r.U16(); var actor = r.U32(); var capacity = r.U16();
                var slots = Enumerable.Range(0,capacity).Select(_ => r.U16()).ToArray();
                Require(r.U16() == capacity,"Native gem template vector differs from its actual slots.");
                for(var n=0;n<capacity;n++) journeyGems[slots[n]]=r.U32();
                Require(actor == Character.Id,"Native gem projection belongs to a different role.");
            }
            else if (id == EidolonPackets.AddMessage && packet.Length >= 12)
            {
                journeyPartners[BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(2))] = BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(8));
                journeyFeatureEvents.Enqueue(new { Utc=DateTimeOffset.UtcNow,Kind="owned-eidolon",
                    Slot=BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(2)),Partner=BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(8)),Hex=Convert.ToHexString(packet) });
            }
            else if (id == EidolonPackets.AttributeMessage && packet.Length >= 10
                && BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(4)) is 0 or 2)
                journeyFeatureEvents.Enqueue(new { Utc=DateTimeOffset.UtcNow,Kind="eidolon-level-or-experience",
                    Slot=BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(2)),Selector=BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(4)),
                    Value=BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(6)),Hex=Convert.ToHexString(packet) });
            else if (id == 1109)
                journeyFeatureEvents.Enqueue(new { Utc=DateTimeOffset.UtcNow,Kind="eidolon-feed-receipt",Hex=Convert.ToHexString(packet) });
            else if (id == InventoryPackets.FinalStateMessage)
            {
                var r = new PacketReader(packet); r.U16(); var groups = r.Byte();
                for (var g = 0; g < groups; g++)
                {
                    var capacity = r.U16(); var group = r.U16(); var bitmap = r.Raw(r.U16());
                    journeyBagCapacities[group]=capacity;
                    for (ushort slot = 0; slot < capacity; slot++)
                        if ((bitmap[slot / 8] & (0x80 >> (slot % 8))) != 0) ReadJourneyItem(r, new(0, group, slot), items);
                }
            }
        }
        private void ReadJourneyItem(PacketReader reader, InventoryAddress address, ClientItemCatalog items)
        {
            var template = reader.U32();
            if (template == 0) { journeyItems.TryRemove(address, out _); return; }
            var quantity = reader.U16(); reader.U16(); reader.String(); reader.Byte();
            var mask = reader.Raw(7);
            int[] sizes = [4,0,0,0,0,4,4,4,1,4,1,4,4,1,4,1,4,0,4,1,4,1,4,1,4,1,2,8,0,0,2,4];
            for (var bit = 0; bit < 56; bit++) if ((mask[bit / 8] & (1 << (bit % 8))) != 0)
            {
                Require(bit < sizes.Length && sizes[bit] > 0, "Unknown native item optional field in journey: " + bit);
                reader.Raw(sizes[bit]);
            }
            journeyItems[address] = new(template, items.GetItem(template)?.WireUsesDurability == true ? 1 : quantity);
        }
        internal async Task RunNewbieJourney(ClientResourceCatalog resources, string evidence)
        {
            if (BossOwnHp == 0)
            {
                using var revived = zone!.Observe(p => Id(p) == PlayerRevivePackets.RevivedMessage, 4);
                await zone.Send(new PacketWriter(PlayerRevivePackets.RequestMessage).U32(PlayerRevivePackets.NearbyMode).Build());
                using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(20));
                await revived.ReadAsync(deadline.Token);
                Console.WriteLine("Journey resumed after ordinary nearby revival; no GM recovery.");
            }
            var catalog = new ClientQuestCatalog(resources);
            var items = new ClientItemCatalog(new ClientDataCatalog(resources.DatabasePath, resources.GameSha256, resources.PackageIndexSha256), resources);
            var journal = new List<object>();
            var scene = new ClientSceneCatalog(resources.DatabasePath, resources.GameSha256, resources.PackageIndexSha256);
            journeyScenes = scene;
            journeyResources = resources;
            if (BossOwnHp > 0 && BossOwnHp * 2 < CaptureBossHealth().Maximum)
                await JourneyRecoverBeforeCombat(resources, items, scene);
            var required = new HashSet<uint>();
            void Include(uint mission)
            {
                if (!required.Add(mission)) return;
                var definition = catalog.Get(mission) ?? throw new InvalidDataException("Canonical prerequisite missing: " + mission);
                foreach (var dependency in definition.Scripts[QuestPhase.AcceptCondition].Instructions.Where(i => i.Name == "If_FMS" && i.Arguments.Count == 2 && i.Arguments[1] == "done")
                    .SelectMany(i => i.Arguments[0].Split(';', StringSplitOptions.RemoveEmptyEntries)).Select(uint.Parse)) Include(dependency);
            }
            Include(3259); // Explicit acceptance end point requested: holy city, pope NPC10451.
            var chain = required.Select(id => catalog.Get(id)!).OrderBy(q => q.Id).ToArray();
            var missingBuffTasks=await JourneyPrepareBuffRecovery(chain);
            await JourneyRetakeRequested(chain,missingBuffTasks);
            foreach(var mount in chain.Where(q => journeyProgress.GetValueOrDefault(q.Id)==QuestStatus.Completed)
                .SelectMany(q => q.Scripts[QuestPhase.RewardAction].Instructions).Where(i => i.Name=="RewardItem")
                .Select(i => uint.Parse(i.Arguments[0])).Where(id => items.GetItem(id)?.ItemType==41).Distinct()
                .Where(id => !journeyVerifiedMounts.Contains(id)))
                await JourneyMountReward(mount,resources,items);
            await File.WriteAllTextAsync(Path.Combine(evidence, "required-chain.json"), JsonSerializer.Serialize(chain.Select(q => new
            { q.Id, q.Name, q.StartNpcId, q.FinishNpcId, Conditions = q.Scripts[QuestPhase.AcceptCondition].Raw,
                Objective = q.Scripts[QuestPhase.Objective].Raw }), new JsonSerializerOptions { WriteIndented = true }));
            try
            {
                for (var step = 0; step < 100; step++)
                {
                    await JourneyAwaitCutscene();
                    var active = chain.Where(q => journeyProgress.GetValueOrDefault(q.Id) is QuestStatus.Active or QuestStatus.Ready).OrderBy(q => q.Id).FirstOrDefault();
                    if (active is null)
                    {
                        var available = chain.Where(q => !journeyProgress.ContainsKey(q.Id) && JourneyAcceptable(q)).OrderBy(q => q.Id).ToArray();
                        Require(available.Length > 0, "No canonical next quest is eligible; observed=" + JsonSerializer.Serialize(journeyProgress));
                        active = available[0];
                        var destination = active.Scripts[QuestPhase.AcceptAction].Instructions.FirstOrDefault(i => i.Name == "AcceptTPA");
                        if (destination is not null && active.Scripts[QuestPhase.Objective].Instructions.Any(i => i.Name == "MonsterKilled"))
                            await JourneyRecoverBeforeCombat(resources, items, scene, TimeSpan.FromMinutes(10));
                        if (destination is not null) zone!.ExpectGracefulClose();
                        if (active.StartNpcId != 0) await JourneyNpc(active.StartNpcId, scene);
                        else
                        {
                            using var opened = zone!.Observe(p => Id(p) == QuestPackets.WindowMessage
                                && BinaryPrimitives.ReadUInt32LittleEndian(p.AsSpan(4)) == active.Id, 4);
                            await zone.Send(new PacketWriter(QuestPackets.OperationMessage).U16(9).U32(active.Id).U32(uint.MaxValue).Build());
                            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(20));
                            await opened.ReadAsync(timeout.Token);
                        }
                        var acceptScriptTransfer=JourneyPrepareScriptTransfer(active,QuestPhase.AcceptAction,resources);
                        await JourneyOperation(active.Id, 1, QuestStatus.Active);
                        if (destination is not null)
                        {
                            await WaitSelection();
                            partyActorBiology.Clear(); partyTargetPositions.Clear(); partyTargetHp.Clear(); partyTargetMaxHp.Clear();
                            journeySpeeds.Clear(); journeyMotions.Clear();
                            await EnterZone(initializeGm: false);
                            Require(map == ushort.Parse(destination.Arguments[0]), "Canonical task transfer entered a different map.");
                        }
                        else await JourneyFollowScriptTransfer(acceptScriptTransfer);
                        journal.Add(new { Step = step, Mission = active.Id, Action = "accept", Map = map, x, y });
                        Console.WriteLine($"Journey accepted {active.Id} {active.Name} on map {map}.");
                    }
                    if (journeyProgress.GetValueOrDefault(active.Id) == QuestStatus.Active)
                    {
                        await JourneyStartMissionScene(active, resources);
                        foreach (var goal in active.Scripts[QuestPhase.Objective].Instructions)
                        {
                            switch (goal.Name)
                            {
                                case "NPCTalk" when goal.Arguments.Count == 0: break;
                                case "NPCItem": break; // Acceptance gives the letter; the real NPC turn-in consumes it.
                                case "MonsterKilled":
                                case "MonsterTreasureGot":
                                    await JourneyMonsterObjective(active, goal, scene, resources, items);
                                    break;
                                case "CheckBuff":
                                    var observedBuff=JourneyBuffGoal(goal);
                                    Require(observedBuff.Known,"Task Buff source selection is ambiguous: "+active.Id);
                                    if(observedBuff.Satisfied || journeyProgress.GetValueOrDefault(active.Id)==QuestStatus.Ready) break;
                                    if(goal.Arguments.Count>=5 && uint.TryParse(Environment.GetEnvironmentVariable("HXSY_NEWBIE_JOURNEY_STOP_BEFORE_MAP"),out var checkpointMap)
                                        && uint.Parse(goal.Arguments[4])==checkpointMap)
                                    {
                                        journal.Add(new { Step=step,Mission=active.Id,Action="authorized-checkpoint-before-scene",Map=map,Destination=checkpointMap,x,y });
                                        Console.WriteLine($"Journey retained at authorized checkpoint: mission={active.Id},before-map={checkpointMap}; no task completion synthesized.");
                                        return;
                                    }
                                    var supplied = active.Scripts[QuestPhase.AcceptAction].Instructions.Where(i => i.Name == "AcceptInventoryItem")
                                        .Select(i => uint.Parse(i.Arguments[0])).ToArray();
                                    if (supplied.Length == 1) await JourneyUse(supplied[0], 0);
                                    else if (active.Scripts[QuestPhase.AcceptAction].Instructions.Any(i => i.Name == "AcceptTime"))
                                        await JourneyFlightTeaching(active,resources);
                                    else await JourneySceneBuffObjective(active,goal,resources,items);
                                    await JourneyAwaitBuffGoal(active,goal);
                                    break;
                                case "TeachingComplete":
                                    await JourneyTeaching(active, goal, resources, items);
                                    break;
                                case "AreaTravel":
                                    await JourneyAreaTravel(active, goal, resources);
                                    break;
                                case "ItemGiven":
                                case "ItemGot":
                                case "NPCTalk" when goal.Arguments.Count == 2:
                                    await JourneyNpc(uint.Parse(goal.Arguments[0]), scene);
                                    break;
                                case "EquipItem":
                                    var template = uint.Parse(goal.Arguments[0]);
                                    var equipment = items.GetItem(template) ?? throw new InvalidDataException("Equip objective item definition missing.");
                                    var source = journeyItems.Single(p => p.Key.Kind == 0 && p.Value.Template == template).Key;
                                    using (var reply = zone!.Observe(p => Id(p) == InventoryPackets.MoveReplyMessage, 4))
                                    {
                                        await zone.Send(new PacketWriter(InventoryRequests.MoveMessage).U16(source.Kind).U16(source.Slot).U16(source.Group)
                                            .U16(1).U16(equipment.EquipmentSlot!.Value).U16(equipment.EquipmentGroup).Build());
                                        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(20));
                                        Require((await reply.ReadAsync(deadline.Token)).Payload[^1] != 0, "Normal equip request rejected.");
                                    }
                                    break;
                                default: throw new InvalidDataException($"JOURNEY BLOCKED mission={active.Id}; objective={goal.Name} {string.Join(' ', goal.Arguments)}; map={map}; x={x}; y={y}; native evidence retained.");
                            }
                        }
                    }
                    await JourneyReturnToNpcWorld(active, resources);
                    if(active.Scripts[QuestPhase.Objective].Instructions.Any(goal=>goal.Name=="CheckBuff"))
                        await JourneyRefreshBuffQuestAtNpc(active,scene);
                    else await JourneyNpc(active.FinishNpcId, scene);
                    var rewardScriptTransfer=JourneyPrepareScriptTransfer(active,QuestPhase.RewardAction,resources);
                    await JourneyOperation(active.Id, 2, QuestStatus.Completed);
                    await JourneyFollowScriptTransfer(rewardScriptTransfer);
                    foreach (var gem in active.Scripts[QuestPhase.RewardAction].Instructions.Where(i => i.Name == "RewardItem")
                        .Select(i => uint.Parse(i.Arguments[0])).Where(id => items.GetItem(id)?.ItemType == 119))
                        await JourneyEquipRewardGem(gem,items);
                    foreach (var mount in active.Scripts[QuestPhase.RewardAction].Instructions.Where(i => i.Name=="RewardItem")
                        .Select(i => uint.Parse(i.Arguments[0])).Where(id => items.GetItem(id)?.ItemType==41))
                        await JourneyMountReward(mount,resources,items);
                    journal.Add(new { Step = step, Mission = active.Id, Action = "reward", Map = map, x, y });
                    Console.WriteLine($"Journey delivered {active.Id} {active.Name}.");
                    if (active.Id == 3259)
                    {
                        Require(map == 613, "Pope quest completed on unexpected map.");
                        var next=catalog.GetAll().Where(q => q.StartNpcId==active.FinishNpcId
                            && q.Scripts[QuestPhase.AcceptCondition].Instructions.Any(i => i.Name=="If_FMS"
                                && i.Arguments.Count==2 && i.Arguments[1]=="done"
                                && i.Arguments[0].Split(';',StringSplitOptions.RemoveEmptyEntries).Contains(active.Id.ToString()))
                            && JourneyAcceptable(q)).OrderBy(q => q.Id).FirstOrDefault();
                        Require(next is not null,"Pope delivery has no canonical eligible follow-up at its actual NPC.");
                        using var offered=zone!.Observe(p => Id(p)==QuestPackets.WindowMessage && p.Length>=14
                            && BinaryPrimitives.ReadUInt16LittleEndian(p.AsSpan(2))==1
                            && BinaryPrimitives.ReadUInt32LittleEndian(p.AsSpan(4))==next!.Id,4);
                        await zone.Send(new PacketWriter(QuestPackets.OperationMessage).U16(9).U32(next!.Id).U32(uint.MaxValue).Build());
                        using var deadline=new CancellationTokenSource(TimeSpan.FromSeconds(20));
                        var offer=(await offered.ReadAsync(deadline.Token)).Payload;
                        journeyFeatureEvents.Enqueue(new { Utc=DateTimeOffset.UtcNow,Kind="actual-pope-follow-up-available",
                            Completed=active.Id,Next=next.Id,Map=map,Npc=next.StartNpcId,Hex=Convert.ToHexString(offer) });
                        return;
                    }
                }
                throw new InvalidDataException("Journey step bound reached before holy city.");
            }
            catch(JourneyCheckpointException checkpoint)
            {
                journal.Add(new { Action="authorized-checkpoint-before-map",Origin=checkpoint.Origin,
                    Destination=checkpoint.Destination,Map=map,x,y });
                Console.WriteLine($"Journey retained at authorized checkpoint: before-map={checkpoint.Destination}; no transfer or completion synthesized.");
            }
            finally { await File.WriteAllTextAsync(Path.Combine(evidence, "steps.json"), JsonSerializer.Serialize(journal, new JsonSerializerOptions { WriteIndented = true })); }
        }
        private bool JourneyAcceptable(QuestDefinition definition) => definition.Scripts[QuestPhase.AcceptCondition].Instructions.All(i => i.Name switch
        {
            "If_FMS" => i.Arguments[0].Split(';', StringSplitOptions.RemoveEmptyEntries).Select(uint.Parse).Any(id => journeyProgress.GetValueOrDefault(id) == QuestStatus.Completed),
            "If_CheckWeapon" => uint.Parse(i.Arguments[0]) == System.Numerics.BitOperations.TrailingZeroCount((uint)Character.ClassId),
            "If_CharLevel" or "If_CheckCreateLevelUp" => definition.Id == 3227,
            _ => false
        });
        private async Task JourneyNpc(uint biology, ClientSceneCatalog scenes,Action? beforeInteract=null)
        {
            await JourneyAwaitCutscene();
            Require(biology != 0, "Journey report NPC is absent.");
            if (!scenes.GetMap(map)!.Biology.Any(p => p.BiologyClientId==biology)
                && !partyActorBiology.Any(p => p.Value==biology))
            {
                var destinations=journeyResources!.GetMapsContainingBiology(biology);
                Require(destinations.Count==1,"Task NPC map is missing or ambiguous: "+biology);
                await JourneyTravelToMap(destinations[0],journeyResources);
            }
            var target = partyActorBiology.Where(p => p.Value == biology).OrderBy(p => Math.Pow(partyTargetPositions[p.Key].X - x, 2) + Math.Pow(partyTargetPositions[p.Key].Y - y, 2)).FirstOrDefault();
            if (target.Key == 0)
            {
                var placement = scenes.GetMap(map)!.Biology.Where(p => p.BiologyClientId == biology)
                    .OrderBy(p => Math.Pow(p.X - x, 2) + Math.Pow(p.Y - y, 2)).FirstOrDefault();
                Require(placement is not null, $"Current map {map} contains no declared NPC {biology}.");
                using var born = zone!.Observe(p => Id(p) == SceneEntityPackets.SpawnMessage && p.Length >= 17
                    && BinaryPrimitives.ReadUInt16LittleEndian(p.AsSpan(6)) == biology, 4);
                await JourneyMove(new(placement!.X, placement.Y), "journey-npc-approach");
                if (!partyActorBiology.Any(p => p.Value == biology))
                {
                    using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
                    await born.ReadAsync(timeout.Token);
                }
                target = partyActorBiology.FirstOrDefault(p => p.Value == biology);
            }
            Require(target.Key != 0, "NPC native actor not visible after ordinary approach: " + biology);
            await JourneyMove(partyTargetPositions[target.Key], "journey-npc");
            beforeInteract?.Invoke();
            await zone!.Send(new PacketWriter(NpcInteractionPackets.InteractMessage).U32(target.Key).Build());
        }
        private async Task JourneyOperation(uint mission, ushort operation, QuestStatus expected)
        {
            await JourneyAwaitCutscene();
            using var progress = zone!.Observe(p => Id(p) == QuestPackets.ProgressMessage && p.Length >= 13 && p[2] == 0
                && BinaryPrimitives.ReadUInt32LittleEndian(p.AsSpan(3)) == mission
                && (BinaryPrimitives.ReadUInt16LittleEndian(p.AsSpan(11)) == (ushort)expected
                    || expected == QuestStatus.Active && BinaryPrimitives.ReadUInt16LittleEndian(p.AsSpan(11)) == (ushort)QuestStatus.Ready), 4);
            await zone.Send(new PacketWriter(QuestPackets.OperationMessage).U16(operation).U32(mission).U32(uint.MaxValue).Build());
            using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(25));
            JourneyObserveQuestProgress((await progress.ReadAsync(deadline.Token)).Payload);
        }
    }
}
