using Impact.Server.Domain;
using Impact.Server.Persistence;
using Impact.Server.Persistence.ClientData;
using Microsoft.Data.Sqlite;

internal static class EquipmentAttributeBaselineTests
{
    internal static Task Run()
    {
        const uint cannonClass = 0x100000;
        var fallback = CharacterInitialProfile.Create(cannonClass);
        Require(!PlayerOffensiveCacheSnapshot.TryCreate(fallback, out _)
            && !PlayerCombatCacheSnapshot.TryCreate(fallback, out _), "Bare fallback acquired combat caches.");
        var reference = "work/runtime/sqlite/impact_client_18_0_1_58.db";
        if (!File.Exists(reference)) return Task.CompletedTask;
        var resources = new ClientResourceCatalog(reference, PlayerCombatCacheSnapshot.ClientSha256,
            "0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388");
        var items = new ClientItemCatalog(new ClientDataCatalog(reference, PlayerCombatCacheSnapshot.ClientSha256,
            "0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388"), resources);
        var candidate = new ClientCandidateEquipmentBaselineCatalog(resources);
        var definitions = new ClientMainWeaponCatalog(resources);
        var catalog = new ClientStrengtheningAttributeCatalog(resources, items.GetItem, definitions);
        var adapter = new ClientMainWeaponStrengtheningAdapter(resources, items.GetItem);
        InventorySnapshot Snapshot(params InventoryItem[] gear) =>
            new([new(0, 30), new(1, 18, InventoryContainerKind.Equipment)], gear);
        var baseline = candidate.GetBaseline(fallback)!;
        Require(baseline is { IsLocalCandidate: true, SourceClientId: 1, SourceColumns: "4..9" }
            && baseline.SourceSha256 == ClientCandidateEquipmentBaselineCatalog.LevelSourceSha256
            && baseline.CoreAttributes == new EquipmentAttributeValues(58, 4, 4, 351, 25, 8)
            && baseline.CriticalDamagePercent == 150,
            "The explicit candidate did not retain its current raw source/hash/values.");
        Require(candidate.GetBaseline(CharacterInitialProfile.Create(4)) is null
            && candidate.GetBaseline(fallback with { Level = 2 }) is null
            && candidate.GetBaseline(fallback with { Provenance = "unknown" }) is null,
            "The local candidate silently expanded its source or level scope.");
        var empty = catalog.Rebuild(fallback, Snapshot());
        Require(empty.Profile.EquipmentAttributeBaseline == baseline && empty.AttributeBaseline == baseline
            && empty.Profile.CurrentHp == 351 && empty.Profile.MaxHp == 351
            && empty.Profile.DerivedField72 == 58 && empty.Profile.DerivedField36 == 25
            && PlayerOffensiveCacheSnapshot.TryCreate(empty.Profile, out var cache)
            && cache == empty.OffensiveCache && PlayerCombatCacheSnapshot.TryCreate(empty.Profile, out _),
            "A captured candidate did not migrate the initial fallback or qualify its caches.");
        Require(catalog.Rebuild(empty.Profile, Snapshot()).Profile == empty.Profile
            && catalog.Rebuild(empty.Profile with { CurrentHp = 1 }, Snapshot()).Profile.CurrentHp == 1
            && catalog.Rebuild(fallback with { CurrentHp = 0 }, Snapshot()).Profile.CurrentHp == 0
            && catalog.Rebuild(fallback with { MaxHp = 200, CurrentHp = 123 }, Snapshot()).Profile.CurrentHp == 123,
            "Candidate initialization healed existing damage, repeated its grant or revived a dead character.");
        Require(!PlayerOffensiveCacheSnapshot.TryCreate(empty.Profile with { ClassMask = 8 }, out _)
            && !PlayerCombatCacheSnapshot.TryCreate(empty.Profile with { Level = 2 }, out _)
            && !PlayerOffensiveCacheSnapshot.TryCreate(empty.Profile with
            { EquipmentAttributeBaseline = baseline with { SourceSha256 = "invalid" } }, out _),
            "A stale or malformed baseline qualified a different profile.");
        for (var bit = 0; bit <= 20; bit++)
        {
            var profile = CharacterInitialProfile.Create(1u << bit);
            var projected = catalog.Rebuild(profile, Snapshot());
            Require(projected.Profile.EquipmentAttributeBaseline is not null
                && projected.Profile.EquipmentAttributeBaseline.IsLocalCandidate == (bit != 2)
                && projected.Profile.DerivedField48 == 150,
                "A current class bit lost its explicit observed/candidate distinction.");
        }

        var cannon = new InventoryItem(1, 1, 1, 5, 110196, 1, 100, Field58: 100);
        var armed = catalog.Rebuild(fallback, Snapshot(cannon));
        Require(armed.MainWeapon is { ActionId: 8301, EffectiveBaseRange: 25, FinalMagicDamage: 194 }
            && armed.Profile.DerivedField72 == 194 && armed.Profile.DerivedField48 == 155
            && armed.OffensiveCache.CriticalDamagePercent == 155
            && armed.MainWeapon.Attacker.FinalCriticalDamagePercent == 155
            && armed.UnappliedEffects.Count == 0
            && armed.MainWeapon.CanResolveOutgoingCombat && armed.MainWeapon.CanResolveIncomingCombat,
            $"Cannon source differs: action={armed.MainWeapon?.ActionId}, range={armed.MainWeapon?.EffectiveBaseRange}, "
            + $"damage={armed.MainWeapon?.FinalMagicDamage}, criticalDamage={armed.Profile.DerivedField48}, attack={armed.Profile.DerivedField72}, "
            + $"macros={string.Join(',', armed.UnappliedEffects.Select(e => e.Macro.MacroId))}.");
        Require(adapter.TryRebuild(fallback, Snapshot(cannon), new(8, 0, 0, 0, 0, 0), out var active, out _)
            && active.Profile.DerivedField72 == 210 && active.Profile.DerivedField48 == 155
            && active.Profile.EquipmentAttributeBaseline == baseline,
            "Candidate core and active percentages did not share one captured source.");
        var target = new CandidatePlayerMeleeTarget(1, 1, 0, 0);
        var critical = CandidatePlayerMeleeDamage.Resolve(armed.MainWeapon!.Attacker, target,
            CandidatePlayerMeleeBranch.NormalPlayerToOrdinaryBiologyEmptyCombatEffects,
            CandidatePlayerMeleeParameters.V15Defaults, new ZeroRandom());
        var ordinary = CandidatePlayerMeleeDamage.Resolve(armed.MainWeapon.Attacker with
        { FinalCriticalDamagePercent = 150 }, target,
            CandidatePlayerMeleeBranch.NormalPlayerToOrdinaryBiologyEmptyCombatEffects,
            CandidatePlayerMeleeParameters.V15Defaults, new ZeroRandom());
        Require(critical.Outcome == CandidateOrdinaryMeleeOutcome.Critical
            && critical.ResolvedDamage == 301 && ordinary.ResolvedDamage == 291,
            "The equipped critical-damage cache did not reach the qualified damage consumer.");
        var unknownEffectWeapon = new InventoryItem(2, 1, 1, 5, 10004, 1, 100, Field58: 100);
        var unknown = catalog.Rebuild(CharacterInitialProfile.Create(16), Snapshot(unknownEffectWeapon));
        var movementFrame = unknown.Profile.AttributeBuildPlan!.CreateFactory(1).ReadSnapshot(DateTimeOffset.MinValue);
        Require(unknown.UnappliedEffects.Count == 0 && movementFrame.Channels.ContainsKey("movement.rate")
            && unknown.MainWeapon is { CanResolveOutgoingCombat: true, CanResolveIncomingCombat: true },
            "Equipment movement macro did not reuse the existing qualified common contribution consumer.");
        var broken = catalog.Rebuild(armed.Profile, Snapshot(cannon with { Durability = 0 }));
        Require(broken.MainWeapon is { ActionId: 1020, FinalMagicDamage: 58 }
            && broken.Profile.DerivedField48 == 150 && broken.UnappliedEffects.Count == 0
            && catalog.Rebuild(armed.Profile, Snapshot(cannon)).Profile == armed.Profile,
            "Cannon critical damage accumulated or survived broken equipment.");
        CheckPersistence(items, catalog, cannonClass);
        CheckExplicitLevelRebuild(resources, items, catalog);
        CheckCurrentLevelGrowth(catalog, adapter);
        return Task.CompletedTask;
    }

