using System.Buffers.Binary;
using Impact.Server.Domain;
using Impact.Server.Hosting;
using Impact.Server.Persistence;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Protocol;
using Microsoft.Data.Sqlite;

internal static class LocalGmGameplayTests
{
    internal static async Task Run()
    {
        const string path = "work/runtime/sqlite/impact_client_18_0_1_58.db";
        var resources = new ClientResourceCatalog(path, ClientPlayerAttributeCatalog.CurrentGameSha256,
            ClientPlayerAttributeCatalog.CurrentPackageIndexSha256);
        var biology = new ClientSceneCatalog(path, ClientPlayerAttributeCatalog.CurrentGameSha256,
            ClientPlayerAttributeCatalog.CurrentPackageIndexSha256);
        var map = biology.GetMap(2) ?? throw new Exception("Current map2 missing.");
        var sample = map.Biology.Select(row => row.Definition).First(definition =>
            SceneBiologyDeathCleanupProfile.Create(definition) is not null
            && LocalSceneAppearance.PictureId(definition) is not null
            && SceneBiologyPlayerCombatProfile.TryCreate(definition, out _, out _));
        var direct = biology.GetBiologyDefinition(sample.ClientId);
        Require(direct.RawFields.SequenceEqual(sample.RawFields) && direct.TemplateMaxHp == sample.TemplateMaxHp
            && direct.TemplateLevel == sample.TemplateLevel
            && System.Text.Json.JsonSerializer.Serialize(direct.CandidateCombat) == System.Text.Json.JsonSerializer.Serialize(sample.CandidateCombat),
            "Original biology ID lookup differs from the shared map parser.");
        Expect<InvalidDataException>(() => biology.GetBiologyDefinition(0));
        Expect<InvalidDataException>(() => new ClientSceneCatalog(path, new string('a', 64),
            ClientPlayerAttributeCatalog.CurrentPackageIndexSha256).GetBiologyDefinition(sample.ClientId));
        foreach (var bad in new LocalGmCommand[] { new("exp", 0), new("level", 0), new("level", 101),
            new("spawn", 0), new("spawn", sample.ClientId, Count: 21), new("killtarget", -1),
            new("killtarget", (long)uint.MaxValue + 1), new("level", 1, Count: 2) })
            Expect<LocalGmException>(() => LocalGmCommands.Validate(bad));

        using var directory = new SqliteTestDirectory("gm-gameplay-tests");
        var dbPath = Path.Combine(directory.Path, "business.db");
        var characters = new CharacterStore(dbPath);
        characters.Initialize();
        var account = characters.GetOrCreateLocalAccount("gm-gameplay");
        var first = characters.Create(account, 0, "GM成长测试", 4, new byte[32]);
        var second = characters.Create(account, 1, "GM场景观察", 4, new byte[32]);
        var items = new ClientItemCatalog(new ClientDataCatalog(path, ClientPlayerAttributeCatalog.CurrentGameSha256,
            ClientPlayerAttributeCatalog.CurrentPackageIndexSha256), resources);
        var inventory = new InventoryStore(dbPath, items.GetItem);
        var equipment = new ClientStrengtheningAttributeCatalog(resources, items.GetItem, new ClientMainWeaponCatalog(resources));
        var experience = new CharacterExperienceStore(new(resources), equipment, new ClientMainWeaponStrengtheningAdapter(resources, items.GetItem));
        var services = new GmGameplayServices(experience, biology, new ClientMonsterSkillCatalog(resources).Get);
        var progress = new CharacterProgressStore(dbPath);
        // The observed seed is 362/351; growth requires a qualified live HP state,
        // matching the health normalization used by the other GM session fixtures.
        foreach (var character in new[] { first, second })
        {
            var initial = progress.GetOrCreate(character);
            new GmHealthStore(dbPath).Set(account, character.Id, initial.CurrentHp, initial.MaxHp, initial.MaxHp);
        }
        var world = ZoneSceneRuntime.CreateSharedScene(null);
        var skills = new ClientSkillCatalog(resources);
        var firstSession = new ZoneSession(first, progress, inventory, [], sharedSceneDefinition: world, gmGameplay: services, skillCatalog: skills);
        var secondSession = new ZoneSession(second, progress, inventory, [], sharedSceneDefinition: world, gmGameplay: services, skillCatalog: skills);
        await using var wire = await LocalGmCommandTests.Transport.Open(firstSession);
        await using var observer = await LocalGmCommandTests.Transport.Open(secondSession);
        var commands = new LocalGmCommands(() => [wire.Target, observer.Target]);
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        var token = timeout.Token;
        async Task<LocalGmResult> Apply(string name, long? value = null, int count = 1) =>
            await commands.ExecuteAsync(new(name, value, first.Id, count), token);
        async Task Chat(string text, bool success)
        {
            var replies = await wire.Chat(text);
            Require(replies.Any(reply => reply.Contains(success ? "成功" : "操作失败")), $"Unexpected GM result: {string.Join(';', replies)}");
        }
        await ExpectAsync<LocalGmException>(() => Apply("level", 10));
        await wire.Enter();
        await observer.Enter();
        using (var db = new SqliteConnection($"Data Source={dbPath};Pooling=False"))
        {
            db.Open();
            using var set = db.CreateCommand();
            set.CommandText = "UPDATE character_progress SET profile_json=json_set(profile_json,'$.FutureGmMarker',73) WHERE character_id=$id;";
            set.Parameters.AddWithValue("$id", first.Id);
            set.ExecuteNonQuery();
        }
        await ExpectAsync<LocalGmException>(() => commands.ExecuteAsync(new("level", 10), token));
        await Chat("/gm exp 543", true);
        Require(progress.GetOrCreate(first) is { Level: 2, Experience: 0 }, "GM XP didn't use current growth threshold.");
        Require(wire.LastChatPackets.Any(packet => Id(packet) == CharacterExperiencePackets.LevelUpMessage)
            && wire.LastChatPackets.Any(packet => Id(packet) == CharacterExperiencePackets.ExperienceMessage), "GM upgrade missed native publications.");
        await Chat("gm level 10", true);
        var previousSkills = skills.GetLevelAbilities(CharacterInitialProfile.Create(4) with { Level = 2 })
            .ToDictionary(a => a.SkillId, a => a.RawValue);
        var expectedSkills = skills.GetLevelAbilities(progress.GetOrCreate(first))
            .Where(a => !previousSkills.ContainsKey(a.SkillId)).ToArray();
        Require(expectedSkills.Length > 0 && wire.LastChatPackets.Count(packet => Id(packet) == PlayerSkillRegistrationPackets.Message)
                == expectedSkills.Length && expectedSkills.All(skill => wire.LastChatPackets.Any(packet =>
                    packet.SequenceEqual(PlayerSkillRegistrationPackets.Register(skill.SkillId, skill.RawValue)))),
            "GM level adjustment did not publish the ordinary level-skill delta.");
        var expectedValues = skills.GetLevelAbilities(progress.GetOrCreate(first))
            .Where(a => previousSkills.TryGetValue(a.SkillId, out var old) && old != a.RawValue).ToArray();
        Require(wire.LastChatPackets.Any(packet => packet.SequenceEqual(PlayerSkillRegistrationPackets.UpdateValues(expectedValues))),
            "GM multi-level adjustment did not publish existing skill values in one native batch.");
        Require(!(await observer.Drain()).Any(packet => Id(packet) is PlayerSkillRegistrationPackets.Message or PlayerSkillRegistrationPackets.ValuesMessage),
            "A private skill registration leaked to another character.");
        await Chat("gm exp 1", true);
        Require(!wire.LastChatPackets.Any(packet => Id(packet) == PlayerSkillRegistrationPackets.Message),
            "Same-level XP repeated learned-skill notifications.");
        Require(!wire.LastChatPackets.Any(packet => Id(packet) == PlayerSkillRegistrationPackets.ValuesMessage),
            "Same-level XP repeated skill value updates.");
        await Chat("gm level 1", true);
        var reset = progress.GetOrCreate(first);
        Require(reset.Level == 1 && reset.Experience == 0 && reset.CurrentHp == reset.MaxHp
            && PlayerCombatCacheSnapshot.TryCreate(reset, out _) && PlayerOffensiveCacheSnapshot.TryCreate(reset, out _),
            "GM downgrade didn't reset XP/rebuild qualified attributes.");
        Require(wire.LastChatPackets.Any(packet => Id(packet) == 9190 && BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(7)) == 1),
            "GM downgrade omitted the absolute native level update.");
        Require(wire.LastChatPackets.Any(packet => Id(packet) == PlayerSkillRegistrationPackets.ValuesMessage),
            "GM downgrade did not synchronize existing ordinary base levels.");
        await Apply("hp", 20);
        await wire.Drain();
        await Chat("gm level 1", true);
        Require(wire.LastChatPackets.Any(packet => Id(packet) == ActorStatePackets.PropertyDeltaMessage),
            "Same-level administrative healing was not synchronized.");
        await Chat("gm level 101", false);
        Require(System.Text.Json.JsonSerializer.Serialize(progress.GetOrCreate(first))
            == System.Text.Json.JsonSerializer.Serialize(reset), "Invalid level changed persisted state.");
        Require(progress.GetOrCreate(second).Level == 1, "GM growth crossed character isolation.");
        using (var db = new SqliteConnection($"Data Source={dbPath};Pooling=False"))
        {
            db.Open();
            using var check = db.CreateCommand();
            check.CommandText = "SELECT json_extract(profile_json,'$.FutureGmMarker') FROM character_progress WHERE character_id=$id;";
            check.Parameters.AddWithValue("$id", first.Id);
            Require((long)check.ExecuteScalar()! == 73, "GM growth overwrote unknown profile data.");
            using var transaction = db.BeginTransaction();
            var tentative = experience.SetLevelInTransaction(db, transaction, first.Id, 20);
            Require(tentative.Level == 20, "Administrative store did not rebuild target level.");
            transaction.Rollback();
        }
        Require(progress.GetOrCreate(first).Level == 1, "Rolled-back adjustment leaked growth.");

