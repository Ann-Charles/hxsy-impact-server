using System.Buffers.Binary;
using System.Text.Json;
using System.Text.Json.Nodes;
using Impact.Server.Domain;
using Impact.Server.Domain.Quests;
using Impact.Server.Persistence;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Protocol;
using Microsoft.Data.Sqlite;

internal static class CharacterExperienceTests
{
    internal static Task Run()
    {
        const string reference = "work/runtime/sqlite/impact_client_18_0_1_58.db";
        const string packages = "0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388";
        if (!File.Exists(reference)) throw new FileNotFoundException("Experience requires the canonical current source.", reference);
        var resources = new ClientResourceCatalog(reference, PlayerCombatCacheSnapshot.ClientSha256, packages);
        var growth = new ClientCharacterGrowthCatalog(resources);
        var items = new ClientItemCatalog(new ClientDataCatalog(reference, PlayerCombatCacheSnapshot.ClientSha256, packages), resources);
        var equipment = new ClientStrengtheningAttributeCatalog(resources, items.GetItem, new ClientMainWeaponCatalog(resources));
        var experience = new CharacterExperienceStore(growth, equipment);
        var activeExperience = new CharacterExperienceStore(growth, equipment,
            new ClientMainWeaponStrengtheningAdapter(resources, items.GetItem));
        Require(growth.GetNormalExperienceRequired(1) == 543 && growth.GetNormalExperienceRequired(2) == 1230
            && growth.GetNormalExperienceRequired(99) == 2506089375UL,
            "The threshold used the current row instead of Level+1 or truncated an unsigned64 source.");
        var large = CharacterExperiencePolicy.Advance(1, 0, int.MaxValue, growth.GetNormalExperienceRequired);
        Require(large.Level == 2 && large.Experience == 1229 && large.DiscardedExperience == int.MaxValue - 543UL - 1229,
            "An ordinary reward looped multiple levels or lost its explicit V15 remainder clamp result.");
        Expect<ArgumentOutOfRangeException>(() => CharacterExperiencePolicy.Advance(1, 0, 0, growth.GetNormalExperienceRequired));
        Expect<ArgumentOutOfRangeException>(() => CharacterExperiencePolicy.Advance(1, 0, ulong.MaxValue, growth.GetNormalExperienceRequired));
        Expect<InvalidDataException>(() => CharacterExperiencePolicy.Advance(1, 543, 1, growth.GetNormalExperienceRequired));
        CheckWire();

        using var directory = new SqliteTestDirectory("growth-xp-tests");
        var path = Path.Combine(directory.Path, "business.db");
        var characters = new CharacterStore(path);
        characters.Initialize();
        var account = characters.GetOrCreateLocalAccount("growth-xp-test");
        var progress = new CharacterProgressStore(path);
        var inventory = new InventoryStore(path, items.GetItem);
        foreach (var classId in new[] { 4, 0x100000 })
        {
            var character = characters.Create(account, classId == 4 ? 0 : 1, classId == 4 ? "升级斧测试" : "升级炮测试", classId, new byte[32]);
            var profile = progress.GetOrCreate(character);
            InitialInventoryItem[] gear = classId == 4 ? [] : [new(1, 5, 110196, 1, Field58: 100)];
            inventory.EnsureInitial(account, character.Id, "growth-xp-fixture",
                [new(0, 30), new(1, 18, InventoryContainerKind.Equipment)], gear);
            using var connection = new SqliteConnection($"Data Source={path};Foreign Keys=True");
            connection.Open();
            var initialized = equipment.Rebuild(profile, inventory.Get(account, character.Id)).Profile;
            Write(connection, character.Id, initialized with { CurrentHp = 125 });
            var instancesBefore = inventory.Get(account, character.Id).Items.ToArray();
            var effects = QuestTransactionalEffects.ForInventoryRewards(inventory);
            experience.RegisterQuestRewards(effects);
            Require(effects.Validate(new(QuestNativeEffects.Experience, ["542"])) is null
                && effects.Validate(new(QuestNativeEffects.Experience, ["0"])) is not null,
                "Quest experience registration bypassed positive base reward validation.");
            using (var tx = connection.BeginTransaction())
            {
                Require(effects.Apply(connection, tx, character.Id, [new(QuestNativeEffects.Experience, ["542"])]) == 542,
                    "Quest notification receipt lost actual credited XP.");
                tx.Commit();
            }
            Require(progress.GetOrCreate(character) is { Level: 1, Experience: 542, CurrentHp: 125 },
                "Below-threshold experience changed level or healed the player.");
            using (var tx = connection.BeginTransaction())
            {
                Require(effects.Apply(connection, tx, character.Id, [new(QuestNativeEffects.Experience, ["2147483647"])]) == 1230,
                    "Quest XP receipt included discarded XP or omitted the consumed level threshold.");
                tx.Rollback();
            }
            using (var tx = connection.BeginTransaction())
            {
                var receipt = experience.ApplyRewardInTransaction(connection, tx, character.Id, 1);
                Require(receipt.Advance.LeveledUp && receipt.Profile.Level == 2 && receipt.Profile.Experience == 0
                    && receipt.Profile.CurrentHp == receipt.Profile.MaxHp
                    && PlayerOffensiveCacheSnapshot.TryCreate(receipt.Profile, out _)
                    && PlayerCombatCacheSnapshot.TryCreate(receipt.Profile, out _),
                    "Crossing the exact threshold did not rebuild/heal/qualify the upgraded profile.");
                tx.Rollback();
            }
            Require(progress.GetOrCreate(character) is { Level: 1, Experience: 542, CurrentHp: 125 },
                "Rolled-back upgrade leaked experience, level or health.");
            CharacterExperienceReceipt committed;
            using (var tx = connection.BeginTransaction())
            {
                committed = experience.ApplyRewardInTransaction(connection, tx, character.Id, 1);
                tx.Commit();
            }
            var reopened = new CharacterProgressStore(path).GetOrCreate(character);
            var reentryJson = System.Text.Json.Nodes.JsonNode.Parse(JsonSerializer.Serialize(reopened))!.AsObject();
            var committedJson = System.Text.Json.Nodes.JsonNode.Parse(JsonSerializer.Serialize(committed.Profile))!.AsObject();
            Require(JsonSerializer.Serialize(reopened) == JsonSerializer.Serialize(committed.Profile) && reopened.Experience == 0
                && reopened.EquipmentAttributeBaseline is { SourceClientId: 2, IsLocalCandidate: true }
                && inventory.Get(account, character.Id).Items.SequenceEqual(instancesBefore),
                "Reentry lost the upgraded source or the upgrade changed equipment instances; differing fields: "
                    + string.Join(",", reentryJson.Where(pair => !System.Text.Json.Nodes.JsonNode.DeepEquals(pair.Value, committedJson[pair.Key]))
                        .Select(pair => pair.Key)));
            var packets = CharacterExperiencePackets.CommittedTransition(checked((uint)character.Id), committed);
            Require(packets.Count == 3 && U16(packets[0], 0) == CharacterExperiencePackets.LevelUpMessage
                && U32(packets[0], 2) == character.Id && packets[0][6] == 0 && U16(packets[0], 7) == 2
                && U32(packets[0], 9) == committed.Profile.CurrentHp && U16(packets[1], 0) == 8825
                && U16(packets[2], 0) == 19201,
                "Committed native upgrade/absolute HP/derived/experience ordering is incorrect or duplicates a delta.");
            var unchanged = committed with { Before = committed.Profile, Advance = committed.Advance with { LeveledUp = false } };
            Require(CharacterExperiencePackets.CommittedTransition(checked((uint)character.Id), unchanged)
                is { Count: 1 } onlyExperience && U16(onlyExperience[0], 0) == 19201,
                "A non-level transition emitted level-up presentation.");
            using var check = connection.CreateCommand();
            check.CommandText = "SELECT json_extract(profile_json,'$.FutureGrowthField'),(SELECT balance FROM character_currency_balances WHERE character_id=$id AND ledger_kind=0 AND currency_key=1) FROM character_progress WHERE character_id=$id;";
            check.Parameters.AddWithValue("$id", character.Id);
            using (var reader = check.ExecuteReader())
            {
                Require(reader.Read() && reader.GetInt64(0) == 73 && reader.GetInt64(1) == 91,
                    "Upgrade replaced unknown fields or existing currency.");
            }
            var activeSource = new WeaponAttributePercentages(5, 0, 0, 0, 0, 0);
            Write(connection, character.Id, reopened with { CurrentHp = 41, Experience = 1229 });
            using (var tx = connection.BeginTransaction())
            {
                Expect<InvalidDataException>(() => experience.ApplyRewardInTransaction(connection, tx, character.Id, 1, activeSource));
                tx.Rollback();
            }
            Require(progress.GetOrCreate(character) is { Level: 2, Experience: 1229, CurrentHp: 41 },
                "A missing active-attribute adapter leaked its attempted upgrade.");
            using (var tx = connection.BeginTransaction())
            {
                var active = activeExperience.ApplyRewardInTransaction(connection, tx, character.Id, 1, activeSource);
                var bareThree = equipment.Rebuild(reopened with { Level = 3, EquipmentAttributeBaseline = null },
                    inventory.Get(account, character.Id)).Profile;
                var expected = checked((uint)MathF.Round(bareThree.DerivedField72 * 1.05f, MidpointRounding.AwayFromZero));
                Require(active.Profile.Level == 3 && active.Profile.DerivedField72 == expected
                    && active.Profile.CurrentHp == active.Profile.MaxHp && active.Profile.DerivedField48 == reopened.DerivedField48,
                    "Upgrade lost the qualified live percentage or multiplied critical damage by fury.");
                tx.Commit();
            }
            Write(connection, character.Id, reopened with { CurrentHp = 41 });
            var liveEffects = new QuestTransactionalEffects();
            activeExperience.RegisterQuestRewards(liveEffects, _ => activeSource);
            using (var tx = connection.BeginTransaction())
            {
                liveEffects.Apply(connection, tx, character.Id, [new(QuestNativeEffects.Experience, ["1"])]);
                tx.Commit();
            }
            Require(progress.GetOrCreate(character) is { Level: 2, Experience: 1, CurrentHp: 41 }
                && progress.GetOrCreate(character).DerivedField72
                == reopened.DerivedField72,
                "A non-upgrade quest grant persisted a temporary percentage or healed HP.");
            using (var read = connection.BeginTransaction(deferred: true))
            {
                var live = activeExperience.ProjectInTransaction(connection, read, character.Id, activeSource);
                Require(live.CurrentHp == 41 && live.DerivedField72
                    == checked((uint)MathF.Round(reopened.DerivedField72 * 1.05f, MidpointRounding.AwayFromZero)),
                    "The live quest projection lost its captured temporary percentage.");
            }
            Write(connection, character.Id, reopened with { CurrentHp = 0 });
            using (var tx = connection.BeginTransaction())
            {
                Expect<InvalidDataException>(() => effects.Apply(connection, tx, character.Id,
                    [new(QuestNativeEffects.Gold, ["10"]), new(QuestNativeEffects.Experience, ["1"])]));
                tx.Rollback();
            }
            Require(progress.GetOrCreate(character).ExtendedProperties[1] == 91
                && progress.GetOrCreate(character) is { CurrentHp: 0, Experience: 0 },
                "A refused dead-player reward committed another reward or revived the character.");
            var ninetyNine = equipment.Rebuild(reopened with { Level = 99, CurrentHp = 41, EquipmentAttributeBaseline = null },
                inventory.Get(account, character.Id)).Profile with
            { Experience = 2400000000UL, CurrentHp = 41 };
            Write(connection, character.Id, ninetyNine);
            using (var tx = connection.BeginTransaction())
            {
                var receipt = experience.ApplyRewardInTransaction(connection, tx, character.Id, 106089375UL);
                Require(receipt.Profile is { Level: 100, Experience: 0 } && receipt.Advance.AtLevelCap,
                    "Large persisted XP was signed-truncated or cap100 queried the unrelated row101 curve.");
                tx.Commit();
            }
            using (var tx = connection.BeginTransaction())
            {
                var capped = experience.ApplyRewardInTransaction(connection, tx, character.Id, 10);
                Require(!capped.Advance.LeveledUp && capped.Advance.DiscardedExperience == 10
                    && capped.Profile == capped.Before, "At-cap reward changed state without an explicit cap receipt.");
                tx.Commit();
            }
            Write(connection, character.Id, reopened with
            { EquipmentAttributeBaseline = reopened.EquipmentAttributeBaseline! with { SourceSha256 = new string('a', 64) } });
            using (var tx = connection.BeginTransaction())
            {
                Expect<InvalidDataException>(() => experience.ApplyRewardInTransaction(connection, tx, character.Id, 1));
                tx.Rollback();
            }
        }
        directory.Complete();
        return Task.CompletedTask;
    }

