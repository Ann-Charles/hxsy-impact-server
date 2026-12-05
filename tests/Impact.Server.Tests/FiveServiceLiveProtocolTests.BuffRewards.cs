using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Impact.Server.Domain;
using Impact.Server.Persistence;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Protocol;

internal static partial class FiveServiceLiveProtocolTests
{
    // Explicit live entry: retain identities and progress; no fixture or owner reset.
    internal static async Task BuffAttributeRewards()
    {
        var evidence=Path.GetFullPath(Environment.GetEnvironmentVariable("HXSY_BUFF_REWARD_EVIDENCE")??"work/logs/20261018/buff-reward-live");
        Directory.CreateDirectory(evidence);
        var resources=Resources();
        var data=new ClientDataCatalog(resources.DatabasePath,resources.GameSha256,resources.PackageIndexSha256);
        var items=new ClientItemCatalog(data,resources);
        var definitions=new ClientCombatEffectCatalog(resources);
        var programs=new ClientCombatEffectProgramCatalog(definitions,new(resources));
        var strengthening=new ClientStrengtheningAttributeCatalog(resources,items.GetItem,new(resources));
        var rows=new List<object>(); var frames=new ConcurrentQueue<object>(); var failures=new List<string>();
        var weeklyOnly=Environment.GetEnvironmentVariable("HXSY_BUFF_REWARD_WEEK_ONLY")=="1";
        await using var roster=new PersistentCombatRoster(Directory.GetCurrentDirectory(),1);
        var member=roster.LoadExisting().Single(m=>m.Character.ClassId==4); var character=member.Character;
        await WaitReleased(roster.Target,character);
        var inventory=new InventoryStore(roster.Target,items.GetItem);
        var progress=new CharacterProgressStore(roster.Target);
        var initial=progress.GetOrCreate(character);
        await Save("identity.json",new{character.Id,character.AccountId,character.Name,initial.Level,initial.Experience,initial.WeaponExpert,
            Existing=true,Retain=true,resources.GameSha256,resources.PackageIndexSha256});
        if(Environment.GetEnvironmentVariable("HXSY_BUFF_REWARD_FINAL_READ")=="1")
        {
            await Save("final.json",new{character.Id,initial.Level,initial.Experience,initial.WeaponExpert,
                Confirmed=HasConfirmedArchiveRelease(roster.Target,character),Owner=roster.ReadOwner(character),
                Inventory=inventory.Get(character.AccountId,character.Id)});
            Console.WriteLine("Retained final profile/inventory and exact Confirmed release read.");
            return;
        }
        foreach(uint id in new uint[]{63199,63307,10040,36199,113218,65819})
        {
            var lookup=programs.Get(id);
            rows.Add(new{Phase="catalog",Effect=id,lookup.Reason,Gaps=lookup.Program?.Gaps});
        }
        rows.Add(new{Phase="life-experience",Result="unsupported-no-life-award-consumer",Macro=2918});
        var grants=new GmItemGrantStore(roster.Target,inventory,new ClientGmItemGrantCatalog(items,resources).Resolve);
        foreach(uint item in weeklyOnly?new uint[]{46963}:new uint[]{40283,40438})
            if(!inventory.Get(character.AccountId,character.Id).Items.Any(i=>i.TemplateId==item&&i.Quantity>=2))
                grants.Grant(character.AccountId,new(Guid.NewGuid().ToString("D"),character.Id,"C_ItemMall.ini",
                    item.ToString(CultureInfo.InvariantCulture),item,2,"真实角色 Buff 与 VIP 经验集中验证，库存保留"));
        var monster=new ClientMonsterRewardCatalog(resources,items.GetItem,data).Get(40013);
        rows.Add(new{Phase="reward-source",monster.BiologyId,monster.BaseExperience});
        if(weeklyOnly)
        {
            var cardQuantity=inventory.Get(character.AccountId,character.Id).Items.Where(i=>i.TemplateId==46963).Sum(i=>i.Quantity);
            await Session("weekly-vip",async live=>
            {
                await CheckStats(live,"existing-vip-before-weekly",[63199]);
                var before=progress.GetOrCreate(character);
                await Kill(live.Role);
                var baseline=await AwaitProfile(p=>p.Experience!=before.Experience);
                var basic=(baseline.Experience-before.Experience)*100/150;
                var expert=Expert(baseline)-Expert(before);
                var card=inventory.Get(character.AccountId,character.Id).Items.First(i=>i.TemplateId==46963);
                await Use(live.Role,card,false);
                await CheckStats(live,"weekly-plus-vip-six-axis-movement",[63199,65819]);
                before=progress.GetOrCreate(character);
                await Kill(live.Role);
                var after=await AwaitProfile(p=>p.Experience!=before.Experience);
                Check("weekly plus VIP character XP",after.Experience-before.Experience,Scale(basic,160));
                Check("weekly independent expertise XP",Expert(after)-Expert(before),Scale(expert,115));
                rows.Add(new{Phase="weekly-retained",after.Level,after.Experience,after.WeaponExpert,Failures=failures});
            });
            var remaining=inventory.Get(character.AccountId,character.Id).Items.Where(i=>i.TemplateId==46963).Sum(i=>i.Quantity);
            Check("weekly persisted item consumption",checked((ulong)remaining),checked((ulong)(cardQuantity-1)));
            await Save("results.json",rows);
            if(failures.Count!=0)throw new InvalidDataException(string.Join(" | ",failures));
            Console.WriteLine("Retained weekly VIP independent reward validation completed.");
            return;
        }
        ulong baselineXp=0,baselineExpert=0;
        // A previous interrupted run may have consumed our test VIP item.
        // Shorten only that retained test source, then let Map expire it.
        roster.UpdateRetained(character,(db,tx)=>
        {
            var before=CharacterQuestAssetStore.Load(db,tx,character.AccountId,character.Id);
            var desired=before.SceneBuffs.ToDictionary();
            foreach(var id in new uint[]{63199,65819})
                if(desired.TryGetValue(id,out var buff))
                    desired[id]=buff with{ExpiresUtcMs=DateTimeOffset.UtcNow.AddSeconds(2).ToUnixTimeMilliseconds()};
            CharacterQuestAssetStore.Save(db,tx,character.Id,before,before with{SceneBuffs=desired});
            rows.Add(new{Phase="previous-test-vip-shortened",Method="retained source expires through actual Map clock"});
        });
        await Session("baseline",async live=>
        {
            await Task.Delay(2500);
            var selected=progress.GetOrCreate(character);
            if(selected.WeaponExpert.SelectedBranch is >=0 and <=1
                && new ClientWeaponExpertCatalog(resources).Threshold(selected.WeaponExpert.Weapons[selected.ClassMask][selected.WeaponExpert.SelectedBranch].Level)==0)
            {
                var other=checked((short)(1-selected.WeaponExpert.SelectedBranch));
                await live.Role.PartyWire.Send(new PacketWriter(WeaponExpertPackets.ChangeRequest).U16((ushort)other).Build());
                await AwaitProfile(p=>p.WeaponExpert.SelectedBranch==other);
                rows.Add(new{Phase="select-uncapped-expertise",Branch=other,PreserveOtherBranch=true});
            }
            var before=progress.GetOrCreate(character);
            await Kill(live.Role);
            var after=await AwaitProfile(p=>p.Experience!=before.Experience);
            baselineXp=after.Experience-before.Experience; baselineExpert=Expert(after)-Expert(before);
            rows.Add(new{Phase="baseline-reward",Character=baselineXp,Expert=baselineExpert,Before=before.WeaponExpert,After=after.WeaponExpert});
        });
        var start=DateTimeOffset.UtcNow;
        var expires=new Dictionary<uint,long>{[113218]=start.AddSeconds(45).ToUnixTimeMilliseconds(),
            [36199]=start.AddSeconds(65).ToUnixTimeMilliseconds(),[10040]=start.AddSeconds(85).ToUnixTimeMilliseconds(),
            [63199]=start.AddSeconds(105).ToUnixTimeMilliseconds()};
        roster.UpdateRetained(character,(db,tx)=>
        {
            var before=CharacterQuestAssetStore.Load(db,tx,character.AccountId,character.Id);
            var desired=before.SceneBuffs.ToDictionary();
            foreach(var(id,deadline)in expires)
            {
                if(desired.TryGetValue(id,out var old)&&old.ExpiresUtcMs>DateTimeOffset.UtcNow.ToUnixTimeMilliseconds())
                    throw new InvalidDataException("Preparation ID still owned by live retained effect: "+id);
                desired[id]=new(1,id==36199?(ushort)2:(ushort)1,deadline,true);
            }
            CharacterQuestAssetStore.Save(db,tx,character.Id,before,before with{SceneBuffs=desired});
        });
        rows.Add(new{Phase="preparation",Method="offline retained facts after exact Confirmed release",Expires=expires});
        await Session("stack-expiry-refresh",async live=>
        {
            await CheckStats(live,"restored-stack-two",[113218,36199,10040,63199]);
            var before=progress.GetOrCreate(character);
            await Kill(live.Role);
            var after=await AwaitProfile(p=>p.Experience!=before.Experience);
            Check("stacked character XP",after.Experience-before.Experience,Scale(baselineXp,160));
            if(baselineExpert!=0) Check("independent expert XP",Expert(after)-Expert(before),Scale(baselineExpert,110));
            else failures.Add("Retained expertise baseline has no measurable credit; expert reward not accepted.");
            rows.Add(new{Phase="stacked-reward",Character=after.Experience-before.Experience,Expert=Expert(after)-Expert(before)});
            var bag=inventory.Get(character.AccountId,character.Id);
            var equipped=bag.Containers.Single(c=>c.Kind==InventoryContainerKind.Equipment&&c.GroupId==0);
            var gear=bag.Items.First(i=>i.ContainerId==equipped.Id&&i.Slot>=2&&i.Slot<=7);
            var target=bag.Containers.Where(c=>c.Kind==InventoryContainerKind.Bag).SelectMany(c=>
                Enumerable.Range(0,c.Capacity).Where(slot=>!bag.Items.Any(i=>i.ContainerId==c.Id&&i.Slot==slot))
                .Select(slot=>new InventoryAddress(0,c.GroupId,checked((ushort)slot)))).First();
            var source=new InventoryAddress(1,equipped.GroupId,gear.Slot);
            await Move(live,source,target);
            try {await CheckStats(live,"unequipped-with-buffs",[113218,36199,10040,63199]);}
            finally {await Move(live,target,source);}
            await CheckStats(live,"reequipped-with-buffs",[113218,36199,10040,63199]);
            var levelBefore=progress.GetOrCreate(character);
            var amount=new ClientCharacterGrowthCatalog(resources).GetNormalExperienceRequired(levelBefore.Level)-levelBefore.Experience;
            using(var upgraded=live.Role.PartyWire.Observe(p=>Id(p)==CharacterExperiencePackets.LevelUpMessage,16))
            {
                await live.Role.PartyWire.Send(new PacketWriter(GmChatPackets.RequestMessage).String("gm exp "+amount).Build());
                using var limit=new CancellationTokenSource(TimeSpan.FromSeconds(20));
                await upgraded.ReadAsync(limit.Token);
            }
            await AwaitProfile(p=>p.Level==levelBefore.Level+1);
            await CheckStats(live,"level-up-with-buffs",[113218,36199,10040,63199]);
            foreach(var id in new uint[]{113218,36199,10040,63199})
            {
                var delay=expires[id]+1000-DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
                if(delay>0) await Task.Delay(TimeSpan.FromMilliseconds(delay));
                await CheckStats(live,"expired-"+id,expires.Where(p=>p.Value>DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()).Select(p=>p.Key).ToArray());
                var removed=live.Removals.ContainsKey(id);
                rows.Add(new{Phase="natural-expiry",Effect=id,RemovalFrame=removed});
                if(!removed)failures.Add("No native removal for naturally expired "+id);
            }
            var noVip=progress.GetOrCreate(character);
            await Kill(live.Role);
            var noVipAfter=await AwaitProfile(p=>p.Experience!=noVip.Experience);
            Check("expired character XP",noVipAfter.Experience-noVip.Experience,baselineXp);
            if(baselineExpert!=0)Check("expired expert XP",Expert(noVipAfter)-Expert(noVip),baselineExpert);
            var vipItem=inventory.Get(character.AccountId,character.Id).Items.First(i=>i.TemplateId==40283);
            await Use(live.Role,vipItem,false); await Use(live.Role,vipItem with{Quantity=vipItem.Quantity-1},false);
            await CheckStats(live,"vip-repeat-full-replacement",[63199]);
            var vipBefore=progress.GetOrCreate(character);
            await Kill(live.Role);
            var vipAfter=await AwaitProfile(p=>p.Experience!=vipBefore.Experience);
            Check("VIP refreshed once character XP",vipAfter.Experience-vipBefore.Experience,Scale(baselineXp,150));
            if(baselineExpert!=0)Check("VIP must not boost expertise XP",Expert(vipAfter)-Expert(vipBefore),baselineExpert);
            rows.Add(new{Phase="vip-repeat-reward",Character=vipAfter.Experience-vipBefore.Experience,Expert=Expert(vipAfter)-Expert(vipBefore)});
            var life=inventory.Get(character.AccountId,character.Id).Items.First(i=>i.TemplateId==40438);
            await Use(live.Role,life,true);
        });
        var final=progress.GetOrCreate(character);
        rows.Add(new{Phase="retained-final",final.Level,final.Experience,final.WeaponExpert,
            Inventory=inventory.Get(character.AccountId,character.Id).Items.Select(i=>new{i.InstanceId,i.TemplateId,i.ContainerId,i.Slot,i.Quantity}),Failures=failures});
        await Save("results.json",rows);await Save("frames.json",frames.ToArray());
        if(failures.Count!=0)throw new InvalidDataException(string.Join(" | ",failures));
        Console.WriteLine("Retained native Buff validation completed: character="+character.Id+"; evidence="+evidence);

        ulong Expert(CharacterInitialProfile p)=>p.WeaponExpert.SelectedBranch<0?0:p.WeaponExpert.Weapons[p.ClassMask][p.WeaponExpert.SelectedBranch].Experience;
        static ulong Scale(ulong value,uint percent)=>checked(value*percent/100);
        void Check(string name,ulong actual,ulong expected)
        {
            rows.Add(new{Phase="assert",Name=name,Actual=actual,Expected=expected,Passed=actual==expected});
            if(actual!=expected)failures.Add(name+": expected "+expected+", actual "+actual);
        }
        async Task<CharacterInitialProfile> AwaitProfile(Func<CharacterInitialProfile,bool> predicate)
        {
            using var limit=new CancellationTokenSource(TimeSpan.FromSeconds(15));
            while(true){var p=progress.GetOrCreate(character);if(predicate(p))return p;await Task.Delay(100,limit.Token);}
        }
        async Task Session(string phase,Func<BuffRewardLive,Task> body)
        {
            var role=new Role(character,member.Account,member.Password);var state=new BuffRewardLive(role);
            state.Inventory=inventory.Get(character.AccountId,character.Id);
            var taps=new List<NativePacketObservation>();var connected=false;
            role.onZoneOpened=wire=>taps.Add(wire.Observe(p=>
            {
                var id=Id(p);
                if(id==8825)state.Stats=p.ToArray();
                if(id==57191&&p.Length>=12&&BinaryPrimitives.ReadUInt32LittleEndian(p.AsSpan(2))==character.Id
                    &&BinaryPrimitives.ReadUInt16LittleEndian(p.AsSpan(6))==2)state.Movement=BitConverter.ToSingle(p,8)/100;
                if(id==BuffPackets.RemoveMessage&&p.Length>=10)state.Removals.TryAdd(BinaryPrimitives.ReadUInt32LittleEndian(p.AsSpan(6)),true);
                if(id is 8825 or 57191 or 17501 or 28356 or 28336 or 61419 or 19225 or 19201 or 9190 or 25285 or 59414 or 1978)
                    frames.Enqueue(new{Phase=phase,At=DateTimeOffset.UtcNow,Id=id,Hex=Convert.ToHexString(p)});
                if(id==RequestFailurePackets.FailureMessage)wire.AcknowledgeExpectedFailure(p);
                return false;
            },1));
            try{await role.Connect();connected=true;await body(state);}
            finally
            {
                try{if(connected)await role.ReturnToSelection();}
                finally{await role.Close();foreach(var tap in taps)tap.Dispose();}
                await WaitReleased(roster.Target,character);
                rows.Add(new{Phase=phase+"-release",Confirmed=HasConfirmedArchiveRelease(roster.Target,character),Owner=roster.ReadOwner(character)});
                await Save("results.json",rows);await Save("frames.json",frames.ToArray());
            }
        }
        async Task CheckStats(BuffRewardLive live,string phase,uint[] active)
        {
            var p=progress.GetOrCreate(character);
            var rebuilt=strengthening.Rebuild(p,live.Inventory!).Profile;
            var plan=rebuilt.AttributeBuildPlan??throw new InvalidDataException("Missing attribute plan");
            var factory=plan.CreateFactory(checked((uint)character.Id));
            var updates=active.Select(id=>
            {
                var source=new AttributeSource(AttributeSourceKind.Buff,"expected/"+id);
                var definition=definitions.Get(id).Definition??throw new InvalidDataException("Missing effect "+id);
                var projection=PlayerAttributeMacroFactory.Project(definition,source,factory,mainWeaponMask:rebuilt.ClassMask);
                var stack=id==36199?2:1;
                return new PlayerAttributeSourceUpdate(source,projection.Contributions.Select(c=>c with{Value=c.Value*stack}).ToArray());
            }).ToArray();
            plan.Publish(factory,updates);
            var snapshot=factory.ReadSnapshot(DateTimeOffset.UtcNow);
            var expected=InitialStatsPackets.DerivedStats(snapshot.Core!.PanelProfile!);var movement=snapshot.Core.MovementSpeed;
            var until=DateTimeOffset.UtcNow.AddSeconds(8);
            bool Matches()=>live.Stats is{} actual&&actual.SequenceEqual(expected)&&movement is{} speed&&Math.Abs(live.Movement-speed)<0.001;
            while(!Matches()&&DateTimeOffset.UtcNow<until)await Task.Delay(100);
            var matches=Matches();
            rows.Add(new{Phase=phase,Active=active,Passed=matches,Expected=Convert.ToHexString(expected),
                Actual=live.Stats is{} stats?Convert.ToHexString(stats):null,ExpectedMovement=movement,ActualMovement=live.Movement});
            if(!matches)failures.Add(phase+" final native statistics differ");
            Console.WriteLine(phase+": "+matches);
            await Save("results.json",rows);
        }
        async Task Kill(Role role)
        {
            using var born=role.PartyWire.Observe(p=>Id(p)==GmChatPackets.ReplyMessage&&Encoding.UTF8.GetString(p).Contains("场景目标ID："),8);
            using var visible=role.PartyWire.Observe(p=>Id(p)==SceneEntityPackets.SpawnMessage&&p.Length>=8
                &&BinaryPrimitives.ReadUInt16LittleEndian(p.AsSpan(6))==40013,16);
            await role.Gm("gm spawn 40013 1");
            using var limit=new CancellationTokenSource(TimeSpan.FromSeconds(15));
            var reply=await born.ReadAsync(limit.Token);
            var actor=Regex.Matches(Encoding.UTF8.GetString(reply.Payload),"0x([0-9A-Fa-f]{8})")
                .Select(m=>uint.Parse(m.Groups[1].Value,NumberStyles.HexNumber)).Single();
            while(BinaryPrimitives.ReadUInt32LittleEndian((await visible.ReadAsync(limit.Token)).Payload.AsSpan(2))!=actor) { }
            await role.Gm("gm killtarget "+actor);
        }
        async Task Move(BuffRewardLive live,InventoryAddress source,InventoryAddress target)
        {
            var role=live.Role; using var reply=role.PartyWire.Observe(p=>Id(p)==InventoryPackets.MoveReplyMessage,8);
            await role.PartyWire.Send(new PacketWriter(InventoryRequests.MoveMessage).U16(source.Kind).U16(source.Slot).U16(source.Group)
                .U16(target.Kind).U16(target.Slot).U16(target.Group).Build());
            using var limit=new CancellationTokenSource(TimeSpan.FromSeconds(15));
            var result=(await reply.ReadAsync(limit.Token)).Payload;Require(result[^1]==1,"Native equipment move rejected");await Task.Delay(300);
            // Follow the native operation rather than Archive's asynchronous
            // save timing when deriving the expected equipment view.
            var inv=live.Inventory!;
            var sourceContainer=inv.Containers.Single(c=>(ushort)c.Kind==source.Kind&&c.GroupId==source.Group);
            var targetContainer=inv.Containers.Single(c=>(ushort)c.Kind==target.Kind&&c.GroupId==target.Group);
            live.Inventory=inv with{Items=inv.Items.Select(i=>i.ContainerId==sourceContainer.Id&&i.Slot==source.Slot
                ?i with{ContainerId=targetContainer.Id,Slot=target.Slot}
                :i.ContainerId==targetContainer.Id&&i.Slot==target.Slot?i with{ContainerId=sourceContainer.Id,Slot=source.Slot}:i).ToArray()};
        }
        async Task Use(Role role,InventoryItem item,bool expectedRejected)
        {
            var snapshot=inventory.Get(character.AccountId,character.Id);var container=snapshot.Containers.Single(c=>c.Id==item.ContainerId);
            using var receipt=role.PartyWire.Observe(p=>Id(p)==InventoryPackets.SlotUpdateMessage&&p.Length>=12
                &&BinaryPrimitives.ReadUInt16LittleEndian(p.AsSpan(2))==(ushort)container.Kind
                &&BinaryPrimitives.ReadUInt16LittleEndian(p.AsSpan(4))==container.GroupId
                &&BinaryPrimitives.ReadUInt16LittleEndian(p.AsSpan(6))==item.Slot,32);
            await role.PartyWire.Send(new PacketWriter(ItemUseRequests.NormalMessage).U16((ushort)container.Kind).U16(container.GroupId)
                .U16(item.Slot).U32(0).U32(item.TemplateId).String("").U16(0).U16(0).U16(0).Build());
            using var limit=new CancellationTokenSource(TimeSpan.FromSeconds(15));
            var result=(await receipt.ReadAsync(limit.Token)).Payload;
            var template=BinaryPrimitives.ReadUInt32LittleEndian(result.AsSpan(8));
            var remaining=template==0?0:BinaryPrimitives.ReadUInt16LittleEndian(result.AsSpan(12));
            var rejected=remaining==item.Quantity;
            rows.Add(new{Phase="native-item-use",Item=item.TemplateId,Before=item.Quantity,After=remaining,Rejected=rejected,
                ExpectedRejected=expectedRejected,Hex=Convert.ToHexString(result)});
            Require(rejected==expectedRejected&&(rejected||remaining==item.Quantity-1),"Native VIP use result differs: "+item.TemplateId);
            await Task.Delay(1200);
        }
        Task Save(string name,object value)=>File.WriteAllTextAsync(Path.Combine(evidence,name),JsonSerializer.Serialize(value,new JsonSerializerOptions{WriteIndented=true}));
    }
    private sealed class BuffRewardLive(Role role)
    {
        internal Role Role{get;}=role;
        internal byte[]? Stats;
        internal float Movement;
        internal InventorySnapshot? Inventory;
        internal ConcurrentDictionary<uint,bool> Removals{get;}=new();
    }
}
