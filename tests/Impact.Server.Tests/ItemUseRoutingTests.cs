using System.Text;
using Impact.Server.Domain;
using Impact.Server.Persistence;
using Impact.Server.Persistence.ClientData;
using Microsoft.Data.Sqlite;

internal static class ItemUseRoutingTests
{
    internal static Task Run()
    {
        using var directory = new SqliteTestDirectory("item-routing-tests");
        var path = Path.Combine(directory.Path, "reference.db");
        string[] Item(uint id, string type, string flags, string effects, string cd = "60")
        {
            var f = Enumerable.Repeat("", 69).ToArray(); f[0] = id.ToString(); f[8] = type;
            f[10] = flags; f[11] = "2"; f[19] = "1"; f[20] = cd;
            f[21] = "1"; f[22] = effects; f[27] = "999"; return f;
        }
        string[] Effect(uint id, string kind, string first, string second, string duration)
        {
            var f = Enumerable.Repeat("", 63).ToArray(); f[0] = id.ToString();
            f[9] = kind; f[10] = first; f[11] = second; f[37] = duration; return f;
        }
        var control = Item(900007, "57", "1", "800001"); control[34] = "5";
        var mixed = Effect(800003, "8006", "7", "10", ""); mixed[16] = "9999";
        var dataset = new ClientResourceDataset("routing-synthetic", new string('a', 64), new string('b', 64), "{}",
            [Source("C_Item.ini", 69,
                [Item(900001,"57","1","800001"), Item(900002,"57","3","800001"),
                 Item(900003,"57","1","800002",""), Item(900004,"62","9","",""),
                 Item(900005,"85","9","",""), Item(900006,"57","1","800003",""), control,
                 Item(900008,"57","3","800002",""), Item(900009,"63","1","",""),
                 Item(900010,"57","1","899999"), Item(900011,"57","1","800001;800001")],1),
             Source("C_Enchant.ini",63,[Effect(800001,"3002","50","50","10"),
                 Effect(800002,"8006","7","10",""),mixed],2),
             Source("C_Parameter.ini",3,[["727","1000",""]],3)], []);
        ClientResourceImporter.Publish(path, dataset);
        var catalog = new ClientItemUseCatalog(new(path,dataset.GameSha256,dataset.PackageIndexSha256));
        Require(catalog.Plan(900001,ItemUseRequestKind.Normal).Route == ItemUseRoute.HpRecovery,"HP route missing");
        Require(!catalog.Plan(900001,ItemUseRequestKind.Batch).Supported,"Timed HP was multiplied by batch use");
        Require(catalog.Lookup(900002).Definition?.Consumption == ItemUseConsumption.ReusableCandidate,"Bit1 consumption mode ignored");
        foreach (var kind in new[] {ItemUseRequestKind.Normal,ItemUseRequestKind.Batch})
            Require(catalog.Plan(900003,kind).Route == ItemUseRoute.PersonalCurrency,"Currency routes diverged");
        Require(catalog.Inspect(900004).Families == ItemUseFamily.RewardContainer,"Box was inferred from an effect");
        Require(catalog.Inspect(900005).Families == ItemUseFamily.OptionalRewardContainer,"Optional box lost separate route");
        Require(catalog.Inspect(900006).Effects.Single().MacroKinds.SequenceEqual(new uint[]{8006,9999}) &&
            !catalog.Plan(900006,ItemUseRequestKind.Normal).Supported,"Mixed unknown effect was partially admitted");
        Require(!catalog.Plan(900007,ItemUseRequestKind.Normal).Supported,"Unknown item controls were discarded");
        Require(!catalog.Plan(900008,ItemUseRequestKind.Normal).Supported,"Reusable currency enabled unlimited rewards");
        Require(catalog.Inspect(900009).Families == ItemUseFamily.NativeSubsystem,"Native subtype became empty success");
        Require(catalog.Inspect(900010).Diagnostic?.Contains("effect=899999") == true,"Missing effect diagnostic lost original ID");
        Require(catalog.Inspect(900011).Diagnostic?.Contains("duplicate-effect") == true,"Duplicate effect disappeared");
        var all = catalog.ReadUseInventory();
        Require(all.Count == 11, "Inventory count changed");
        Require(all.Single(i => i.ItemId == 900006).Effects.Single().MacroKinds.SequenceEqual(new uint[]{8006,9999}),
            "Bulk classification differs from requested lookup");
        TestExecution(directory.Path, catalog);
        directory.Complete(); return Task.CompletedTask;
    }

