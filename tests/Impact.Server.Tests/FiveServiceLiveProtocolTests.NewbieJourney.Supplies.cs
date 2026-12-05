using Impact.Server.Domain;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Protocol;

internal static partial class FiveServiceLiveProtocolTests
{
    private sealed partial class Role
    {
        private sealed record JourneySupply(LiveShopDefinition Shop, ItemUseDefinition Use, int Desired, int Buy, double Rate);
        private static double JourneyHealingRate(ItemUseDefinition use) =>
            use.RecoveryEffects.Sum(e => (double)e.HpPerTick*e.TickCount)
                /Math.Max(1,Math.Max(use.CooldownMilliseconds,use.RecoveryEffects.Max(e => e.TickCount*e.TickIntervalMilliseconds)));
        private IReadOnlyList<uint> JourneyPortalDestinations(uint origin, ClientResourceCatalog resources)
        {
            var events=new ClientQuestSceneEventCatalog(resources);
            return new ClientSceneGatewayCatalog(resources).Get(origin).Gateways
                .Select(g => events.GetForMap(origin,g.EventId).Graph).Where(g => g is not null)
                .SelectMany(g => g!.Events.Values).SelectMany(e => e.Branches).SelectMany(b => b.Actions)
                .OfType<ScenePlayerTransport>().Select(t => t.MapId).Where(id => id!=origin).Distinct().ToArray();
        }
        private async Task JourneyRecoverBeforeCombat(ClientResourceCatalog resources, ClientItemCatalog items,
            ClientSceneCatalog scenes, TimeSpan? combatBudget=null)
        {
            Require(journeyLevel>0,"No actual native level was observed for healing-supply eligibility.");
            var uses=new ClientItemUseCatalog(resources,itemCatalog:items);
            var menus=new ClientNpcInteractionCatalog(resources); var stores=new ClientNpcShopCatalog(resources);
            var budget=combatBudget??TimeSpan.Zero;
            var origin=map;
            int Count(uint template) => journeyItems.Where(p => p.Key.Kind==0 && p.Value.Template==template)
                .Sum(p => p.Value.Quantity);
            int Desired(ItemUseDefinition use)
            {
                var interval=Math.Max(1,Math.Max(use.CooldownMilliseconds,
                    use.RecoveryEffects.Max(e => e.TickCount*e.TickIntervalMilliseconds)));
                // Explicit client-driver strategy: cover the bounded combat
                // window plus enough ordinary uses to recover before entry.
                var healing=use.RecoveryEffects.Sum(e => (double)e.HpPerTick*e.TickCount);
                return checked((int)Math.Ceiling(budget.TotalMilliseconds/interval)
                    +Math.Max(1,(int)Math.Ceiling(Math.Max(0,CaptureBossHealth().Maximum-BossOwnHp)/healing)));
            }
            JourneySupply[] Stock(uint candidate)
            {
                var scene=scenes.GetMap(candidate);
                if(scene is null) return [];
                var free=journeyBagCapacities.Sum(p => Math.Max(0,p.Value-journeyItems.Count(i => i.Key.Kind==0
                    && i.Key.Group==p.Key && i.Value.Quantity>0)));
                return (from placement in scene.Biology.DistinctBy(p => p.BiologyClientId)
                    let menu=menus.GetDialogue(placement.BiologyClientId)
                    where menu is not null
                    from option in menu.Options.Where(o => o.Kind==NpcDialogueActionKind.Shop)
                    let store=stores.GetStore(option.StoreId)
                    where store is { NativeIndicesResolved:true }
                    from goods in store.Goods
                    where goods.UnsupportedReason is null
                    let item=items.GetItem(goods.TemplateId)
                    let use=uses.GetByClientId(goods.TemplateId)
                    where item is not null && use is not null && use.RequiredLevel<=journeyLevel
                        && (use.ClassMask==0 || (use.ClassMask&(uint)Character.ClassId)!=0)
                        && use.RecoveryEffects.Any(e => e.HpPerTick>0)
                    let unit=NpcShopPurchasePricing.Quote(goods,item,new(goods.NativeIndex,1,0)).GoldSpent
                    where unit>0 && (ulong)unit<=LiveShopGold
                    let owned=Count(item.Id)
                    let desired=Desired(use)
                    let partial=journeyItems.Where(p => p.Key.Kind==0 && p.Value.Template==item.Id)
                        .Sum(p => Math.Max(0,item.MaxStack-p.Value.Quantity))
                    let room=checked(free*item.MaxStack+partial)
                    let buy=(int)Math.Min((ulong)Math.Min(Math.Max(0,desired-owned),room),Math.Min(LiveShopGold/(ulong)unit,(ulong)int.MaxValue))
                    where owned>=desired || buy>0
                    select new JourneySupply(new(checked((ushort)candidate),scene.SceneKey,placement.BiologyClientId,
                        new(placement.X,placement.Y),option.StoreId,option.ShopType,option.MenuDialogueId,goods,item,(ulong)unit),
                        use,desired,buy,JourneyHealingRate(use)))
                    .OrderByDescending(p => Count(p.Shop.Item.Id)+p.Buy>=p.Desired)
                    .ThenByDescending(p => p.Rate).ThenBy(p => p.Shop.UnitPrice)
                    .ThenBy(p => candidate==map ? Math.Pow(p.Shop.Position.X-x,2)+Math.Pow(p.Shop.Position.Y-y,2) : 0).ToArray();
            }
            var selected=Stock(map).FirstOrDefault();
            if(selected is null)
            {
                // Existing sufficient owned supplies need no store route. An
                // otherwise empty instance can use only a real bidirectional
                // neighbouring gateway, never a fabricated world transfer.
                var owned=journeyItems.Where(p => p.Key.Kind==0 && p.Value.Quantity>0)
                    .Select(p => uses.GetByClientId(p.Value.Template)).OfType<ItemUseDefinition>()
                    .Where(use => use.RequiredLevel<=journeyLevel && use.RecoveryEffects.Any(e => e.HpPerTick>0)
                        && (use.ClassMask==0 || (use.ClassMask&(uint)Character.ClassId)!=0)
                        && Count(use.ItemId)>=Desired(use)).OrderByDescending(JourneyHealingRate).FirstOrDefault();
                if(owned is null)
                {
                    selected=JourneyPortalDestinations(map,resources)
                        .Where(destination => JourneyPortalDestinations(destination,resources).Contains((uint)map))
                        .SelectMany(Stock).OrderByDescending(p => Count(p.Shop.Item.Id)+p.Buy>=p.Desired)
                        .ThenByDescending(p => p.Rate).ThenBy(p => p.Shop.UnitPrice).FirstOrDefault();
                    Require(selected is not null,$"No affordable usable complete recovery supply or canonical returnable shop route: map={map},level={journeyLevel},gold={LiveShopGold}.");
                    await JourneyTravelToMap(selected!.Shop.Map,resources);
                }
            }
            if(selected is { Buy:>0 })
            {
                var stock=selected.Shop;
                await JourneyMove(stock.Position,"journey-supply-shop");
                await OpenLiveShop(stock);
                var remaining=selected.Buy;
                while(remaining>0)
                {
                    var quantity=checked((ushort)Math.Min(remaining,Math.Min(stock.Goods.RawStack,stock.Item.MaxStack)));
                    var before=Count(stock.Item.Id);
                    using var bought=zone!.Observe(p => Id(p)==NpcInteractionPackets.BuyCompleteMessage
                        || Id(p)==RequestFailurePackets.FailureMessage,4);
                    await zone.Send(new PacketWriter(NpcInteractionPackets.BuyMessage).U16(stock.Goods.NativeIndex).U16(quantity).Byte(0).Build());
                    using var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(20));
                    Require(Id((await bought.ReadAsync(timeout.Token)).Payload)==NpcInteractionPackets.BuyCompleteMessage,
                        "Actual ordinary healing-supply purchase rejected; no grant substituted.");
                    while(Count(stock.Item.Id)<before+quantity) await Task.Delay(25,timeout.Token);
                    remaining-=quantity;
                    Console.WriteLine($"Journey bought {quantity} ordinary healing supplies {stock.Item.Id}; level={journeyLevel}; stock={Count(stock.Item.Id)}/{selected.Desired}; rate={selected.Rate*1000:F1}HP/s,earnedGold={LiveShopGold}.");
                }
                journeyFeatureEvents.Enqueue(new { Utc=DateTimeOffset.UtcNow,Kind="ordinary-combat-supplies",Map=map,
                    Template=stock.Item.Id,Level=journeyLevel,selected.Desired,selected.Buy,selected.Rate,
                    BudgetSeconds=budget.TotalSeconds,Gold=LiveShopGold,Origin=origin });
            }
            for(var attempt=0;attempt<12 && BossOwnHp*10<CaptureBossHealth().Maximum*9;attempt++)
            {
                await JourneyDrinkIfNeeded(uses,90);
                var wait=Math.Max(100,journeyPotionReady-DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
                await Task.Delay(TimeSpan.FromMilliseconds(Math.Min(wait,30000)));
                Console.WriteLine($"Journey ordinary recovery HP={BossOwnHp}/{CaptureBossHealth().Maximum}.");
            }
            Require(BossOwnHp*10>=CaptureBossHealth().Maximum*9,"Normally owned healing supplies did not restore enough actual HP for combat.");
            if(map!=origin) await JourneyTravelToMap(origin,resources);
        }
    }
}
