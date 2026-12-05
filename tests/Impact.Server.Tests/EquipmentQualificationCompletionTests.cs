using System.Text.Json;
using Impact.Server.Domain;
using Impact.Server.Domain.Quests;
using Impact.Server.Hosting;
using Impact.Server.Persistence;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Protocol;
using Microsoft.Data.Sqlite;

internal static class EquipmentQualificationCompletionTests
{
    internal static async Task Run()
    {
        var resources = new ClientResourceCatalog("work/runtime/sqlite/impact_client_18_0_1_58.db",
            PlayerCombatCacheSnapshot.ClientSha256, "0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388");
        var skills = new ClientSkillCatalog(resources);
        Require(skills.Classes.Count == 21 && skills.WeaponClassPolicy() == (40, 600000L), "Current class definitions/policy differ.");
        Require(EidolonScore.Calculate(1, 1, EquipmentAttributeValues.Zero) == 303
            && EidolonScore.Calculate(40, 2, new(10, 20, 30, 40, 50, 60)) == 8920,
            "V15 candidate unfed/fed eidolon score stages differ.");
        var parsed = WeaponClassRequests.Parse(new PacketReader(new PacketWriter(0).U16(0).U16(1).U32(1).Build()[2..]));
        Require(parsed == new WeaponClassRequest(0, 1, 1), "Native class request layout differs.");
        Require(WeaponClassRequests.Parse(new PacketReader(new PacketWriter(0).U16(1).U16(65535).U32(uint.MaxValue).Build()[2..]))
            == new WeaponClassRequest(1, 0, 0), "Swap sender uninitialized fields were treated as constraints.");
        Expect<InvalidDataException>(() => WeaponClassRequests.Parse(new PacketReader([0, 0, 1, 0, 1, 0, 0, 0, 0])));
        Expect<InvalidDataException>(() => WeaponClassRequests.Parse(new PacketReader([0, 0, 1, 0, 3, 0, 0, 0])));
        using var temporary = new SqliteTestDirectory("equipment-qualification-completion");
        string path = Path.Combine(temporary.Path, "business.db");
        var characters = new CharacterStore(path); characters.Initialize();
        long account = characters.GetOrCreateLocalAccount("qualifications");
        var character = characters.Create(account, 0, "资格验证", 4, new byte[32]);
        var progress = new CharacterProgressStore(path); var initial = progress.GetOrCreate(character);
        void Save(CharacterInitialProfile profile)
        {
            using var db = new SqliteConnection("Data Source=" + path); db.Open();
            CharacterProfileTestSupport.WriteWithField(db, character.Id, profile, "FutureOwnedState", 19);
        }
        uint partner = resources.GetAll("C_Partner.ini").First(r => r.ClientId is > 0).ClientId!.Value;
        var definitions = new Dictionary<uint, ItemDefinition>
        {
            [1] = new(1, 1, 0, 1, false, "score basis") { ItemType = 1, RequiredLevel = 1, QualityCode = 1 },
            [2] = new(2, 1, 0, 9, false, "named score") { ItemType = 37, ScoreQualificationReference = (int)partner, RequiredQualificationScore = 303 },
            [3] = new(3, 1, 0, 10, false, "total score") { ItemType = 40, RequiredTotalEidolonScore = 303 },
            [4] = new(4, 1, 0, 11, false, "equipment score") { ItemType = 39, ScoreQualificationReference = -1, RequiredQualificationScore = 1 },
            [5] = new(5, 1, 0, 5, false, "class4 main weapon") { ItemType = 9, ClassMask = 4, RequiredLevel = 1, AlternateEquipmentSlot = 6 }
        };
        var scores = new ClientEquipmentScoreCatalog(resources, id => definitions.GetValueOrDefault(id));
        var inventory = new InventoryStore(path, id => definitions.GetValueOrDefault(id), scores);
        Save(initial with { Level = 40 });
        inventory.EnsureInitial(account, character.Id, "qualification", [new(0, 10), new(1, 21, InventoryContainerKind.Equipment)],
            [new(0, 0, 1, 1), new(0, 1, 2, 1), new(0, 2, 3, 1), new(0, 3, 4, 1), new(0, 4, 5, 1)]);
        Expect<InventoryOperationException>(() => inventory.Move(account, character.Id, new(0, 1), new(1, 9)));
        Expect<InventoryOperationException>(() => inventory.Move(account, character.Id, new(0, 2), new(1, 10)));
        Expect<InventoryOperationException>(() => inventory.Move(account, character.Id, new(0, 3), new(1, 11)));
        inventory.Move(account, character.Id, new(0, 0), new(1, 1));
        inventory.Move(account, character.Id, new(0, 3), new(1, 11));
        using (var db = new SqliteConnection("Data Source=" + path))
        {
            db.Open(); using var command = db.CreateCommand();
            command.CommandText = "INSERT INTO account_eidolons(account_id,partner_client_id,level,star,source_key_id) VALUES($a,$p,1,1,1);";
            command.Parameters.AddWithValue("$a", account); command.Parameters.AddWithValue("$p", partner); command.ExecuteNonQuery();
        }
        inventory.Move(account, character.Id, new(0, 1), new(1, 9));
        inventory.Move(account, character.Id, new(0, 2), new(1, 10));
        definitions[2] = definitions[2] with { RequiredQualificationScore = 304 };
        inventory.MoveToAnyBag(account, character.Id, new(1, 9));
        var named = inventory.Get(account, character.Id).Items.Single(i => i.TemplateId == 2);
        Expect<InventoryOperationException>(() => inventory.Move(account, character.Id, new(named.ContainerId, named.Slot), new(1, 9)));
        definitions[2] = definitions[2] with { RequiredQualificationScore = 303 };
        // A new character has no inherited account permission to select a secondary class.
        Expect<InventoryOperationException>(() => progress.SelectWeaponClass(character, parsed, inventory, skills, 1000));
        var missionFields = Enumerable.Repeat("", 30).ToArray();
        missionFields[0] = "1"; missionFields[2] = "Synthetic state-flag mission";
        missionFields[11] = "#If_CharLevel 1 40"; missionFields[15] = "#PlayerLevel 1 40";
        missionFields[19] = "#RewardCharacterStateFlags 0 1";
        var mission = QuestDefinition.Parse(missionFields);
        var rewardEffects = QuestTransactionalEffects.ForInventoryRewards(inventory);
        var quests = new NativeQuestStore(path, id => id == 1 ? mission : null, rewardEffects);
        Require(quests.Execute(account, character.Id, 1, QuestOperation.Accept).Planning.Success, "Unlock task was not accepted.");
        Expect<InvalidDataException>(() => quests.ExecuteWithReceipt(account, character.Id, 1, QuestOperation.TurnIn,
            _ => throw new InvalidDataException("Synthetic post-reward qualification failure.")));
        Require(progress.GetOrCreate(character).EffectiveCharacterStateFlags == 0
            && quests.Get(account, character.Id, 1)?.Status != QuestStatus.Completed, "Failed task reward leaked its unlock flag.");
        Require(quests.Execute(account, character.Id, 1, QuestOperation.TurnIn).Planning.Success
            && progress.GetOrCreate(character).EffectiveCharacterStateFlags == 1, "Native task did not durably unlock secondary selection.");
        var chosen = progress.SelectWeaponClass(character, parsed, inventory, skills, 1000);
        Require(chosen.Profile.SecondaryClassMask == 1 && chosen.Profile.WeaponClassChangeReadyUtcMs == 601000,
            "Native class selection/cooldown was not durable.");
        Expect<InventoryOperationException>(() => progress.SelectWeaponClass(character, new(0, 1, 2), inventory, skills, 1001));
        inventory.Move(account, character.Id, new(0, 4), new(1, 5));
        Expect<InventoryOperationException>(() => progress.SelectWeaponClass(character, new(1, 0, 0), inventory, skills, 601000));
        Require(progress.GetOrCreate(character).ClassMask == 4 && progress.GetOrCreate(character).WeaponClassChangeReadyUtcMs == 601000
            && inventory.Get(account, character.Id).Items.Any(i => i.ContainerId == 1 && i.Slot == 5 && i.TemplateId == 5),
            "Incompatible weapon class swap did not roll back character/progress/cooldown/inventory together.");
        inventory.MoveToAnyBag(account, character.Id, new(1, 5));
        var swap = progress.SelectWeaponClass(character, new(1, 0, 0), inventory, skills, 601000);
        Require(swap.Character.ClassId == 1 && swap.Profile.SecondaryClassMask == 4
            && progress.GetOrCreate(swap.Character).ClassMask == 1, "Swap did not atomically update selection and progress.");
        Expect<InvalidDataException>(() => progress.SelectWeaponClass(character, new(0, 1, 8), inventory, skills, 1201000));
        using (var db = new SqliteConnection("Data Source=" + path))
        {
            db.Open(); using var command = db.CreateCommand();
            command.CommandText = "SELECT json_extract(profile_json,'$.FutureOwnedState') FROM character_progress WHERE character_id=$id;";
            command.Parameters.AddWithValue("$id", character.Id); Require((long)command.ExecuteScalar()! == 19, "Class selection overwrote unknown progress.");
        }
        var packet = new PacketReader(WeaponClassPackets.Swapped((uint)character.Id, 1, 4));
        Require(packet.U16() == 65017 && packet.U16() == 1 && packet.U32() == character.Id && packet.U16() == 0 && packet.U32() == 0
            && packet.U16() == 2 && packet.U16() == 0 && packet.U32() == 1 && packet.U16() == 1 && packet.U32() == 4,
            "Native swap notification map differs."); packet.End();
        Require(skills.GetLevelAbilities(initial with { Level = 40, SecondaryClassMask = 1 })
            .Any(a => skills.GetByClientId(a.SkillId)?.ClassMask == 1), "Secondary class skills were omitted.");
        var qualification = new PacketReader(WeaponClassPackets.Qualification(1, 33));
        Require(qualification.U16() == 57191 && qualification.U32() == 1 && qualification.U16() == 1046
            && BitConverter.UInt32BitsToSingle(qualification.U32()) == 33 && qualification.Byte() == 0,
            "Native absolute state flag channel differs."); qualification.End();
        await VerifySession(resources, skills, characters, account, progress, path);
        temporary.Complete();
    }