    private static void TestExecution(string directory, ClientItemUseCatalog catalog)
    {
        var path=Path.Combine(directory,"business.db"); var chars=new CharacterStore(path); chars.Initialize();
        var account=chars.GetOrCreateLocalAccount("routing-owner"); var ch=chars.Create(account,0,"使用路由测试",4,new byte[32]);
        new CharacterProgressStore(path).GetOrCreate(ch);
        using (var db=new SqliteConnection($"Data Source={path};Pooling=False"))
        {
            db.Open();
            using var sql=db.CreateCommand(); sql.CommandText="UPDATE character_vitals SET current_hp=100,max_hp=1000;";
            sql.ExecuteNonQuery();
        }
        var inventory=new InventoryStore(path,id=>new(id,999,0,null,true,"Synthetic routing item"));
        inventory.EnsureInitial(account,ch.Id,"routing",[new(0,8)],
            [new(0,0,900001,2),new(0,1,900002,1),new(0,2,900003,3),new(0,3,900006,1)]);
        var store=new ItemUseStore(path,inventory,catalog.GetByClientId,catalog.GetBatchByClientId,catalog.Plan);
        var currency=store.Execute(account,ch.Id,new(0,2),900003,1,1000,ItemUseRequestKind.Normal);
        Require(currency.Currency?.CurrencyBalances.Single().After == 10 && currency.After.Items.Single(i=>i.Slot==2).Quantity==2,
            "Normal currency did not commit once");
        var batch=store.Execute(account,ch.Id,new(0,2),900003,2,1001,ItemUseRequestKind.Batch);
        Require(batch.Currency?.CurrencyBalances.Single().After==30 && batch.After.Items.All(i=>i.Slot!=2),"Batch currency diverged");
        var reuse=store.Execute(account,ch.Id,new(0,1),900002,1,2000,ItemUseRequestKind.Normal);
        Require(reuse.After.Items.Single(i=>i.Slot==1).Quantity==1 && reuse.Recovery?.AppliedBuffs.Count==1,"Reusable buff consumed its source");
        Expect(ItemUseError.Cooldown,()=>store.Execute(account,ch.Id,new(0,0),900001,1,2001,ItemUseRequestKind.Normal));
        Expect(ItemUseError.Cooldown,()=>store.Execute(account,ch.Id,new(0,1),900002,1,2001,ItemUseRequestKind.Normal));
        var reopened=new ItemUseStore(path,inventory,catalog.GetByClientId,catalog.GetBatchByClientId,catalog.Plan);
        Expect(ItemUseError.Cooldown,()=>reopened.Execute(account,ch.Id,new(0,1),900002,1,7999,ItemUseRequestKind.Normal));
        reopened.Execute(account,ch.Id,new(0,1),900002,1,8000,ItemUseRequestKind.Normal);
        var consumed=reopened.Execute(account,ch.Id,new(0,0),900001,1,14000,ItemUseRequestKind.Normal);
        Require(consumed.After.Items.Single(i=>i.Slot==0).Quantity==1,"Consumable buff did not consume one");
        var before=inventory.Get(account,ch.Id);
        Expect(ItemUseError.UnsupportedDefinition,()=>store.Execute(account,ch.Id,new(0,3),900006,1,20000,ItemUseRequestKind.Normal));
        Require(before.Items.SequenceEqual(inventory.Get(account,ch.Id).Items),"Unsupported mixed effect consumed the source");
        Expect(ItemUseError.InvalidQuantity,()=>store.Execute(account,ch.Id,new(0,0),900001,2,20000,ItemUseRequestKind.Normal));
    }

    private static void Expect(ItemUseError error,Action action)
    { try{action();}catch(ItemUseOperationException e)when(e.Error==error){return;}throw new InvalidOperationException("Expected "+error); }
    private static ClientResourceSource Source(string name,int count,IReadOnlyList<string[]> rows,int hash)
    {
        var bytes=Encoding.UTF8.GetBytes("V.1|"+count+"|"+string.Join('|',rows.SelectMany(r=>r))+"|");
        return new(name,"data","data/db/"+name,hash.ToString("x16"),ClientDatasetLoader.Hash(bytes),"utf-8-sig",null,bytes,
            ClientResourceDatasetLoader.Parse(name,"data",bytes));
    }
    private static void Require(bool value,string message){if(!value)throw new InvalidOperationException(message);}
}