    private static void Write(SqliteConnection connection, long character, CharacterInitialProfile profile)
    {
        var node = JsonSerializer.SerializeToNode(profile)!.AsObject();
        node["FutureGrowthField"] = 73;
        node.Remove(nameof(CharacterInitialProfile.ExtendedProperties));
        node.Remove(nameof(CharacterInitialProfile.GuildMemberCurrency));
        CharacterProfileTestSupport.WriteJson(connection, character, node.ToJsonString());
        using var tx = connection.BeginTransaction();
        CharacterCurrencyStore.Set(connection, tx, character, 1, 91);
        tx.Commit();
    }

    private static void CheckWire()
    {
        var packet = CharacterExperiencePackets.Experience(7, 0x123456789UL);
        byte[] expected = [0x01, 0x4b, 7, 0, 0, 0, 0x18, 0x04, 0x89, 0x67, 0x45, 0x23, 1, 0, 0, 0];
        Require(packet.SequenceEqual(expected), "S19201 does not preserve the independent actor/key/u64 fixture.");
        Expect<ArgumentOutOfRangeException>(() => CharacterExperiencePackets.Experience(0, 1));
        byte[] levelUp = [0xe6, 0x23, 7, 0, 0, 0, 0, 2, 0, 0x59, 1, 0, 0, 0, 0, 0, 0];
        Require(CharacterExperiencePackets.LevelUp(7, 2, 345).SequenceEqual(levelUp),
            "S9190 actor/mode/level/absolute HP/opaque final DWORD differs from the current reader fixture.");
        Expect<ArgumentOutOfRangeException>(() => CharacterExperiencePackets.LevelUp(0, 2, 345));
        Expect<ArgumentOutOfRangeException>(() => CharacterExperiencePackets.LevelUp(7, 0, 345));
        Expect<ArgumentOutOfRangeException>(() => CharacterExperiencePackets.LevelUp(7, ushort.MaxValue, 345));
        Expect<ArgumentOutOfRangeException>(() => CharacterExperiencePackets.LevelUp(7, 2, uint.MaxValue));
    }

    private static ushort U16(byte[] bytes, int offset) => BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(offset));
    private static uint U32(byte[] bytes, int offset) => BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(offset));
    private static void Require(bool value, string message)
    { if (!value) throw new InvalidOperationException(message); }
    private static void Expect<T>(Action action) where T : Exception
    {
        try { action(); }
        catch (T) { return; }
        throw new InvalidOperationException($"Expected {typeof(T).Name}");
    }
}
