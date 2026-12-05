using System.Text;
using System.Text.Json;
using Impact.Server.Domain;
using Impact.Server.Hosting;
using Impact.Server.Persistence;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Protocol;
using Microsoft.Data.Sqlite;

internal static class WeaponClassResetScrollTests
{
    internal static async Task Run()
    {
        const string game = PlayerCombatCacheSnapshot.ClientSha256;
        const string index = "0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388";
        const string canonical = "work/runtime/sqlite/impact_client_18_0_1_58.db";
        var resources = new ClientResourceCatalog(canonical, game, index);
        var items = new ClientItemCatalog(new ClientDataCatalog(canonical, game, index), resources);
        var uses = new ClientItemUseCatalog(resources, itemCatalog: items);
        foreach (var id in new uint[] { 40077, 40078 })
        {
            var plan = uses.Plan(id, ItemUseRequestKind.Normal);
            Require(plan.Route == ItemUseRoute.WeaponClassReset && plan.WeaponClassReset?.RequiredLevel == 40,
                $"Current voucher {id} is unavailable: {plan.Diagnostic}");
            Require(!uses.Plan(id, ItemUseRequestKind.Batch).Supported, "A class voucher admitted batch use.");
            Require(uses.Inspect(id).Effects.Single().MacroKinds.SequenceEqual(new uint[] { 9002 }), "Mall effect namespace was lost.");
        }
        using var temporary = new SqliteTestDirectory("weapon-class-reset-scroll");
        VerifyMalformedGraphs(temporary.Path);
        var skills = new ClientSkillCatalog(resources);
        var path = Path.Combine(temporary.Path, "business.db");
        var characters = new CharacterStore(path); characters.Initialize();
        var account = characters.GetOrCreateLocalAccount("class-scroll");
        var character = characters.Create(account, 0, "重置券事务", 4, new byte[32]);
        var progress = new CharacterProgressStore(path);
        var initial = progress.GetOrCreate(character) with { Level = 40, SecondaryClassMask = 1, CharacterStateFlags = 33,
            WeaponClassChangeReadyUtcMs = long.MaxValue, Provenance = PlayerEquipmentAttributeBaseline.LevelGrowthProfileProvenance };
        Save(path, character, initial);
        var definitions = new Dictionary<uint, ItemDefinition>
        {
            [40077] = items.GetItem(40077)!, [40078] = items.GetItem(40078)!,
            [1] = new(1, 1, 0, 5, false, "Synthetic secondary weapon")
                { ItemType = 1, ClassMask = 1, RequiredLevel = 1, AlternateEquipmentSlot = 6 }
        };
        var inventory = new InventoryStore(path, id => definitions.GetValueOrDefault(id));
        inventory.EnsureInitial(account, character.Id, "scroll", [new(0, 10), new(1, 21, InventoryContainerKind.Equipment)],
            [new(0, 0, 40077, 30), new(0, 1, 40078, 2), new(0, 2, 1, 1)]);
        var store = new ItemUseStore(path, inventory, uses.GetByClientId, uses.GetBatchByClientId, uses.Plan);
        WeaponClassResetResult Reset(InventorySlot? source = null, uint template = 40077) =>
            store.UseWeaponClassReset(character, source ?? new(0, 0), template, 1000, progress, skills);
        Expect<ItemUseOperationException>(() => Reset(new(0, 1)));
        Expect<ItemUseOperationException>(() => Reset(new(1, 0)));
        Expect<InvalidDataException>(() => store.UseWeaponClassReset(character with { AccountId = account + 1 }, new(0, 0), 40077, 1000, progress, skills));
        Expect<ItemUseOperationException>(() => store.Execute(account, character.Id, new(0, 0), 40077, 2, 1000, ItemUseRequestKind.Batch));
        Save(path, character, initial with { WeaponClassChangeReadyUtcMs = 0 });
        Expect<InventoryOperationException>(() => progress.SelectWeaponClass(character, new(0, 1, 2), inventory, skills, 1000));
        Expect<InvalidDataException>(() => progress.SelectWeaponClass(character, new(0, 1, 0), inventory, skills, 1000));
        Require(progress.GetOrCreate(character).SecondaryClassMask == 1, "Normal selection bypassed the reset voucher.");
        foreach (var blocked in new[] { initial with { Level = 39 }, initial with { CurrentHp = 0 },
            initial with { CharacterStateFlags = 0, SecondaryClassUnlocked = false }, initial with { SecondaryClassMask = 0 },
            initial with { PacketField176 = 0 }, initial with { SurvivalGhostMode = 0 } })
        {
            Save(path, character, blocked);
            Expect<ItemUseOperationException>(() => Reset());
            Require(Quantity(inventory, character, 0) == 30, "A rejected reset consumed its voucher.");
        }
        Save(path, character, initial);
        inventory.Move(account, character.Id, new(0, 2), new(1, 6));
        Expect<InventoryOperationException>(() => Reset());
        Require(Quantity(inventory, character, 0) == 30 && progress.GetOrCreate(character).SecondaryClassMask == 1
            && progress.GetOrCreate(character).WeaponClassChangeReadyUtcMs == long.MaxValue, "Equipment failure leaked consumed source or class state.");
        inventory.MoveToAnyBag(account, character.Id, new(1, 6));
        // Every current profession uses the same reset and reselection, including high mask bits.
        foreach (var secondary in skills.Classes.Select(c => c.ClassMask).Where(mask => mask != 4))
        {
            Save(path, character, initial with { SecondaryClassMask = secondary });
            var beforeQuantity = Quantity(inventory, character, 0);
            var reset = Reset();
            var p = reset.ClassChange.Profile;
            Require(p.ClassMask == 4 && p.SecondaryClassMask == 0 && p.WeaponClassChangeReadyUtcMs == 0
                && p.EffectiveCharacterStateFlags == 33 && Quantity(inventory, character, 0) == beforeQuantity - 1,
                $"Class mask {secondary} did not atomically reset and consume exactly one.");
            Expect<ItemUseOperationException>(() => Reset());
            Require(Quantity(inventory, character, 0) == beforeQuantity - 1, "Repeated reset consumed another voucher.");
            var chosen = progress.SelectWeaponClass(character, new(0, 1, secondary), inventory, skills, 1001);
            Require(chosen.Profile.SecondaryClassMask == secondary && chosen.Profile.WeaponClassChangeReadyUtcMs == 601001,
                "Voucher reselection inherited the previous cooldown.");
        }
        Save(path, character, initial);
        var limited = Reset(new(0, 1), 40078);
        Require(limited.After.Items.Single(i => i.TemplateId == 40078).Quantity == 1, "Limited voucher reused its source.");
        using (var db = new SqliteConnection("Data Source=" + path))
        {
            db.Open(); using var command = db.CreateCommand();
            command.CommandText = "SELECT json_extract(profile_json,'$.FutureOwnedState') FROM character_progress WHERE character_id=$id;";
            command.Parameters.AddWithValue("$id", character.Id);
            Require((long)command.ExecuteScalar()! == 19, "Reset overwrote another module's progress.");
        }
        await VerifySession(resources, uses, items, skills, characters, progress, account, path);
        temporary.Complete();
    }

