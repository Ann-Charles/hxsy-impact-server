using System.Buffers.Binary;
using System.Net;
using System.Net.Sockets;
using System.Text;
using Impact.Server.Domain;
using Impact.Server.Hosting;
using Impact.Server.Persistence;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Protocol;
using Microsoft.Data.Sqlite;

internal static class MonsterRewardSessionTests
{
    public static async Task Run()
    {
        await Verify(0);
        await Verify(500);
    }

    private static async Task Verify(ulong initialExperience)
    {
        const string reference = "work/runtime/sqlite/impact_client_18_0_1_58.db";
        const string index = "0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388";
        var resources = new ClientResourceCatalog(reference,PlayerCombatCacheSnapshot.ClientSha256,index);
        var rawItems = new ClientDataCatalog(reference,PlayerCombatCacheSnapshot.ClientSha256,index);
        var items = new ClientItemCatalog(rawItems,resources);
        var equipment = new ClientStrengtheningAttributeCatalog(resources,items.GetItem,new(resources));
        using var directory = new SqliteTestDirectory("monster-reward-session-tests");
        var characters = new CharacterStore(Path.Combine(directory.Path,"business.db"));characters.Initialize();
        var account = characters.GetOrCreateLocalAccount("monster-session");
        var character = characters.Create(account,0,"死亡奖励链",4,new byte[32]);
        var progress = new CharacterProgressStore(characters.DatabasePath);progress.GetOrCreate(character);
        var inventory = new InventoryStore(characters.DatabasePath,items.GetItem);
        inventory.EnsureInitial(account,character.Id,"monster-session",[new(0,1),new(1,32,InventoryContainerKind.Equipment)],
            [new(0,0,10067,1)]);
        // Match the qualified scene's canonical attribute baseline before testing reward commits.
        using (var db = BusinessDatabase.Open(characters.DatabasePath)) using (var write = db.CreateCommand())
        {
            CharacterProfileTestSupport.WriteJson(db, character.Id, CharacterCurrencyStore.SerializeProfile(equipment.Rebuild(
                progress.GetOrCreate(character), inventory.Get(account, character.Id)).Profile));
        }
        var experience = new CharacterExperienceStore(new(resources),equipment,
            new ClientMainWeaponStrengtheningAdapter(resources,items.GetItem));
        if (initialExperience > 0)
        {
            using var db = new SqliteConnection($"Data Source={characters.DatabasePath}"); db.Open();
            using var tx = db.BeginTransaction();
            experience.ApplyRewardInTransaction(db, tx, character.Id, initialExperience);
            tx.Commit();
        }
        var store = new MonsterRewardStore(characters.DatabasePath,inventory,experience);
        var services = new MonsterRewardServices(new(resources,items.GetItem,rawItems),store);
        var raw = resources.GetByClientId("C_Biology.ini",40323).Single();
        var biology = new SceneBiologyDefinition(40323,"Rabbit reward fixture",null,"2",raw.Fields,TemplateMaxHp:10,TemplateLevel:1,TemplateCategory:2);
        var map = new SceneMapData(2,"Reward fixture","S002",
            [SceneTestData.Placement(1,biology,466.198f,437.207f),SceneTestData.Placement(2,biology,466.198f,437.207f)],[],[]);
        var world = ZoneSceneRuntime.CreateSharedScene(map);
        uint groundId;
        await using (var transport = await Transport.Open(character,progress,inventory,map,world,new(resources),services))
        {
            await transport.Enter();
            var target=world.World.Snapshot().Actors.First(a=>a.Kind==SceneActorKind.Biology && a.IsAlive);
            Require(world.World.TryDamage(transport.Lease,target.ActorId,10,1).Accepted,"Could not commit common death.");
            // No request: the serialized recovery tick consumes the common death journal.
            var packets=await transport.ReadUntil(p=>Id(p)==ChannelTextPackets.Message
                && p[2] == (byte)PlayerNotificationCategory.Experience);
            Require(packets.Any(p=>Id(p)==19201) && Text(packets.Last())=="获得了 46 点经验值。",
                "Death reward did not publish native XP before its exact channel notification.");
            var leveledUp = initialExperience == 500;
            var upgrade = packets.Where(p => Id(p) == CharacterExperiencePackets.LevelUpMessage).ToArray();
            Require(upgrade.Length == (leveledUp ? 1 : 0), "A native upgrade notification was missing or emitted without a level change.");
            if (leveledUp)
            {
                Require(U32(upgrade[0], 2) == transport.Lease.ActorId && upgrade[0][6] == 0
                    && U16(upgrade[0], 7) == 2 && U32(upgrade[0], 9) == world.World.Snapshot().Actors.Single(a => a.ActorId == transport.Lease.ActorId).CurrentHp
                    && Array.IndexOf(packets.ToArray(), upgrade[0]) < Array.FindIndex(packets.ToArray(), p => Id(p) == 8825),
                    "Native upgrade did not carry the committed actor/level/absolute HP before derived statistics.");
                Require(!packets.Any(p => Id(p) == ActorStatePackets.PropertyDeltaMessage
                    && U32(p, 2) == transport.Lease.ActorId), "Native upgrade was duplicated by a level/HP delta.");
            }
            await transport.Handle(43660,new PacketWriter(43660).U32(0).Build()[2..]);
            var repeated = await transport.Drain();
            Require(!repeated.Any(p => Id(p) is ChannelTextPackets.Message or CharacterExperiencePackets.LevelUpMessage
                || Id(p) == ActorStatePackets.PropertyDeltaMessage && U32(p, 2) == transport.Lease.ActorId),
                "A repeated death journal or scene refresh replayed XP/upgrade/HP.");
            var expectedExperience = leveledUp ? 3UL : 46UL;
            Require(progress.GetOrCreate(character).Experience==expectedExperience,"Tick did not credit current rabbit XP.");
            var death=world.World.ReadBiologyDeathNotifications().Single();
            var alternate=death with {Incarnation=Guid.NewGuid()};
            var prototype=inventory.Get(account,character.Id).Items.Single();
            var forced=new MonsterRewardDefinition(40323,0,[new(10067,1,100_000_000,prototype)],[]);
            groundId=store.Settle(account,character.Id,world.World.Key,alternate,forced,DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),randomBelow:_=>0).Ground.Single().ActorId;
            await transport.ReadUntil(p=>Id(p)==40069 && U32(p,2)==groundId);
            await transport.Handle(43660,new PacketWriter(43660).U32(groundId).Build()[2..]);
            Require((await transport.Drain()).Any(p=>Id(p)==1978) && store.ReadGround(world.World.Key,DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()).Any(t=>t.ActorId==groundId),
                "Full bag request consumed ground loot.");
        }
        await using (var reopened = await Transport.Open(character,progress,inventory,map,world,new(resources),services))
        {
            var entry=await reopened.Enter();
            if (!entry.Any(p=>Id(p)==40069 && U32(p,2)==groundId))
                entry = entry.Concat(await reopened.ReadUntil(p=>Id(p)==40069 && U32(p,2)==groundId)).ToArray();
            Require(entry.Any(p=>Id(p)==40069 && U32(p,2)==groundId)
                && progress.GetOrCreate(character).Experience==(initialExperience == 500 ? 3UL : 46UL),
                "Reentry lost live ground treasure or credited death twice.");
            Require(!entry.Any(p => Id(p) is ChannelTextPackets.Message or CharacterExperiencePackets.LevelUpMessage),
                "Reentry replayed a committed XP or upgrade notification.");
            inventory.Discard(account,character.Id,new(0,0),1);
            await reopened.Handle(43660,new PacketWriter(43660).U32(groundId).Build()[2..]);
            var picked=await reopened.Drain();
            Require(picked.Any(p=>Id(p)==31688) && picked.Any(p=>Id(p)==18337 && U32(p,2)==groundId)
                && inventory.Get(account,character.Id).Items.Single().TemplateId==10067,
                "Pickup did not commit and publish inventory/notification/disappearance.");
            await reopened.Handle(43660,new PacketWriter(43660).U32(groundId).Build()[2..]);
            Require((await reopened.Drain()).Any(p=>Id(p)==1978) && inventory.Get(account,character.Id).Items.Count==1,
                "Duplicate pickup created another item.");
        }
        directory.Complete();
    }
    internal sealed class Transport(TcpClient client, TcpClient accepted, GameConnection connection, Peer peer, ZoneSession session) : IAsyncDisposable
    {
        private readonly CancellationTokenSource timeout = new(TimeSpan.FromSeconds(25));
        internal ScenePlayerLease Lease => (ScenePlayerLease)typeof(ZoneSession).GetField("sceneLease",
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.GetValue(session)!;
        internal Task? PendingReward => (Task?)typeof(ZoneSession).GetField("pendingDeathRewardTask",
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.GetValue(session);
        internal int DeferredRewards => ((Array?)typeof(ZoneSession).GetField("deferredDeathCompletions",
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.GetValue(session))?.Length ?? 0;
        internal bool HasObservedQuestInventory => typeof(ZoneSession).GetField("questObservedInventory",
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.GetValue(session) is not null;
        internal static async Task<Transport> Open(Character character, CharacterProgressStore progress, InventoryStore inventory,
            SceneMapData map, ZoneSceneDefinition world, ClientNpcInteractionCatalog npc, MonsterRewardServices services,
            ClientMainWeaponCatalog? mainWeapon = null, ClientSkillCatalog? skills = null, PlayerWeaponResourceStore? weaponResources = null,
            PlayerTargetSkillServices? targeted = null, ClientPlayerOrdinaryCombatCatalog? ordinary = null,
            CharacterCombatStore? combat = null, QuestSessionServices? quests = null, ItemUseStore? itemUse = null)
        {
            var listener = new TcpListener(IPAddress.Loopback, 0); listener.Start();
            try
            {
                using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(25));
                var accept = listener.AcceptTcpClientAsync(timeout.Token);
                var client = new TcpClient(); await client.ConnectAsync(IPAddress.Loopback, ((IPEndPoint)listener.LocalEndpoint).Port, timeout.Token);
                var accepted = await accept; var connection = new GameConnection(accepted.GetStream());
                var handshake = connection.HandshakeAsync(timeout.Token); var peer = await Peer.OpenAsync(client.GetStream(), timeout.Token); await handshake;
                return new(client, accepted, connection, peer, new ZoneSession(character, progress, inventory, [], map,
                    sharedSceneDefinition: world, npcInteractionCatalog: npc, monsterRewards: services,
                    mainWeaponCatalog: mainWeapon, skillCatalog: skills,
                    weaponResources: weaponResources, targetSkills: targeted, playerCombatCatalog: ordinary, combatStore: combat,
                    questServices: quests, itemUse: itemUse));
            }
            finally { listener.Stop(); }
        }
        internal Task<bool> HandleUnknown(ushort id) => session.HandleAsync(id, new([]), connection, timeout.Token);
        internal async Task Handle(ushort id, byte[] body)
        {
            Require(await session.HandleAsync(id, new(body), connection, timeout.Token), "Monster reward request was not handled.");
        }
        internal async Task<IReadOnlyList<byte[]>> Enter()
        {
            await Handle(43672, []); await peer.ReadAsync(timeout.Token);
            foreach (var id in ZoneInitializationPackets.RequestSequence) { await Handle(id, []); await peer.ReadAsync(timeout.Token); }
            await Handle(15433, []); return await Drain();
        }
        internal async Task<IReadOnlyList<byte[]>> Drain()
        {
            await connection.SendAsync(new PacketWriter(ushort.MaxValue).Build(), timeout.Token);
            var packets = new List<byte[]>();
            while (true) { var packet = await peer.ReadAsync(timeout.Token, includeEconomicNotifications: true); if (Id(packet) == ushort.MaxValue) return packets; packets.Add(packet); }
        }
        internal async Task<IReadOnlyList<byte[]>> ReadUntil(Func<byte[], bool> match)
        {
            var packets = new List<byte[]>();
            while (true) { var packet = await peer.ReadAsync(timeout.Token, includeEconomicNotifications: true); packets.Add(packet); if (match(packet)) return packets; }
        }
        public async ValueTask DisposeAsync()
        {
            await timeout.CancelAsync(); await session.DisposeAsync(); await connection.DisposeAsync();
            accepted.Dispose(); client.Dispose(); timeout.Dispose();
        }
    }
    private static ushort Id(byte[] p)=>BinaryPrimitives.ReadUInt16LittleEndian(p);
    private static ushort U16(byte[] p,int offset)=>BinaryPrimitives.ReadUInt16LittleEndian(p.AsSpan(offset));
    private static uint U32(byte[] p,int offset)=>BinaryPrimitives.ReadUInt32LittleEndian(p.AsSpan(offset));
    private static string Text(byte[] p)
    {
        var count=BinaryPrimitives.ReadUInt16LittleEndian(p.AsSpan(3));
        Require(p[2]==(byte)PlayerNotificationCategory.Experience && p.Length==count+11 && p.AsSpan(count+5).ToArray().All(b=>b==0),
            "Experience notification violates the native literal-text layout.");
        return new UTF8Encoding(false,true).GetString(p,5,count);
    }
    private static void Require(bool value,string message){if(!value)throw new InvalidOperationException(message);}
}
