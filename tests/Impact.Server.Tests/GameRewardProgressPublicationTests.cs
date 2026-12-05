using System.Buffers.Binary;
using Impact.Server.Domain;
using Impact.Server.Hosting;
using Impact.Server.Persistence;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Protocol;

internal static class GameRewardProgressPublicationTests
{
    internal static Task Run()
    {
        var resources = new ClientResourceCatalog("work/runtime/sqlite/impact_client_18_0_1_58.db",
            PlayerCombatCacheSnapshot.ClientSha256, ClientPlayerAttributeCatalog.CurrentPackageIndexSha256);
        var growth = new ClientCharacterGrowthCatalog(resources);
        var items = new ClientItemCatalog(new ClientDataCatalog("work/runtime/sqlite/impact_client_18_0_1_58.db",
            PlayerCombatCacheSnapshot.ClientSha256, ClientPlayerAttributeCatalog.CurrentPackageIndexSha256), resources);
        var equipment = new ClientStrengtheningAttributeCatalog(resources, items.GetItem, new ClientMainWeaponCatalog(resources));
        var experience = new CharacterExperienceStore(growth, equipment);
        var inventory = new InventorySnapshot([new(0, 30), new(1, 32, InventoryContainerKind.Equipment)], []);
        var before = equipment.Rebuild(CharacterInitialProfile.Create(4), inventory).Profile;
        var skillCatalog = new ClientSkillCatalog(resources);
        var registered = skillCatalog.GetLevelAbilities(before).ToDictionary(value => value.SkillId, value => (ushort)value.RawValue);
        Check(386, false);
        Check(growth.GetNormalExperienceRequired(before.Level), true);

        void Check(ulong amount, bool levelUp)
        {
            var scene = new SharedSceneInstance(new("reward-progress-" + amount),
                [new(1, 77, new(0, 0), IsOffensiveTarget: true, InitialMaxHp: 5, InitialLevel: 1,
                    DeathCleanupProfile: new(false))]);
            var player = scene.RegisterPlayer(1, 1, new(0, 0), before.CurrentHp, before.MaxHp);
            var target = scene.Snapshot().Actors.Single(value => value.Kind == SceneActorKind.Biology);
            Require(scene.TryDamage(player, target.ActorId, 5, 1).Change is { AfterHp: 0 }, "Reward source was not a real committed death.");
            var entry = new MonsterRewardEntry(scene.ReadBiologyDeaths().Single(), new(77, amount, [], [])) { PreparedDrops = [] };
            var store = new MonsterRewardStore("work/tmp/unused-progress-publication.db",
                new InventoryStore("work/tmp/unused-progress-publication.db", items.GetItem), experience);
            CharacterAssetMutationContext Context(CharacterInitialProfile profile, bool duplicate = false) => new(
                new(inventory, profile, 0, 0, 0), () => 1, () => 1, _ => duplicate, _ => false);
            var planned = store.PlanDeferred(Context(before), 1, scene.Key, [entry], 1000, null,
                MonsterRewardDeathReadiness.CommittedMapDeath);
            var result = GameRewardProgressBusiness.Prepare(1, before, planned.Profile, planned.Result.Settlements, skillCatalog, registered);
            var xp = result.Frames.Where(frame => Id(frame) == CharacterExperiencePackets.ExperienceMessage).ToArray();
            Require(xp.Length == 1 && xp[0].Length == 16
                && BinaryPrimitives.ReadUInt32LittleEndian(xp[0].AsSpan(2)) == 1
                && BinaryPrimitives.ReadUInt64LittleEndian(xp[0].AsSpan(8)) == planned.Profile.Experience,
                "Real reward progress was lost by the Map-only profile projection.");
            Require(result.Frames.Count(frame => Id(frame) == CharacterExperiencePackets.LevelUpMessage) == (levelUp ? 1 : 0),
                "A fixed reward lost or duplicated its real level transition.");
            if (levelUp)
            {
                var derived = PlayerDerivedStatsPublisher.Prepare(1, planned.Profile);
                Require(!result.Frames.Any(frame => derived.Any(panel => frame.AsSpan().SequenceEqual(panel))),
                    "Game emitted a permanent-only panel before Map's actual Buff/Fury panel publication.");
                var legacy = new GameBusinessFrameCollector();
                PlayerProgressPublisher.PublishAsync(legacy, 1, 1, before, planned.Profile, CancellationToken.None)
                    .GetAwaiter().GetResult();
                Require(derived.All(panel => legacy.Frames.Any(frame => frame.AsSpan().SequenceEqual(panel))),
                    "The shared progress publisher lost its ordinary single-host derived-stat output.");
            }
            var replayed = store.PlanDeferred(Context(planned.Profile, duplicate: true), 1, scene.Key, [entry], 1000, null,
                MonsterRewardDeathReadiness.CommittedMapDeath);
            var replay = GameRewardProgressBusiness.Prepare(1, planned.Profile, replayed.Profile,
                replayed.Result.Settlements, skillCatalog, result.Skills);
            Require(replay.Frames.Length == 0, "A duplicate death generated a second progress presentation.");
            var zeroPlanned = store.PlanDeferred(Context(before), 1, scene.Key,
                [entry with { Definition = entry.Definition with { BaseExperience = 0 } }], 1000, null,
                MonsterRewardDeathReadiness.CommittedMapDeath);
            var zero = GameRewardProgressBusiness.Prepare(1, before, zeroPlanned.Profile,
                zeroPlanned.Result.Settlements, skillCatalog, registered);
            Require(zero.Frames.Length == 0, "A zero-XP death fabricated an experience receipt.");
            var expectedSkills = skillCatalog.GetLevelAbilities(planned.Profile, registered.Keys);
            Require(expectedSkills.All(value => result.Skills.GetValueOrDefault(value.SkillId) == value.RawValue),
                "Reward growth did not freeze its actual learned skill values.");
        }
        return Task.CompletedTask;
    }
    private static ushort Id(byte[] value) => BinaryPrimitives.ReadUInt16LittleEndian(value);
    private static void Require(bool value, string diagnostic) { if (!value) throw new InvalidOperationException(diagnostic); }
}