    private static void VerifyMalformedGraphs(string directory)
    {
        string[] Item(uint id, string effects)
        {
            var f = Enumerable.Repeat("", 69).ToArray(); f[0] = id.ToString(); f[8] = "57"; f[10] = "3";
            f[11] = "2"; f[13] = "40"; f[19] = "1"; f[22] = effects; f[27] = "100"; return f;
        }
        string[] Effect(uint id)
        {
            var f = Enumerable.Repeat("", 63).ToArray(); f[0] = id.ToString(); f[7] = "1"; f[9] = "9002"; f[10] = "2"; return f;
        }
        var mixed = Effect(11); mixed[16] = "3002"; mixed[17] = "50"; mixed[18] = "50";
        var main = Effect(12); main[10] = "1";
        var dangling = Effect(13); dangling[24] = "1";
        var tail = Effect(14); tail[41] = "1";
        var controlled = Item(5, "10"); controlled[34] = "5";
        var data = new ClientResourceDataset("scroll-synthetic", new string('a', 64), new string('b', 64), "{}",
            [Source("C_ItemMall.ini", 69, [Item(1,"10"),Item(2,"11"),Item(3,"12"),Item(4,"13"),controlled,
                Item(6,"10;10"),Item(7,"10;15"),Item(8,"99"),Item(9,"14")], 1),
             Source("C_ItemMallEnchant.ini",63,[Effect(10),mixed,main,dangling,tail,Effect(15)],2),
             Source("C_Enchant.ini",63,[withId(main,10)],3)], []);
        ClientResourceImporter.Publish(Path.Combine(directory, "reference.db"), data);
        var catalog = new ClientItemUseCatalog(new(Path.Combine(directory, "reference.db"), data.GameSha256, data.PackageIndexSha256));
        Require(catalog.Plan(1, ItemUseRequestKind.Normal).Route == ItemUseRoute.WeaponClassReset, "Mall shadow priority differs.");
        foreach (var id in Enumerable.Range(2, 8)) Require(!catalog.Plan((uint)id, ItemUseRequestKind.Normal).Supported,
            $"Malformed or mixed graph {id} partially executed.");
        var bulk = catalog.ReadUseInventory();
        Require(bulk.Single(i => i.ItemId == 1).Effects.Single().MacroKinds.SequenceEqual(new uint[] { 9002 }), "Bulk mall resolution differs.");
        string[] withId(string[] f, uint id) { var copy = f.ToArray(); copy[0] = id.ToString(); return copy; }
    }