    private static void CheckExplicitLevelRebuild(ClientResourceCatalog resources, ClientItemCatalog items,
        ClientStrengtheningAttributeCatalog original)
    {
        var armor = StarterInventory.ForClass(4).Select((entry, index) =>
            new InventoryItem(index + 10, 1, 1, entry.Slot, entry.TemplateId, 1, 0,
                Field58: entry.Field58)).ToArray();
        var weapon = new InventoryItem(20, 1, 1, 5, 10002, 1, 100, Field58: 100)
        { StrengthLevel = 1, StrengthMultiplier = 1.02f, AttributeQuality = new(120, 119, 118, 117, 116, 115) };
        var inventory = new InventorySnapshot([new(0, 30), new(1, 18, InventoryContainerKind.Equipment)],
            armor.Append(weapon).ToArray());
        var levelOne = original.Rebuild(CharacterInitialProfile.Create(4), inventory);
        var upgraded = levelOne.Profile with { Level = 2, CurrentHp = 123 };
        int calls = 0;
        PlayerEquipmentAttributeBaseline? NewLevel(CharacterInitialProfile profile)
        {
            calls++;
            return new(profile.ClassMask, profile.Level, new(201, 14, 9, 401, 22, 11), 173,
                150, 0, 100, 10, profile.Provenance, "Explicit independent synthetic level-two core");
        }
        var definitions = new ClientMainWeaponCatalog(resources);
        var changed = new ClientStrengtheningAttributeCatalog(resources, items.GetItem, definitions, NewLevel);
        var rebuilt = changed.Rebuild(upgraded, inventory);
        Require(calls == 1 && rebuilt.Profile.Level == 2 && rebuilt.AttributeBaseline?.Level == 2
            && rebuilt.Profile.DerivedField72 == 375 && rebuilt.Profile.DerivedField76 == 173
            && rebuilt.Profile.DerivedField32 == 14 && rebuilt.Profile.DerivedField36 == 60
            && rebuilt.Profile.MaxHp == 413 && rebuilt.Profile.CurrentHp == 123
            && rebuilt.Contributions.Single(c => c.Item.Slot == 5).Item == weapon
            && !PlayerOffensiveCacheSnapshot.TryCreate(upgraded, out _),
            "Upgraded equipment reused a stale core, changed the instance or healed HP.");
        calls = 0;
        var adapter = new ClientMainWeaponStrengtheningAdapter(resources, items.GetItem, NewLevel);
        Require(adapter.TryRebuild(upgraded, inventory, new(8, 0, 0, 0, 0, 0), out var active, out _)
            && calls == 1 && active.Profile.DerivedField72 == 405
            && active.Profile.CurrentHp == 123 && active.Profile.EquipmentAttributeBaseline?.Level == 2,
            "Active percentages did not use the same newly captured level core.");
        Require(changed.Rebuild(rebuilt.Profile, inventory).Profile == rebuilt.Profile
            && changed.Rebuild(upgraded with { CurrentHp = 0 }, inventory).Profile.CurrentHp == 0,
            "Level equipment rebuild accumulated attributes or revived a dead profile.");
        var highRequirement = new ClientStrengtheningAttributeCatalog(resources,
            id => id == weapon.TemplateId ? items.GetItem(id)! with { RequiredLevel = 76 } : items.GetItem(id),
            definitions, NewLevel);
        Require(!highRequirement.TryRebuild(upgraded with { Level = 76 }, inventory, out _, out var reason)
            && reason!.Contains("normalized quality", StringComparison.Ordinal),
            "Actor level alone qualified an unresolved high-requirement quality basis.");
    }