    private static async Task VerifySession(ClientResourceCatalog resources, ClientSkillCatalog skills,
        CharacterStore characters, long account, CharacterProgressStore progress, string path)
    {
        var character = characters.Create(account, 1, "原生选职联测", 4, new byte[32]);
        var profile = progress.GetOrCreate(character) with { Level = 40, CharacterStateFlags = 1,
            Provenance = PlayerEquipmentAttributeBaseline.LevelGrowthProfileProvenance };
        using (var db = new SqliteConnection("Data Source=" + path))
        {
            db.Open();
            CharacterProfileTestSupport.WriteJson(db, character.Id, JsonSerializer.Serialize(profile));
        }
        var items = new ClientItemCatalog(new ClientDataCatalog("work/runtime/sqlite/impact_client_18_0_1_58.db",
            PlayerCombatCacheSnapshot.ClientSha256, "0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388"), resources);
        var inventory = new InventoryStore(path, items.GetItem, new(resources, items.GetItem));
        var adapter = new ClientMainWeaponStrengtheningAdapter(resources, items.GetItem);
        var weapons = new ClientMainWeaponCatalog(resources, adapter);
        var attributes = new PlayerWeaponResourceStore(path, weapons);
        var roadEffects = new ClientAdventureRoadEffectCatalog(resources);
        var roads = new AdventureRoadServices(new(path, new(resources, new(resources)), attributes), roadEffects);
        var session = new ZoneSession(character, progress, inventory, [], skillCatalog: skills,
            mainWeaponCatalog: weapons, weaponResources: attributes, adventureRoad: roads);
        await using (var wire = await LocalGmCommandTests.Transport.Open(session))
        {
            await wire.Enter();
            async Task<IReadOnlyList<byte[]>> Request(ushort index, uint mask)
            {
                await wire.Target.Session.HandleAsync(10781, new PacketReader(new PacketWriter(0).U16(0).U16(index).U32(mask).Build()[2..]),
                    wire.Target.Connection, CancellationToken.None);
                return await wire.Drain();
            }
            var denied = await Request(0, 8);
            Require(denied.Any(p => new PacketReader(p).U16() == 1978) && progress.GetOrCreate(character).ClassMask == 4,
                "Locked primary selection changed the live profile.");
            var chosen = await Request(1, 1);
            Require(chosen.Any(p => new PacketReader(p).U16() == 65017)
                && chosen.Any(p => new PacketReader(p).U16() == InitialStatsPackets.DerivedStatsMessage)
                && chosen.Any(p => new PacketReader(p).U16() == 52112)
                && progress.GetOrCreate(character).SecondaryClassMask == 1, "Native class dispatcher omitted its committed common state outputs.");
            var cooldown = await Request(1, 2);
            Require(cooldown.Any(p => new PacketReader(p).U16() == 1978)
                && progress.GetOrCreate(character).SecondaryClassMask == 1, "Live class cooldown did not roll back.");
        }
        var before = progress.GetOrCreate(character);
        var swap = progress.SelectWeaponClass(character, new(1, 0, 0), inventory, skills,
            before.WeaponClassChangeReadyUtcMs, attributes, roads: roadEffects);
        Require(swap.Attributes is not null && swap.Profile.EquipmentAttributeBaseline?.ClassMask == 1
            && swap.Profile.AdventureRoadNodes.SequenceEqual([AdventureRoadDefinition.CenterPosition])
            && JsonSerializer.Serialize(swap.Profile) == JsonSerializer.Serialize(progress.GetOrCreate(swap.Character)),
            "Class swap did not rebuild/persist the new main-class baseline and free road center.");
        var rebuilt = attributes.Recalculate(account, character.Id);
        Require(rebuilt.Profile.DerivedField72 == swap.Profile.DerivedField72
            && rebuilt.Profile.MaxHp == swap.Profile.MaxHp, "Class change attributes drifted on reconstruction.");
    }

    private static void Require(bool value, string message) { if (!value) throw new InvalidOperationException(message); }
    private static void Expect<T>(Action action) where T : Exception
    {
        try { action(); } catch (T) { return; } throw new InvalidOperationException("Expected " + typeof(T).Name);
    }
}