        var spawn = await Apply("spawn", sample.ClientId, 2);
        var actorIds = spawn.ActorIds ?? throw new Exception("Spawn omitted scene identities.");
        Require(actorIds.Count == 2 && actorIds.Distinct().Count() == 2 && actorIds.All(id => id >= 0xC0000000), "Spawn did not use ordinary scene actor allocator.");
        await wire.Drain();
        // Other connection views publish births on the ordinary scene tick.
        await Task.Delay(world.Policy.TickMilliseconds + 100, token);
        var observerPackets = await observer.Drain();
        var spawned = world.World.Snapshot().Actors.Where(actor => actorIds.Contains(actor.ActorId)).ToArray();
        Require(spawned.Length == 2 && spawned.All(actor => actor.BiologyId == sample.ClientId && actor.CurrentHp == sample.TemplateMaxHp
            && actor.Level == sample.TemplateLevel && actor.Position == new ScenePoint(spawn.Character.X, spawn.Character.Y)), "Spawn used wrong ID, HP, level or position.");
        Require(world.CombatProfiles.ContainsKey(sample.ClientId), "Dynamic biology was omitted from shared combat qualification.");
        Require(observerPackets.Any(packet => Id(packet) == SceneEntityPackets.SpawnMessage), "Another observer did not receive spawned entities.");
        var beforeInvalid = world.World.Snapshot().Actors.Count;
        await Chat("gm spawn 0", false);
        await Chat($"gm spawn {sample.ClientId} 21", false);
        Require(world.World.Snapshot().Actors.Count == beforeInvalid, "Rejected summon produced partial births.");
        if (map.Biology.Select(row => row.Definition).FirstOrDefault(definition => !LocalSceneInteraction.FromDefinition(definition).IsOffensiveTarget) is { } npc)
            await ExpectAsync<InvalidDataException>(() => Apply("spawn", npc.ClientId));
        await wire.Select(actorIds[0]);
        await Chat("gm killtarget", true);
        Require(world.World.ReadBiologyDeaths().Any(death => death.FinalActor.ActorId == actorIds[0]
            && death.RewardOwnerCharacterId == first.Id), "GM kill bypassed common monster death ownership.");
        Require(wire.LastChatPackets.Any(packet => Id(packet) == ActorStatePackets.PropertyDeltaMessage), "GM kill missed normal HP notification.");
        await Chat($"gm killtarget 0x{actorIds[1]:X8}", true);
        await Task.Delay(world.Policy.BiologyDeathDelayMilliseconds + 100, token);
        Require(world.World.ReadBiologyDeathNotifications().Count(death => actorIds.Contains(death.FinalActor.ActorId)) == 2,
            "GM deaths bypassed delayed cleanup/reward readiness.");
        await wire.Select(0);
        await Chat("gm killtarget", false);
        await Chat($"gm killtarget {second.Id}", false);
        Require(progress.GetOrCreate(second).CurrentHp > 0, "GM monster kill mutated another player.");
        await Chat($"gm spawn {sample.ClientId} 3", true);
        Require(world.World.Snapshot().Actors.Any(actor => actor.Kind == SceneActorKind.Biology && actor.IsAlive
            && !actorIds.Contains(actor.ActorId)), "Temporary births recycled actor identities after deaths.");
        await Apply("kill");
        await wire.Drain();
        await Chat("gm exp 1", false);
        await Chat("gm level 2", false);
        await Chat($"gm spawn {sample.ClientId}", false);
        await observer.CloseConnection();
        await ExpectAsync<IOException>(() => commands.ExecuteAsync(new("level", 20, second.Id), token));
        Require(progress.GetOrCreate(second) is { Level: 20, Experience: 0 },
            "Transport failure undid a committed level adjustment.");
        directory.Complete();
    }

    private static ushort Id(byte[] packet) => BinaryPrimitives.ReadUInt16LittleEndian(packet);
    private static void Require(bool condition, string message) { if (!condition) throw new Exception(message); }
    private static void Expect<T>(Action operation) where T : Exception
    { try { operation(); } catch (T) { return; } throw new Exception($"Expected {typeof(T).Name}."); }
    private static async Task ExpectAsync<T>(Func<Task> operation) where T : Exception
    { try { await operation(); } catch (T) { return; } throw new Exception($"Expected {typeof(T).Name}."); }
}
