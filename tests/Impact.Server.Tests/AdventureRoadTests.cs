using System.Text.Json;
using Impact.Server.Domain;
using Impact.Server.Persistence;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Protocol;
using Microsoft.Data.Sqlite;

internal static class AdventureRoadTests
{
    internal static Task Run()
    {
        var resources = new ClientResourceCatalog("work/runtime/sqlite/impact_client_18_0_1_58.db",
            ClientPlayerAttributeCatalog.CurrentGameSha256, ClientPlayerAttributeCatalog.CurrentPackageIndexSha256);
        var catalog = new ClientAdventureRoadCatalog(resources, new(resources));
        for (int bit = 0; bit < 21; bit++)
        {
            var definition = catalog.Get(1u << bit);
            Require(definition.Nodes.ContainsKey(40) && definition.Nodes.Keys.All(p => p <= 80), "Current profession grid identity changed.");
        }
        var road = catalog.Get(1u << 20);
        Require(road.Nodes[40].DefinitionIds.SequenceEqual(new uint[] { 52360, 120700, 62343 })
            && road.Budget(2) == 0 && road.Budget(3) == 2 && road.Budget(4) == 2
            && road.Budget(75) == 26 && road.Budget(100) == 26 && catalog.ResetGold(4) == 1,
            "Current grid IDs, P337 cap or raw reset cost changed.");
        Reject(() => catalog.Get(3));
        Reject(() => road.Add(4, [40], [31, 41]));
        Reject(() => road.Add(4, [40], [30]));
        Reject(() => road.Add(4, [40], [uint.MaxValue]));
        Reject(() => road.Add(4, [40], [41, 41]));
        Require(road.Add(4, [40, 41], [41]).SequenceEqual(new uint[] { 40, 41 }), "A full replay spent points twice.");
        var decoded = new PacketReader(AdventureRoadPackets.State([40, 41]));
        Require(decoded.U16() == 52112 && decoded.U32() == 1 && decoded.U16() == 2
            && decoded.U32() == 40 && decoded.U32() == 41, "Native state widths changed."); decoded.End();
        Require(AdventureRoadPackets.ReadLearn(new(new PacketWriter(56332).U16(1).U32(41).Build()[2..]))
            .SequenceEqual(new uint[] { 41 }), "Native learning request was decoded as a full selection.");
        Reject(() => AdventureRoadPackets.ReadLearn(new(new byte[] { 1, 0, 41 })));

        using var temporary = new SqliteTestDirectory("adventure-road");
        var path = Path.Combine(temporary.Path, "business.db");
        var characters = new CharacterStore(path); characters.Initialize();
        var account = characters.GetOrCreateLocalAccount("road-test");
        var character = characters.Create(account, 0, "冒险事务测试", 1 << 20, new byte[32]);
        var progress = new CharacterProgressStore(path); progress.GetOrCreate(character);
        var items = new ClientItemCatalog(new ClientDataCatalog(resources.DatabasePath,
            resources.GameSha256, resources.PackageIndexSha256), resources);
        var inventory = new InventoryStore(path, items.GetItem);
        inventory.EnsureInitial(account, character.Id, "road-fixture", [new(0, 30), new(1, 32, InventoryContainerKind.Equipment)],
            [new(1, 5, 110196, 1, Field58: 100)]);
        var equipment = new ClientStrengtheningAttributeCatalog(resources, items.GetItem, new(resources));
        var adapter = new ClientMainWeaponStrengtheningAdapter(resources, items.GetItem);
        var weapons = new PlayerWeaponResourceStore(path, new(resources, adapter));
        weapons.Recalculate(account, character.Id);
        var xp = new CharacterExperienceStore(new(resources), equipment, adapter);
        using (var db = new SqliteConnection($"Data Source={path};Pooling=False"))
        {
            db.Open(); using var tx = db.BeginTransaction();
            var proposed = xp.SetLevelInTransaction(db, tx, character.Id, 4);
            Require(proposed.AdventureRoadNodes.SequenceEqual(new uint[] { 40 }), "Opening was not staged inside growth transaction.");
            tx.Rollback();
        }
        Require(progress.GetOrCreate(character).Level == 1 && progress.GetOrCreate(character).AdventureRoadNodes.Count == 0,
            "Rolled-back growth leaked the opening selection.");
        using (var db = new SqliteConnection($"Data Source={path};Pooling=False"))
        {
            db.Open(); using var tx = db.BeginTransaction(); xp.SetLevelInTransaction(db, tx, character.Id, 4); tx.Commit();
            using var query = db.CreateCommand();
            query.CommandText = "UPDATE character_progress SET profile_json=json_set(profile_json,'$.FutureRoadField',73);"; query.ExecuteNonQuery();
        }
        var effects = new ClientAdventureRoadEffectCatalog(resources);
        var store = new CharacterAdventureRoadStore(path, catalog, weapons);
        void Commit(AdventureRoadCommit proposed, Action commit) { effects.RequireLearnable(proposed.Profile); commit(); }
        var before = progress.GetOrCreate(character);
        var center = effects.Project(before, new(1, PlayerAttributeMacroFactory.QualifiedDefinitions));
        Require(center.PendingCenterEffects.Count == 0 && center.ActiveSources.Count == 1,
            "Mapped central macro families did not produce their complete source.");
        var centerFactory = new PlayerAttributeFactory(1, PlayerAttributeMacroFactory.QualifiedDefinitions);
        centerFactory.CompileCombatCore(_ => PlayerCombatAttributeCore.FromProfile(before));
        centerFactory.ApplyBatch(center.ActiveSources);
        var centerFrame = centerFactory.ReadSnapshot(DateTimeOffset.UtcNow);
        Require(centerFrame.CanCalculateCombat
            && centerFrame.Skills.EffectiveLevel(4, 1u << 20) == 7
            && centerFrame.Skills.EffectiveLevel(4, 1u << 6) == 4
            && centerFrame.Skills.EffectReplacements[52340] == 120698
            && centerFrame.Channels["combat.against-target-element.2"].Value == 25
            && centerFrame.Channels["combat.against-target-element.4"].Value == 25
            && centerFrame.Channels["combat.damage.skill.0"].Value == 5
            && centerFrame.Channels["combat.damage.skill.2"].Value == 5
            && centerFrame.Channels["combat.penetration.rating"].Value == 100,
            "Central passive snapshot lost conditions, formula levels, effect substitution or penetration units.");
        Require(!centerFactory.ApplyBatch(center.ActiveSources).Published, "Repeated central source stacked its skills or damage.");
        VerifyCentralDamage(centerFrame);
        var panels = PlayerPanelAttributePackets.ConditionalAttributes(1, centerFrame);
        float Panel(ushort key)
        {
            var reader = new PacketReader(panels.Single(p => BitConverter.ToUInt16(p, 6) == key));
            Require(reader.U16() == 57191 && reader.U32() == 1 && reader.U16() == key, "Invalid absolute panel identity.");
            return BitConverter.UInt32BitsToSingle(reader.U32());
        }
        Require(Panel(1096) == 25 && Panel(1098) == 25 && Panel(1095) == 0 && Panel(1112) == 100,
            "Conditional native panel exit used the wrong element family or units.");
        centerFactory.RemoveSource(ClientAdventureRoadEffectCatalog.Source(1u << 20, 40));
        Require(centerFactory.ReadSnapshot(DateTimeOffset.UtcNow).Skills.EffectiveLevel(4, 1u << 20) == 4
            && centerFactory.ReadSnapshot(DateTimeOffset.UtcNow).Skills.EffectReplacements.Count == 0,
            "Withdrawing a passive left skill modifiers or replacement metadata.");
        VerifyOtherSource(resources, before);
        Reject(() => store.Learn(character, [31], Commit));
        Require(progress.GetOrCreate(character).AdventureRoadNodes.SequenceEqual(new uint[] { 40 }), "Unsupported node spent points.");
        var learned = store.Learn(character, [41], Commit);
        Require(learned.State.RemainingPoints == 0 && learned.Profile.DerivedField72 > before.DerivedField72,
            "Learning attack node did not rebuild final combat attributes.");
        var replay = store.Learn(character, [41], Commit);
        Require(!replay.Changed && replay.Profile.DerivedField72 == learned.Profile.DerivedField72, "Replay stacked a passive twice.");
        Reject(() => store.Reset(character, (_, _) => throw new InvalidDataException("test-preflight")));
        var money = new CharacterCurrencyStore(path);
        money.SetBalance(account, character.Id, 1, 0);
        Reject(() => store.Reset(character, Commit));
        Require(progress.GetOrCreate(character).AdventureRoadNodes.Count == 2, "Failed reset lost nodes.");
        money.SetBalance(account, character.Id, 1, 9);
        var reset = store.Reset(character, Commit);
        Require(reset.GoldAfter == 8 && reset.Profile.DerivedField72 == before.DerivedField72
            && reset.State.RemainingPoints == 1, "Reset debit and passive removal were not composed atomically.");
        Require(!store.Reset(character, Commit).Changed && money.GetBalance(account, character.Id, 1) == 8,
            "Repeated empty reset charged again.");
        store.Learn(character, [41], Commit);
        using (var db = new SqliteConnection($"Data Source={path};Pooling=False"))
        {
            db.Open(); using var tx = db.BeginTransaction();
            var grown = xp.SetLevelInTransaction(db, tx, character.Id, 6);
            Require(grown.AdventureRoadNodes.Count == 2 && grown.DerivedAttributePercentages!.Attack == learned.Profile.DerivedAttributePercentages!.Attack,
                "Growth discarded the permanent road source."); tx.Commit();
            using var query = db.CreateCommand(); query.CommandText = "SELECT json_extract(profile_json,'$.FutureRoadField') FROM character_progress;";
            Require(Convert.ToInt64(query.ExecuteScalar()) == 73, "Road mutation replaced an unknown JSON field.");
        }
        var hpBefore = progress.GetOrCreate(character);
        var hpAfter = store.Learn(character, [49], Commit).Profile;
        Require(hpAfter.MaxHp > hpBefore.MaxHp && hpAfter.CurrentHp == hpBefore.CurrentHp, "HP passive healed during learning.");
        Require(JsonSerializer.Serialize(weapons.Recalculate(account, character.Id).Profile) == JsonSerializer.Serialize(hpAfter),
            "Equipment rebuild lost or double counted permanent road contributions.");
        temporary.Complete();
        return Task.CompletedTask;
    }
    private static void VerifyCentralDamage(PlayerBattleAttributeSnapshot snapshot)
    {
        var now = DateTimeOffset.UtcNow;
        var target = new CandidatePlayerMeleeTarget(4, 4, 0, 0);
        var spell = new CandidatePlayerSkillDamageInputs(100, 0, 0, 0, 0, 0, 0, 0, 0);
        var attacker = new CandidatePlayerSkillAttacker(4, 4, 11, 1000, 150, 0, 0);
        int Damage(int element, string category)
            => CombatDamageCalculator.Resolve(new PlayerSkillDamageRequest(attacker, target, spell,
                CandidatePlayerTargetSkillBranch.NormalPlayerToOrdinaryBiologyEmptyCombatEffects,
                CandidatePlayerMeleeParameters.V15Defaults,
                new(snapshot, new(SkillElement: 0, TargetAttribute: element, TargetCategory: category), now)),
                new CentralRolls()).ResolvedDamage;
        // 11 -> elemental14 -> critical21 -> outgoing22. Applying the generic
        // 5% before element/critical would incorrectly produce23.
        Require(Damage(2, "ordinary") == 22 && Damage(4, "ordinary") == 22
            && Damage(1, "ordinary") == 18 && Damage(2, "boss") == 23,
            "Central conditional damage used the wrong selector, category or rounding phase.");
        var melee = CombatDamageCalculator.Resolve(new PlayerMeleeDamageRequest(new(4, 11, 1000, 150, 0, 0, 0), target,
            CandidatePlayerMeleeBranch.NormalPlayerToOrdinaryBiologyEmptyCombatEffects,
            CandidatePlayerMeleeParameters.V15Defaults,
            new(snapshot, new(SkillElement: 0, TargetAttribute: 2, TargetCategory: "ordinary"), now)), new CentralRolls());
        Require(melee.ResolvedDamage == 22 && melee.PhysicalDamage == 14,
            "Central ordinary damage lost the target-element or post-critical outgoing stage.");
    }

