using Impact.Server.Domain;
using Impact.Server.Hosting;
using Impact.Server.Persistence;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Protocol;
using Microsoft.Data.Sqlite;

internal static partial class PlayerTargetSkillSessionTests
{
    internal static async Task VerifyLevelSkillRegistrationOnly()
    {
        var packet = PlayerSkillRegistrationPackets.Register(52335, ushort.MaxValue);
        var reader = new PacketReader(packet);
        Require(packet.Length == 12 && reader.U16() == 41655 && reader.U16() == 52335
            && reader.U16() == 52335 && reader.U16() == ushort.MaxValue && reader.U32() == 0,
            "Skill registration truncated its raw value, shifted the source IDs or omitted Field40.");
        reader.End();
        reader = new PacketReader(PlayerSkillRegistrationPackets.UpdateValues([new(51501, 4), new(51502, 100)]));
        Require(reader.U16() == 61419 && reader.U16() == 2 && reader.U16() == 51501 && reader.U16() == 4
            && reader.U16() == 51502 && reader.U16() == 100, "Skill value updates changed their count, pair order or WORD widths.");
        reader.End();
        foreach (var invalid in new Action[]
        {
            () => PlayerSkillRegistrationPackets.Register(0, 1),
            () => PlayerSkillRegistrationPackets.Register(52335, 0)
        })
        {
            try { invalid(); throw new Exception("Invalid registration was accepted."); }
            catch (ArgumentOutOfRangeException) { }
        }

        var resources = new ClientResourceCatalog(Canonical, GameHash, IndexHash);
        var map = new ClientSceneCatalog(Canonical, GameHash, IndexHash).GetMap(2)!;
        foreach (var (mask, weapon, skill) in new (uint, uint, ushort)[]
        { (4, 10002, 51503), (1048576, 110196, 52335) })
        {
            using var directory = new SqliteTestDirectory("level-skill-tests");
            var f = new Fixture(resources, map, equip: true, classMask: mask, testWeapon: weapon,
                databasePath: Path.Combine(directory.Path, "business.db"));
            var growth = new ClientCharacterGrowthCatalog(resources);
            var xp = new CharacterExperienceStore(growth,
                new(resources, f.Inventory.GetDefinition, new ClientMainWeaponCatalog(resources)),
                new ClientMainWeaponStrengtheningAdapter(resources, f.Inventory.GetDefinition));
            await using (var wire = await Transport.Open(f))
            {
                await wire.Enter();
                var start = wire.RegisteredValues();
                Require(!start.ContainsKey(skill), "A level-one actor received the level-four skill.");
                await wire.CommitProgress((_, _) =>
                {
                    using var db = new SqliteConnection($"Data Source={f.DatabasePath};Pooling=False"); db.Open();
                    using var tx = db.BeginTransaction();
                    var profile = xp.SetLevelInTransaction(db, tx, f.Character.Id, 3);
                    wire.ValidateProgressProfile(profile); tx.Commit();
                    return new ScenePersistedHealth<CharacterInitialProfile>(profile, profile.CurrentHp, profile.MaxHp, profile);
                }, _ => [], progressPublisher: true);
                var levelThreePackets = await wire.Drain();
                Require(!wire.RegisteredValues().ContainsKey(skill)
                    && !levelThreePackets.Any(p => Id(p) == PlayerSkillRegistrationPackets.Message)
                    && levelThreePackets.Count(p => Id(p) == PlayerSkillRegistrationPackets.ValuesMessage) == 1
                    && start.Keys.Where(k => f.Skills.GetByClientId(k)?.ClassMask == mask)
                        .All(k => wire.RegisteredValues()[k] == 3), "Level-three update missed ordinary levels or leaked a future skill.");

                var required = growth.GetNormalExperienceRequired(3);
                try
                {
                    await wire.CommitProgress<CharacterExperienceReceipt>((_, _) =>
                    {
                        using var db = new SqliteConnection($"Data Source={f.DatabasePath};Pooling=False"); db.Open();
                        using var tx = db.BeginTransaction();
                        xp.ApplyRewardInTransaction(db, tx, f.Character.Id, required);
                        throw new InvalidDataException("level-skill-rollback");
                    }, _ => [], progressPublisher: true);
                    throw new Exception("Failed reward was accepted.");
                }
                catch (InvalidDataException error) when (error.Message == "level-skill-rollback") { }
                Require(f.Progress.GetOrCreate(f.Character).Level == 3 && !wire.RegisteredValues().ContainsKey(skill)
                    && wire.RegisteredValues().Where(a => f.Skills.GetByClientId(a.Key)?.ClassMask == mask).All(a => a.Value == 3)
                    && !(await wire.Drain()).Any(p => Id(p) is PlayerSkillRegistrationPackets.Message or PlayerSkillRegistrationPackets.ValuesMessage),
                    "Rolled-back XP published or granted a skill.");

                async Task<PlayerProgressCommit<CharacterExperienceReceipt>?> Reward(ulong amount) =>
                    await wire.CommitProgress((_, fury) =>
                    {
                        using var db = new SqliteConnection($"Data Source={f.DatabasePath};Pooling=False"); db.Open();
                        using var tx = db.BeginTransaction();
                        var receipt = xp.ApplyRewardInTransaction(db, tx, f.Character.Id, amount, new(fury, 0, 0, 0, 0, 0));
                        wire.ValidateProgressProfile(receipt.Profile); tx.Commit();
                        return new ScenePersistedHealth<CharacterExperienceReceipt>(receipt,
                            receipt.Profile.CurrentHp, receipt.Profile.MaxHp, receipt.Profile);
                    }, _ => [], progressPublisher: true);
                var commit = await Reward(required);
                var packets = await wire.Drain();
                Require(commit?.Profile.Level == 4 && commit.NewAbilities.Single().SkillId == skill
                    && packets.Count(p => Id(p) == PlayerSkillRegistrationPackets.Message) == 1
                    && packets.Any(p => p.SequenceEqual(PlayerSkillRegistrationPackets.Register(skill, 4)))
                    && commit.UpdatedAbilities.Count == 2
                    && packets.Count(p => Id(p) == PlayerSkillRegistrationPackets.ValuesMessage) == 1
                    && packets.Any(p => p.SequenceEqual(PlayerSkillRegistrationPackets.UpdateValues(commit.UpdatedAbilities)))
                    && packets.ToList().FindIndex(p => Id(p) == CharacterExperiencePackets.LevelUpMessage)
                        < packets.ToList().FindIndex(p => Id(p) == PlayerSkillRegistrationPackets.Message)
                    && f.Skills.AssessLearning(skill, new(4, mask, 0, wire.RegisteredValues())).MeetsKnownConditions,
                    "Real XP upgrade missed the native skill delta, ordering or server cast eligibility.");
                foreach (var key in wire.RegisteredValues().Keys.Where(k => f.Skills.GetByClientId(k)?.ClassMask == mask))
                {
                    var assessment = f.Skills.AssessLearning(key, new(4, mask, 0, wire.RegisteredValues()));
                    Require(f.Services.Definitions.GetRegistered(key, assessment, new(0, 0, 0, "qualified base-level fixture"), out _)
                        is { FormulaKey: 4 }, "Combat formula did not consume the refreshed ordinary base level.");
                }
                var duplicate = (await Reward(1))!;
                Require(duplicate.NewAbilities.Count == 0 && duplicate.UpdatedAbilities.Count == 0
                    && !(await wire.Drain()).Any(p => Id(p) is PlayerSkillRegistrationPackets.Message or PlayerSkillRegistrationPackets.ValuesMessage),
                    "Repeated XP notified the already learned skill again.");
            }
            await using (var reconnect = await Transport.Open(f))
            {
                VerifyEquippedWeaponDurability(await reconnect.Enter(), f, 100, skill, 4);
                Require(reconnect.RegisteredValues().GetValueOrDefault(skill) == 4
                    && reconnect.RegisteredValues().Where(a => f.Skills.GetByClientId(a.Key)?.ClassMask == mask).All(a => a.Value == 4),
                    "Reconnect did not recover server-side learned state from the saved level.");
            }
            directory.Complete();
        }
    }
}