    private static void CheckCurrentLevelGrowth(ClientStrengtheningAttributeCatalog catalog,
        ClientMainWeaponStrengtheningAdapter adapter)
    {
        const string growthProvenance = "LocalImpact58NormalLevelGrowthV1";
        var weapon = new InventoryItem(30, 1, 1, 5, 10002, 1, 100, Field58: 100)
        { StrengthLevel = 1, StrengthMultiplier = 1.02f, AttributeQuality = new(120, 119, 118, 117, 116, 115) };
        var inventory = new InventorySnapshot([new(0, 30), new(1, 18, InventoryContainerKind.Equipment)],
            [weapon]);
        var initial = catalog.Rebuild(CharacterInitialProfile.Create(4), inventory);
        Require(!catalog.TryRebuild(initial.Profile with { Level = 2 }, inventory, out _, out _),
            "Changing only Level bypassed the growth profile qualification.");
        foreach (ushort level in new ushort[] { 2, 50, 100 })
        {
            // Hash-checked current rows1/2/50/100, independently anchored to
            // the observed class4 pre-equipment core rather than final caches.
            var expectedCore = level switch
            {
                2 => new EquipmentAttributeValues(190, 4, 4, 356, 21, 50),
                50 => new EquipmentAttributeValues(799, 316, 316, 9891, 426, 674),
                100 => new EquipmentAttributeValues(2627, 1254, 1254, 34417, 1645, 2549),
                _ => throw new InvalidOperationException("Unexpected test level.")
            };
            var upgraded = initial.Profile with { Level = level, Provenance = growthProvenance, CurrentHp = 123 };
            if (!adapter.TryRebuild(upgraded, inventory, null, out var result, out var reason))
                throw new InvalidOperationException(reason ?? "The current growth provider did not qualify the upgraded equipment.");
            Require(result.AttributeBaseline is { IsLocalCandidate: true } baseline
                && baseline.Level == level && baseline.SourceClientId == level
                && baseline.CoreAttributes == expectedCore
                && result.Profile.DerivedField72 == expectedCore.Attack + 174
                && result.Profile.DerivedField76 == expectedCore.Attack
                && result.Profile.CurrentHp == 123
                && result.Contributions.Single().Item == weapon
                && catalog.Rebuild(result.Profile, inventory).Profile == result.Profile,
                $"Class4 growth differs at level{level}: core={result.AttributeBaseline?.CoreAttributes}, "
                + $"initial={initial.AttributeBaseline?.CoreAttributes}, main/sub={result.Profile.DerivedField72}/{result.Profile.DerivedField76}, "
                + $"HP={result.Profile.CurrentHp}, source={result.AttributeBaseline?.SourceClientId}, "
                + $"repeated={catalog.Rebuild(result.Profile, inventory).Profile == result.Profile}.");
        }
        var empty = new InventorySnapshot(inventory.Containers, []);
        for (var bit = 0; bit <= 20; bit++)
        {
            var levelTwo = CharacterInitialProfile.Create(1u << bit) with
            { Level = 2, Provenance = growthProvenance, CurrentHp = 0 };
            var result = catalog.Rebuild(levelTwo, empty);
            Require(result.Profile.CurrentHp == 0 && result.AttributeBaseline?.SourceClientId == 2
                && result.Profile.DerivedField72 == (bit == 2 ? 190u : 58u)
                && result.Profile.DerivedField60 == (bit == 2 ? 20 : 10),
                "Current growth qualification lost a class anchor or revived a dead profile.");
        }
        var cannon = new InventoryItem(31, 1, 1, 5, 110196, 1, 100, Field58: 100);
        var cannonInventory = new InventorySnapshot(inventory.Containers, [cannon]);
        var cannonLevelTwo = CharacterInitialProfile.Create(0x100000) with
        { Level = 2, Provenance = growthProvenance };
        Require(adapter.TryRebuild(cannonLevelTwo, cannonInventory, null, out var upgradedCannon, out _)
            && upgradedCannon.Profile.DerivedField72 == 194 && upgradedCannon.Profile.DerivedField48 == 155
            && upgradedCannon.Profile.CurrentHp == 1 && upgradedCannon.MainWeapon?.ActionId == 8301,
            "Level growth lost the cannon macro or repeated the initial fallback HP grant.");
        Require(!catalog.TryRebuild(initial.Profile with { Level = 101, Provenance = growthProvenance },
            inventory, out _, out _), "Normal growth qualified the separate level101+ phase.");
    }