    private sealed class CentralRolls : ICandidateOrdinaryMeleeRandom
    {
        public int Next(int bound) => 0;
    }

    private static void VerifyOtherSource(ClientResourceCatalog resources, CharacterInitialProfile profile)
    {
        var factory = new PlayerAttributeFactory(3, PlayerAttributeMacroFactory.QualifiedDefinitions);
        var template = new ClientCombatEffectCatalog(resources).Get(52360).Definition!;
        CurrentCombatEffectMacro Macro(uint kind, params decimal[] args)
            => new(1, kind, args.Select(v => v.ToString(System.Globalization.CultureInfo.InvariantCulture)).ToArray(), new(kind, args));
        var source = new AttributeSource(AttributeSourceKind.Passive, "independent-resource-family");
        var skill = PlayerAttributeMacroFactory.Project(template with
        { Macros = [Macro(2114, 7, 3, 0, 0, 0, 0)] }, source, factory);
        Require(skill.Complete, "Another profession's weapon level selector was not supported.");
        PlayerAttributeMacroFactory.ReplaceCompleteSource(factory, source, skill);
        Require(factory.ReadSnapshot(DateTimeOffset.UtcNow).Skills.EffectiveLevel(4, 1u << 6) == 7
            && factory.ReadSnapshot(DateTimeOffset.UtcNow).Skills.EffectiveLevel(4, 1u << 20) == 4,
            "Weapon level bonuses leaked across professions.");
        Require(!PlayerAttributeMacroFactory.Project(template with
        { Macros = [Macro(2114, 22, 3, 0, 0, 0, 0)] }, source, factory).Complete,
            "Unknown profession selector received success.");
        var level = PlayerAttributeMacroFactory.Project(template with
        { Macros = [Macro(2210, 100, 200, 101, 201, 0, 0)] }, source, factory);
        PlayerAttributeMacroFactory.ReplaceCompleteSource(factory, source, level);
        var snapshot = factory.ReadSnapshot(DateTimeOffset.UtcNow);
        Require(snapshot.Skills.WeaponLevels.Count == 0 && snapshot.Skills.EffectReplacements[100] == 200
            && snapshot.Skills.EffectReplacements[101] == 201,
            "Complete source replacement lost one skill group or retained stale levels.");
    }

    private static void Reject(Action action)
    { try { action(); } catch (InvalidDataException) { return; } throw new InvalidOperationException("Invalid road request accepted."); }
    private static void Require(bool value, string reason) { if (!value) throw new InvalidOperationException(reason); }
}