    private static async Task VerifySession(ClientResourceCatalog resources, ClientItemUseCatalog uses, ClientItemCatalog items,
        ClientSkillCatalog skills, CharacterStore characters, CharacterProgressStore progress, long account, string path)
    {
        var character = characters.Create(account, 1, "重置券原生联测", 4, new byte[32]);
        var initial = progress.GetOrCreate(character) with { Level = 40, SecondaryClassMask = 1, CharacterStateFlags = 1,
            WeaponClassChangeReadyUtcMs = long.MaxValue, Provenance = PlayerEquipmentAttributeBaseline.LevelGrowthProfileProvenance };
        Save(path, character, initial);
        var inventory = new InventoryStore(path, items.GetItem, new(resources, items.GetItem));
        inventory.EnsureInitial(account, character.Id, "native-scroll", [new(0, 10), new(1, 21, InventoryContainerKind.Equipment)], [new(0, 0, 40078, 2)]);
        var weapons = new ClientMainWeaponCatalog(resources, new ClientMainWeaponStrengtheningAdapter(resources, items.GetItem));
        var attributes = new PlayerWeaponResourceStore(path, weapons);
        var roadEffects = new ClientAdventureRoadEffectCatalog(resources);
        var roads = new AdventureRoadServices(new(path, new(resources, new(resources)), attributes), roadEffects);
        var store = new ItemUseStore(path, inventory, uses.GetByClientId, uses.GetBatchByClientId, uses.Plan);
        ZoneSession Session() => new(character, progress, inventory, [], itemUse: store, skillCatalog: skills,
            mainWeaponCatalog: weapons, weaponResources: attributes, adventureRoad: roads);
        await using (var wire = await LocalGmCommandTests.Transport.Open(Session()))
        {
            await wire.Enter();
            async Task<IReadOnlyList<byte[]>> Use(uint target = 0, string parameter = "")
            {
                await wire.Target.Session.HandleAsync(21783, new PacketReader(new PacketWriter(0).U16(0).U16(0).U16(0)
                    .U32(target).U32(40078).String(parameter).U16(0).U16(0).U16(0).Build()[2..]), wire.Target.Connection, CancellationToken.None);
                return await wire.Drain();
            }
            var rejected = await Use(uint.MaxValue);
            Require(rejected.All(p => new PacketReader(p).U16() != 51692) && Quantity(inventory, character, 0) == 2, "Invalid target opened selection or consumed source.");
            await Use(parameter: "2");
            Require(Quantity(inventory, character, 0) == 2, "Unqualified scroll parameter consumed source.");
            var before = progress.GetOrCreate(character);
            var accepted = await Use();
            var ids = accepted.Select(p => new PacketReader(p).U16()).ToArray();
            Require(ids.Contains(WeaponClassPackets.ChangedMessage) && ids.Contains(WeaponClassPackets.OpenSelectionMessage)
                && Array.IndexOf(ids, WeaponClassPackets.ChangedMessage) < Array.IndexOf(ids, WeaponClassPackets.OpenSelectionMessage),
                "Native reset did not clear the class before opening selection.");
            var open = new PacketReader(accepted.Single(p => new PacketReader(p).U16() == 51692));
            Require(open.U16() == 51692 && open.U16() == 2, "Selection mode/body differs."); open.End();
            var changed = new PacketReader(accepted.Single(p => new PacketReader(p).U16() == 65017));
            Require(changed.U16() == 65017 && changed.U16() == 0 && changed.U32() == character.Id && changed.U16() == 1
                && changed.U32() == 0 && changed.U16() == 0, "Reset class notification differs."); changed.End();
            var after = progress.GetOrCreate(character);
            Require(after.SecondaryClassMask == 0 && after.AdventureRoadNodes.SequenceEqual(before.AdventureRoadNodes)
                && after.EquipmentAttributeBaseline?.ClassMask == 4 && Quantity(inventory, character, 0) == 1,
                "Native reset lost main road/baseline or failed to persist consumption.");
            await Use(); Require(Quantity(inventory, character, 0) == 1, "Repeated TCP use consumed an extra source.");
        }
        Require(progress.GetOrCreate(character).SecondaryClassMask == 0, "Reset did not survive disconnect before selection.");
        await using (var wire = await LocalGmCommandTests.Transport.Open(Session()))
        {
            await wire.Enter();
            await wire.Target.Session.HandleAsync(10781, new PacketReader(new PacketWriter(0).U16(0).U16(1).U32(2).Build()[2..]),
                wire.Target.Connection, CancellationToken.None);
            var selected = await wire.Drain();
            Require(selected.Any(p => new PacketReader(p).U16() == 65017) && progress.GetOrCreate(character).SecondaryClassMask == 2
                && Quantity(inventory, character, 0) == 1, "Reconnect/reselection failed or consumed twice.");
            Save(path, character, progress.GetOrCreate(character) with { WeaponClassChangeReadyUtcMs = 0 });
            await wire.Target.Session.HandleAsync(10781, new PacketReader(new PacketWriter(0).U16(0).U16(1).U32(8).Build()[2..]),
                wire.Target.Connection, CancellationToken.None);
            var bypass = await wire.Drain();
            Require(bypass.Any(p => new PacketReader(p).U16() == 1978) && progress.GetOrCreate(character).SecondaryClassMask == 2
                && Quantity(inventory, character, 0) == 1, "Native selection bypassed the voucher after cooldown elapsed.");
        }
        var stable = attributes.Recalculate(account, character.Id);
        Require(JsonSerializer.Serialize(stable.Profile) == JsonSerializer.Serialize(progress.GetOrCreate(character)), "Reset/reselection attributes were not durable.");
    }

    private static ClientResourceSource Source(string name, int count, string[][] rows, int resource)
    {
        var bytes = Encoding.UTF8.GetBytes("V.1|" + count + "|" + string.Join('|', rows.SelectMany(r => r)) + "|");
        return new(name, "data", "data/db/" + name, resource.ToString("x16"), ClientDatasetLoader.Hash(bytes),
            "utf-8-sig", null, bytes, ClientResourceDatasetLoader.Parse(name, "data", bytes));
    }
    private static int Quantity(InventoryStore inventory, Character character, ushort slot) =>
        inventory.Get(character.AccountId, character.Id).Items.Single(i => i.ContainerId == 0 && i.Slot == slot).Quantity;
    private static void Save(string path, Character character, CharacterInitialProfile profile)
    {
        using var db = new SqliteConnection("Data Source=" + path); db.Open();
        CharacterProfileTestSupport.WriteWithField(db, character.Id, profile, "FutureOwnedState", 19);
    }
    private static void Require(bool condition, string why) { if (!condition) throw new InvalidOperationException(why); }
    private static void Expect<T>(Action action) where T : Exception
    { try { action(); } catch (T) { return; } throw new InvalidOperationException("Expected " + typeof(T).Name); }
}