    private static void CheckPersistence(ClientItemCatalog items, ClientStrengtheningAttributeCatalog catalog, uint classMask)
    {
        var path = Path.Combine("work/tmp/tests", "candidate-core-" + Guid.NewGuid().ToString("N"), "business.db");
        var characters = new CharacterStore(path);
        characters.Initialize();
        var account = characters.GetOrCreateLocalAccount("candidate-core-test");
        var character = characters.Create(account, 0, "候选属性短检", checked((int)classMask), new byte[32]);
        var progress = new CharacterProgressStore(path);
        progress.GetOrCreate(character);
        var inventory = new InventoryStore(path, items.GetItem);
        inventory.EnsureInitial(account, character.Id, "candidate-core-fixture",
            [new(0, 30), new(1, 18, InventoryContainerKind.Equipment)], []);
        using var connection = new SqliteConnection($"Data Source={path};Foreign Keys=True");
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "UPDATE character_progress SET profile_json=json_set(profile_json,'$.FutureCoreField',73); INSERT OR REPLACE INTO character_currency_balances SELECT character_id,0,1,23,0 FROM character_progress;";
        command.ExecuteNonQuery();
        var store = new StrengtheningAttributeStore(path, catalog);
        using (var transaction = connection.BeginTransaction())
        {
            var receipt = store.RecalculateInTransaction(connection, transaction, account, character.Id);
            Require(receipt.AttributesChanged && receipt.Projection.Profile.CurrentHp == 351,
                "Candidate migration did not participate in the caller transaction.");
            transaction.Rollback();
        }
        Require(progress.GetOrCreate(character) is { EquipmentAttributeBaseline: null, CurrentHp: 1, MaxHp: 1 },
            "Rolled-back candidate migration leaked metadata or health.");
        var first = store.Recalculate(account, character.Id);
        var reopened = new StrengtheningAttributeStore(path, catalog).Recalculate(account, character.Id);
        Require(first.AttributesChanged && !reopened.AttributesChanged
            && first.Projection.OffensiveCache == reopened.Projection.OffensiveCache
            && first.Projection.DefensiveCache == reopened.Projection.DefensiveCache
            && first.Projection.Profile.CurrentHp == reopened.Projection.Profile.CurrentHp
            && reopened.Projection.Profile.EquipmentAttributeBaseline is { IsLocalCandidate: true }
            && PlayerOffensiveCacheSnapshot.TryCreate(progress.GetOrCreate(character), out _),
            "Reopen lost the candidate metadata, cache qualification or idempotence.");
        command.CommandText = "SELECT json_extract(profile_json,'$.FutureCoreField') FROM character_progress;";
        Require(Convert.ToInt64(command.ExecuteScalar()) == 73 && progress.GetOrCreate(character).ExtendedProperties[1] == 23,
            "Candidate persistence replaced unknown profile or currency values.");
    }

    private static void Require(bool value, string message)
    { if (!value) throw new InvalidOperationException(message); }

    private sealed class ZeroRandom : ICandidateOrdinaryMeleeRandom
    {
        public int Next(int exclusiveMaximum) => 0;
    }
}
